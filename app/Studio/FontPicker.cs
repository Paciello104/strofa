using System.Numerics;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>
/// Il selettore dei caratteri: ogni riga è scritta con il suo font, e quello sotto il mouse si vede subito sulle parole della canzone.
/// Finché non si fa clic nulla cambia davvero: l'anteprima è uno spettacolo a parte, che sparisce insieme al riquadro.
/// </summary>
sealed unsafe partial class StudioWindow
{
    enum FontTab { All, Favourites, Recent, Imported }

    /// <summary>Per quale carattere si sta scegliendo, e a che punto è la scelta.</summary>
    sealed class Picking
    {
        public required string Key, Label;
        public EditLevel Level;
        public FontSpec Now;                              // il font in uso
        public string Find = "", Marked = "";             // Marked: la famiglia evidenziata, con il mouse o con le frecce
        public string? Doomed;                            // famiglia di cui si è chiesta la rimozione
        public FontTab Tab;
        public double Since;                              // da quando è evidenziata
        public Vector2 Mouse;
        public (string Find, FontTab Tab, int Fonts, int Count) For = ("", 0, -1, 0);
        public string[] List = [];
        public bool Reveal = true;                        // porta in vista la riga evidenziata
    }

    static readonly (string Key, string Label)[] FontRoles = [("text", "Font del testo"), ("display", "Font delle parole grandi"), ("voice", "Font della voce")];
    static readonly (string Key, string Label) OverFont = ("over", "Font");
    static readonly int PickerId = Ui.Id("selettore dei font"), FindFont = Ui.Id("cerca font"), FontList = Ui.Id("elenco dei font");
    const string FontPhrase = "Perché la città è già più blu";
    const double Settled = .06;                           // chi scorre veloce non fa ricomporre la canzone a ogni riga
    const int MostRecent = 12;

    Picking? _picking;
    (string Key, EditLevel Level, int Line, int Word, string Font)? _wanted;
    (SongSession Song, Look From, string Font, string Key, Show Show)? _trial;
    double _trialAt;

    /// <summary>Lo spettacolo con il font che si sta provando. Nullo se non se ne sta provando nessuno per questo brano.</summary>
    public Show? TrialOf(SongSession? song) => song != null && _trial is { } trial && trial.Song == song ? trial.Show : null;

    FontSpec FontOf(string key, EditLevel level)
    {
        var look = level switch { EditLevel.Scene => Song.Show.SceneLook(SceneIndex), EditLevel.Line => Song.Show.LineLook(_line), _ => Song.Show.Base };
        return key == "text" ? look.TextFont : key == "display" ? look.DisplayFont : key == "voice" ? look.VoiceFont : look.OverFont ?? look.TextFont;
    }

    // ------------------------------------------------------------ righe nella colonna di destra

    void FontRow(string key, string label, EditLevel level)
    {
        var font = FontOf(key, level);
        // L'overlay ha un font suo solo se qualcuno l'ha scelto: di solito usa i tre del brano.
        bool lent = key == OverFont.Key && Song.Show.Base.OverFont == null;
        bool own = Peek(level)?.Names.ContainsKey(key) == true, here = lent || _text.Has(font.Family);
        var row = Row(38, 4);
        var lines = _ui.Wrap(label, Painter.Regular, Ui.Body * S, row.W * .42f);
        for (int i = 0; i < lines.Length; i++) _ui.Letter(new(row.X, row.Y + (row.H - lines.Length * 18 * S) / 2 + i * 18 * S, row.W * .42f, 18 * S), lines[i], own ? Ink.Text : Ink.Dim);
        if (own)
        {
            _painter.Circle(new(row.X - 8 * S, row.Y + row.H / 2), 3 * S, Ink.Accent);
            if (_ui.Click(Ui.Id("mf", key), new(row.X - 15 * S, row.Y, 14 * S, row.H), "Cambiato da te: clic per tornare a quello di partenza", stop: false)) _ui.Do(() => { Song.Change(() => Peek(level)!.Names.Remove(key)); _app.Refresh(); });
        }
        var box = new Box(row.X + row.W * .43f, row.Y, row.W * .57f, row.H);
        _ui.See("carattere " + key, box);
        int id = Ui.Id("carattere", key);
        string shown = lent ? "Quelli del brano" : font.Family;
        _ui.Say(label, shown);
        _ui.Tell(id, Role.Combo, "", box);
        if (own && _ui.At == id && _ui.Ring && _ui.Take(Keys.Delete)) _ui.Do(() => { Song.Change(() => Peek(level)!.Names.Remove(key)); _app.Refresh(); });
        bool click = _ui.Opener(id, box, "Scegli il font: ognuno si vede com'è");
        _painter.Fill(box, _ui.Surface(id, box), 6 * S);
        _ui.Outline(box, 6);
        var inner = new Box(box.X + 9 * S, box.Y, box.W - 32 * S, box.H);
        // Il nome è scritto con il font stesso. I simboli e i font che mancano non si leggerebbero.
        if (lent) _ui.Letter(inner, shown);
        else if (!here || _text.Symbols(font.Family) || !_painter.Sample(font.Family, inner, Ink.Text, font with { Tracking = 0 }, 15 * S)) _ui.Letter(inner, font.Family, here ? Ink.Text : Ink.Warn);
        else _ui.See(font.Family, inner);
        _ui.Glyph(new(box.Right - 24 * S, box.Y, 20 * S, box.H), Icon.Down, Ink.Dim, 10);
        if (click) _ui.Do(() => OpenFonts(key, level));

        if (lent) { Space(4); return; }
        var faces = _text.Faces(font.Family);
        if (!here) Note($"«{font.Family}» non è su questo PC: al suo posto si vede un font di Windows. Importalo di nuovo e torna da solo.", Ink.Warn);
        else if (faces.Length > 1)
        {
            var names = Array.ConvertAll(faces, f => f.Name);
            int now = Array.IndexOf(faces, faces.MinBy(f => Math.Abs(f.Weight - font.Weight) + (f.Italic != font.Italic ? 2000 : 0) + Math.Abs(f.Stretch - font.Stretch) * 400));
            var second = Row(28, 8);
            _ui.Letter(second with { X = second.X + 12 * S, W = second.W * .4f }, "variante", Ink.Faint, Ui.Note);
            var pick = new Box(second.X + second.W * .43f, second.Y, second.W * .57f, second.H);
            _ui.See("variante " + key, pick);
            _ui.Say(label + ", variante", names[now]);
            _ui.Dropdown(Ui.Id("variante", key, level), pick, names[now], () => names, i => SetFont(key, level, font with { Weight = faces[i].Weight, Italic = faces[i].Italic, Stretch = faces[i].Stretch }), _limits);
        }
        else Space(4);
    }

    void SetFont(string key, EditLevel level, FontSpec font)
    {
        Song.Change(() => Song.PatchOf(level, _line, _word).Names[key] = font.Format());
        _app.Refresh();
    }

    /// <summary>Il pulsante per importare, sempre in vista accanto ai font.</summary>
    void ImportRow()
    {
        if (_ui.Button(Row(32, 4), "Importa font…", icon: Icon.Import, tip: "Uno o più file TTF, OTF o TTC. Puoi anche trascinarli nella finestra")) _ui.Do(_app.ImportFonts);
        Space(6);
    }

    // ------------------------------------------------------------ riquadro

    void OpenFonts(string key, EditLevel level, FontTab tab = FontTab.All, string? mark = null)
    {
        var now = FontOf(key, level);
        _picking = new() { Key = key, Label = key == OverFont.Key ? "Font dell'overlay" : FontRoles.First(r => r.Key == key).Label, Level = level, Now = now, Tab = tab, Marked = mark ?? now.Family, Mouse = _ui.Mouse, Since = Qpc.Now };
        _ui.ResetScroll(FontList);
        _ui.ClosePopup();
        _ui.Open(PickerId, _limits, FontsPopup);
        _ui.Write(FindFont);                              // si può scrivere subito
        Dirty = true;
    }

    /// <summary>Font appena importati: si aprono nel selettore, già visibili con il loro carattere.</summary>
    public void ShowFonts(string[] families)
    {
        if (_picking is { } open && _ui.PopupOpen) (open.Tab, open.Find, open.Marked, open.Reveal, open.Doomed) = (FontTab.Imported, "", families[0], true, null);
        else if (Current != null && !_painting && _limits.W > 0)
        {
            if (_section == Section.Editor && _tab == 0 && _level <= EditLevel.Line) OpenFonts("text", _level, FontTab.Imported, families[0]);
            else if (_section == Section.Look && _part == Part.Type) OpenFonts("text", Chosen, FontTab.Imported, families[0]);
        }
        Dirty = true;
    }

    void Confirm(Picking picking, string family)
    {
        var font = _text.Nearest(family, picking.Now);
        _ui.ClosePopup();
        _ui.Focus = 0;
        _ui.Do(() =>
        {
            SetFont(picking.Key, picking.Level, font);
            var recent = _app.Settings.RecentFonts;
            recent.RemoveAll(f => f.Equals(family, StringComparison.OrdinalIgnoreCase));
            recent.Insert(0, family);
            if (recent.Count > MostRecent) recent.RemoveRange(MostRecent, recent.Count - MostRecent);
            _app.SaveSettings();
        });
    }

    string[] FontsIn(Picking picking)
    {
        var settings = _app.Settings;
        var state = (picking.Find, picking.Tab, _text.Version, settings.FavouriteFonts.Count);
        if (state == picking.For) return picking.List;
        picking.For = state;
        IEnumerable<string> all = picking.Tab switch
        {
            FontTab.Favourites => settings.FavouriteFonts.Where(_text.Has).Order(StringComparer.CurrentCultureIgnoreCase),
            FontTab.Recent => settings.RecentFonts.Where(_text.Has),
            FontTab.Imported => _app.Fonts.Families.Where(_text.Has),
            _ => _text.Families(),
        };
        var words = picking.Find.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return picking.List = [.. all.Where(f => words.All(w => f.Contains(w, StringComparison.CurrentCultureIgnoreCase)))];
    }

    void FontsPopup(Box box)
    {
        if (_picking is not { } picking) { _ui.ClosePopup(); return; }
        if (_ui.Take(Keys.Esc)) { _ui.ClosePopup(); _ui.Focus = 0; _ui.Again = true; return; }
        if (_ui.Focus == 0 && !_ui.Ring) _ui.Focus = FindFont;      // qualunque cosa si sia cliccata, scrivere cerca
        var inside = box.Inset(12 * S, 10 * S);
        float y = inside.Y;
        Box Line(float height, float gap) { var line = new Box(inside.X, y, inside.W, height * S); y += (height + gap) * S; return line; }

        var title = Line(26, 6);
        _ui.Label(title, picking.Label, Ink.Text, Ui.Title, 0, true);
        if (_ui.IconButton(new(title.Right - 30 * S, title.Y - 2 * S, 30 * S, 30 * S), Icon.Close, "Chiudi senza cambiare (Esc)")) { _ui.ClosePopup(); _ui.Focus = 0; _ui.Again = true; return; }
        var tools = Line(32, 8);
        float wide = 138 * S;
        string find = picking.Find;
        bool enter = _ui.Input(FindFont, tools with { W = tools.W - wide - 8 * S }, ref find, "Cerca per nome…");
        if (find != picking.Find) (picking.Find, picking.Reveal) = (find, true);
        if (_ui.Button(new(tools.Right - wide, tools.Y, wide, tools.H), "Importa font…", icon: Icon.Import, tip: "Uno o più file TTF, OTF o TTC. Puoi anche trascinarli nella finestra")) _ui.Do(_app.ImportFonts);
        int tab = _ui.Segments(Line(30, 8), ["Tutti", "Preferiti", "Recenti", "Importati"], (int)picking.Tab);
        if (tab >= 0) { (picking.Tab, picking.Reveal, picking.Doomed) = ((FontTab)tab, true, null); _ui.ResetScroll(FontList); _ui.Again = true; }

        var list = FontsIn(picking);
        int marked = Array.FindIndex(list, f => f.Equals(picking.Marked, StringComparison.OrdinalIgnoreCase));
        // Cercando, la prima riga è quella che Invio sceglie.
        if (marked < 0 && list.Length > 0 && picking.Find.Length > 0) (marked, picking.Marked, picking.Since) = (0, list[0], Qpc.Now);
        int step = _ui.Take(Keys.Up) ? -1 : _ui.Take(Keys.Down) ? 1 : _ui.Take(Keys.PageUp) ? -6 : _ui.Take(Keys.PageDown) ? 6 : 0;
        if (step != 0 && list.Length > 0) { marked = Math.Clamp(marked + step, 0, list.Length - 1); (picking.Marked, picking.Since, picking.Reveal) = (list[marked], Qpc.Now, true); }
        if (enter && marked >= 0) { Confirm(picking, list[marked]); return; }

        float foot = 96 * S, row = 76 * S;
        var area = new Box(box.X + 4 * S, y, box.W - 8 * S, box.Bottom - foot - y);
        if (picking.Reveal) { picking.Reveal = false; if (marked >= 0) _ui.Reveal(FontList, marked * row, row, area.H, list.Length * row); }
        bool moved = _ui.Mouse != picking.Mouse;
        picking.Mouse = _ui.Mouse;
        if (list.Length == 0)
        {
            var empty = new Box(inside.X, area.Y + 18 * S, inside.W, 20 * S);
            foreach (var line in Empty(picking)) { _ui.Label(empty, line, Ink.Dim, Ui.Body, .5f); empty = empty with { Y = empty.Y + 20 * S }; }
        }
        else _ui.Scroll(FontList, area, content =>
        {
            int first = Math.Max(0, (int)((area.Y - content.Y) / row)), last = Math.Min(list.Length - 1, (int)((area.Bottom - content.Y) / row));
            for (int i = first; i <= last; i++) FontCell(picking, list[i], new(content.X, content.Y + i * row, content.W - 8 * S, row - 4 * S), moved, i == marked);
            return content.Y + list.Length * row;
        });
        FontFoot(picking, new(box.X + 1, box.Bottom - foot, box.W - 2, foot - 1));

        // Ciò che si vede nella canzone è la riga evidenziata, appena il mouse ci si ferma.
        if (picking.Marked.Length == 0 || picking.Marked.Equals(picking.Now.Family, StringComparison.OrdinalIgnoreCase) || !_text.Has(picking.Marked)) return;
        if (Qpc.Now - picking.Since < Settled) _trialAt = picking.Since + Settled;
        else _wanted = (picking.Key, picking.Level, _line, _word, _text.Nearest(picking.Marked, picking.Now).Format());
    }

    static string[] Empty(Picking picking) => picking.Find.Length > 0 ? ["Nessun font con questo nome"] : picking.Tab switch
    {
        FontTab.Favourites => ["Nessun preferito", "La stella accanto a un font lo aggiunge qui"],
        FontTab.Recent => ["Qui compaiono i font che scegli"],
        _ => ["Nessun font importato", "Usa «Importa font…» o trascina qui i file"],
    };

    /// <summary>Una riga: il nome e una frase, scritti davvero con quel font, e sotto le sue varianti.</summary>
    void FontCell(Picking picking, string family, Box cell, bool moved, bool marked)
    {
        var favourites = _app.Settings.FavouriteFonts;
        bool now = family.Equals(picking.Now.Family, StringComparison.OrdinalIgnoreCase), imported = _text.Owns(family), favourite = favourites.Contains(family);
        if (picking.Doomed == family) { Farewell(picking, family, cell); return; }
        _ui.See("font " + family, cell);
        if (moved && _ui.Over(cell) && !marked) { (picking.Marked, picking.Since) = (family, Qpc.Now); marked = true; _ui.Again = true; }
        if (now) _painter.Fill(cell, Ink.Selected, 6 * S); else if (marked) _painter.Fill(cell, Ink.Hover, 6 * S);
        if (marked) _painter.Stroke(cell, Ink.Accent, 6 * S);
        float side = 30 * S;
        var star = new Box(cell.Right - side - 4 * S, cell.Y + 4 * S, side, side);
        var bin = star with { Y = star.Bottom + 2 * S };
        if (_ui.IconButton(star, favourite ? Icon.StarOn : Icon.Star, favourite ? "Togli dai preferiti" : "Aggiungi ai preferiti", favourite, toggles: true)) { _ui.Do(() => { if (!favourites.Remove(family)) favourites.Add(family); _app.SaveSettings(); }); return; }
        if (imported && _ui.IconButton(bin, Icon.Delete, "Togli dalla libreria di Strofa")) { picking.Doomed = family; _ui.Again = true; return; }
        _ui.Tell(Ui.Id(FontList, family), Role.Item, family, cell, now);
        if (_ui.Click(Ui.Id(FontList, family), cell with { W = cell.W - side - 8 * S }, stop: false)) { Confirm(picking, family); return; }

        var font = _text.Nearest(family, picking.Now with { Tracking = 0 });
        var line = new Box(cell.X + 10 * S, cell.Y + 5 * S, cell.W - side - 24 * S, 26 * S);
        _ui.PushClip(cell, out var before);
        bool ready = _painter.Sample(family, line, Ink.Text, font, 19 * S);
        ready &= _painter.Sample(FontPhrase, line with { Y = line.Bottom, H = 18 * S }, Ink.Dim, font, 13 * S);
        _ui.PopClip(before);
        if (!ready) _unfinished = true;
        string missing = _text.Missing(family, FontPhrase), about = _text.Symbols(family) ? family + "  ·  simboli" : missing.Length > 0 ? $"{family}  ·  mancano {string.Join(' ', missing.Take(6))}" : $"{family}  ·  {Variants(family)}";
        _ui.Letter(line with { Y = line.Bottom + 19 * S, H = 16 * S }, about, missing.Length > 0 ? Ink.Warn : Ink.Dim, Ui.Small);
    }
    bool _unfinished;                                     // qualche riga non è ancora scritta con il suo font

    string Variants(string family)
    {
        var faces = _text.Faces(family);
        return faces.Length switch { 0 => "", 1 => faces[0].Name, <= 4 => string.Join(", ", faces.Select(f => f.Name)), _ => $"{faces.Length} varianti: {string.Join(", ", faces.Where(f => f.Stretch == faces[0].Stretch).Select(f => f.Name).Take(5))}…" };
    }

    void Farewell(Picking picking, string family, Box cell)
    {
        var together = _app.Fonts.Together(family);
        _painter.Fill(cell, Ink.Raised, 6 * S);
        _painter.Stroke(cell, Ink.Warn, 6 * S);
        _ui.Label(new(cell.X + 10 * S, cell.Y + 6 * S, cell.W - 20 * S, 18 * S), together.Length == 0 ? $"Togliere «{family}» da Strofa?" : $"Togliere «{family}» e {string.Join(", ", together)}? Sono nello stesso file", Ink.Text, Ui.Note);
        var buttons = Split(new(cell.X + 10 * S, cell.Bottom - 34 * S, cell.W - 20 * S, 28 * S), 2);
        if (_ui.Button(buttons[0], "Togli", tip: "Si cancella la copia di Strofa. Il file da cui l'hai importato resta dov'è")) { picking.Doomed = null; _ui.Do(() => _app.RemoveFont(family)); }
        if (_ui.Button(buttons[1], "Annulla")) { picking.Doomed = null; _ui.Again = true; }
    }

    /// <summary>In fondo, una frase della canzone con il font evidenziato: si vede sempre, anche se nella scena di adesso quel carattere non compare.</summary>
    void FontFoot(Picking picking, Box foot)
    {
        _painter.Fill(new(foot.X, foot.Y, foot.W, 1), Ink.Line);
        string family = _text.Has(picking.Marked) ? picking.Marked : picking.Now.Family;
        var font = _text.Nearest(family, picking.Now with { Tracking = 0 });
        var inside = foot.Inset(12 * S, 8 * S);
        var lines = Song.Lyrics.Lines;
        string phrase = lines.Length > 0 ? lines[Math.Clamp(_view == View.Live ? Math.Max(0, Song.Lyrics.IndexAt(PreviewTime)) : _line, 0, lines.Length - 1)].Text : Song.Show.Title;
        string missing = _text.Missing(family, phrase), name = _text.Faces(family).FirstOrDefault(f => (f.Weight, f.Italic, f.Stretch) == (font.Weight, font.Italic, font.Stretch)).Name ?? "";
        _ui.See("prova " + family, foot);
        _ui.PushClip(foot, out var before);
        if (!_painter.Sample(phrase, inside with { H = 42 * S }, Ink.Text, font, 25 * S)) _unfinished = true;
        _ui.PopClip(before);
        _ui.Label(inside with { Y = inside.Y + 44 * S, H = 15 * S }, missing.Length > 0 ? $"In questa frase mancano {string.Join(' ', missing.Take(8))}: Windows usa un altro font" : $"{family}  {name}", missing.Length > 0 ? Ink.Warn : Ink.Dim, Ui.Small);
        _ui.Label(inside with { Y = inside.Y + 60 * S, H = 15 * S }, "Clic o Invio per scegliere, Esc per lasciare com'era", Ink.Dim, Ui.Small);
    }

    // ------------------------------------------------------------ anteprima nella canzone

    /// <summary>Dopo ogni disegno del pannello: prepara lo spettacolo con il font evidenziato, o lo lascia andare se il riquadro non c'è più.</summary>
    void Attempt()
    {
        if (!_ui.PopupOpen) _picking = null;
        if (_wanted is not { } wanted)
        {
            if (_trial == null) return;
            _trial = null;
            _app.Refresh();
            return;
        }
        var song = Song;
        // Lo stesso font sullo stesso aspetto: non c'è nulla da rifare. Se intanto è arrivata la copertina, l'aspetto è un altro.
        if (_trial is { } trial && trial.Song == song && trial.From == song.Show.Base && trial.Show.Lyrics == song.Lyrics && trial.Font == wanted.Font && trial.Key == wanted.Key) return;
        _trial = (song, song.Show.Base, wanted.Font, wanted.Key, song.Try(wanted.Level, wanted.Line, wanted.Word, wanted.Key, wanted.Font));
        _app.Refresh();
    }
}
