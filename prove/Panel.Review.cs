using System.Reflection;
using System.Text.Json;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Studio;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>I difetti trovati dalla revisione della nuova interfaccia, uno per uno.</summary>
sealed unsafe partial class Panel
{
    void Review(string audio)
    {
        string b = Another(audio, "Brano B");
        void Listen(string path) { _app.OpenAudio(path); Step(.5); }
        // Porta la tastiera su un cursore, come farebbe Tab.
        bool Reach(string label)
        {
            _studio.Ui.Leave();
            for (int i = 0; i < 120; i++) { Key(Keys.Tab); if (_studio.Ui.Nodes.Find(n => n.Id == _studio.Ui.At) is { Role: Role.Slider } n && n.Name.StartsWith(label)) return true; }
            return false;
        }
        void Held(int key) { _studio.Input(0x100, key, 1 << 30); Step(); }        // il bit che Windows mette ai tasti tenuti giù
        float Size() => _app.Song!.Show.Base[P.Size];

        Listen(audio); _app.TogglePlay();

        Case("R1 Un preset che non si può scrivere: il pannello lo dice, tiene il nome e non riprova da solo", () =>
        {
            Section("Preset");
            Click("Nome del preset"); Type("Bloccato");
            string blocked = Path.Combine(_folder, "stili", "Bloccato.json.tmp");
            Directory.CreateDirectory(blocked);
            Click("Crea preset"); Step(.1);
            bool told = _app.Notice?.Text.StartsWith("Preset non creato") == true && StyleLibrary.Find("Bloccato") == null;
            Directory.Delete(blocked); Step(.2);
            bool quiet = StyleLibrary.Find("Bloccato") == null;
            Click("Crea preset"); Step(.1);
            return told && quiet && StyleLibrary.Find("Bloccato") is { Custom: true };
        });
        Case("R1 Qualsiasi comando che non riesce a scrivere un file è un avviso, e viene eseguito una volta sola", () =>
        {
            int runs = 0;
            _studio.Ui.Do(() => { runs++; throw new UnauthorizedAccessException("di prova"); });
            _studio.Dirty = true; Step(.1); Step(.1);
            return runs == 1 && _app.Notice?.Text.StartsWith("Non riuscito") == true;
        });

        Case("R2 Una freccia tenuta premuta al cambio di brano non regola quello nuovo; premuta di nuovo sì, con il suo passo indietro", () =>
        {
            Listen(audio); Section("Testo");
            if (!Reach("Dimensione")) return false;
            Key(Keys.Right); Held(Keys.Right); Held(Keys.Right);
            var first = _app.Song!;
            _app.OpenAudio(b);
            for (int i = 0; i < 40 && _app.Song == first; i++) { Held(Keys.Right); Step(.01); }     // finché suona, la freccia è ancora del primo
            float a = first.Show.Base[P.Size];
            for (int i = 0; i < 5; i++) { Held(Keys.Right); Step(.05); }
            // Un altro tasto premuto intanto non libera quello ancora giù.
            Key(0x10); for (int i = 0; i < 3; i++) Held(Keys.Right);
            float before = Size(); bool still = !_app.Song!.CanUndo && _app.Song != first && first.Show.Base[P.Size] == a;
            Key(Keys.Right);
            return still && Size() > before && _app.Song.CanUndo;
        });

        Case("R3 Il preset è del brano di cui si stava scrivendo il nome, anche se intanto ne è cominciato un altro", () =>
        {
            Listen(audio);
            var a = _app.Song!;
            a.Change(() => a.Active.Look.Set(P.Size, 1.37f)); _app.Refresh();
            Section("Preset"); Click("Nome del preset"); Type("Di A");
            _app.OpenAudio(b); Step(.4);
            bool named = Exists($"Crea un preset dall'aspetto di «{a.Show.Title}»");
            Click("Crea preset"); Step(.1);
            var made = StyleLibrary.Find("Di A");
            a.Undo();
            return named && made?.Look.Values.TryGetValue(Params.Of(P.Size).Key, out float size) == true && Math.Abs(size - 1.37f) < .001f;
        });

        Case("R5 «Continua a modificarlo» riprende il brano con i suoi passi indietro", () =>
        {
            Listen(audio); Section("Testo");
            var a = _app.Song!; float from = Size();
            if (!Reach("Dimensione")) return false;
            Key(Keys.Right); float changed = Size();
            _app.OpenAudio(b); Step(.4);
            if (_app.Notice?.Name != "Continua a modificarlo") return false;
            _app.Notice.Do!(); Step(.3);
            var open = _studio.Song;
            bool same = open.Key == a.Key && open.Show.Base[P.Size] == changed && open.CanUndo;
            open.Undo(); Step();
            bool back = Math.Abs(open.Show.Base[P.Size] - from) < .0001f;
            _studio.CloseSong(); Step();
            return changed != from && same && back;
        });

        Case("R6 Freccia, Annulla, freccia: la seconda è una modifica nuova, che si annulla da sola", () =>
        {
            Listen(audio); Section("Testo");
            float from = Size();
            if (!Reach("Dimensione")) return false;
            Key(Keys.Right);
            _studio.Ui.Control = true;
            typeof(StudioWindow).GetMethod("Undo", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_studio, null); Step();
            bool undone = Math.Abs(Size() - from) < .0001f && _app.Song!.CanRedo;
            Key(Keys.Right); Key(Keys.Right);
            bool fresh = !_app.Song!.CanRedo && _app.Song.CanUndo && Size() > from;
            _app.Song.Undo(); Step();
            return undone && fresh && Math.Abs(Size() - from) < .0001f;
        });

        Case("R9 In un elenco aperto il lettore dello schermo segue la voce evidenziata, non quella scelta", () =>
        {
            Section("Testo"); _studio.Ui.Leave();
            for (int i = 0; i < 80 && _studio.Ui.Nodes.Find(n => n.Id == _studio.Ui.At) is not { Role: Role.Combo, Name: "Maiuscole" }; i++) Key(Keys.Tab);
            Key(Keys.Enter); Key(Keys.Down); Key(Keys.Down);
            var access = Field(_studio, "_access").GetValue(_studio)!;
            int told = (int)typeof(Access).GetMethod("Focused", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(access, null)!;
            var nodes = _studio.Ui.Nodes; var here = told > 0 ? nodes[told - 1] : default; var chosen = nodes.Find(n => n.Role == Role.Item && n.On);
            Key(Keys.Esc);
            return here.Role == Role.Item && here.Here && here.Name != chosen.Name && chosen.Name != null;
        });

        Case("R10 Impostazioni che non si possono scrivere: la striscia resta finché non ci si riesce", () =>
        {
            string blocked = Path.Combine(_folder, "impostazioni.json.tmp");
            if (File.Exists(blocked)) File.Delete(blocked);
            Directory.CreateDirectory(blocked);
            Section("Brani"); _app.SaveSettings(); Step(.1);
            bool shown = _app.SettingsProblem != null && Exists("Riprova");
            Step(5.5);
            bool stays = Exists("Riprova");
            Click("Riprova"); Step(); bool still = _app.SettingsProblem != null;
            Directory.Delete(blocked);
            Click("Riprova"); Step();
            return shown && stays && still && _app.SettingsProblem == null && !Exists("Riprova");
        });

        // Schermi finti, lontani da quelli veri.
        static Rect At(int x, int y, int w, int h) => new() { Left = x, Top = y, Right = x + w, Bottom = y + h };
        static Display Screen(string id, string name, Rect area, bool first = false) => new(id, name, area, area with { Bottom = area.Bottom - 48 }, first, 60);
        Display desk = Screen("a", "Scrivania", At(-14000, 0, 1920, 1080), true), wall = Screen("b", "Parete", At(-12080, 0, 2560, 1440));
        void Screens(params Display[] now) { Displays.Pretend = () => [.. now]; Displays.Forget(); SendMessageW(_studio.Handle, 0x7E, 0, 0); Step(.05); }
        void Win32_Changed() => SendMessageW(_studio.Handle, 0x7E, 0, 0);
        OutputWindow? Window() => _app.Find(OutputKind.Visualizer);
        try
        {
            Win32.SetWindowPos(_studio.Handle, 0, desk.Area.Left + 200, 100, 1300, 800, 0x14); Win32.ShowWindow(_studio.Handle, 4);
            Screens(desk, wall);
            Case("R4 Lo schermo si scollega con l'elenco aperto: l'elenco si chiude, e sceglierlo comunque non manda la finestra nel vuoto", () =>
            {
                Section("Stile"); _app.StartVisualizer(desk); Step(.1);
                Click("Scegli lo schermo"); bool open = _studio.Ui.PopupOpen;
                Screens(desk);
                bool closed = !_studio.Ui.PopupOpen;
                // Lo stesso, ma scegliendolo prima che il programma abbia avuto un giro per accorgersene.
                Screens(desk, wall);
                Displays.Pretend = () => [desk]; Win32_Changed();
                _app.StartVisualizer(wall);
                closed &= Displays.Of(Window()!.Now).Id == "a" && _app.Settings.Screen == "a";
                Step(.05);
                _app.StartVisualizer(wall); Step(.05);
                bool told = _app.Notice?.Text.Contains("non è più collegato") == true, seen = Displays.Of(Window()!.Now).Id == "a" && Displays.Shared(Window()!.Now, desk.Area) > 0;
                _app.PreferScreen(wall); _app.MoveOverlay(wall); Step();
                bool kept = _app.Settings.Screen == "a" && _app.Find(OutputKind.Overlay) == null;
                Screens(desk, wall);
                return open && closed && told && seen && kept;
            });
            Case("R12 Gli schermi cambiano mentre si cerca un font: l'elenco si chiude e la tastiera torna ai comandi", () =>
            {
                Section("Testo"); Click("carattere text"); Step(.1);
                bool open = _studio.Ui.PopupOpen && _studio.Ui.Focus != 0;
                Screens(desk); Screens(desk, wall);
                bool playing = _app.Player.Playing;
                Key(Keys.Space); Step(.05);
                bool heard = _app.Player.Playing != playing;
                if (heard) _app.TogglePlay();
                return open && !_studio.Ui.PopupOpen && _studio.Ui.Focus == 0 && heard;
            });
            Case("R13 Due cambi di vista nello stesso istante: a svanire è quella che si vedeva, con la sua anteprima", () =>
            {
                Section("Stile"); _moving = true; Step(.4);
                var paint = typeof(StudioWindow).GetMethod("Repaint", BindingFlags.NonPublic | BindingFlags.Instance)!;
                object? Now(string name) => Field(_studio, name).GetValue(_studio);
                var shown = Now("_panel"); var scene = Now("_preview"); var hole = _studio.Hole;
                _studio.Go(Studio.Section.Editor); paint.Invoke(_studio, null);
                _studio.Go(Studio.Section.Library); paint.Invoke(_studio, null);
                var left = ((Box Hole, bool Ground)?)Now("_leftScene");
                bool kept = Now("_past") == shown && Now("_left") == scene && scene != null && left?.Hole == hole;
                Step(.4); bool over = Now("_past") == null && Now("_left") == null;
                _moving = false; Step();
                return kept && over;
            });
            Case("R7 Il visualizzatore ridotto a icona si sposta sullo schermo scelto, in finestra e a schermo intero", () =>
            {
                bool Trip(bool full)
                {
                    _app.SetVisible(OutputKind.Visualizer, false);
                    _app.Settings.Visualizer.Full = full;
                    _app.StartVisualizer(wall); Step(.05);
                    var window = Window()!;
                    if (window.Fullscreen != full || Displays.Of(window.Now).Id != "b") return false;
                    Win32.ShowWindow(window.Handle, 6); Step(.05);
                    bool there = window.Hidden && _app.VisualizerScreen.Id == "b";
                    _app.StartVisualizer(desk); Step(.1);
                    return there && !window.Hidden && Displays.Of(window.Now).Id == "a" && window.Fullscreen == full && Displays.Shared(window.Now, wall.Area) == 0;
                }
                bool windowed = Trip(false), filled = Trip(true);
                return windowed && filled;
            });
            Case("R11 Il mouse esce passando sopra i comandi: spariscono lo stesso, e tornano quando rientra", () =>
            {
                var window = Window()!; var controls = window.Controls!;
                void Tell(uint message, float x = 0, float y = 0) => SendMessageW(window.Handle, message, 0, (nint)((int)y << 16 | (int)x & 0xFFFF));
                Tell(0x200, 900, 500); Tell(0x200, 905, 500); Step();
                var place = controls.Ui.Nodes.Find(n => n.Name == "Torna al pannello").Box;
                Tell(0x200, place.X + place.W / 2 + controls.Region.X, place.Y + place.H / 2 + controls.Region.Y); Step();
                bool over = controls.Alpha == 1;
                Tell(0x2A3); Step(3.1);
                bool gone = controls.Alpha == 0;
                Tell(0x200, 700, 400); Step();
                return over && gone && controls.Alpha == 1;
            });
            _app.SetVisible(OutputKind.Visualizer, false);
            Win32.ShowWindow(_studio.Handle, 0);
        }
        finally { Displays.Pretend = null; Displays.Forget(); }
    }
}
