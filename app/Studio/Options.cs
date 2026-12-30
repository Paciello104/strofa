using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>Le impostazioni: schermi e uscite, musica, salvataggio, qualità, tasti. La diagnostica sta in fondo, tra quelle avanzate.</summary>
sealed unsafe partial class StudioWindow
{
    static readonly (Page Page, string Icon, string Name)[] Pages =
    [
        (Page.Visualizer, Icon.Screen, "Visualizzatore"), (Page.Wallpaper, Icon.Wallpaper, "Wallpaper"), (Page.Overlay, Icon.Overlay, "Overlay"), (Page.Obs, Icon.Video, "OBS"), (Page.Network, Icon.Network, "Rete locale"),
        (Page.Music, Icon.Music, "Musica e testi"), (Page.Songs, Icon.Save, "Brani e salvataggio"), (Page.Quality, Icon.Quality, "Qualità e movimento"), (Page.Keys, Icon.Keyboard, "Scorciatoie"), (Page.Advanced, Icon.Pulse, "Avanzate"),
    ];

    void SettingsPage(Box b)
    {
        float nav = Math.Min(216 * S, b.W * .27f);
        _painter.Fill(b with { W = nav }, Ink.Back);
        float y = b.Y + Gap * S, row = Math.Min(38 * S, (b.H - 2 * Gap * S) / Pages.Length);
        int whole = Ui.Id("pagine");
        var list = new Box(b.X + Near * S, y, nav - 2 * Near * S, row * Pages.Length);
        var (dx, dy) = _ui.Arrows(whole, list with { Y = y + row * (int)_page, H = row - 2 * S });
        if (dx + dy != 0 && Math.Clamp((int)_page + dx + dy, 0, Pages.Length - 1) is var to && to != (int)_page) _ui.Do(() => Go((Page)to));
        foreach (var (page, icon, name) in Pages)
        {
            var line = new Box(list.X, y, list.W, row - 2 * S);
            int id = Ui.Id("pagina", page);
            bool here = page == _page;
            _ui.Tell(whole, Role.Tab, name, line, here);
            if (_ui.Click(id, line, stop: false)) _ui.Do(() => { _ui.Go(whole); Go(page); });
            _painter.Fill(line, here ? Ink.Selected : _ui.Surface(id, line, Ink.Back), 6 * S);
            if (here) _painter.Fill(new(line.X, line.Y + 9 * S, 3 * S, line.H - 18 * S), Ink.Accent, S);
            _ui.Glyph(new(line.X + 10 * S, line.Y, 20 * S, line.H), icon, here ? Ink.OnSelected : Ink.Dim, 15);
            _ui.Letter(new(line.X + 38 * S, line.Y, line.W - 42 * S, line.H), name, here ? Ink.OnSelected : Ink.Text, Ui.Body, 0, here);
            y += row;
        }

        var body = new Box(b.X + nav, b.Y, b.W - nav, b.H);
        if (_page == Page.Overlay) { OverlaySection(body); return; }
        // Anche il formato per OBS si regola guardandolo.
        bool shows = _page == Page.Obs && body.W >= 760 * S && Current != null;
        var column = shows ? body with { W = Math.Clamp(body.W * .46f, 360 * S, 480 * S) } : body;
        _painter.Fill(column, Ink.Panel);
        _limits = column.Inset(Near * S);
        Column(Ui.Id("impostazioni", _page), column, () =>
        {
            Space(4);
            _ui.Label(Row(26, 8), Pages[(int)_page].Name, Ink.Text, Ui.Title, 0, true);
            switch (_page)
            {
                case Page.Visualizer: VisualizerPage(); break;
                case Page.Wallpaper: WallpaperPage(); break;
                case Page.Obs: ObsPage(); break;
                case Page.Network: ScreensPart(); break;
                case Page.Music: MusicPage(); break;
                case Page.Songs: KeepingPage(); break;
                case Page.Quality: QualityPage(); break;
                case Page.Keys: KeysPage(); break;
                default: AdvancedPage(); break;
            }
        }, 560);
        if (!shows) return;
        var side = new Box(column.Right, body.Y, body.Right - column.Right, body.H);
        _painter.Fill(new(side.X, side.Y, 1, side.H), Ink.Line);
        Stage(new(side.X + 1, side.Y, side.W - 1, side.H));
    }

    void Switch(string text, bool value, Action<bool> set, string? tip = null) { if (_ui.Toggle(Row(34, 2), text, value, tip)) _ui.Do(() => { set(!value); _app.SettingsChanged(); }); }

    // ------------------------------------------------------------ schermi e uscite

    void VisualizerPage()
    {
        var open = _app.Find(OutputKind.Visualizer);
        var displays = Displays.All;
        var where = _app.VisualizerScreen;
        Note("È la finestra che mostra testo e scena, da tenere su un secondo schermo o a schermo intero. Aprirla o chiuderla non cambia la musica né le tue modifiche.");
        if (displays.Count > 1)
        {
            Head("Schermo");
            foreach (var display in displays) ScreenRow(display, display.Id == where.Id, open == null ? "Il visualizzatore si aprirà qui" : "Il visualizzatore è qui", () => { if (open != null) _app.StartVisualizer(display); else _app.PreferScreen(display); });
            Space(4);
        }
        else Note($"C'è un solo schermo collegato: {where.Name}, {where.Size}. Se ne colleghi un altro, qui e accanto ad «{StartText}» potrai scegliere quale usare.");
        Head("Finestra");
        bool full = open?.Fullscreen ?? _app.OpensFull;
        if (_ui.Toggle(Row(34, 2), "A schermo intero", full, "Anche con F11 o con un doppio clic sul visualizzatore")) _ui.Do(() => { if (open != null) _app.ToggleFullscreen(); else { _app.Settings.Visualizer.Full = !full; _app.SaveSettings(); } });
        Note("Muovendo il mouse sul visualizzatore compaiono i comandi per tornare qui, ridurlo o chiuderlo. Spariscono da soli dopo qualche secondo.");
    }

    bool _wallMore;

    void WallpaperPage()
    {
        var (wall, s) = (_app.Wallpaper, _app.Settings.Wallpaper);
        // Qui le scelte valgono solo per il desktop: l'aspetto del brano, e ciò che mostra il visualizzatore, non cambiano.
        void Set(string text, bool value, Action<bool> set, string? tip = null) { if (_ui.Toggle(Row(34, 2), text, value, tip)) _ui.Do(() => { set(!value); _app.WallChanged(); }); }
        void Pull(string label, float value, float min, float max, float origin, Func<float, string> show, Action<float> set, float step = 0) => Slide(label, value, min, max, origin, show, v => { set(v); _app.WallChanged(); }, step: step);
        string Percent(float v) => $"{v * 100:0}%";
        int Pick(IReadOnlyList<string> names, int now, string tip) => _ui.Segments(Row(34), names, now, tip);

        Note("La scena del brano diventa lo sfondo del desktop, dietro alle icone. Finita la musica resta l'ultima, senza testo e con gli effetti in movimento, finché non la spegni qui o chiudi Strofa.");
        if (_ui.Toggle(Row(34, 4), "Wallpaper attivo", wall.On, "Lo sfondo di Windows non viene toccato: spegnendo, torna quello")) _ui.Do(() => wall.Set(!wall.On));
        if (_ui.Button(Row(34), wall.Paused ? "Riprendi" : "Sospendi", enabled: wall.On, icon: wall.Paused ? Icon.Play : Icon.Pause, tip: "Sospeso, resta l'immagine e non si consuma nulla")) _ui.Do(() => wall.Hold(!wall.Paused));
        Fact("Adesso", wall.About, wall.State switch { WallState.On => Ink.Good, WallState.Off => Ink.Dim, _ => Ink.Warn });
        if (DesktopLayer.Rival is { } rival) Note($"È aperto anche {rival}. Quello di Strofa gli sta davanti, ma lavorano tutti e due: sugli schermi che usi qui conviene metterlo in pausa.", Ink.Warn);

        var displays = Displays.All;
        Head("Dove");
        if (displays.Count > 1 || s.Where == WallOn.One)
        {
            var choices = new List<(string Name, WallOn Where, string? Screen, bool Wide)> { ("Schermo principale", WallOn.Main, null, false), ("Schermo secondario", WallOn.Second, null, false) };
            foreach (var d in displays) choices.Add((d.Name, WallOn.One, d.Id, false));
            choices.Add(("Tutti, una scena per ciascuno", WallOn.All, null, false));
            choices.Add(("Tutti, una scena sola distesa", WallOn.All, null, true));
            int now = choices.FindIndex(c => c.Where == s.Where && (s.Where != WallOn.One || c.Screen == s.Screen) && (s.Where != WallOn.All || c.Wide == s.Wide));
            string current = now >= 0 ? choices[now].Name : "Uno schermo non collegato";
            _ui.Say("Schermo del wallpaper", current);
            _ui.Dropdown(Ui.Id("schermo del wallpaper"), Row(34), current, () => [.. choices.Select(c => c.Name)], i => { (s.Where, s.Screen, s.Wide) = (choices[i].Where, choices[i].Screen, choices[i].Wide); _app.WallChanged(); }, _limits);
            if (wall.State == WallState.Waiting && now < 0) Note("Quando lo ricolleghi il wallpaper torna lì da solo.", Ink.Warn);
            else if (s is { Where: WallOn.All, Wide: true }) Note("Lo sfondo è uno solo per tutti gli schermi; copertina e testo stanno interi su quello principale.");
        }
        else Note($"C'è un solo schermo collegato: {displays[0].Name}, {displays[0].Size}. Con più schermi, qui si sceglie quali usare.");

        Head("Che cosa si vede");
        Set("Copertina", s.Cover, v => s.Cover = v);
        Set("Testo sincronizzato", s.Words, v => s.Words = v);
        Set("Titolo e artista", s.Title, v => s.Title = v);
        _ui.Label(Row(22, 4), "Spazio libero per le icone", Ink.Dim, Ui.Note);
        if (Pick(["Nessuno", "Sinistra", "Destra", "Sopra", "Sotto"], (int)s.Free, "Copertina e testo si spostano: lì resta solo lo sfondo") is >= 0 and var side) _ui.Do(() => { s.Free = (WallFree)side; _app.WallChanged(); });
        if (s.Free != WallFree.None) Pull("Quanto spazio", s.FreeSize, .05f, .5f, .15f, Percent, v => s.FreeSize = v, .01f);

        Head("Luce ed effetti");
        Pull("Luminosità dello sfondo", s.Light, .2f, 1.6f, 1, Percent, v => s.Light = v, .05f);
        Pull("Attenua tutto", s.Dim, 0, .9f, 0, Percent, v => s.Dim = v, .05f);
        Pull("Intensità degli effetti", s.Force, 0, 1.6f, 1, Percent, v => s.Force = v, .05f);
        _ui.Label(Row(22, 4), "Fluidità", Ink.Dim, Ui.Note);
        int[] rates = [15, 30, 60];
        if (Pick(["15, risparmio", "30, bilanciato", "60, qualità"], Array.IndexOf(rates, s.FrameRate), "Fotogrammi al secondo, al massimo") is >= 0 and var rate) _ui.Do(() => { s.FrameRate = rates[rate]; _app.WallChanged(); });

        Space(4);
        if (_ui.Button(Row(34), _wallMore ? "Meno regolazioni" : "Altre regolazioni", icon: _wallMore ? Icon.Up : Icon.Down)) _ui.Do(() => _wallMore = !_wallMore);
        if (_wallMore)
        {
            Head("Disposizione");
            if (Pick(["Come il brano", "Copertina a sinistra", "Copertina a destra"], (int)s.Place, "Vale solo per il desktop") is >= 0 and var place) _ui.Do(() => { s.Place = (WallPlace)place; _app.WallChanged(); });
            Pull("Dimensione del testo", s.Zoom, .5f, 1.8f, 1, Percent, v => s.Zoom = v, .05f);
            Pull("Sposta in orizzontale", s.X, -.4f, .4f, 0, v => $"{v * 100:+0;-0;0}%", v => s.X = v, .01f);
            Pull("Sposta in verticale", s.Y, -.4f, .4f, 0, v => $"{v * 100:+0;-0;0}%", v => s.Y = v, .01f);
            Head("Movimento");
            Pull("Velocità degli effetti", s.Speed, .2f, 2, 1, Percent, v => s.Speed = v, .05f);
            Pull("Passaggio tra due brani", s.Fade, .8f, 1.5f, 1.2f, v => $"{v:0.0} s", v => s.Fade = v, .1f);
            Head("Consumi");
            Set("Risparmio energetico sempre", s.Saver, v => s.Saver = v, "15 fotogrammi al secondo e meno effetti");
            Set("Risparmia a batteria", s.WhenOnBattery, v => s.WhenOnBattery = v, "Come sopra, ma solo quando il PC non è collegato alla corrente");
            Set("Fermati dove non si vede", s.WhenCovered, v => s.WhenCovered = v, "Uno schermo coperto da finestre o da un gioco non si disegna; gli altri continuano");
            Set("Fermati ovunque con un programma a schermo intero", s.WhenGaming, v => s.WhenGaming = v, "Giochi, ma anche video e presentazioni: Windows non dice quale dei tre");
            Set("Rallenta se il PC è inattivo", s.WhenIdle, v => s.WhenIdle = v, "Dopo cinque minuti senza mouse e tastiera, se non c'è musica");
            Set("Alleggerisci se il PC rallenta", s.WhenLoaded, v => s.WhenLoaded = v);
        }

        Head("All'avvio del PC");
        if (_ui.Toggle(Row(34, 2), "Avvia Strofa con Windows", _app.Autostarts, "Parte in silenzio, accanto all'orologio")) _ui.Do(() => _app.SetAutostart(!_app.Autostarts));
        Note("Si apre solo l'icona accanto all'orologio, senza questa finestra. Se il wallpaper era attivo torna, con l'ultima scena. È un collegamento nella cartella Esecuzione automatica: spegnendo qui, sparisce.");
    }

    /// <summary>Uno schermo tra cui scegliere, con nome e misura.</summary>
    void ScreenRow(Display display, bool here, string chosen, Action choose)
    {
        var row = Row(52, 6);
        int id = Ui.Id("schermo", display.Id);
        _ui.Tell(id, Role.Radio, display.Name, row, here, value: display.About);
        _ui.See("schermo " + display.Name, row);
        if (_ui.Click(id, row)) _ui.Do(choose);
        _painter.Fill(row, here ? Ink.Selected : _ui.Surface(id, row), 7 * S);
        if (here) _painter.Fill(new(row.X, row.Y + 10 * S, 3 * S, row.H - 20 * S), Ink.Accent, S); else _ui.Outline(row, 7);
        _ui.Glyph(new(row.X + 14 * S, row.Y, 20 * S, row.H), Icon.Screen, here ? Ink.OnSelected : Ink.Dim, 18);
        _ui.Letter(new(row.X + 46 * S, row.Y + 6 * S, row.W - 56 * S, 20 * S), display.Name, here ? Ink.OnSelected : Ink.Text, Ui.Body, 0, true);
        _ui.Letter(new(row.X + 46 * S, row.Y + 27 * S, row.W - 56 * S, 18 * S), here ? $"{display.About}  ·  {chosen}" : display.About, here ? Ink.OnSelected : Ink.Dim, Ui.Note);
    }

    void ObsPage()
    {
        var settings = _app.Settings;
        bool open = _app.Find(OutputKind.Obs) != null;
        int w = settings.Obs.Width > 0 ? settings.Obs.Width : 1920, h = settings.Obs.Height > 0 ? settings.Obs.Height : 1080;
        Note("Una finestra pulita, senza comandi, che OBS può catturare con la trasparenza.");
        if (_ui.Toggle(Row(34, 4), "Uscita per OBS attiva", open)) _ui.Do(() => _app.SetVisible(OutputKind.Obs, !open));
        Head("Formato");
        (string Name, int W, int H)[] sizes = [("16:9", 1920, 1080), ("9:16", 1080, 1920), ("1:1", 1080, 1080), ("4K", 3840, 2160)];
        int size = _ui.Segments(Row(34), [.. sizes.Select(s => s.Name)], Array.FindIndex(sizes, s => s.W == w && s.H == h));
        if (size >= 0) _ui.Do(() => _app.SetObs(sizes[size].W, sizes[size].H, settings.ObsBackground));
        Note($"{w}×{h}" + ((w, h) == (1080, 1920) ? ", per TikTok, Reel e Shorts." : "."));
        var custom = Split(Row(34), 3);
        int idW = Ui.Id("w"), idH = Ui.Id("h");
        // Ciò che si sta scrivendo resta finché non si applica: le caselle tornano alla misura in uso solo quando questa cambia, o quando si rientra qui.
        if (_obsFor != (w, h)) (_obsFor, _obsW, _obsH) = ((w, h), w.ToString(), h.ToString());
        bool enter = _ui.Input(idW, custom[0], ref _obsW, "Larghezza") | _ui.Input(idH, custom[1], ref _obsH, "Altezza");
        if (_ui.Button(custom[2], "Applica") || enter) { var (a, b) = (_obsW, _obsH); _ui.Do(() => { if (int.TryParse(a, out int nw) && int.TryParse(b, out int nh) && nw is >= 160 and <= 7680 && nh is >= 160 and <= 7680) _app.SetObs(nw, nh, settings.ObsBackground); else _app.Notify("Misura non valida: scrivi due numeri da 160 a 7680 pixel"); }); }
        if (_ui.Toggle(Row(34, 4), "Includi lo sfondo", settings.ObsBackground, "Spento: solo testo e copertina, su fondo trasparente")) _ui.Do(() => _app.SetObs(w, h, !settings.ObsBackground));

        Head("Formati salvati");
        var save = Row(34);
        float wide = _ui.Wide("Salva formato") + 28 * S;
        _ui.Input(Ui.Id("scena"), save with { W = save.W - wide - Near * S }, ref _sceneName, "Nome, per esempio Shorts");
        if (_ui.Button(new(save.Right - wide, save.Y, wide, save.H), "Salva formato", enabled: _sceneName.Trim().Length > 0))
            _ui.Do(() => { settings.ObsScenes.RemoveAll(s => s.Name == _sceneName.Trim()); settings.ObsScenes.Add(new() { Name = _sceneName.Trim(), Width = w, Height = h, Background = settings.ObsBackground }); _sceneName = ""; _app.SaveSettings(); });
        foreach (var scene in settings.ObsScenes)
        {
            var row = Row(34, 4);
            if (_ui.Button(row with { W = row.W - 36 * S }, $"{scene.Name}  ·  {scene.Width}×{scene.Height}{(scene.Background ? ", con sfondo" : "")}", align: 0)) _ui.Do(() => _app.SetObs(scene.Width, scene.Height, scene.Background));
            if (_ui.IconButton(new(row.Right - 32 * S, row.Y + S, 32 * S, 32 * S), Icon.Delete, "Elimina il formato " + scene.Name)) _ui.Do(() => { settings.ObsScenes.Remove(scene); _app.SaveSettings(); });
        }
        Head("In OBS");
        Note($"1. Aggiungi la sorgente «Cattura finestra».\n2. Scegli «{OutputWindow.ObsTitle}».\n3. Metodo: Windows 10 (1903 e successivi).\n4. Lascia spento «Cattura cursore».\nIl testo arriva già trasparente: non serve nessun filtro.");
    }
    string _obsW = "", _obsH = "", _sceneName = "";

    // ------------------------------------------------------------ musica, brani, qualità

    void MusicPage()
    {
        var s = _app.Settings;
        if (_ui.Toggle(Row(34, 2), "Segui Spotify", s.Spotify)) _ui.Do(() => _app.SetSpotify(!s.Spotify));
        Note("Titolo, copertina e posizione arrivano da Windows: Strofa non entra nel tuo account e non comanda il lettore.");
        Switch("Cerca i testi su LRCLIB", s.OnlineLyrics, v => { s.OnlineLyrics = v; _app.SearchLyrics(false); });
        Note("Per ogni brano senza testo invia a lrclib.net solo titolo, artista, album e durata. Il risultato resta su questo PC.");
        Switch("Cerca copertine grandi negli archivi aperti", _app.Catalogued, v => _app.SetCatalog(v));
        Note("Spotify dà a Windows una copertina di 300 punti, che a schermo intero è sgranata. Strofa chiede la stessa immagine a MusicBrainz e Cover Art Archive, archivi aperti e senza account, insieme ad anno e generi. "
            + "Invia solo titolo, artista e album, una volta per album. Con entrambe le ricerche spente il programma non usa la rete.");
        Slide("Anticipo del testo, per tutti i brani", s.OffsetMs, -500, 500, 0, v => $"{v:+0;-0;0} ms", v => { s.OffsetMs = (int)MathF.Round(v / 5) * 5; _app.SaveSettings(); }, step: 5);
        Note("Serve se il suono esce in ritardo, per esempio con cuffie o casse Bluetooth. Di solito resta a zero.");
    }

    static readonly string[] LookNames = ["Per artista", "Sempre nuovo", "Sempre uguale"];

    void KeepingPage()
    {
        var s = _app.Settings;
        Switch("Salva da solo le modifiche", s.AutoSave, v => s.AutoSave = v, "Un secondo dopo ogni modifica");
        Note(s.AutoSave ? $"Ogni modifica resta come bozza. «{SaveText}» in più fissa tutto l'aspetto, anche ciò che non hai toccato."
            : $"Le modifiche restano finché Strofa è aperta, poi si perdono, se non premi «{SaveText}». Prima di uscire te lo chiede.");
        Head("Aspetto dei brani");
        Note($"Ora: {LookNames[(int)s.Looks].ToLowerInvariant()}. Si sceglie insieme allo stile di tutti i brani.");
        Link("Brani senza un aspetto fissato", () => { _forAll = true; Go(Section.Look); Show_(Part.Style); });
    }

    /// <summary>Che aspetto prendono i brani che non ne hanno uno fissato.</summary>
    void NewSongs()
    {
        var s = _app.Settings;
        Head("Brani senza un aspetto fissato");
        int looks = _ui.Segments(Row(34, 2), LookNames, (int)s.Looks, "Vale subito, anche per il brano che sta suonando");
        if (looks >= 0) _ui.Do(() => _app.SetLooks((LookChoice)looks));
        Note(s.Looks switch
        {
            LookChoice.Identity => "Ogni artista ha un suo linguaggio visivo: caratteri, composizione e movimenti si riconoscono sempre. Sfondo ed effetti cambiano a ogni ascolto, tra quelli adatti al brano.",
            LookChoice.Fresh => "Ogni volta che un brano comincia riceve stile, sfondo ed effetti nuovi, anche se è lo stesso di prima. Pausa, ripresa e spostamenti non li cambiano.",
            _ => "Ogni brano ritrova sempre lo stesso aspetto, con gli effetti dello stile o quelli scelti per tutti i brani.",
        });
        _ui.Label(Row(22, 4), s.Looks == LookChoice.Identity ? "Come si sceglie il linguaggio di un artista" : "Come si sceglie lo stile", Ink.Dim, Ui.Note);
        int mode = _ui.Segments(Row(34), ["A caso", "Dal brano", "Sempre questo"], (int)s.Mode, "Vale per i brani ascoltati da adesso in poi");
        if (mode >= 0) _ui.Do(() => { s.Mode = (GenerationMode)mode; _app.SaveSettings(); });
        if (s.Mode == GenerationMode.Hybrid)
        {
            var names = StyleLibrary.All.Select(x => x.Name).ToArray();
            _ui.Say("Stile dei brani nuovi", s.Style);
            _ui.Dropdown(Ui.Id("preset iniziale"), Row(34), s.Style, () => names, i => { s.Style = names[i]; _app.SaveSettings(); }, _limits);
        }
        else if (s.Looks == LookChoice.Identity) Note(s.Mode == GenerationMode.Random ? "A caso, ma una volta sola: poi resta quello." : "Da genere, copertina, epoca, ritmo e parole. Le parole si leggono qui sul computer e non escono da qui.");
        else Note(s.Mode == GenerationMode.Random ? "Stile e dettagli scelti a caso, sempre compatibili tra loro." : "Lo stile dipende dal ritmo del testo e, per i file audio, dall'energia del brano.");
    }

    void QualityPage()
    {
        var s = _app.Settings;
        (QualityProfile Profile, string Name)[] profiles = [(QualityProfile.Auto, "Automatico"), (QualityProfile.Low, "Risparmio energetico"), (QualityProfile.Medium, "Bilanciato"), (QualityProfile.High, "Alta qualità"), (QualityProfile.Ultra, "Ultra"), (QualityProfile.Gaming, "Mentre giochi"), (QualityProfile.Custom, "Personalizzato")];
        string name = Array.Find(profiles, p => p.Profile == s.Quality).Name;
        var row = Row(34);
        _ui.Letter(row with { W = row.W * .4f }, "Qualità", Ink.Dim);
        _ui.Say("Qualità", name);
        _ui.Dropdown(Ui.Id("qualita"), new(row.X + row.W * .41f, row.Y, row.W * .59f, row.H), name, () => Array.ConvertAll(profiles, p => p.Name), i => { s.Quality = profiles[i].Profile; _app.SettingsChanged(); }, _limits);
        var q = Quality.Of(s);
        if (s.Quality == QualityProfile.Auto) Note((Quality.Automatic switch { QualityProfile.Ultra => "Scheda video capace: dettaglio massimo.", QualityProfile.Medium => "Il PC va a batteria: consumi ridotti.", _ => "Dettaglio alto, adatto a questa scheda video." }) + " Si alleggerisce da solo se il PC rallenta.");
        Note($"{(q.FrameRate > 60 ? "Fino a " : "")}{q.FrameRate} fotogrammi al secondo, particelle {q.Motes * 100:0}%, effetti sull'immagine {(q.Effects ? "attivi" : "spenti")}." + (s.Quality == QualityProfile.Gaming ? " Il più leggero mentre giochi." : ""));
        if (s.Quality == QualityProfile.Custom)
        {
            Slide("Fotogrammi al secondo", s.FrameRate, 15, 240, 60, v => $"{v:0}", v => { s.FrameRate = (int)MathF.Round(v / 5) * 5; _app.SettingsChanged(); }, step: 5);
            Slide("Particelle", s.CustomMotes, 0, 1, 1, v => $"{v * 100:0}%", v => { s.CustomMotes = v; _app.SettingsChanged(); });
            Switch("Effetti sull'immagine", s.CustomEffects, v => s.CustomEffects = v);
        }
        if (s.Quality != QualityProfile.Auto) Switch("Alleggerisci se il PC rallenta", s.AdaptiveQuality, v => s.AdaptiveQuality = v, "Toglie prima le particelle, poi gli effetti: il testo resta puntuale");

        Head("Movimento e lampi");
        Switch("Movimento ridotto", s.Calm, v => (s.ReducedMotion, s.FullMotion) = (v, !v && Preferences.Still), "Solo dissolvenze, camera ferma, niente distorsioni. Anche i comandi cambiano senza transizioni");
        if (Preferences.Still) Note(s.Calm && !s.ReducedMotion ? "È acceso perché in Windows gli effetti di animazione sono spenti. Qui puoi comunque riaccendere il movimento." : "In Windows gli effetti di animazione sono spenti; Strofa segue la scelta fatta qui.");
        Switch("Protezione dai lampi", s.FlashProtection, v => s.FlashProtection = v, "Accesa: nessun preset può produrre lampi");
        if (!s.FlashProtection) Note("Attenzione: i lampi possono dare fastidio alle persone fotosensibili.", Ink.Warn);
    }

    void KeysPage()
    {
        void Table(string title, params ReadOnlySpan<(string Keys, string What)> rows)
        {
            Head(title);
            foreach (var (keys, what) in rows)
            {
                var row = Row(24, 0);
                _ui.Label(row with { W = 148 * S }, keys, Ink.Text, Ui.Note, 0, true);
                _ui.Label(row with { X = row.X + 152 * S, W = row.W - 152 * S }, what, Ink.Dim, Ui.Note);
            }
        }
        Note("Nessuna è indispensabile: ogni comando ha anche un pulsante. Mentre scrivi in una casella, i tasti non agiscono sul brano.");
        if (_app.TakenKeys.Length > 0) Note($"{_app.TakenKeys}: usata già da un altro programma, qui non funziona. Lo stesso comando è in Overlay.", Ink.Warn);
        Table("Ovunque in Windows", ("Ctrl+Alt+O", "mostra o nasconde l'overlay"), ("Ctrl+Alt+L", "sblocca l'overlay per spostarlo"));
        Table("Nel visualizzatore", ("F11, doppio clic", "schermo intero"), ("Esc", "chiude il menu, poi esce dallo schermo intero"), ("Tab", "mostra i comandi e passa dall'uno all'altro"));
        Table("Nel pannello e nel visualizzatore", ("Spazio", "pausa (file aperti da Strofa)"), ("← →", "indietro o avanti di 5 secondi (file aperti da Strofa)"), ("+ −", "anticipa o ritarda il testo di 50 ms"), ("1–9, 0", "composizione fissa o automatica"), ("D", "diagnostica"));
        Table("Mentre personalizzi", ("Ctrl+Z, Ctrl+Y", "annulla, ripeti"), ("Ctrl+S", "salva l'aspetto per questo brano"), ("Canc", "toglie il punto chiave scelto"));
        Table("Sui comandi", ("Tab, Maiusc+Tab", "comando successivo o precedente"), ("Invio, Spazio", "attiva"), ("Frecce", "cambiano scelte e cursori; con Maiusc a passi più grandi"), ("Maiusc e trascina", "sposta un cursore con più precisione"), ("Doppio clic, Canc", "riportano un cursore al valore di partenza, segnato da una tacca"));
    }

    void AdvancedPage()
    {
        Head("In questo momento");
        double now = Qpc.Now;
        Note(_app.Describe(now, _app.TimeAt(now)), Ink.Text);
        if (_ui.Toggle(Row(34), "Mostra anche nel visualizzatore", _app.Diagnostics)) _ui.Do(_app.ToggleDiagnostics);
        if (Current is { } song)
        {
            var lyrics = song.Lyrics;
            Head("Testo");
            int guessed = lyrics.Lines.Sum(l => l.Words.Count(w => w.Guess));
            Note($"{lyrics.Lines.Length} frasi, {lyrics.Second.Length} di seconda voce.\nParole: {lyrics.Lines.Sum(l => l.Words.Length) - guessed} con tempi indicati, {guessed} con tempi stimati." + (lyrics.Pending.Length > 0 ? $"\n{lyrics.Pending.Length} frasi ancora senza tempo." : "") + (lyrics.IgnoredLines > 0 ? $"\n{lyrics.IgnoredLines} righe non riconosciute." : ""), Ink.Text);
        }
        Head("Suono");
        Note(_app.Audio is { } audio ? $"{audio.Beats} battiti riconosciuti, energia {audio.Loudness * 100:0}%." : "L'analisi dell'audio funziona solo con i file locali. Da Spotify il programma riceve titolo e posizione; del suono conosce solo il volume, lo stesso numero del mixer di Windows.", Ink.Text);
        Head("Schermi collegati");
        foreach (var d in Displays.All) Fact(d.Name, $"{d.Size}, {d.Hertz:0.#} Hz, a {d.Area.Left},{d.Area.Top}{(d.Primary ? ", principale" : "")}");
        Space(4);
        Head("Dati salvati");
        Note(_app.Store.Folder);
    }
}
