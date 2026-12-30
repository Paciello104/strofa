using System.Globalization;
using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// L'overlay leggero. 1-4: i fotogrammi che non si disegnano devono essere uguali a quelli che si sarebbero disegnati, con ogni stile e ogni composizione;
/// 5: la finestra vera si ferma, riparte, si nasconde e torna quando deve.
/// </summary>
static unsafe class Light
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    static readonly Quality Full = new(60, 1, true, 4);

    public static int Run(string audio, string lyrics, int part) => part switch { 5 => Window(audio), 6 => Step(audio), _ => Same(lyrics, part) };

    // ------------------------------------------------------------ a passo con lo schermo

    /// <summary>
    /// Lo schermo si aggiorna quando vuole lui. Qui lo si finge in ritardo, a metà e in anticipo rispetto a noi, e si guarda in quale punto tra un aggiornamento e l'altro
    /// arrivano i fotogrammi: devono stare lontani dal confine, sempre, anche dopo che il programma è rimasto bloccato.
    /// </summary>
    static int Step(string audio)
    {
        var checks = new Checks();
        Rect area = new() { Right = 1920, Bottom = 1080 }, other = new() { Left = 1920, Right = 3840, Bottom = 1080 };
        try
        {
            Pulse.Pretend = a => a.Left == 0 ? 1000.003 : a.Left == 1920 ? 1000.011 : double.NaN;
            double Part(double at, double beat, double hertz) { double p = (at - beat) * hertz; return p - Math.Floor(p); }
            foreach (double hertz in new[] { 59.94, 60, 144, 164.999 })
            {
                var pulse = new Pulse(); pulse.Near(1000, area, hertz, 1000); Thread.Sleep(30);
                double off = 0, moved = 0; var random = new Random(5);
                for (int i = 0; i < 2000; i++) { double wanted = 1000 + random.NextDouble() * 50, got = pulse.Near(wanted, area, hertz, 1001); off = Math.Max(off, Math.Abs(Part(got, 1000.003, hertz) - .5)); moved = Math.Max(moved, Math.Abs(got - wanted) * hertz); }
                checks.That(off < .001 && moved <= .5001, $"A {hertz} Hz ogni istante finisce a metà tra due aggiornamenti, spostato al massimo di mezzo giro");
            }
            var lone = new Pulse(); Rect odd = new() { Left = 77, Right = 500, Bottom = 500 };
            lone.Near(5, odd, 60, 0); Thread.Sleep(30);
            checks.That(lone.Near(5.0123, odd, 60, 1) == 5.0123, "Se Windows non dice quando si aggiorna lo schermo, il ritmo resta quello di prima");
            var moving = new Pulse(); moving.Near(1000, area, 60, 1000); Thread.Sleep(30); moving.Near(1000, other, 60, 1001); Thread.Sleep(30);
            checks.That(Math.Abs(Part(moving.Near(1002, other, 60, 1002), 1000.011, 60) - .5) < .001, "Spostandosi su un altro schermo segue quello nuovo");
        }
        finally { Pulse.Pretend = null; }

        var folder = Path.Combine(Path.GetTempPath(), $"strofa-prove-passo{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            var store = new Store(folder);
            store.Save(new Settings { Spotify = false, OnlineLyrics = false, Quality = QualityProfile.Ultra, Studio = new() { Visible = false }, Wallpaper = new() { Where = WallOn.Second, FrameRate = 60 } });
            using var shell = new Walls.Shell(true);
            Display[] screens = [Walls.Fake("principale", 0, 0, 2560, 1440, true, 164), Walls.Fake("secondo", 2560, 0, 1920, 1080, false, 60)];
            Displays.Pretend = () => [.. screens]; Displays.Forget();
            Surroundings.PretendWindows = () => []; (Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (false, 0, false);
            using var app = new App(store, [], null, "Strofa · passo " + Environment.ProcessId);
            app.Player.Silent = true;
            app.Start(app.OpenAudio(audio), false, true);
            foreach (double phase in new[] { .0, .33, .66 })
            {
                double beat = Math.Floor(Qpc.Now) + phase / 60;
                Pulse.Pretend = _ => beat;
                app.Wallpaper.Set(true);
                var parts = new List<double>(); int stalled = 0;
                double start = Qpc.Now, end = start + 4.5;
                while (Qpc.Now < end)
                {
                    Win32.Message message; while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                    int before = app.Wallpaper.Frames;
                    double wait = Math.Min(app.Tick(), end - Qpc.Now), at = Qpc.Now, p = (at - beat) * 60;
                    if (app.Wallpaper.Frames > before && at > start + 1.5) parts.Add(p - Math.Floor(p));
                    if (at > start + 2.5 && stalled == 0 || at > start + 3.3 && stalled == 1) { stalled++; Thread.Sleep(80); wait = 0; }
                    if (wait > 0) Rest(Math.Min(wait, .05));
                }
                app.Wallpaper.Set(false);
                parts.Sort();
                double low = parts[parts.Count / 20], high = parts[parts.Count * 19 / 20];
                checks.That(low > .3 && high < .85 && parts.Count > 150, $"Schermo partito {phase * 16.7:0} ms dopo: le consegne cadono tra {low:0.00} e {high:0.00} del giro, anche dopo due blocchi di 80 ms ({parts.Count} fotogrammi)");
            }
            // L'overlay, sullo schermo veloce: la stessa regola, e nessun risveglio che non serva a calcolare un fotogramma.
            foreach (double phase in new[] { .1, .6 })
            {
                double beat = Math.Floor(Qpc.Now) + phase / 164;
                Pulse.Pretend = _ => beat;
                app.Player.Seek(14); app.SetVisible(OutputKind.Overlay, true);
                var parts = new List<double>(); int looked = 0, turns = 0;
                double start = Qpc.Now, end = start + 4;
                while (Qpc.Now < end)
                {
                    Win32.Message message; while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                    int before = app.Overlay.Drawn; bool counted = Qpc.Now > start + 1;
                    if (counted && looked == 0) (looked, turns) = (app.Overlay.Looked, app.Turns);
                    double wait = Math.Min(app.Tick(), end - Qpc.Now), p = (Qpc.Now - beat) * 164;
                    if (app.Overlay.Drawn > before && counted) parts.Add(p - Math.Floor(p));
                    if (wait > 0) Rest(Math.Min(wait, .5));
                }
                (looked, turns) = (app.Overlay.Looked - looked, app.Turns - turns);
                app.SetVisible(OutputKind.Overlay, false);
                parts.Sort();
                double low = parts[parts.Count / 10], high = parts[parts.Count * 9 / 10];
                checks.That(low > .35 && high < .95 && parts.Count > 60 && turns < looked * 1.15 + 5, $"Overlay a 164 Hz: disegna tra {low:0.00} e {high:0.00} del giro ({parts.Count} fotogrammi), {turns} risvegli per {looked} calcoli");
            }
        }
        finally
        {
            (Pulse.Pretend, Displays.Pretend, Surroundings.PretendWindows, Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (null, null, null, null, null, null);
            Displays.Forget();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
        return checks.Result();
    }

    static readonly nint _timer = Win32.CreateWaitableTimerExW(0, 0, 2, 0x1F0003);
    /// <summary>Un'attesa precisa come quella del programma: quella normale di Windows può sbagliare di un fotogramma.</summary>
    static void Rest(double seconds)
    {
        long due = -Math.Max(1, (long)(seconds * 1e7)); nint timer = _timer;
        Win32.SetWaitableTimer(timer, &due, 0, 0, 0, false);
        Win32.MsgWaitForMultipleObjectsEx(1, &timer, 1000, 0x4FF, 4);
    }

    // ------------------------------------------------------------ fotogrammi saltati

    static (string Name, string Look)[] Cases()
    {
        var list = new List<(string, string)> { ("com'era", "") };
        for (int i = 1; i < OverlayStyles.All.Length; i++) list.Add((OverlayStyles.All[i].Name, string.Join(';', OverlayStyles.All[i].Values.Select(v => $"{Params.Of(v.Id).Key}={v.Value.ToString(CultureInfo.InvariantCulture)}"))));
        for (int e = 1; e < Params.Entrances.Length; e++) list.Add(("ingresso " + Params.Entrances[e], $"overEnter={e};overPlate={e % 4}"));
        for (int layout = 1; layout <= 2; layout++) for (int plate = 0; plate < 4; plate++) list.Add(($"contenuto {layout}, fondo {plate}", $"overLayout={layout};overPlate={plate};overAlign={plate};overPlateLine=.4"));
        list.AddRange([("copertina", "overProp=1;prop=5;overPlate=2"), ("disco", "overProp=1;prop=2"), ("barra", "overWave=1;waveWhen=1;suono=1"), ("scia e contorno", "smear=1;outline=1;overEnter=2;overEdge=.5"), ("alone e disturbi", "bloom=.6;aberration=.4;overLayout=1"),
            ("sfumatura", "gradient=1;overMove=1.5"), ("eco e segno", "ghost=1;mark=2"), ("evoluzione", "arc=1;overPlate=1"), ("verticale", "layout=8"), ("sequenza", "layout=9;overPlate=2"), ("elenco", "layout=7;overPlate=3")]);
        return [.. list];
    }

    static int Same(string lyrics, int part)
    {
        var checks = new Checks();
        const int W = 443, H = 244;
        using var gpu = new Gpu();
        using var text = new TextEngine();
        using var kept = gpu.CreateTexture(W, H, Format.Bgra8);
        using var fresh = gpu.CreateTexture(W, H, Format.Bgra8);
        using var cover = gpu.CreateImage(Pictures.Picture(256), 256, 256);
        var words = LyricFile.Load(lyrics);
        var options = new RenderOptions(false, true, true);
        const double Tick = 1 / 82.0, From = 11, To = 26;
        var cases = Cases();
        for (int c = Environment.GetEnvironmentVariable("SOLO") != null ? 0 : part - 1; c < cases.Length; c += Environment.GetEnvironmentVariable("SOLO") != null ? 1 : 4)
        {
            if (Environment.GetEnvironmentVariable("SOLO") is { } only && !cases[c].Name.Contains(only)) continue;
            var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 7 };
            Media.Sound? sound = null;
            foreach (var pair in cases[c].Look.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = pair.Split('=');
                if (p[0] == "suono") sound = new Media.Sound(); else variant.Look.Values[(Params.Find(p[0]) ?? throw new ArgumentException(p[0])).Key] = float.Parse(p[1], CultureInfo.InvariantCulture);
            }
            var show = new Show(new Track("prova", "Quasi mattina", "Strofa", 100), words, variant, null, null, Features.Of(words, null));
            using var lazy = new SceneRenderer(gpu, text);
            using var full = new SceneRenderer(gpu, text);
            int drawn = 0, total = 0, broken = 0, far = 0; float most = 0; double worst = 0, sleep = 0, at = 0;
            for (double time = From; time < To; time += Tick)
            {
                total++;
                sound?.Pretend(time);
                var frame = new FrameInput(show, time, cover, null, .3f, Full, Sound: sound);
                bool changed = lazy.Compose(frame, W, H, options);
                // Chi dorme si fida della previsione: se prima del risveglio l'immagine cambia, la previsione era sbagliata.
                if (changed && time < sleep - Tick * 1.01) broken++;
                if (changed) { lazy.Paint(frame, kept.Target, options); drawn++; sleep = 0; }
                else if (time >= sleep) sleep = time + lazy.Stillness(frame, W, H, options, Tick, .25);
                // La differenza si guarda dove conta: nei fotogrammi saltati, e solo ogni tanto perché rileggere i pixel costa molto più che disegnarli.
                if (changed || total % 3 != 0) continue;
                full.Compose(frame, W, H, options); full.Paint(frame, fresh.Target, options);
                var (big, mean, many) = Apart(gpu.Read(kept), gpu.Read(fresh));
                if (big > most) (most, at) = (big, time);
                worst = Math.Max(worst, mean); far = Math.Max(far, many);
            }
            checks.That(far <= 30 && worst < .25 && broken == 0, $"{cases[c].Name}: {drawn} disegnati su {total}; nei saltati la differenza massima è {most:0} su 255 (a {at:0.00} s), la media {worst:0.000}, i pixel oltre 30 {far}{(broken > 0 ? $", {broken} risvegli in ritardo" : "")}");
        }
        return checks.Result();
    }

    /// <summary>La differenza più grande, quella media, e quanti pixel superano ciò che uno spostamento di un decimo di pixel può dare sul bordo di una lettera.</summary>
    static (int Most, double Mean, int Far) Apart(byte[] a, byte[] b)
    {
        int most = 0, far = 0; long sum = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            int worst = 0;
            for (int k = 0; k < 4; k++) { int d = Math.Abs(a[i + k] - b[i + k]); worst = Math.Max(worst, d); sum += d; }
            most = Math.Max(most, worst); if (worst > 30) far++;
        }
        return (most, (double)sum / a.Length, far);
    }

    // ------------------------------------------------------------ la finestra vera

    static int Window(string audio)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), $"strofa-prove-leggero{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            var store = new Store(folder);
            // Lontano da ogni schermo: chi sta usando il computer non vede nulla.
            store.Save(new Settings { Spotify = false, OnlineLyrics = false, Mode = GenerationMode.Hybrid, Quality = QualityProfile.Ultra, Studio = new() { Visible = false }, Overlay = new() { X = Walls.Shell.Away + 600, Y = Walls.Shell.Away + 500, Width = 443, Height = 244 } });
            using var shell = new Walls.Shell(true);
            Display[] screens = [Walls.Fake("principale", 0, 0, 2560, 1440, true, 164), Walls.Fake("secondo", 2560, 0, 1920, 1080, false, 60)];
            Displays.Pretend = () => [.. screens]; Displays.Forget();
            using var app = new App(store, [], null, "Strofa · leggero " + Environment.ProcessId);
            app.Player.Silent = true;
            var song = app.OpenAudio(audio);
            app.Start(song, false, true);
            // Come con Spotify: nessuna traccia, nessun battito.
            typeof(App).GetField("_audio", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(app, null);
            (int Drawn, int Looked, int Turns, double Longest) Go(double seconds)
            {
                var (drawn, looked, turns) = (app.Overlay.Drawn, app.Overlay.Looked, app.Turns);
                double end = Qpc.Now + seconds, longest = 0;
                while (Qpc.Now < end)
                {
                    Win32.Message message; while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                    double wait = Math.Min(app.Tick(), end - Qpc.Now); longest = Math.Max(longest, wait);
                    if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(Math.Min(wait, .05)));
                }
                return (app.Overlay.Drawn - drawn, app.Overlay.Looked - looked, app.Turns - turns, longest);
            }
            bool Shown() => app.Find(OutputKind.Overlay) is { } w && IsWindowVisible(w.Handle);
            app.Player.Seek(14); Go(.3);
            app.SetVisible(OutputKind.Overlay, true);
            checks.That(!Shown(), "Appena acceso la finestra aspetta di avere qualcosa da mostrare");
            Go(.3); checks.That(Shown(), "Compare con le prime parole");
            app.Player.Seek(38); Go(.3);
            var sung = Go(3);
            checks.That(sung.Drawn / 3.0 is > 10 and < 90, $"Nel tratto più cantato si disegna {sung.Drawn / 3.0:0} volte al secondo, non 164");
            app.Player.SetPlaying(false); app.Player.Seek(14); Go(1);
            var still = Go(2);
            checks.That(still.Drawn == 0 && still.Looked <= 6 && Shown(), $"In pausa il testo resta e non si disegna più nulla ({still.Drawn} disegni, {still.Looked} controlli in 2 s)");
            int before = app.Overlay.Drawn; app.Player.Seek(50); Go(.15);
            checks.That(app.Overlay.Drawn > before, "Un salto durante la pausa si vede subito");
            before = app.Overlay.Drawn; app.Player.SetPlaying(true); Go(.25);
            checks.That(app.Overlay.Drawn > before + 2, "Alla ripresa riparte subito");
            before = app.Overlay.Drawn; double t0 = Qpc.Now; app.Player.Seek(14); while (app.Overlay.Drawn == before && Qpc.Now - t0 < 1) Go(.004);
            checks.That(Qpc.Now - t0 < .06, $"Dopo un salto all'indietro il primo disegno arriva in {(Qpc.Now - t0) * 1000:0} ms");

            // I tre ritmi.
            foreach (var (pace, low, high) in new[] { (OverlayPace.Light, 5, 31), (OverlayPace.Auto, 10, 100), (OverlayPace.Full, 20, 166) })
            {
                app.Settings.OverlayPace = pace; app.Player.Seek(38); Go(.2);
                var paced = Go(2);
                checks.That(paced.Looked / 2.0 <= high + 1 && paced.Drawn / 2.0 >= low, $"{pace}: {paced.Drawn / 2.0:0} disegni e {paced.Looked / 2.0:0} controlli al secondo, al massimo {high}");
            }
            app.Settings.OverlayPace = OverlayPace.Auto;

            // In pausa svanisce, se così si è scelto.
            app.Song!.Change(() => app.Song.Active.Look.Set(P.OverRest, 1)); app.Refresh(); app.Player.Seek(14); Go(.4);
            checks.That(Shown(), "Con «Il testo svanisce» durante la musica si vede come sempre");
            app.Player.SetPlaying(false); Go(1.2);
            var faded = app.Find(OutputKind.Overlay)!;
            checks.That(faded.Renderer.Blank, "In pausa svanisce");
            Go(2.2); checks.That(!Shown(), "E poco dopo la finestra lascia lo schermo: Windows non deve più comporla");
            app.Player.SetPlaying(true); Go(.5); checks.That(Shown() && !faded.Renderer.Blank, "Alla ripresa torna da sola");
            app.Song.Change(() => app.Song.Active.Look.Clear(P.OverRest)); app.Refresh();

            // Nelle pause lunghe del testo la finestra se ne va, e torna in tempo per la frase seguente.
            var lines = app.Song.Lyrics.Lines;
            double quiet = lines[^1].End + 3;
            app.Player.Seek(Math.Min(quiet, app.Song.Track.Duration - 4.4)); Go(3.6);
            checks.That(!Shown() || !faded.Renderer.Blank, $"Finito il testo la finestra lascia lo schermo (a {app.TimeAt(Qpc.Now):0.0} s su {app.Song.Track.Duration:0}, ultima frase finita a {lines[^1].End:0.0})");
            app.Player.Seek(lines[0].Start - 6.5); bool gone = false; double came = double.NaN;
            for (int i = 0; i < 900 && double.IsNaN(came); i++) { Go(.01); gone |= !Shown(); if (Shown() && gone) came = lines[0].Start - app.TimeAt(Qpc.Now); }
            checks.That(double.IsNaN(came) && !gone || came > .05, gone ? $"Torna {came * 1000:0} ms prima dell'attacco" : "Con una frase in arrivo non se ne va");

            // Sbloccato: sempre visibile, anche senza testo.
            app.Player.SetPlaying(false); app.Player.Seek(Math.Min(quiet, app.Song.Track.Duration - 8)); app.ToggleLock(); Go(.4);
            checks.That(Shown() && app.Find(OutputKind.Overlay)!.Unlocked, "Mentre lo si sposta la finestra c'è sempre, anche senza parole");
            var edit = Go(1); checks.That(edit.Drawn <= 2, $"E ferma non consuma ({edit.Drawn} disegni in un secondo)");
            app.ToggleLock();

            // Cambiare misura: la prima immagine dopo è già intera e della misura giusta.
            app.Player.Seek(14); app.Player.SetPlaying(true); Go(.4);
            var window = app.Find(OutputKind.Overlay)!;
            Win32.SetWindowPos(window.Handle, 0, 0, 0, 900, 200, 0x16); Go(.3);
            checks.That(window.Width == 900 && window.Height == 200 && Shown(), $"Ridimensionato a {window.Width}x{window.Height}");

            // La copertina sta nella memoria della scheda solo se qualcuno la mostra.
            checks.That(!app.ShowsArt, "Con il solo overlay senza copertina nessuno chiede copertina o foto alla scheda video");
            app.Song.Change(() => app.Song.Active.Look.Set(P.OverProp, 1)); app.Refresh(); Go(.2);
            checks.That(app.ShowsArt, "Con la copertina nell'overlay sì");
            app.SetVisible(OutputKind.Overlay, false); Go(.1);
            checks.That(app.Find(OutputKind.Overlay) == null && app.Tick() > .2, "Spento non resta nulla da fare");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        return checks.Result();
    }
}
