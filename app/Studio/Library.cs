using Strofa.Lyrics;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Styles;

namespace Strofa.Studio;

/// <summary>La libreria: i brani con le loro modifiche e i preset. Si guarda, si apre e si copia da qui; chi modifica passa a Personalizza.</summary>
sealed unsafe partial class StudioWindow
{
    List<(string Key, SongProfile Profile)> _songs = [], _deleted = [];
    int _read = -1;                                       // a quale stato dell'archivio corrispondono i due elenchi
    string _find = "", _styleName = "";
    (string? Key, double At) _removing;                   // ciò di cui si è chiesta l'eliminazione, e quando
    (string Key, int Version) _conservedFor;
    List<(string Path, DateTime At)> _conserved = [];

    void LibraryPage(Box b)
    {
        // L'anteprima accompagna l'elenco solo se c'è spazio e c'è qualcosa da far vedere.
        bool wide = b.W >= 980 * S && Current != null;
        var list = wide ? b with { W = Math.Clamp(b.W * .46f, 460 * S, 620 * S) } : b;
        _painter.Fill(list, Ink.Panel);
        _limits = list.Inset(Near * S);
        var head = new Box(list.X + Pad * S, list.Y + Gap * S, Math.Min(list.W - 2 * Pad * S, 300 * S), 34 * S);
        int view = _ui.Segments(head, ["Brani", "Preset"], _presets ? 1 : 0);
        if (view >= 0) _ui.Do(() => { _presets = view == 1; _ui.Focus = 0; });
        float top = head.Bottom + Gap * S;
        _painter.Fill(new(list.X, top, list.W, 1), Ink.Line);
        Column(Ui.Id("libreria", _presets), new(list.X, top + 1, list.W, list.Bottom - top - 1), () => { if (_presets) PresetsPart(); else SongsPart(); }, 760);
        if (!wide) return;

        var side = new Box(list.Right, b.Y, b.W - list.W, b.H);
        _painter.Fill(new(side.X, side.Y, 1, side.H), Ink.Line);
        float foot = 60 * S;
        Stage(new(side.X + 1, side.Y, side.W - 1, side.H - foot));
        var low = new Box(side.X + 1, side.Bottom - foot, side.W - 1, foot);
        _painter.Fill(low, Ink.Back);
        var (word, _) = Where();
        float go = _ui.Wide("Personalizza", Ui.Body) + 52 * S, x = low.Right - Pad * S - go;
        if (_ui.Button(new(x, low.Y + 6 * S, go, 36 * S), "Personalizza", icon: Icon.Edit)) _ui.Do(() => Go(Section.Look));
        var song = Song;
        if (_ui.IconButton(new(x -= 44 * S, low.Y + 6 * S, 36 * S, 36 * S), Icon.Redo, "Ripeti (Ctrl+Y)", enabled: song.CanRedo)) _ui.Do(Redo);
        if (_ui.IconButton(new(x -= 36 * S, low.Y + 6 * S, 36 * S, 36 * S), Icon.Undo, "Annulla (Ctrl+Z)", enabled: song.CanUndo)) _ui.Do(Undo);
        _ui.Label(new(low.X + Pad * S, low.Y + 4 * S, x - low.X - 2 * Pad * S, 20 * S), Song.Show.Title, Ink.Text, Ui.Body, 0, true);
        _ui.Label(new(low.X + Pad * S, low.Y + 24 * S, x - low.X - 2 * Pad * S, 18 * S), word, Ink.Dim, Ui.Note);
    }

    /// <summary>Che rapporto c'è tra il brano mostrato e quello che si sente.</summary>
    (string Word, uint Ink) Where() => IsDemo ? ("Esempio", Ink.Grip) : _open != null ? ("Non in ascolto, aperto dalla libreria", Ink.Warn) : _app.Source?.Playing == true ? ("In ascolto", Ink.Good) : ("In pausa", Ink.Grip);

    /// <summary>Un'eliminazione si conferma con un secondo clic entro pochi secondi, sullo stesso pulsante.</summary>
    bool Confirmed(string key, string warning)
    {
        if (_removing.Key == key && Sync.Qpc.Now - _removing.At < 5) { _removing = default; return true; }
        _removing = (key, Sync.Qpc.Now);
        _app.Notify(warning);
        return false;
    }
    bool Doomed(string key) => _removing.Key == key && Sync.Qpc.Now - _removing.At < 5;

    // ------------------------------------------------------------ brani

    void SongsPart()
    {
        // Da disco si rilegge solo dopo che qualcosa è cambiato.
        if (_read != _app.Store.Version) (_read, _songs, _deleted) = (_app.Store.Version, [.. _app.Store.Songs().Where(s => s.Key != "esempio")], _app.Store.DeletedSongs());
        var tools = Row(34);
        float port = _ui.Wide("Importa…") + 52 * S;
        _ui.Input(Ui.Id("cerca brano"), tools with { W = tools.W - port - Near * S }, ref _find, "Cerca per titolo, artista o album");
        if (_ui.Button(new(tools.Right - port, tools.Y, port, tools.H), "Importa…", icon: Icon.Import, tip: "Un aspetto esportato da Strofa. Se il brano ne ha già uno, le versioni si aggiungono")) _ui.Do(() => _app.Dialog("Importa un aspetto", "Configurazione di Strofa|*.json", _app.Import));

        if (_app.Song is { } heard && Matches(heard.Profile))
        {
            Head("In ascolto");
            SongCard(heard.Key, heard.Profile);
        }
        else if (IsDemo) { Head("Esempio"); Note("Stai provando su un brano inventato. Sparisce da solo quando arriva un brano vero."); }

        var found = _songs.Where(s => s.Key != _app.Song?.Key && Matches(s.Profile)).ToArray();
        Head(_songs.Count == 0 ? "I tuoi brani" : $"I tuoi brani  ·  {_songs.Count}");
        if (_songs.Count == 0) Note("Qui trovi i brani che hai personalizzato. Compaiono da soli, appena ne modifichi uno.");
        else if (found.Length == 0) Note(_find.Length > 0 ? "Nessun brano corrisponde alla ricerca." : "Nessun altro brano personalizzato.");
        foreach (var (key, profile) in found) SongCard(key, profile);
        if (found.Length > 0) Note("Aprendo un brano lo modifichi anche senza ascoltarlo. La musica e il visualizzatore non cambiano.");

        var gone = _deleted.Where(s => Matches(s.Profile)).ToArray();
        if (gone.Length == 0 || !Fold($"Eliminati  ·  {gone.Length}", _find.Length > 0, out _)) return;
        foreach (var (key, profile) in gone)
        {
            var row = Row(34, 4);
            _ui.Label(row with { W = row.W - 116 * S }, profile.Artist.Length > 0 ? $"{profile.Title}  ·  {profile.Artist}" : profile.Title, Ink.Dim);
            _ui.Say("Ripristina " + profile.Title);
            if (_ui.Button(new(row.Right - 108 * S, row.Y + S, 108 * S, 32 * S), "Ripristina", tip: "Rimette le modifiche al brano. Se nel frattempo ne sono nate altre, prendono il loro posto qui")) _ui.Do(() => _app.RestoreSong(key));
        }
    }

    bool Matches(SongProfile profile) => _find.Length == 0 || new[] { profile.Title, profile.Artist, profile.Album }.Any(t => t.Contains(_find, StringComparison.OrdinalIgnoreCase));

    void SongCard(string key, SongProfile profile)
    {
        bool shown = key == Current?.Key, heard = key == _app.Song?.Key, stored = !heard || _songs.Exists(s => s.Key == key);
        var card = Row(56, 6);
        float side = 32 * S, x = card.Right - 8 * S, y = card.Y + 12 * S;
        bool doomed = Doomed(key), copies = !shown && Current is { } && !IsDemo;
        var body = card with { W = card.W - side * ((stored ? 1 : 0) + (copies ? 2 : 0)) - 12 * S };
        int id = Ui.Id("brano", key);
        _ui.Say(profile.Title + (profile.Artist.Length > 0 ? ", " + profile.Artist : ""), shown ? "aperto" : null);
        _ui.Tell(id, Role.Button, "", body, shown);
        if (_ui.Click(id, body, shown ? null : heard ? "Torna al brano in ascolto" : "Apri per modificarlo")) _ui.Do(() => { if (heard) CloseSong(); else if (!shown) OpenSong(key, profile); });
        _painter.Fill(card, shown ? Ink.Selected : _ui.Surface(id, body), 7 * S);
        if (shown) _painter.Fill(new(card.X, card.Y + 10 * S, 3 * S, card.H - 20 * S), Ink.Accent, S); else _ui.Outline(card, 7);
        if (stored && _ui.IconButton(new(x -= side, y, side, side), Icon.Delete, (doomed ? "Premi ancora per eliminare le modifiche a " : "Elimina le modifiche a ") + profile.Title, doomed, ink: doomed ? Ink.Bad : null))
            _ui.Do(() => { if (Confirmed(key, "Premi ancora per eliminare le modifiche a " + profile.Title + ". Si possono ripristinare")) _app.DeleteSong(key); });
        if (copies)
        {
            if (_ui.IconButton(new(x -= side, y, side, side), Icon.Export, $"Dai a questo brano l'aspetto di «{Song.Show.Title}»")) { var song = Song; _ui.Do(() => _app.CopyLook(song, key, profile)); }
            if (_ui.IconButton(new(x -= side, y, side, side), Icon.Import, $"Usa questo aspetto per «{Song.Show.Title}»")) { var song = Song; _ui.Do(() => { song.TakeFrom(profile); _app.Notify($"«{song.Show.Title}» ha preso l'aspetto di «{profile.Title}»", "Annulla", () => { if (Current == song) Undo(); }); _app.Refresh(); }); }
        }
        uint text = shown ? Ink.OnSelected : Ink.Text;
        string state = heard ? (_app.Source?.Playing == true ? "In ascolto" : "In pausa") : profile.Saved != null ? "Aspetto fissato" : "Bozza";
        string versions = profile.Variants.Count == 1 ? "" : $"  ·  {profile.Variants.Count} versioni";
        _ui.Letter(new(card.X + 14 * S, card.Y + 8 * S, body.W - 18 * S, 20 * S), profile.Title, text, Ui.Body, 0, true);
        _ui.Letter(new(card.X + 14 * S, card.Y + 29 * S, body.W - 18 * S, 18 * S), (profile.Artist.Length > 0 ? profile.Artist + "  ·  " : "") + state + (profile.Duration > 0 ? $"  ·  {Clock(profile.Duration)}" : "") + versions, shown ? Ink.OnSelected : Ink.Dim, Ui.Note);
    }

    // ------------------------------------------------------------ preset

    void PresetsPart()
    {
        var song = Current;
        Note(song == null ? "Un preset è un aspetto pronto da usare su qualsiasi brano. Per applicarne uno serve un brano, in ascolto o aperto." : $"Un clic applica il preset a «{song.Show.Title}». Si può annullare.");
        var tools = Split(Row(34), 2);
        if (_ui.Button(tools[0], "Importa…", icon: Icon.Import, tip: "Un preset esportato da Strofa, in formato .json")) _ui.Do(() => _app.Dialog("Importa un preset", "Preset di Strofa|*.json", _app.Import));
        if (_ui.Button(tools[1], "Esporta l'aspetto…", icon: Icon.Export, enabled: song != null, tip: "Contiene solo valori e nomi di font: niente musica, testi o immagini"))
            _ui.Do(() => _app.Dialog("Esporta il preset", "Preset di Strofa|*.json", path => { Store.WriteStyle(path, song!.ToStyle(Path.GetFileNameWithoutExtension(path))); _app.Notify("Preset esportato"); }, song!.Show.StyleName + ".json"));
        if (song != null)
        {
            // Chi comincia a scrivere il nome pensa al brano che vede: se intanto ne parte un altro, il preset resta di quello.
            _styleOf = _styleName.Length == 0 ? song : _styleOf ?? song;
            Head($"Crea un preset dall'aspetto di «{_styleOf.Show.Title}»");
            var row = Row(34);
            bool known = StyleLibrary.Find(_styleName.Trim()) is { Custom: true };
            string make = known ? "Sostituisci" : "Crea preset";
            float save = _ui.Wide(make) + 28 * S;
            bool enter = _ui.Input(Ui.Id("stile"), row with { W = row.W - save - Near * S }, ref _styleName, "Nome del preset");
            if (_ui.Button(new(row.Right - save, row.Y, save, row.H), make, enabled: _styleName.Trim().Length > 0) || enter && _styleName.Trim().Length > 0) _ui.Do(() => SaveStyle(_styleName.Trim(), _styleOf ?? Song));
            // Ritoccare un preset già in uso: un clic, senza riscriverne il nome.
            if (StyleLibrary.Find(song.Show.StyleName) is { Custom: true } mine && _ui.Button(Row(34), $"Aggiorna «{mine.Name}»", icon: Icon.Save, tip: $"Mette nel preset l'aspetto che ha ora «{song.Show.Title}». Lo prendono anche gli altri brani che lo usano"))
                _ui.Do(() => SaveStyle(mine.Name, song));
        }

        var favourites = _app.Settings.FavouriteStyles;
        foreach (var (title, styles) in new[] { ("Preferiti", StyleLibrary.All.Where(s => favourites.Contains(s.Name))), ("I tuoi preset", StyleLibrary.All.Where(s => s.Custom && !favourites.Contains(s.Name))), ("Inclusi", StyleLibrary.All.Where(s => !s.Custom && !favourites.Contains(s.Name))) })
        {
            var list = styles.ToArray();
            if (list.Length == 0) continue;
            Head(title);
            foreach (var style in list) StyleCard(style, song);
        }
    }

    SongSession? _styleOf;                                // il brano di cui si sta salvando l'aspetto come preset

    void SaveStyle(string name, SongSession song)
    {
        if (StyleLibrary.Find(name) is { Custom: false }) { _app.Notify("C'è già un preset incluso con questo nome: scegline un altro"); return; }
        var before = StyleLibrary.Find(name);
        try { _app.Store.SaveStyle(song.ToStyle(name)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _app.Notify("Preset non creato: " + Store.Explain(error)); return; }
        StyleLibrary.SetCustom(_app.Store.LoadStyles());
        _styleName = "";
        _app.SettingsChanged();
        if (before == null) _app.Notify($"Preset creato: {name}");
        else _app.Notify($"Preset aggiornato: {name}", "Annulla", () => { _app.Store.SaveStyle(before); StyleLibrary.SetCustom(_app.Store.LoadStyles()); _app.SettingsChanged(); });
    }

    void StyleCard(Style style, SongSession? song)
    {
        bool active = song?.Show.StyleName == style.Name, favourite = _app.Settings.FavouriteStyles.Contains(style.Name);
        var card = Row(58, 6);
        float side = 32 * S, x = card.Right - side;
        if (_ui.IconButton(new(x, card.Y + 13 * S, side, side), favourite ? Icon.StarOn : Icon.Star, "Preferito: " + style.Name, favourite, toggles: true)) _ui.Do(() => { if (!_app.Settings.FavouriteStyles.Remove(style.Name)) _app.Settings.FavouriteStyles.Add(style.Name); _app.SaveSettings(); });
        string doom = "preset " + style.Name;
        if (style.Custom && _ui.IconButton(new(x -= side, card.Y + 13 * S, side, side), Icon.Delete, (Doomed(doom) ? "Premi ancora per eliminare il preset " : "Elimina il preset ") + style.Name, Doomed(doom), ink: Doomed(doom) ? Ink.Bad : null))
            _ui.Do(() =>
            {
                if (!Confirmed(doom, "Premi ancora per eliminare il preset. I brani che lo usano ne riceveranno un altro")) return;
                _app.Store.DeleteStyle(style.Name);
                StyleLibrary.SetCustom(_app.Store.LoadStyles());
                _app.SettingsChanged();
            });
        var body = card with { W = x - card.X - Tight * S };
        int id = Ui.Id("stile", style.Name);
        _ui.Tell(id, Role.Radio, style.Name, body, active, song != null, style.Note);
        // In una finestra stretta l'anteprima non c'è: l'avviso dice che cosa è successo e permette di tornare indietro.
        if (song != null && _ui.Click(id, body, active ? null : $"Applica a «{song.Show.Title}»")) _ui.Do(() => { song.UseStyle(style.Name); if (_hole.W <= 0) _app.Notify($"«{song.Show.Title}» ora usa {style.Name}", "Annulla", () => { if (Current == song) Undo(); }); _app.Refresh(); });
        _painter.Fill(body, active ? Ink.Selected : song != null ? _ui.Surface(id, body) : Ink.Raised, 7 * S);
        if (active) _painter.Fill(new(body.X, body.Y + 10 * S, 3 * S, body.H - 20 * S), Ink.Accent, S); else _ui.Outline(body, 7);
        float left = body.X + 12 * S + Swatch(style, new(body.X + 12 * S, body.Y + 10 * S, 38 * S, 38 * S)) + Tight * S;
        _ui.Letter(new(left, body.Y + 9 * S, body.Right - left - 8 * S, 20 * S), style.Name, active ? Ink.OnSelected : Ink.Text, Ui.Body, 0, true);
        _ui.Letter(new(left, body.Y + 30 * S, body.Right - left - 8 * S, 18 * S), style.Note, active ? Ink.OnSelected : Ink.Dim, Ui.Note);
    }

    // ------------------------------------------------------------ testo del brano

    /// <summary>Da dove viene il testo, che cosa segue, come sceglierne un altro. Senza testo: perché manca.</summary>
    void TextPart()
    {
        var song = Song;
        if (IsDemo) { Note("Avvia un brano da Spotify o apri un file audio: qui troverai il suo testo."); return; }
        if (Tray.Sync(song.Lyrics) is { } sync)
        {
            Fact("Provenienza", _app.Origin(song));
            Fact("Sincronia", sync);
            Fact("Modifiche", _app.Kept(song), _app.Keeper.StateOf(song) == DraftState.Unsaved ? Ink.Warn : Ink.Text, 8);
        }
        else Note(Tray.Status(_app, song) + ".", !Silent && _app.Search is SearchState.Failed or SearchState.NoLength ? Ink.Warn : Ink.Dim);
        var row = Split(Row(32), 2);
        if (_ui.Button(row[0], "Scegli un file…", tip: "LRC, SRT, VTT, TTML, Lyricsfile o testo semplice")) _ui.Do(() => _app.Dialog("Scegli il testo di questo brano", LyricFile.Filter, _app.AssignLyrics, about: song));
        if (_ui.Button(row[1], "Cerca su LRCLIB", enabled: !Silent && _app.Search != SearchState.Searching, tip: "Invia titolo, artista, album e durata a lrclib.net")) _ui.Do(() => _app.SearchLyrics(true));
        if (!Silent && _app.SearchNote is { Notes.Count: > 0 } note && song == _app.Song && Fold(Tray.Sync(song.Lyrics) == null ? "Perché manca" : "Com'è stato trovato", false, out _, 0))
        {
            foreach (var step in note.Notes) Note(step + ".");
            Note($"Ultima ricerca: {note.At.ToLocalTime():dd/MM/yyyy, HH:mm}.");
        }
        if (!_app.Settings.OnlineLyrics) Note("La ricerca in rete è spenta in Impostazioni: si usano solo i file di questo PC.");
        if (_conservedFor != (song.Key, _app.Store.Version)) (_conservedFor, _conserved) = ((song.Key, _app.Store.Version), _app.Store.Conserved(song.Key));
        foreach (var (path, at) in _conserved.Take(3))
            if (_ui.Button(Row(32, 4), $"Riprendi i tuoi tempi del {at:dd/MM/yyyy, HH:mm}", tip: "Messi al sicuro quando li hai sostituiti con un altro testo")) _ui.Do(() => _app.AssignLyrics(path));
        Slide("Anticipo del testo", song.Profile.OffsetMs, -2000, 2000, 0, v => $"{v:+0;-0;0} ms", v => { song.Profile.OffsetMs = (int)MathF.Round(v / 10) * 10; song.Touch(); }, song.Begin, 10);
        Note("Verso destra il testo arriva prima, verso sinistra dopo. Vale solo per questo brano. Anche con i tasti + e −.");
    }

    void Fact(string name, string value, uint ink = Ink.Text, float after = 2)
    {
        var row = Row(20, after);
        _ui.Label(row with { W = 96 * S }, name, Ink.Dim, Ui.Note);
        _ui.Label(new(row.X + 98 * S, row.Y, row.W - 98 * S, row.H), value, ink, Ui.Note);
    }

    /// <summary>Cursore per un valore che non è un parametro dell'aspetto.</summary>
    void Slide(string label, float value, float min, float max, float origin, Func<float, string> show, Action<float> set, Action? begin = null, float step = 0)
    {
        var title = Row(20, 0);
        _ui.Letter(title, label, Ink.Dim);
        _ui.Letter(title, show(value), Ink.Text, Ui.Note, 1);
        _ui.Say(label, show(value));
        if (_ui.Slider(Ui.Id("v", label), Row(20, 10).Inset(8 * S, 0), ref value, min, max, origin, out bool started, out bool reset, step)) { if (started) begin?.Invoke(); set(reset ? origin : value); _ui.Again = true; _app.Refresh(); }
    }
}
