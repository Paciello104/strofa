using System.Numerics;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>
/// L'ossatura del pannello. In alto, sempre nello stesso posto, il nome, le destinazioni e il comando del visualizzatore;
/// sotto, il pannello iniziale oppure la vista scelta. Ogni vista occupa la stessa finestra: non se ne aprono altre.
/// </summary>
sealed unsafe partial class StudioWindow
{
    /// <summary>I margini usati ovunque, in unità logiche.</summary>
    const float Tight = 4, Near = 8, Gap = 12, Pad = 16, Wide = 24, Far = 32;

    static readonly (Section Section, string Name)[] Destinations = [(Section.Look, "Personalizza"), (Section.Editor, "Editor avanzato"), (Section.Library, "Libreria"), (Section.Settings, "Impostazioni")];

    void Layout(float w, float h)
    {
        float top = 56 * S;
        _hole = _lanes = _calm = default;
        _painter.Fill(new(0, 0, w, top), Ink.Panel);
        _painter.Fill(new(0, top - 1, w, 1), Ink.Line);
        TopBar(new(0, 0, w, top));
        top += Strips(new(0, top, w, 48 * S));
        var body = new Box(0, top, w, h - top);
        _limits = body.Inset(Near * S);
        switch (_section)
        {
            case Section.Start: StartPage(body); break;
            case Section.Look or Section.Editor: Workbench(body); break;
            case Section.Library: LibraryPage(body); break;
            default: SettingsPage(body); break;
        }
        Toast(_calm.W > 0 ? _calm : body);
    }

    // ------------------------------------------------------------ barra in alto

    /// <summary>Il segno di Strofa: tre righe di una strofa, quella che si sta cantando è accesa.</summary>
    void Mark(Vector2 at, float size)
    {
        float row = size * .19f, gap = size * .215f, y = at.Y + (size - 3 * row - 2 * gap) / 2;
        foreach (var (length, ink) in new[] { (.66f, Ink.Grip), (1f, Ink.Accent), (.52f, Ink.Grip) }) { _painter.Fill(new(at.X, y, size * length, row), ink, row / 2); y += row + gap; }
    }

    void TopBar(Box b)
    {
        bool start = _section == Section.Start;
        float name = _ui.Wide("Strofa", Ui.Title, true);
        var brand = new Box(b.X + Near * S, b.Y + 10 * S, 20 * S + 10 * S + name + 2 * Near * S, 36 * S);
        if (!start)
        {
            int id = Ui.Id("inizio");
            _ui.Say("Strofa, torna al pannello iniziale");
            _ui.Tell(id, Role.Button, "", brand);
            if (_ui.Click(id, brand, "Torna al pannello iniziale")) _ui.Do(() => Go(Section.Start));
            if (_ui.Over(brand)) _painter.Fill(brand, _ui.Surface(id, brand, Ink.Panel), 6 * S);
        }
        Mark(new(brand.X + Near * S, brand.Y + 8 * S), 20 * S);
        _ui.Letter(new(brand.X + (Near + 30) * S, brand.Y, name + 4 * S, brand.H), "Strofa", Ink.Text, Ui.Title, 0, true);

        if (start) { Launcher(b); return; }
        float right = LauncherRoom(b).Left;
        // Le destinazioni stanno sempre qui, nello stesso ordine. In una finestra stretta si accorcia la spaziatura, poi il nome più lungo.
        float x = brand.Right + Gap * S, pad = Gap * S;
        float Total(bool brief) => Destinations.Sum(d => _ui.Wide(Brief(d.Name, brief), Ui.Body, true) + 2 * pad);
        bool brief = Total(false) > right - x - Near * S;
        if (brief && Total(true) > right - x - Near * S) pad = Near * S;
        foreach (var (section, full) in Destinations)
        {
            string text = Brief(full, brief);
            bool here = section == _section;
            int id = TabId(section);
            var tab = new Box(x, b.Y + 10 * S, _ui.Wide(text, Ui.Body, true) + 2 * pad, 36 * S);
            _ui.Tell(id, Role.Tab, full, tab, here);
            _ui.See(full, tab);
            if (_ui.Click(id, tab)) _ui.Do(() => Go(section));
            if (_ui.Over(tab) && !here) _painter.Fill(tab, _ui.Surface(id, tab, Ink.Panel), 6 * S);
            if (here) _painter.Fill(new(tab.X + pad, b.Bottom - 3 * S, tab.W - 2 * pad, 3 * S), Ink.Accent, S);
            _ui.Letter(tab, text, here ? Ink.Text : Ink.Dim, Ui.Body, .5f, here);
            x = tab.Right;
        }
        Launcher(b);
        static string Brief(string name, bool brief) => brief && name.StartsWith("Editor") ? "Editor" : name;
    }

    const string StartText = "Avvia visualizzatore", ShowText = "Mostra visualizzatore";

    /// <summary>
    /// Il posto del comando principale e, accanto, quello dello schermo che verrà usato. Il pulsante non cambia né posto né misura quando
    /// il visualizzatore si apre.
    /// </summary>
    (Box Main, Box Pick, bool Named, float Left) LauncherRoom(Box b)
    {
        var displays = Displays.All;
        bool many = displays.Count > 1, named = many && (_section == Section.Start || b.W >= 1080 * S);
        float side = 36 * S, y = b.Y + 10 * S, x = b.Right - Gap * S;
        var pick = default(Box);
        if (many)
        {
            float wide = named ? Math.Min(150 * S, displays.Max(d => _ui.Wide(d.Name, Ui.Note)) + 42 * S) : side;
            pick = new(x -= wide, y, wide, side);
            x -= Tight * S;
        }
        float main = Math.Max(_ui.Wide(StartText, Ui.Body, true), _ui.Wide(ShowText, Ui.Body, true)) + 52 * S;
        var start = new Box(x - main, y, main, side);
        float left = _app.Find(OutputKind.Visualizer) != null ? start.X - side - Tight * S : start.X;
        return (start, pick, named, Shortcuts(b) ? left - 2 * (side + Tight * S) : left);
    }

    /// <summary>Gli interruttori di wallpaper e overlay stanno nella barra dove c'è posto; nel pannello iniziale sono tra le tre modalità.</summary>
    bool Shortcuts(Box b) => _section != Section.Start && b.W >= 1080 * S;

    void Launcher(Box b)
    {
        var open = _app.Find(OutputKind.Visualizer);
        var (main, pick, named, left) = LauncherRoom(b);
        var where = _app.VisualizerScreen;
        if (Shortcuts(b))
        {
            bool over = _app.Find(OutputKind.Overlay) != null;
            if (_ui.IconButton(new(left, main.Y, main.H, main.H), Icon.Overlay, over ? "Nascondi l'overlay" : "Mostra l'overlay sopra le altre finestre", over, toggles: true)) _ui.Do(() => _app.SetVisible(OutputKind.Overlay, !over));
            left += main.H + Tight * S;
            var wall = _app.Wallpaper;
            if (_ui.IconButton(new(left, main.Y, main.H, main.H), Icon.Wallpaper, wall.On ? "Disattiva il wallpaper" : "Attiva il wallpaper", wall.On, toggles: true)) _ui.Do(() => wall.Set(!wall.On));
            left += main.H + Tight * S;
        }
        if (open != null && _ui.IconButton(new(left, main.Y, main.H, main.H), Icon.Close, "Chiudi il visualizzatore")) _ui.Do(() => _app.SetVisible(OutputKind.Visualizer, false));
        if (_ui.Button(main, open == null ? StartText : ShowText, primary: open == null, icon: Icon.Screen, tip: open != null ? "Lo riporta in primo piano" : pick.W > 0 ? $"Si apre su {where.Name}. La musica non cambia" : "Testo e scena in una finestra loro. La musica non cambia"))
            _ui.Do(() => _app.StartVisualizer());
        if (pick.W <= 0) return;
        int id = Ui.Id("schermo del visualizzatore");
        _ui.Say("Scegli lo schermo", where.Name);
        _ui.Tell(id, Role.Combo, "", pick);
        _ui.See("Scegli lo schermo", pick);
        if (_ui.Opener(id, pick, (open != null ? "Il visualizzatore è su " : "Il visualizzatore si aprirà su ") + where.Name)) _ui.Do(() => ScreenMenu(id, pick));
        _painter.Fill(pick, _ui.Surface(id, pick), 6 * S);
        _ui.Outline(pick, 6);
        if (named) _ui.Letter(new(pick.X + Gap * S, pick.Y, pick.W - 38 * S, pick.H), where.Name, Ink.Text, Ui.Note);
        _ui.Glyph(new(pick.Right - 26 * S, pick.Y, 18 * S, pick.H), Icon.Down, Ink.Dim, 10);
    }

    void ScreenMenu(int id, Box at)
    {
        var open = _app.Find(OutputKind.Visualizer);
        var displays = Displays.All;
        var where = _app.VisualizerScreen;
        var items = displays.Select(d => ((open != null ? "Sposta su " : "Avvia su ") + d.Name, d.About)).ToList();
        if (open != null) items.Add((open.Fullscreen ? "Riduci a finestra" : "Schermo intero", "F11"));
        float wide = items.Max(i => _ui.Wide(i.Item1) + _ui.Wide(i.Item2, Ui.Small)) + 68 * S;
        _ui.List(id, at, [.. items], displays.FindIndex(d => d.Id == where.Id), i => { if (i < displays.Count) _app.StartVisualizer(displays[i]); else _app.ToggleFullscreen(); }, _limits with { Y = 0, H = _limits.Bottom }, wide);
    }

    // ------------------------------------------------------------ pannello iniziale

    void StartPage(Box b)
    {
        _painter.Fill(b, Ink.Back);
        float w = Math.Min(480 * S, b.W - 2 * Wide * S), cards = 92 * S, head = (22 + Pad + Pad) * S + cards;
        // In una finestra bassa si rinuncia al segno, poi le righe si stringono: tutte le voci restano in vista.
        float row = Math.Clamp((b.H - 2 * Pad * S - head) / 4 - Tight * S, 44 * S, 60 * S), tall = head + 4 * (row + Tight * S), mark = (48 + Wide) * S;
        bool signed = tall + mark < b.H - 2 * Pad * S;
        float x = b.X + (b.W - w) / 2, y = b.Y + Math.Max(Pad * S, (b.H - tall - (signed ? mark : 0)) * .42f);
        if (signed) { Mark(new(x + Pad * S, y), 48 * S); y += mark; }

        var (text, ink) = _app.Listening switch
        {
            Listening.File => ("File audio aperto", Ink.Good), Listening.Found => (_app.PlayerName + " rilevato", Ink.Good), Listening.Off => ("Collegamento con Spotify spento", Ink.Grip), _ => ("In attesa di musica", Ink.Grip),
        };
        _painter.Circle(new(x + (Pad + 5) * S, y + 11 * S), 4 * S, ink);
        _ui.Label(new(x + (Pad + Pad + 2) * S, y, w - 40 * S, 22 * S), text, Ink.Dim, Ui.Body);
        y += (22 + Pad) * S;
        Modes(new(x, y, w, cards));
        y += cards + Pad * S;

        foreach (var (icon, name, about, act) in new (string, string, string, Action)[]
        {
            (Icon.Magic, "Personalizza aspetto", "Stile, testo, colori, copertina, sfondo ed effetti", () => Go(Section.Look)),
            (Icon.Library, "Libreria", "I tuoi brani e i preset", () => Go(Section.Library)),
            (Icon.Open, "Apri file audio", "Un brano dal tuo PC. Puoi anche trascinarlo qui", ChooseAudio),
            (Icon.Settings, "Impostazioni", "Schermi, wallpaper, overlay, OBS e accessibilità", () => Go(Section.Settings)),
        })
        {
            var line = new Box(x, y, w, row);
            int id = Ui.Id("inizio", name);
            _ui.Say(name, about);
            _ui.Tell(id, Role.Button, name, line);
            _ui.See(name, line);
            if (_ui.Click(id, line)) _ui.Do(act);
            _painter.Fill(line, _ui.Surface(id, line, Ink.Back), 8 * S);
            _ui.Glyph(new(line.X + Pad * S, line.Y, 20 * S, line.H), icon, Ink.Dim, 18);
            _ui.Letter(new(line.X + 52 * S, line.Y + (row - 40 * S) / 2, line.W - 64 * S, 20 * S), name, Ink.Text, Ui.Body, 0, true);
            _ui.Letter(new(line.X + 52 * S, line.Y + (row - 40 * S) / 2 + 21 * S, line.W - 64 * S, 18 * S), about, Ink.Dim, Ui.Note);
            y += row + Tight * S;
        }
    }

    /// <summary>Le tre modalità: ognuna si accende e si spegne per conto suo, con un clic, e dice come sta.</summary>
    void Modes(Box b)
    {
        var (visualizer, overlay, wall) = (_app.Find(OutputKind.Visualizer), _app.Find(OutputKind.Overlay), _app.Wallpaper);
        var cells = Split(b, 3);
        Mode(cells[0], Icon.Screen, "Visualizzatore", visualizer != null, visualizer == null ? "Disattivato" : "Attivo", visualizer != null, "Testo e scena in una finestra, anche a schermo intero", () => { if (visualizer == null) _app.StartVisualizer(); else _app.SetVisible(OutputKind.Visualizer, false); });
        Mode(cells[1], Icon.Wallpaper, "Wallpaper", wall.On, wall.Brief, wall.State == WallState.On, "La scena del brano come sfondo del desktop, dietro alle icone", () => wall.Set(!wall.On));
        Mode(cells[2], Icon.Overlay, "Overlay", overlay != null, overlay == null ? "Disattivato" : "Attivo", overlay != null, "Il solo testo, trasparente, sopra le altre finestre", () => _app.SetVisible(OutputKind.Overlay, overlay == null));
    }

    /// <param name="live">Vero se in questo momento si vede davvero; falso se è accesa ma ferma.</param>
    void Mode(Box b, string icon, string name, bool on, string state, bool live, string tip, Action act)
    {
        int id = Ui.Id("modalità", name);
        _ui.Say(name, state);
        _ui.Tell(id, Role.Check, name, b, on);
        _ui.See(name, b);
        if (_ui.Click(id, b, tip)) _ui.Do(act);
        _painter.Fill(b, on ? Ink.Selected : _ui.Surface(id, b, Ink.Panel), 8 * S);
        if (on) _painter.Fill(new(b.X, b.Y + 14 * S, 3 * S, b.H - 28 * S), Ink.Accent, S); else _ui.Outline(b, 8);
        _ui.Glyph(new(b.X + Pad * S, b.Y + Gap * S, 20 * S, 22 * S), icon, on ? Ink.OnSelected : Ink.Dim, 18);
        _painter.Circle(new(b.Right - Pad * S, b.Y + 23 * S), 4 * S, !on ? Ink.Grip : live ? Ink.Good : Ink.Warn);
        _ui.Letter(new(b.X + Pad * S, b.Y + 42 * S, b.W - 2 * Gap * S, 20 * S), name, on ? Ink.OnSelected : Ink.Text, Ui.Body, 0, true);
        _ui.Letter(new(b.X + Pad * S, b.Y + 63 * S, b.W - 2 * Gap * S, 18 * S), state, on ? Ink.OnSelected : Ink.Dim, Ui.Note);
    }

    void ChooseAudio() => _app.Dialog("Scegli un file audio", Tray.AudioFiles, path => _app.OpenAudio(path));

    // ------------------------------------------------------------ avvisi

    /// <summary>Ciò che aspetta una risposta sta in una striscia sotto la barra, in ogni vista, e ci resta finché non la riceve. Restituisce lo spazio occupato.</summary>
    float Strips(Box b)
    {
        float used = 0;
        if (_app.Keeper.Problem is { } problem) Ask("Modifiche non salvate: " + problem, Ink.Bad, ("Riprova", _app.Retry));
        else if (_app.SettingsProblem is { } trouble) Ask("Impostazioni non salvate: " + trouble, Ink.Bad, ("Riprova", _app.Retry));
        if (_app.Asking is { } question && question.Song == Current && _section != Section.Start) Ask(question.Text, Ink.Warn, (question.Yes, () => _app.Reply(true)), ("Lascia com'è", () => _app.Reply(false)));
        return used;

        void Ask(string text, uint ink, params ReadOnlySpan<(string Name, Action Do)> answers)
        {
            var row = b with { Y = b.Y + used };
            _painter.Fill(row, Ink.Raised);
            _painter.Fill(new(row.X, row.Bottom - 1, row.W, 1), Ink.Line);
            _ui.Glyph(new(row.X + Pad * S, row.Y, 18 * S, row.H), Icon.Warning, ink);
            float x = row.Right - Gap * S;
            for (int i = answers.Length - 1; i >= 0; i--)
            {
                float wide = _ui.Wide(answers[i].Name) + 28 * S;
                var act = answers[i].Do;
                if (_ui.Button(new(x -= wide, row.Y + 8 * S, wide, 32 * S), answers[i].Name)) _ui.Do(act);
                x -= Near * S;
            }
            _ui.Label(new(row.X + 44 * S, row.Y, x - row.X - 52 * S, row.H), text);
            used += row.H;
        }
    }

    Box _calm;                                            // dove un avviso non copre comandi: l'anteprima, se c'è

    /// <summary>Un avviso breve, con al massimo un'azione. Sta in basso, sull'anteprima quando si vede, e se ne va da solo.</summary>
    void Toast(Box b)
    {
        if (_app.Notice is not { } notice) return;
        float action = notice.Do == null ? 0 : _ui.Wide(notice.Name!, Ui.Body) + 28 * S, most = Math.Min(b.W - 2 * Pad * S, 640 * S);
        var lines = _ui.Wrap(notice.Text, Painter.Regular, Ui.Body * S, most - 2 * Pad * S - action);
        float wide = MathF.Ceiling(lines.Max(l => _ui.Wide(l))) + 2 * S + 2 * Pad * S + action + (action > 0 ? Near * S : 0), high = lines.Length * 20 * S + 20 * S;
        var toast = new Box(MathF.Round(b.X + (b.W - wide) / 2), b.Bottom - high - Pad * S, wide, Math.Max(high, action > 0 ? 44 * S : 0));
        _painter.Fill(toast, Ink.Tip, 8 * S);
        _painter.Stroke(toast, Ink.Edge, 8 * S);
        _ui.Tell(0, Role.Alert, notice.Text, toast);
        for (int i = 0; i < lines.Length; i++) _ui.Letter(new(toast.X + Pad * S, toast.Y + (toast.H - lines.Length * 20 * S) / 2 + i * 20 * S, wide - 2 * Pad * S - action, 20 * S), lines[i]);
        if (notice.Do is { } act && _ui.Button(new(toast.Right - action - 6 * S, toast.Y + (toast.H - 32 * S) / 2, action, 32 * S), notice.Name!)) _ui.Do(() => { _app.Hush(); act(); });
    }

    // ------------------------------------------------------------ Personalizza ed editor avanzato

    void Workbench(Box b)
    {
        bool editor = _section == Section.Editor, song = Current != null;
        if (editor && song) Track_();
        float side = Math.Clamp(b.W * .34f, 330 * S, 420 * S);
        if (song) { var head = new Box(b.X, b.Y, b.W, 60 * S); SongBar(head); b = new(b.X, head.Bottom, b.W, b.H - head.H); }
        var center = new Box(b.X, b.Y, b.W - side, b.H);
        float bar = song ? 48 * S : 0, low = editor && song && _app.Settings.Timeline ? Math.Min(190 * S, b.H * .42f) : 0;
        Stage(center with { H = center.H - bar - low });
        if (song) PreviewBar(new(center.X, center.Bottom - low - bar, center.W, bar), editor);
        if (low > 0) Timeline(new(center.X, center.Bottom - low, center.W, low));
        Inspector(new(center.Right, b.Y, side, b.H));
    }

    /// <summary>Lo spazio dell'anteprima: tutto pieno tranne il riquadro in cui passa la scena. Senza un brano lo dice e propone che cosa fare.</summary>
    void Stage(Box area)
    {
        var p = _painter;
        _calm = area;
        if (Current == null || area.W < 60 * S || area.H < 60 * S)
        {
            p.Fill(area, Ink.Back);
            if (Current == null) Empty(area);
            return;
        }
        var room = area.Inset(Pad * S);
        float aspect = Aspect(), width = Math.Min(room.W, room.H * aspect);
        _hole = new(MathF.Round(room.X + (room.W - width) / 2), MathF.Round(room.Y + (room.H - width / aspect) / 2), MathF.Round(width), MathF.Round(width / aspect));
        p.Fill(new(area.X, area.Y, area.W, _hole.Y - area.Y), Ink.Back);
        p.Fill(new(area.X, _hole.Bottom, area.W, area.Bottom - _hole.Bottom), Ink.Back);
        p.Fill(new(area.X, _hole.Y, _hole.X - area.X, _hole.H), Ink.Back);
        p.Fill(new(_hole.Right, _hole.Y, area.Right - _hole.Right, _hole.H), Ink.Back);
        PreviewInput(area);
    }

    void Empty(Box area)
    {
        float w = Math.Min(400 * S, area.W - 2 * Pad * S), x = area.X + (area.W - w) / 2, y = area.Y + (area.H - 130 * S) * .45f;
        _ui.Label(new(x, y, w, 24 * S), "Nessun brano in ascolto", Ink.Text, Ui.Title, .5f, true);
        var about = _ui.Wrap("Avvia la musica su Spotify, apri un file audio, oppure prova le regolazioni su un esempio.", Painter.Regular, Ui.Body * S, w);
        for (int i = 0; i < about.Length; i++) _ui.Label(new(x, y + (32 + i * 20) * S, w, 20 * S), about[i], Ink.Dim, Ui.Body, .5f);
        var pair = Split(new(x, y + (44 + about.Length * 20) * S, w, 36 * S), 2);
        if (_ui.Button(pair[0], "Apri file audio", icon: Icon.Open)) _ui.Do(ChooseAudio);
        if (_ui.Button(pair[1], "Usa un esempio", tip: "Un brano inventato, solo per vedere l'effetto delle regolazioni")) _ui.Do(UseSample);
    }

    /// <summary>Quale brano si sta modificando, se è quello che si sente, che cosa è al sicuro. E i comandi che lo riguardano tutto.</summary>
    void SongBar(Box b)
    {
        _painter.Fill(b, Ink.Panel);
        _painter.Fill(new(b.X, b.Bottom - 1, b.W, 1), Ink.Line);
        var (song, show) = (Song, Song.Show);
        float side = 36 * S, y = b.Y + 12 * S, x = b.Right - Gap * S;
        bool brief = b.W < 1120 * S, tiny = b.W < 960 * S, narrow = b.W < 460 * S;
        var state = IsDemo ? DraftState.None : _app.Keeper.StateOf(song);
        string save = brief ? "Salva aspetto" : SaveText;
        float wide = _ui.Wide(save) + 52 * S;
        if (narrow) { if (_ui.IconButton(new(x -= side, y, side, side), state == DraftState.Fixed ? Icon.Check : Icon.Save, SaveText, enabled: !IsDemo)) _ui.Do(() => _app.KeepSong(song)); }
        else if (_ui.Button(new(x -= wide, y, wide, side), save, enabled: !IsDemo, icon: state == DraftState.Fixed ? Icon.Check : Icon.Save, tip: IsDemo ? "L'esempio non si salva: avvia un brano vero" : "Da qui in poi questo brano torna sempre così, con copertina, sfondo, effetti, tempi e overlay. Anche con Ctrl+S"))
            _ui.Do(() => _app.KeepSong(song));
        x -= Near * S;
        if (_ui.IconButton(new(x -= side, y, side, side), Icon.Redo, "Ripeti (Ctrl+Y)", enabled: song.CanRedo)) _ui.Do(Redo);
        if (_ui.IconButton(new(x -= side, y, side, side), Icon.Undo, "Annulla (Ctrl+Z)", enabled: song.CanUndo)) _ui.Do(Undo);
        if (_open != null)
        {
            string back = narrow ? "Chiudi" : _app.Song != null ? tiny ? "Torna all'ascolto" : "Torna al brano in ascolto" : "Chiudi";
            float close = _ui.Wide(back) + 24 * S;
            if (_ui.Button(new(x -= close + Near * S, y, close, side), back, tip: "Le modifiche a questo brano restano")) _ui.Do(() => CloseSong());
        }

        float left = b.X + Pad * S, room = x - left - Gap * S;
        _ui.Label(new(left, b.Y + 8 * S, room, 22 * S), show.Artist.Length > 0 ? $"{show.Title}  ·  {show.Artist}" : show.Title, Ink.Text, Ui.Title, 0, true);
        var (word, ink) = IsDemo ? ("Esempio", Ink.Grip) : _open != null ? ("Non in ascolto, aperto dalla libreria", Ink.Warn) : _app.Source?.Playing == true ? ("In ascolto", Ink.Good) : ("In pausa", Ink.Grip);
        // Chi modifica un brano mentre ne suona un altro deve sapere che cosa si vede sullo schermo grande.
        string rest = _open != null && _app.Find(OutputKind.Visualizer) != null && _app.Song is { } heard ? $"il visualizzatore mostra «{heard.Show.Title}»" : IsDemo ? "sparisce da solo quando arriva un brano vero" : _app.Kept(song);
        string text = $"{word}  ·  {char.ToLower(rest[0])}{rest[1..]}";
        if (_ui.Wide(text, Ui.Note) > room - Pad * S) text = state == DraftState.Unsaved ? rest : word;
        _painter.Circle(new(left + 4 * S, b.Y + 41 * S), 4 * S, ink);
        _ui.Label(new(left + Pad * S, b.Y + 31 * S, room - Pad * S, 20 * S), text, state == DraftState.Unsaved ? Ink.Warn : Ink.Dim, Ui.Note);
    }
    internal const string SaveText = "Salva aspetto per questo brano";

    /// <summary>Sotto l'anteprima: il tempo, ciò che si sta guardando e, nell'editor, la linea del tempo.</summary>
    void PreviewBar(Box b, bool editor)
    {
        _painter.Fill(b, Ink.Back);
        float side = 36 * S, y = b.Y + 4 * S, x = b.X + Pad * S, right = b.Right - Pad * S;
        var player = _app.Player;
        if (_open == null && player.Track != null)
        {
            if (_ui.IconButton(new(x, y, side, side), player.Playing ? Icon.Pause : Icon.Play, player.Playing ? "Pausa (Spazio)" : "Riproduci (Spazio)", ink: Ink.Text)) _ui.Do(() => { _view = View.Live; _app.TogglePlay(); });
            if (_ui.IconButton(new(x += side, y, side, side), Icon.Back, "Indietro di 5 secondi")) _ui.Do(() => { _view = View.Live; _app.Skip(-5); });
            if (_ui.IconButton(new(x += side, y, side, side), Icon.Forward, "Avanti di 5 secondi")) _ui.Do(() => { _view = View.Live; _app.Skip(5); });
            x += side + Near * S;
        }
        if (editor)
        {
            bool shown = _app.Settings.Timeline;
            bool full = b.W > 640 * S;
            float wide = full ? _ui.Wide("Linea del tempo") + 52 * S : side;
            var box = new Box(right - wide, y, wide, side);
            string tip = shown ? "Nascondi la linea del tempo" : "Mostra la linea del tempo";
            if (full ? _ui.Button(box, "Linea del tempo", icon: Icon.Timeline, tip: tip, on: shown) : _ui.IconButton(box, Icon.Timeline, tip, shown, toggles: true)) _ui.Do(() => { _app.Settings.Timeline = !shown; _app.SaveSettings(); });
            right = box.X - Near * S;
        }
        float views = Math.Min(250 * S, (right - x) * .62f);
        bool brief = views / 2 < _ui.Wide("Ripeti la frase", Ui.Note, true) + 12 * S;
        int view = _ui.Segments(new(right - views, y + 2 * S, views, 32 * S), brief ? ["Segui", "Ripeti"] : ["Segui il brano", "Ripeti la frase"], _view == View.Loop ? 1 : _view == View.Live ? 0 : -1, "Che cosa mostra l'anteprima");
        if (view == 0) _ui.Do(() => { _view = View.Live; _app.Refresh(); });
        if (view == 1) _ui.Do(() => { if (Math.Max(0, Song.Lyrics.IndexAt(PreviewTime)) is var i) Focus_(i); _app.Refresh(); });
        // I lettori esterni si leggono soltanto: qui si vede il loro stato, i comandi restano là.
        string state = Silent ? "  ·  senza musica" : player.Track == null && _app.Source is { } source ? $"  ·  {_app.PlayerName}{(source.Playing ? "" : ", in pausa")}" : Song.Track.Duration > 1 ? " / " + Clock(Song.Track.Duration) : "";
        string clock = Clock(Silent ? PreviewTime : _app.TimeAt(Qpc.Now));
        float left = right - views - x - Near * S;
        _ui.Label(new(x, y, left, side), _ui.Wide(clock + state, Ui.Note) <= left ? clock + state : clock, Ink.Dim, Ui.Note);
    }

    static string Clock(double time) => TimeSpan.FromSeconds(Math.Max(0, time)) is var t && t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

    void Undo() { _ui.Settled(); Song.Undo(); Changed(); }
    void Redo() { _ui.Settled(); Song.Redo(); Changed(); }

    /// <summary>Dopo una modifica che può valere per tutti i brani: si vede anche in quello in ascolto, se il pannello ne ha aperto un altro.</summary>
    void Changed() { if (_open != null) _app.Song?.Renew(); _app.Refresh(); }
}
