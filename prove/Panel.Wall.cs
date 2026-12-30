using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Studio;

namespace Strofa.Prove;

/// <summary>Le tre modalità del pannello iniziale e la pagina del wallpaper, su un desktop finto fuori dagli schermi.</summary>
sealed unsafe partial class Panel
{
    void Wall(string audio)
    {
        using var shell = new Walls.Shell();
        List<Display> screens = [Walls.Fake("uno", 0, 0, 1280, 720, true), Walls.Fake("due", 1280, 0, 800, 600)];
        (Displays.Pretend, Surroundings.PretendWindows, Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (() => screens, () => [], false, 0, false);
        Displays.Forget();
        Autostart.Folder = Path.Combine(_folder, "avvio");
        Directory.CreateDirectory(Autostart.Folder);
        var (wall, s) = (_app.Wallpaper, _app.Settings.Wallpaper);
        void Wait(Func<bool> reached) { for (int i = 0; i < 40 && !reached(); i++) Step(.05); }
        string? State(string name) => _studio.Ui.Nodes.Find(n => n.Name == name && n.Role == Role.Check).Value;
        try
        {
            Step(.3);
            _checks.That(new[] { "Visualizzatore", "Wallpaper", "Overlay" }.All(n => State(n) == "Disattivato"), "Pannello iniziale: tre modalità, tutte disattivate");
            Shot("w01-inizio-spento");
            Click("Wallpaper"); Wait(() => wall.State == WallState.On); Step(.3);
            _checks.That(wall.State == WallState.On && State("Wallpaper") == "Attivo" && State("Visualizzatore") == "Disattivato" && State("Overlay") == "Disattivato", "Un clic accende il wallpaper, e solo quello");
            Shot("w02-inizio-attivo");
            wall.Hold(true); Step(.1);
            _checks.That(State("Wallpaper") == "Sospeso", "Sospeso dall'area di notifica: si vede anche qui");
            Shot("w03-inizio-sospeso"); wall.Hold(false);
            Click("Overlay"); Step(.2);
            _checks.That(_app.Find(OutputKind.Overlay) != null && wall.On, "L'overlay si accende senza toccare il wallpaper");
            Click("Overlay"); Click("Wallpaper"); Step(.2);
            _checks.That(!wall.On && _app.Find(OutputKind.Overlay) == null && State("Wallpaper") == "Disattivato", "Un altro clic li spegne");

            // Finestre basse e strette: ci deve stare tutto.
            foreach (var (w, h, scale) in new[] { (1600, 960, 1f), (900, 560, 1f), (1366, 720, 1f), (1600, 960, 1.5f) })
            {
                Fit(w, h, scale); Step(.1);
                var inside = Client();
                var missing = new[] { "Visualizzatore", "Wallpaper", "Overlay", "Personalizza aspetto", "Libreria", "Apri file audio", "Impostazioni" }.Where(n => !_studio.Ui.Nodes.Exists(x => x.Name == n && x.Box.Bottom <= inside.Height && x.Box.Right <= inside.Width)).ToArray();
                _checks.That(missing.Length == 0, $"Pannello iniziale a {inside.Width}×{inside.Height}, ingrandimento {scale * 100:0}%: si vede tutto{(missing.Length > 0 ? ", tranne " + string.Join(", ", missing) : "")}");
            }
            Fit(W, H); Step();

            Section("Wallpaper");
            _checks.That(Has("Wallpaper attivo") && !Exists("Velocità degli effetti"), "Pagina Wallpaper: le regolazioni avanzate non si vedono finché non si chiedono");
            Wheel(200); Shot("w04-pagina");
            Click("Wallpaper attivo"); Wait(() => wall.State == WallState.On);
            _checks.That(wall.On && _app.Store.LoadSettings().Wallpaper.On, "Acceso dalla pagina, e ricordato");
            Click("Sospendi"); _checks.That(wall.Paused && Has("Riprendi"), "Sospendi"); Click("Riprendi"); _checks.That(!wall.Paused, "Riprendi");
            foreach (var (name, value) in new (string, Func<bool>)[] { ("Copertina", () => s.Cover), ("Testo sincronizzato", () => s.Words), ("Titolo e artista", () => s.Title) })
            {
                bool before = value(); Click(name); bool off = value(); Click(name);
                _checks.That(before && !off && value(), name + ": si toglie e si rimette");
            }
            Click("Sinistra"); _checks.That(s.Free == WallFree.Left, "Spazio per le icone a sinistra");
            Slide("Quanto spazio", 1); _checks.That(s.FreeSize > .45f, $"Quanto spazio: fino a {s.FreeSize * 100:0}%");
            Click("Nessuno"); _checks.That(s.Free == WallFree.None && !Has("Quanto spazio"), "Nessuno: la misura sparisce");
            foreach (var (name, value) in new (string, Func<float>)[] { ("Luminosità dello sfondo", () => s.Light), ("Attenua tutto", () => s.Dim), ("Intensità degli effetti", () => s.Force) })
            {
                float before = value(); Slide(name, .95f);
                _checks.That(value() > before + .2f, $"{name}: da {before:0.00} a {value():0.00}");
            }
            Click("60, qualità"); Step(.6);
            _checks.That(s.FrameRate == 60 && wall.Count.Rate > 50, $"Fluidità 60: {wall.Count.Rate:0} fotogrammi al secondo");
            Click("30, bilanciato");

            Click("Altre regolazioni");
            foreach (var (name, value) in new (string, Func<float>)[] { ("Dimensione del testo", () => s.Zoom), ("Sposta in orizzontale", () => s.X), ("Sposta in verticale", () => s.Y), ("Velocità degli effetti", () => s.Speed), ("Passaggio tra due brani", () => s.Fade) })
            {
                float before = value(); Slide(name, .95f);
                _checks.That(value() > before + .1f, $"{name}: da {before:0.00} a {value():0.00}");
            }
            Click("Copertina a destra"); _checks.That(s.Place == WallPlace.CoverRight, "Copertina a destra");
            foreach (var (name, value) in new (string, Func<bool>)[] { ("Risparmio energetico sempre", () => s.Saver), ("Risparmia a batteria", () => s.WhenOnBattery), ("Fermati dove non si vede", () => s.WhenCovered),
                ("Fermati ovunque con un programma a schermo intero", () => s.WhenGaming), ("Rallenta se il PC è inattivo", () => s.WhenIdle), ("Alleggerisci se il PC rallenta", () => s.WhenLoaded) })
            {
                bool before = value(); Click(name); bool turned = value() != before; Click(name);
                _checks.That(turned && value() == before, name);
            }
            Shot("w05-altre");

            // Lo schermo si sceglie dall'elenco.
            Wheel(200);
            void Where(string choice)
            {
                Look("Dove");
                var menu = _studio.Ui.Nodes.Find(n => n.Name == "Schermo del wallpaper");
                Press(new(menu.Box.X + menu.Box.W / 2, menu.Box.Y + menu.Box.H / 2)); FromList(choice); Wait(() => wall.State != WallState.Waiting); Step(.2);
            }
            Where("due"); _checks.That(s is { Where: WallOn.One, Screen: "due" } && wall.About.EndsWith("due"), "Uno schermo preciso: " + wall.About);
            Where("Tutti, una scena sola distesa"); _checks.That(s is { Where: WallOn.All, Wide: true } && wall.Count is { Canvases: 1, Panes: 2 }, "Disteso su tutti");
            Where("Tutti, una scena per ciascuno"); _checks.That(s is { Where: WallOn.All, Wide: false } && wall.Count.Canvases == 2, "Uno per ciascuno");
            Where("Schermo secondario"); _checks.That(s.Where == WallOn.Second && wall.About.EndsWith("due"), "Il secondario");
            Where("due");
            screens = [screens[0]]; Displays.Forget(); _app.SettingsChanged(); wall.ScreensChanged(); Step(.4);
            _checks.That(wall.State == WallState.Waiting && Exists("Uno schermo non collegato") | _studio.Ui.Nodes.Exists(n => n.Value == "Uno schermo non collegato") && Exists("Quando lo ricolleghi il wallpaper torna lì da solo."), "Scollegato quello scelto: la pagina lo dice");
            Wheel(200); Shot("w06-scollegato");
            Where("Schermo principale"); _checks.That(wall.State == WallState.On, "Si può scegliere subito un altro schermo");

            Click("Avvia Strofa con Windows");
            var link = Directory.GetFiles(Autostart.Folder);
            _checks.That(link.Length == 1 && _app.Autostarts, "Avvio con Windows: un collegamento, in una cartella di prova");
            Click("Avvia Strofa con Windows");
            _checks.That(Directory.GetFiles(Autostart.Folder).Length == 0 && !_app.Autostarts, "Spento: il collegamento non c'è più");

            // Nelle altre viste resta il comando in alto.
            Section("Personalizza");
            Click("Disattiva il wallpaper"); _checks.That(!wall.On && Has("Attiva il wallpaper"), "Dalla barra in alto si spegne da ogni vista");
            _app.OpenAudio(audio); Step(1); Shot("w07-barra");
            Click("Attiva il wallpaper"); Wait(() => wall.State == WallState.On); Shot("w08-barra-attivo");
            _checks.That(wall.On, "E si riaccende");
            wall.Set(false);
        }
        finally
        {
            if (wall.On) wall.Set(false);
            (Displays.Pretend, Surroundings.PretendWindows, Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame, Autostart.Folder) = (null, null, null, null, null, null);
            Displays.Forget();
        }
    }
}
