using System.Diagnostics;
using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Il programma vero, avviato a parte con dati suoi e un lettore finto, comandato da fuori: i controlli si trovano per nome, come fa un lettore dello schermo,
/// e si premono con i messaggi di Windows. Il mouse e la tastiera di chi usa il PC non si toccano, e si fotografano soltanto le finestre di Strofa.
/// </summary>
static unsafe class Live
{
    [ComImport, Guid("618736E0-3C3D-11CF-810C-00AA00389B71"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IAccessible
    {
        [return: MarshalAs(UnmanagedType.IDispatch)] object? Parent();
        int Count();
        [return: MarshalAs(UnmanagedType.IDispatch)] object? Child(object child);
        [return: MarshalAs(UnmanagedType.BStr)] string? Name(object child);
        [return: MarshalAs(UnmanagedType.BStr)] string? Value(object child);
        [return: MarshalAs(UnmanagedType.BStr)] string? Description(object child);
        object Role(object child);
        object State(object child);
        [return: MarshalAs(UnmanagedType.BStr)] string? Help(object child);
        int HelpTopic(out string file, object child);
        [return: MarshalAs(UnmanagedType.BStr)] string? Shortcut(object child);
        object Focus();
        object Selection();
        [return: MarshalAs(UnmanagedType.BStr)] string? Action(object child);
        void Select(int how, object child);
        void Location(out int x, out int y, out int w, out int h, object child);
        object Navigate(int way, object from);
        object HitTest(int x, int y);
        void Do(object child);
    }

    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(nint window, int id, in Guid type, [MarshalAs(UnmanagedType.Interface)] out IAccessible? result);
    [DllImport("user32.dll")] static extern bool EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, char* text, int length);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint thing);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint thing);
    [StructLayout(LayoutKind.Sequential)] struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important; }
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, Header* info, uint usage, void** bits, nint section, uint offset);

    public const string PanelTitle = "Strofa", ScreenTitle = "Strofa · visualizzatore", OverlayTitle = "Strofa · overlay";
    [ThreadStatic] static (uint Process, List<nint> Found) s_looking;
    [UnmanagedCallersOnly] static int Look(nint window, nint _) { Win32.GetWindowThreadProcessId(window, out uint process); if (process == s_looking.Process && IsWindowVisible(window)) s_looking.Found.Add(window); return 1; }
    static string Title(nint window) { char* text = stackalloc char[100]; return new(text, 0, GetWindowTextW(window, text, 100)); }

    public sealed record Thing(int Number, string Name, string Value, int Role, int State, Rect Box);

    /// <summary>Una finestra di Strofa vista da fuori.</summary>
    public sealed class Window(nint handle)
    {
        public nint Handle => handle;
        public string Title => Live.Title(handle);
        public Rect Place { get { Rect r; Win32.GetWindowRect(handle, &r); return r; } }

        IAccessible? Root() { const int Client = -4; return AccessibleObjectFromWindow(handle, Client, new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"), out var root) == 0 ? root : null; }

        public List<Thing> Things()
        {
            var list = new List<Thing>();
            if (Root() is not { } root) return list;
            int count = root.Count();
            for (int i = 1; i <= count; i++)
            {
                try
                {
                    root.Location(out int x, out int y, out int w, out int h, i);
                    list.Add(new(i, root.Name(i) ?? "", root.Value(i) ?? "", (int)root.Role(i), (int)root.State(i), new() { Left = x, Top = y, Right = x + w, Bottom = y + h }));
                }
                catch (Exception error) when (error is COMException or ArgumentException) { }          // il pannello si è ridisegnato con meno controlli
            }
            return list;
        }
        public Thing? Find(string name, int role = 0) => Things().Find(t => t.Name == name && (role == 0 || t.Role == role));
        public bool Has(string part) => Things().Exists(t => t.Name.Contains(part, StringComparison.OrdinalIgnoreCase) || t.Value.Contains(part, StringComparison.OrdinalIgnoreCase));
        /// <summary>Il nome del controllo che ha la tastiera, se la finestra è davanti.</summary>
        public Thing? Focused() => Things().Find(t => (t.State & 4) != 0);

        void Post(uint message, nint w, int x, int y) => Win32.PostMessageW(handle, message, w, (nint)(y << 16 | x & 0xFFFF));

        public bool Click(string name, int role = 0, bool twice = false)
        {
            if (Find(name, role) is not { Box.Width: > 0 } thing) return false;
            int* at = stackalloc int[2] { (thing.Box.Left + thing.Box.Right) / 2, (thing.Box.Top + thing.Box.Bottom) / 2 };
            Win32.ScreenToClient(handle, at);
            Click(at[0], at[1], twice);
            return true;
        }
        public void Click(int x, int y, bool twice = false)
        {
            Post(0x200, 0, x, y); Post(0x201, 1, x, y); Post(0x202, 0, x, y);
            if (twice) { Post(0x203, 1, x, y); Post(0x202, 0, x, y); }
            Thread.Sleep(120);
        }
        public void Move(int x, int y) => Post(0x200, 0, x, y);
        /// <param name="x">Come <paramref name="y"/>, in punti dello schermo.</param>
        public void Wheel(int x, int y, int delta) => Post(0x20A, delta << 16, x, y);
        public void Key(int key) { Win32.PostMessageW(handle, 0x100, key, 0); Thread.Sleep(60); }
        /// <summary>Porta la tastiera su un controllo, come fa un lettore dello schermo.</summary>
        public void Reach(Thing thing) => Root()?.Select(1, thing.Number);
        public void Close() => Win32.PostMessageW(handle, 0x10, 0, 0);

        /// <summary>I pixel della finestra, composti da Windows: solo lei, anche se un'altra la copre.</summary>
        public (byte[] Pixels, int W, int H) Picture()
        {
            Rect r; Win32.GetClientRect(handle, &r);
            var (w, h) = (Math.Max(1, r.Width), Math.Max(1, r.Height));
            nint dc = CreateCompatibleDC(0);
            var info = new Header { Size = sizeof(Header), Width = w, Height = -h, Planes = 1, Bits = 32 };
            void* bits;
            nint image = CreateDIBSection(dc, &info, 0, &bits, 0, 0), old = SelectObject(dc, image);
            const uint ClientOnly = 1, FullContent = 2;
            PrintWindow(handle, dc, ClientOnly | FullContent);
            var pixels = new byte[w * h * 4];
            Marshal.Copy((nint)bits, pixels, 0, pixels.Length);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            SelectObject(dc, old); DeleteObject(image); DeleteDC(dc);
            return (pixels, w, h);
        }
        public void Shot(string path) { var (pixels, w, h) = Picture(); Png.Write(path, pixels, w, h); }
    }

    /// <summary>Un avvio del programma, con la sua cartella di dati.</summary>
    /// <summary>Se c'è, il programma si avvia su quel desktop di prova invece che davanti a chi usa il PC.</summary>
    [ThreadStatic] public static string? Desktop;

    public sealed class Run : IDisposable
    {
        public readonly Process Process;
        public readonly double Started = Qpc.Now;
        /// <summary>Un programma avviato altrove, per esempio su un altro desktop.</summary>
        public Run(Process process) => Process = process;
        public Run(string exe, string folder, params string[] args)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            string[] all = [.. new[] { "--dati", folder, "--soltanto", "Prove" }, .. args];
            if (Desktop != null) { Process = Walls.Launch(Desktop, exe, all); return; }
            foreach (var a in all) start.ArgumentList.Add(a);
            Process = Process.Start(start)!;
        }
        public List<Window> Windows() { s_looking = ((uint)Process.Id, []); EnumWindows(&Look, 0); return [.. s_looking.Found.Select(h => new Window(h)).Where(w => w.Title.StartsWith("Strofa"))]; }
        public Window? Find(string title) => Windows().Find(w => w.Title == title);
        public Window? Await(string title, double seconds = 5) { Window? w = null; Until(() => (w = Find(title)) != null, seconds); return w; }
        /// <summary>Chiude come farebbe una persona; con la forza solo se non basta.</summary>
        public bool Quit()
        {
            foreach (var w in Windows().Where(w => w.Title != PanelTitle)) w.Close();
            Thread.Sleep(150);
            Find(PanelTitle)?.Close();
            return Process.WaitForExit(4000);
        }
        public void Dispose() { try { if (!Process.HasExited && !Quit()) { Process.Kill(); Process.WaitForExit(3000); } } catch (InvalidOperationException) { } Process.Dispose(); }
    }

    public static bool Until(Func<bool> done, double seconds)
    {
        for (double until = Qpc.Now + seconds; Qpc.Now < until;) { if (done()) return true; Thread.Sleep(4); }
        return done();
    }

    /// <summary>Punti diversi tra due immagini, lasciando fuori un riquadro.</summary>
    /// <summary>Il riquadro che racchiude i punti diversi.</summary>
    static string Where((byte[] P, int W, int H) a, (byte[] P, int W, int H) b)
    {
        int l = int.MaxValue, t = int.MaxValue, r = -1, d = -1;
        for (int i = 0; i < Math.Min(a.P.Length, b.P.Length); i += 4)
            if (Math.Abs(a.P[i] - b.P[i]) + Math.Abs(a.P[i + 1] - b.P[i + 1]) + Math.Abs(a.P[i + 2] - b.P[i + 2]) > 6) { int x = i / 4 % a.W, y = i / 4 / a.W; (l, t, r, d) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(d, y)); }
        return $"da {l},{t} a {r},{d} su {a.W}×{a.H} e {b.W}×{b.H}";
    }
    static int Different((byte[] P, int W, int H) a, (byte[] P, int W, int H) b, Rect except, Rect except2 = default)
    {
        if ((a.W, a.H) != (b.W, b.H)) return int.MaxValue;
        int count = 0;
        for (int y = 0; y < a.H; y++)
            for (int x = 0; x < a.W; x++)
            {
                if (x >= except.Left && x < except.Right && y >= except.Top && y < except.Bottom) continue;
                if (x >= except2.Left && x < except2.Right && y >= except2.Top && y < except2.Bottom) continue;
                int i = (y * a.W + x) * 4;
                if (Math.Abs(a.P[i] - b.P[i]) + Math.Abs(a.P[i + 1] - b.P[i + 1]) + Math.Abs(a.P[i + 2] - b.P[i + 2]) > 6) count++;
            }
        return count;
    }

    // ------------------------------------------------------------ prove

    /// <param name="part">1 avvio, 2 visualizzatore e schermi, 3 pannello usato dal lettore dello schermo, 4 brevi sequenze da riguardare; 0 tutte.</param>
    public static int Check(string exe, string photos, string audio, int part)
    {
        Directory.CreateDirectory(photos);
        var checks = new Checks();
        string data = Path.Combine(Path.GetTempPath(), $"strofa-prove-d{Environment.ProcessId}-");
        var parts = new Action<string, string, string, string, Checks>[] { Starting, Showing, Using, Filming };
        try { for (int i = 0; i < parts.Length; i++) if (part == 0 || part == i + 1) parts[i](exe, data + i, photos, audio, checks); }
        finally { foreach (var folder in Directory.GetDirectories(Path.GetTempPath(), $"strofa-prove-d{Environment.ProcessId}-*")) for (int i = 0; i < 20 && Directory.Exists(folder); i++) try { Directory.Delete(folder, true); } catch (IOException) { Thread.Sleep(100); } }
        return checks.Result();
    }

    static void Settings(string folder, string more = "")
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "impostazioni.json"), $$"""{ "version": 2, "spotify": true, "onlineLyrics": false{{more}} }""");
    }

    const string Song = "Brano sintetico", Other = "Seconda traccia finta";

    static void Starting(string exe, string data, string photos, string audio, Checks c)
    {
        foreach (var state in new[] { "chiuso", "in pausa", "in riproduzione" })
        {
            var fake = state == "chiuso" ? null : new Sessions.FakePlayer();
            fake?.Title(Song, "Prove", 180);
            fake?.Set(12, state == "in riproduzione");
            Thread.Sleep(200);
            string folder = data + state.Replace(' ', '-');
            // Com'era stato lasciato dalla versione precedente: tutto aperto. Non si deve riaprire nulla.
            Settings(folder, """, "studio": { "visible": true }, "visualizer": { "visible": true, "x": 200, "y": 200, "width": 900, "height": 520 }, "overlay": { "visible": true }, "obs": { "visible": true }""");
            using var run = new Run(exe, folder);
            Window? panel = null;
            Until(() => (panel = run.Find(PanelTitle)) != null, 8);
            if (panel == null) { c.That(false, $"Lettore {state}: il pannello compare"); continue; }
            double shown = Qpc.Now - run.Started;
            // Una fotografia dopo l'altra, dal primo istante in cui la finestra è visibile.
            var frames = new List<(byte[], int, int)>();
            for (double until = Qpc.Now + 1.6; Qpc.Now < until;) { frames.Add(panel.Picture()); Thread.Sleep(5); }
            var status = panel.Things().Find(t => t.Name.EndsWith("rilevato") || t.Name == "In attesa di musica");
            int* corner = stackalloc int[2];
            Win32.ClientToScreen(panel.Handle, corner);
            var line = status == null ? default : new Rect { Left = status.Box.Left - corner[0] - 40, Top = status.Box.Top - corner[1], Right = status.Box.Right - corner[0], Bottom = status.Box.Bottom - corner[1] };
            var last = frames[^1];
            // Il mouse vero, se sta fermo sopra un comando, lo evidenzia: quella riga non fa parte del confronto.
            int* mouse = stackalloc int[2];
            Win32.GetCursorPos(mouse);
            var hover = panel.Things().Find(t => t.Box.Width < 700 && mouse[0] >= t.Box.Left && mouse[0] < t.Box.Right && mouse[1] >= t.Box.Top && mouse[1] < t.Box.Bottom)?.Box ?? default;
            if (hover.Width > 0) hover = new() { Left = hover.Left - corner[0] - 1, Top = hover.Top - corner[1] - 1, Right = hover.Right - corner[0] + 1, Bottom = hover.Bottom - corner[1] + 1 };
            int odd = frames.Count(f => Different(f, last, line, hover) > 0);
            c.That(odd == 0, $"Lettore {state}: pannello visibile dopo {shown * 1000:0} ms; {frames.Count} fotografie dal primo istante, tutte uguali salvo la riga di stato" + (odd > 0 ? $" ({odd} diverse, {Where(frames[0], last)}, comando sotto il mouse {hover.Left},{hover.Top} {hover.Width}×{hover.Height})" : ""));
            for (int i = 0; odd > 0 && i < frames.Count; i++) if (Different(frames[i], last, line, hover) > 0) { Png.Write(Path.Combine(photos, $"d1-{state.Replace(' ', '-')}-diversa.png"), frames[i].Item1, last.Item2, last.Item3); break; }
            c.That(status != null && status.Name == (state == "chiuso" ? "In attesa di musica" : "Lettore rilevato"), $"Lettore {state}: il pannello dice «{status?.Name}»");
            c.That(!panel.Has(Song) && !panel.Has("Brano di esempio") && run.Windows().Count == 1, $"Lettore {state}: nessun titolo, nessun esempio, nessun'altra finestra riaperta");
            panel.Shot(Path.Combine(photos, $"d1-{state.Replace(' ', '-')}.png"));
            if (fake != null)
            {
                nint front = Win32.GetForegroundWindow();
                var before = panel.Picture();
                int moved = 0;
                foreach (var title in new[] { Other, Song, Other })
                {
                    fake.Title(title, "Prove", 200); fake.Set(1, true);
                    for (double until = Qpc.Now + .6; Qpc.Now < until;) { if (Different(panel.Picture(), before, line) > 0) moved++; Thread.Sleep(15); }
                }
                c.That(moved == 0 && !panel.Has(Other) && run.Windows().Count == 1 && Win32.GetForegroundWindow() == front, "Tre cambi di canzone: il pannello resta identico e non prende il primo piano");
            }
            var idle = Load(run.Process, 3);
            c.That(idle < 1, $"Pannello iniziale fermo, lettore {state}: CPU {idle:0.000}% di tutto il processore");
            fake?.Close();
            c.That(run.Quit(), "Chiudendo il pannello, senza uscite attive, il programma termina");
        }
        // Un file chiesto apposta si vede subito.
        Settings(data + "file");
        using (var run = new Run(exe, data + "file", audio))
        {
            var panel = run.Await(PanelTitle, 8);
            c.That(panel != null && Until(() => panel.Has("Quasi mattina"), 3) && panel.Find("Personalizza") is { } tab && (tab.State & 2) != 0, "Aperto con un file audio: si arriva in Personalizza su quel brano");
        }
        Settings(data + "opzione");
        using (var run = new Run(exe, data + "opzione", "--visualizzatore")) c.That(run.Await(ScreenTitle, 8) != null && run.Find(PanelTitle) != null, "Opzione --visualizzatore: si aprono pannello e visualizzatore");
    }

    static double Load(Process process, double seconds)
    {
        process.Refresh();
        var (cpu, from) = (process.TotalProcessorTime, Qpc.Now);
        Thread.Sleep((int)(seconds * 1000));
        process.Refresh();
        return (process.TotalProcessorTime - cpu).TotalSeconds / (Qpc.Now - from) / Environment.ProcessorCount * 100;
    }

    static bool Same(Rect a, Rect b) => (a.Left, a.Top, a.Right, a.Bottom) == (b.Left, b.Top, b.Right, b.Bottom);
    static string Say(Rect r) => $"{r.Width}×{r.Height} a {r.Left},{r.Top}";

    static void Showing(string exe, string data, string photos, string audio, Checks c)
    {
        const string Start = "Avvia visualizzatore", Again = "Mostra visualizzatore", Calm = "Avvia un brano su Spotify o apri un file audio";
        var displays = Displays.All;
        Console.WriteLine("      schermi veri: " + string.Join("; ", displays.Select(d => $"{d.Name} {Say(d.Area)}")));
        var main = Displays.Main;
        Settings(data, $$""", "studio": { "x": {{main.Work.Left + 300}}, "y": {{main.Work.Top + 120}}, "width": 1200, "height": 760 }""");
        using (var run = new Run(exe, data))
        {
            var panel = run.Await(PanelTitle, 8)!;
            Until(() => panel.Find(Start) != null, 3);
            c.That(panel.Find("Scegli lo schermo")?.Value == (displays.Count > 1 ? main.Name : null), $"Prima volta: accanto al comando c'è lo schermo del pannello, {panel.Find("Scegli lo schermo")?.Value}");

            // Senza musica.
            double at = Qpc.Now;
            panel.Click(Start);
            var screen = run.Await(ScreenTitle);
            c.That(screen != null, $"Un clic e il visualizzatore è aperto, dopo {(Qpc.Now - at) * 1000:0} ms (compresi i 120 del clic simulato)");
            if (screen == null) return;
            c.That(!Same(screen.Place, main.Area) && Displays.Of(screen.Place).Id == main.Id, "Sullo stesso schermo del pannello si apre in una finestra, non lo copre: " + Say(screen.Place));
            c.That(Until(() => screen.Has(Calm), 2), "Senza musica dice con calma che cosa fare");
            Thread.Sleep(200); screen.Shot(Path.Combine(photos, "d2-senza-musica.png"));
            c.That(Until(() => panel.Find(Again) != null, 1) && panel.Find(Start) == null, "Nel pannello il comando è diventato «Mostra visualizzatore»");
            panel.Click(Again);
            c.That(run.Windows().Count(w => w.Title == ScreenTitle) == 1, "Un altro clic non ne apre un secondo");

            // Arriva la musica.
            var fake = new Sessions.FakePlayer();
            fake.Title(Song, "Prove", 180); fake.Set(30, true);
            c.That(Until(() => !screen.Has(Calm), 5), "Arriva un brano: il visualizzatore prosegue da solo");
            Thread.Sleep(900);
            var one = screen.Picture(); Thread.Sleep(300); var two = screen.Picture();
            c.That(Different(one, two, default) > 500, "La scena si muove");
            c.That(!panel.Has(Song) && panel.Find("Personalizza aspetto") != null, "Intanto il pannello è rimasto dov'era");

            // Comandi sopra la scena.
            screen.Move(300, 200); screen.Move(320, 210);
            c.That(Until(() => screen.Find("Torna al pannello") is { Box.Width: > 0 }, 1), "Muovendo il mouse compaiono i comandi, con «Torna al pannello»");
            Thread.Sleep(60); screen.Shot(Path.Combine(photos, "d2-comandi.png"));

            // Sposta su un altro schermo e a schermo intero.
            if (displays.Count > 1)
            {
                var far = displays.First(d => d.Id != main.Id);
                panel.Click("Scegli lo schermo");
                Until(() => panel.Find("Sposta su " + far.Name) != null, 1);
                panel.Shot(Path.Combine(photos, "d2-menu-schermi.png"));
                panel.Click("Sposta su " + far.Name);
                c.That(Until(() => Displays.Of(screen.Place).Id == far.Id, 2) && run.Windows().Count(w => w.Title == ScreenTitle) == 1, $"Dallo stesso menu si sposta su {far.Name}, senza duplicarsi: {Say(screen.Place)}");
                screen.Key(0x7A);
                c.That(Until(() => Same(screen.Place, far.Area), 2), "F11: riempie tutto quello schermo, " + Say(screen.Place));
                Thread.Sleep(300); screen.Shot(Path.Combine(photos, "d2-secondo-schermo.png"));
                panel.Click("Scegli lo schermo"); Until(() => panel.Find("Sposta su " + main.Name) != null, 1); panel.Click("Sposta su " + main.Name);
                c.That(Until(() => Same(screen.Place, main.Area), 2), "A schermo intero passa all'altro schermo e lo riempie, anche se ha un'altra misura");
                panel.Click("Scegli lo schermo"); Until(() => panel.Find("Sposta su " + far.Name) != null, 1); panel.Click("Sposta su " + far.Name);
                Until(() => Same(screen.Place, far.Area), 2);
            }
            else
            {
                screen.Key(0x7A);
                c.That(Until(() => Same(screen.Place, main.Area), 2), "F11: riempie lo schermo, " + Say(screen.Place));
            }
            screen.Click(400, 300, twice: true);
            c.That(Until(() => !Displays.All.Exists(d => Same(d.Area, screen.Place)), 2), "Doppio clic: torna una finestra, " + Say(screen.Place));
            screen.Click(400, 300, twice: true);
            c.That(Until(() => Displays.All.Exists(d => Same(d.Area, screen.Place)), 2), "Un altro doppio clic: di nuovo a schermo intero");
            var full = screen.Place;
            bool playing = fake.Playing;
            screen.Close();
            c.That(Until(() => run.Find(ScreenTitle) == null, 2) && !run.Process.HasExited && run.Find(PanelTitle) != null && playing == fake.Playing, "Chiuso il visualizzatore: pannello e riproduzione non cambiano");
            panel.Click(Start);
            screen = run.Await(ScreenTitle);
            c.That(screen != null && Until(() => Same(screen.Place, full), 1), "Riaperto: stesso schermo, di nuovo a schermo intero");
            // Il pannello si mette da parte, le uscite restano.
            panel.Close();
            c.That(Until(() => run.Find(PanelTitle) == null, 2) && run.Find(ScreenTitle) != null && !run.Process.HasExited, "Chiuso il pannello con il visualizzatore aperto: lui resta");
            screen!.Move(500, 300); screen.Move(520, 310);
            Until(() => screen.Find("Torna al pannello") is { Box.Width: > 0 }, 1);
            screen.Click("Torna al pannello");
            c.That(run.Await(PanelTitle, 2) != null && run.Find(ScreenTitle) != null, "«Torna al pannello» lo riporta, senza conoscere tasti");
            // Avviarne un'altra copia porta davanti questa, con tutto com'era.
            using (var second = new Run(exe, data)) c.That(second.Process.WaitForExit(4000) && run.Windows().Count == 2, "Riavviare Strofa quando è già aperta non ne apre un'altra e non chiude le uscite");
            fake.Close();
            c.That(run.Quit(), "Chiuso tutto, il programma termina");
        }
        using (var run = new Run(exe, data))
        {
            var panel = run.Await(PanelTitle, 8)!;
            Thread.Sleep(700);
            c.That(run.Windows().Count == 1, "Nuovo avvio: il visualizzatore non si riapre da solo");
            string? chosen = panel.Find("Scegli lo schermo")?.Value;
            panel.Click(Start);
            var screen = run.Await(ScreenTitle);
            c.That(screen != null && Until(() => Displays.All.Exists(d => Same(d.Area, screen.Place)), 1) && (chosen == null || Displays.Of(screen.Place).Name == chosen), $"Ma ricorda schermo e schermo intero: {chosen}, {(screen == null ? "" : Say(screen.Place))}");
        }
        // Collegamento spento.
        Settings(data + "spento");
        File.WriteAllText(Path.Combine(data + "spento", "impostazioni.json"), """{ "version": 2, "spotify": false, "onlineLyrics": false }""");
        using (var run = new Run(exe, data + "spento"))
        {
            var panel = run.Await(PanelTitle, 8)!;
            Until(() => panel.Find(Start) != null, 3);
            panel.Click(Start);
            var screen = run.Await(ScreenTitle);
            c.That(screen != null && Until(() => screen.Find("Riaccendi il collegamento") is { Box.Width: > 0 }, 2), "Collegamento spento: il visualizzatore lo dice e offre di riaccenderlo");
            Thread.Sleep(150); screen?.Shot(Path.Combine(photos, "d2-collegamento-spento.png"));
            screen?.Click("Riaccendi il collegamento");
            c.That(screen != null && Until(() => screen.Has(Calm), 3), "Un clic lo riaccende, e si torna ad aspettare la musica");
        }
    }

    public static void Using(string exe, string data, string photos, string audio, Checks c)
    {
        Settings(data);
        using var run = new Run(exe, data, audio);
        var panel = run.Await(PanelTitle, 8)!;
        Until(() => panel.Has("Quasi mattina"), 3);
        // Un aspetto salvato si ritrova al nuovo avvio. Se è indicata anche una versione precedente, la si apre in mezzo sugli stessi dati: deve leggerli e lasciarli com'erano.
        panel.Click("Salva aspetto per questo brano");
        c.That(Until(() => panel.Things().Any(t => t.Name.Contains("Aspetto fissato")), 2), "Salva aspetto per questo brano: il pannello dice che è fissato");
        string[] Kept() => Directory.GetFiles(data, "*.salvato", SearchOption.AllDirectories);
        string Core() => string.Join("\n", Kept().Select(File.ReadAllText));
        c.That(run.Quit() && Kept().Length == 1 && Core().Length > 200, $"Chiuso il programma, l'aspetto è su disco: {string.Join(", ", Kept().Select(Path.GetFileName))}, {Core().Length} caratteri");
        string before = Core();
        if (Environment.GetEnvironmentVariable("STROFA_PRIMA") is { Length: > 0 } older)
        {
            // Senza lettori: le versioni precedenti non sanno limitarsi a quello finto.
            string settings = Path.Combine(data, "impostazioni.json");
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(settings))!;
            json["spotify"] = false;
            File.WriteAllText(settings, json.ToJsonString());
            using (var old = new Run(older, data, audio))
            {
                bool up = Until(() => old.Windows().Count > 0, 8);
                Thread.Sleep(2500);
                old.Find(PanelTitle)?.Shot(Path.Combine(photos, "d3-versione-precedente.png"));
                c.That(up && !old.Process.HasExited && old.Quit(), "La versione precedente apre gli stessi dati e si chiude senza errori");
            }
            c.That(Core() == before && Directory.GetFiles(data, "*", SearchOption.AllDirectories).All(f => !f.Contains("rovinat") && !f.Contains("illeggibil")), "L'aspetto salvato è rimasto identico, nessun file messo da parte come illeggibile");
        }
        using var again = new Run(exe, data, audio);
        panel = again.Await(PanelTitle, 8)!;
        c.That(Until(() => panel.Has("Quasi mattina") && panel.Things().Any(t => t.Name.Contains("Aspetto fissato")), 3) && Core() == before, "Riaperto con questa versione: lo stesso aspetto, ancora fissato");
        // Ogni vista: controlli con un nome, un ruolo e un posto.
        foreach (var name in new[] { "Personalizza", "Editor avanzato", "Libreria", "Impostazioni" })
        {
            panel.Click(name, 37); Thread.Sleep(250);
            var things = panel.Things();
            var nameless = things.Where(t => t.Role != 41 && t.Name.Length == 0).ToArray();
            c.That(things.Count > 10 && nameless.Length == 0, $"{name}: {things.Count(t => t.Role != 41)} controlli e {things.Count(t => t.Role == 41)} scritte descritti a Windows, tutti con un nome" + (nameless.Length > 0 ? $"; senza nome: {string.Join(", ", nameless.Take(5).Select(t => $"ruolo {t.Role} a {t.Box.Left},{t.Box.Top}"))}" : ""));
        }
        // Un lettore dello schermo può andare su un controllo fuori vista: il pannello scorre fin lì, anche se era fermo.
        panel.Click("Editor avanzato", 37); Thread.Sleep(500);
        var bars = panel.Things().Where(t => t.Role == 51).ToArray();
        var far = bars.LastOrDefault(t => t.Box.Width <= 0 && bars.Count(b => b.Name == t.Name) == 1);     // un nome solo: di «Opacità» ce n'è più d'una
        if (far != null) panel.Reach(far);
        c.That(far != null && Until(() => panel.Find(far.Name, 51) is { Box.Width: > 0 }, 1), $"Portata la tastiera su «{far?.Name}», che era fuori vista: il pannello scorre e lo mostra");
    }

    // ------------------------------------------------------------ 4: sequenze

    static double Light((byte[] P, int W, int H) image) { long sum = 0; int count = 0; for (int i = 0; i < image.P.Length; i += 4 * 37) { sum += image.P[i] + image.P[i + 1] + image.P[i + 2]; count += 3; } return (double)sum / count; }

    /// <summary>Fotografa una finestra senza sosta dopo un'azione. Il tempo di ogni fotografia parte dall'azione.</summary>
    static List<(double At, (byte[] P, int W, int H) Image)> Film(Window window, double seconds, Action act)
    {
        var film = new List<(double, (byte[], int, int))> { (0, window.Picture()) };
        double from = Qpc.Now;
        act();
        while (Qpc.Now - from < seconds) { double at = Qpc.Now - from; film.Add((at, window.Picture())); }
        return film;
    }

    static void Filming(string exe, string data, string photos, string audio, Checks c)
    {
        void Keep(string name, List<(double At, (byte[] P, int W, int H) Image)> film, int most = 12)
        {
            foreach (var old in Directory.GetFiles(photos, $"f-{name}-*.png")) File.Delete(old);
            for (int i = 0; i < Math.Min(most, film.Count); i++) Png.Write(Path.Combine(photos, $"f-{name}-{i:00}-{film[i].At * 1000:000}ms.png"), film[i].Image.P, film[i].Image.W, film[i].Image.H);
        }
        var main = Displays.Main;
        Settings(data, $$""", "studio": { "x": {{main.Work.Left + 200}}, "y": {{main.Work.Top + 100}}, "width": 1200, "height": 760 }, "randomLooks": false""");       // sempre la stessa scena: i comandi si riconoscono dal loro fondo
        using var run = new Run(exe, data, audio);
        Window? panel = null; Until(() => (panel = run.Find(PanelTitle)) != null, 8);
        var opening = new List<(double At, (byte[] P, int W, int H) Image)>();
        for (double from = Qpc.Now; Qpc.Now - from < .7;) opening.Add((Qpc.Now - from, panel!.Picture()));
        Keep("apertura", opening);
        c.That(opening.All(f => Light(f.Image) > 12), $"Apertura: {opening.Count} fotogrammi, nessuno vuoto o bianco");
        Until(() => panel!.Has("Quasi mattina"), 3);
        Thread.Sleep(800);

        // Clic: quanto passa prima che si veda qualcosa.
        int* at = stackalloc int[2];
        double Seen(List<(double At, (byte[] P, int W, int H) Image)> film, Rect skip) => film.Skip(1).FirstOrDefault(f => Different(f.Image, film[0].Image, skip) > 40) is { Image.P: not null } first ? first.At * 1000 : -1;
        var hole = new Rect { Left = 0, Top = 100, Right = 800, Bottom = 760 };          // l'anteprima si muove per conto suo
        var tab = panel!.Find("Impostazioni", 37)!; at[0] = (tab.Box.Left + tab.Box.Right) / 2; at[1] = (tab.Box.Top + tab.Box.Bottom) / 2; Win32.ScreenToClient(panel.Handle, at);
        int tx = at[0], ty = at[1];
        void Down(int x, int y) { Win32.PostMessageW(panel.Handle, 0x200, 0, (nint)(y << 16 | x)); Win32.PostMessageW(panel.Handle, 0x201, 1, (nint)(y << 16 | x)); Win32.PostMessageW(panel.Handle, 0x202, 0, (nint)(y << 16 | x)); }
        var turn = Film(panel, .5, () => Down(tx, ty));
        Keep("vista", turn);
        double answered = Seen(turn, hole);
        // La dissolvenza va dalla vista vecchia alla nuova senza passare da altro: la distanza dalla fine non risale mai.
        var end = turn[^1].Image; var gaps = turn.Select(f => Different(f.Image, end, default)).ToArray();
        int settled = Array.FindIndex(gaps, g => g < 200);
        c.That(answered is >= 0 and < 100 && settled > 0 && turn[settled].At < .32 && turn.All(f => Light(f.Image) > 8), $"Cambio di vista: la prima risposta si vede entro {answered:0} ms, tutto fermo entro {turn[settled].At * 1000:0} ms, nessun fotogramma vuoto");
        // Anche l'anteprima svanisce per gradi: nel suo riquadro la vista nuova non deve comparire di colpo.
        double Apart((byte[] P, int W, int H) a, (byte[] P, int W, int H) b) { double sum = 0; for (int y = 200; y < 600; y += 3) for (int x = 40; x < 760; x += 3) for (int k = 0; k < 3; k++) sum += Math.Abs(a.P[(y * a.W + x) * 4 + k] - b.P[(y * b.W + x) * 4 + k]); return sum; }
        var early = turn.First(f => f.At > 0 && Different(f.Image, turn[0].Image, hole) > 40);
        double share = Apart(early.Image, turn[0].Image) / Apart(end, turn[0].Image);
        c.That(share < .6, $"Cambio di vista: dopo {early.At * 1000:0} ms il riquadro dell'anteprima ha fatto il {share:P0} del cambiamento");

        // Rotella nella pagina delle scorciatoie.
        panel.Click("Libreria", 37); Thread.Sleep(200); panel.Click("Preset"); Thread.Sleep(400);
        at[0] = 250; at[1] = 500; Win32.ClientToScreen(panel.Handle, at); int wx = at[0], wy = at[1];
        var roll = Film(panel, .5, () => { panel.Wheel(wx, wy, -120); panel.Wheel(wx, wy, -120); });
        Keep("rotella", roll);
        c.That(Seen(roll, new() { Left = 600, Top = 0, Right = 2000, Bottom = 2000 }) is >= 0 and < 100, $"Rotella: il primo movimento si vede entro {Seen(roll, new() { Left = 600, Top = 0, Right = 2000, Bottom = 2000 }):0} ms");

        // Visualizzatore: dall'apertura al passaggio sull'altro schermo.
        panel.Click("Avvia visualizzatore");
        var screen = run.Await(ScreenTitle)!;
        var first = new List<(double At, (byte[] P, int W, int H) Image)>();
        for (double from = Qpc.Now; Qpc.Now - from < .5;) first.Add((Qpc.Now - from, screen.Picture()));
        Keep("visualizzatore", first);
        c.That(first.All(f => Light(f.Image) > 1.5), $"Visualizzatore: {first.Count} fotogrammi dall'apertura, il primo ha già la scena (luce media {Light(first[0].Image):0.0})");
        if (Displays.All.Count < 2) return;
        var far = Displays.All.First(d => d.Id != main.Id);
        panel.Click("Scegli lo schermo"); Until(() => panel.Find("Sposta su " + far.Name) != null, 1);
        var item = panel.Find("Sposta su " + far.Name)!; at[0] = (item.Box.Left + item.Box.Right) / 2; at[1] = (item.Box.Top + item.Box.Bottom) / 2; Win32.ScreenToClient(panel.Handle, at);
        int ix = at[0], iy = at[1];
        var move = Film(screen, .6, () => Down(ix, iy));
        Keep("passaggio", move);
        c.That(Displays.Of(screen.Place).Id == far.Id && move.All(f => Light(f.Image) > 1.5), $"Passaggio su {far.Name}: {move.Count} fotogrammi, mai uno vuoto (il più scuro {move.Min(f => Light(f.Image)):0.0})");
        screen.Key(0x7A); Thread.Sleep(300);
        // I comandi si riconoscono dal loro fondo: chiederli a Windows li farebbe ricomparire.
        static int Bar((byte[] P, int W, int H) image)
        {
            int count = 0;
            for (int y = image.H * 85 / 100; y < image.H; y += 2) for (int x = image.W / 4; x < image.W * 3 / 4; x += 2) { int i = (y * image.W + x) * 4; if (image.P[i + 2] is > 20 and < 46 && Math.Abs(image.P[i + 1] - image.P[i + 2]) < 6 && Math.Abs(image.P[i] - image.P[i + 2]) < 9) count++; }
            return count;
        }
        screen.Move(300, 200); screen.Move(330, 220); Thread.Sleep(60);
        var with = screen.Picture();
        Png.Write(Path.Combine(photos, "f-comandi.png"), with.Pixels, with.W, with.H);
        int shown = Bar(with);
        Thread.Sleep(3100);
        var clean = screen.Picture();
        c.That(shown > 2000 && Bar(clean) < shown / 10, $"I comandi compaiono con il mouse e dopo tre secondi non ci sono più ({shown} punti del loro fondo, poi {Bar(clean)})");
        Png.Write(Path.Combine(photos, "f-pulito.png"), clean.Pixels, clean.W, clean.H);
    }
}
