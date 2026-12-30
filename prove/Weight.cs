using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Strofa.Media;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Quanto pesa ciò che resta acceso mentre si fa altro: overlay e wallpaper, con il ciclo vero del programma e due schermi finti come quelli di chi lo usa.
/// I numeri li danno i contatori di Windows: tempo di processore, tempo di scheda video, memoria di tutt'e due.
/// </summary>
static unsafe class Weight
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string? source, nint data, nint* query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(nint query, string path, nint data, nint* counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetRawCounterArrayW(nint counter, uint* bytes, uint* count, byte* items);
    [DllImport("pdh.dll")] static extern int PdhCloseQuery(nint query);
    [StructLayout(LayoutKind.Sequential)] struct Raw { public char* Name; public uint Status; public long Stamp; public long First, Second; public uint Multi; }

    [DllImport("kernel32.dll")] static extern bool QueryProcessCycleTime(nint process, ulong* cycles);
    [DllImport("kernel32.dll")] static extern nint GetCurrentProcess();
    /// <summary>I cicli usati finora dal programma. Il tempo di processore di Windows va a scatti di 15 millesimi: chi lavora poco e spesso non ci si vede.</summary>
    static double Cycles { get { ulong cycles; QueryProcessCycleTime(GetCurrentProcess(), &cycles); return cycles; } }
    static double PerMillisecond() { long at = Stopwatch.GetTimestamp(); double from = Cycles; while (Stopwatch.GetElapsedTime(at).TotalMilliseconds < 50) { } return (Cycles - from) / Stopwatch.GetElapsedTime(at).TotalMilliseconds; }

    /// <summary>La somma di un contatore della scheda video su tutte le voci di un processo. In secondi se è un tempo, in byte se è memoria.</summary>
    internal static double Sum(string path)
    {
        nint query, counter;
        if (PdhOpenQueryW(null, 0, &query) != 0) return double.NaN;
        try
        {
            if (PdhAddEnglishCounterW(query, path, 0, &counter) != 0 || PdhCollectQueryData(query) != 0) return 0;
            uint bytes = 0, count = 0;
            PdhGetRawCounterArrayW(counter, &bytes, &count, null);
            if (bytes == 0) return 0;
            var buffer = new byte[bytes];
            double total = 0;
            fixed (byte* b = buffer)
            {
                if (PdhGetRawCounterArrayW(counter, &bytes, &count, b) != 0) return double.NaN;
                for (int i = 0; i < count; i++) total += ((Raw*)b)[i].First;
            }
            return total;
        }
        finally { PdhCloseQuery(query); }
    }
    internal static double Busy(int process) => Sum($@"\GPU Engine(pid_{process}_*)\Running Time") / 1e7;
    internal static double Video(int process) => Sum($@"\GPU Process Memory(pid_{process}_*)\Dedicated Usage") / 1048576;

    /// <param name="mode">overlay, sfondo o insieme; con «pausa» il brano resta fermo.</param>
    /// <param name="size">Misura dell'overlay, per esempio 443x244. Zero: quella predefinita.</param>
    public static int Run(string audio, double seconds, string mode, string settings, string size)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"strofa-prove-peso{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            File.Copy(settings, Path.Combine(folder, "impostazioni.json"), true);
            var store = new Store(folder);
            var set = store.LoadSettings();
            (set.Spotify, set.OnlineLyrics, set.Studio, set.Wallpaper.On, set.Wallpaper.Where) = (false, false, new() { Visible = false }, false, WallOn.Second);
            set.Visualizer.Visible = false; set.Obs.Visible = false; set.Overlay = new();
            if (size != "0") { var s = size.Split('x'); set.Overlay = new() { X = Walls.Shell.Away + 685, Y = Walls.Shell.Away + 535, Width = int.Parse(s[0]), Height = int.Parse(s[1]) }; }
            foreach (var pair in (Environment.GetEnvironmentVariable("ASPETTO") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) { var p = pair.Split('='); set.Global.Values[p[0]] = float.Parse(p[1], CultureInfo.InvariantCulture); }
            store.Save(set);
            using var shell = new Walls.Shell(true);
            Display[] screens = [Walls.Fake("principale", 0, 0, 2560, 1440, true, 164), Walls.Fake("secondo", 2560, 0, 1920, 1080, false, 60)];
            Displays.Pretend = () => [.. screens]; Displays.Forget();
            Surroundings.PretendWindows = () => []; (Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (false, 0, false);
            var report = Path.Combine(folder, "rapporto.txt");
            var log = new FrameLog(seconds + 4, report);
            using var app = new App(store, [], log, "Strofa · peso " + Environment.ProcessId);
            // BATTITO=<schermo>: si annota anche quando si aggiorna davvero lo schermo, per vedere se a ogni aggiornamento arriva un fotogramma nuovo.
            var beats = new List<double>(); bool over = false; Thread? drum = null;
            if (Environment.GetEnvironmentVariable("BATTITO") is { } real)
            {
                Displays.Pretend = null; Displays.Forget(); var area = Displays.All[int.Parse(real)].Area; Displays.Pretend = () => [.. screens]; Displays.Forget();
                log.Walls = [];
                drum = new Thread(() => { void* output = Pulse.Output(area); while (!Volatile.Read(ref over)) { ((delegate* unmanaged<void*, int>)ComApi.Slot(output, 10))(output); beats.Add(Qpc.Now); } ComApi.Release(ref output); }) { IsBackground = true, Priority = ThreadPriority.Highest };
                Pulse.Pretend = _ => { void* output = Pulse.Output(area); ((delegate* unmanaged<void*, int>)ComApi.Slot(output, 10))(output); double at = Qpc.Now; ComApi.Release(ref output); return at; };
                drum.Start();
            }
            app.Player.Silent = true;
            app.Start(app.OpenAudio(audio), false, true);
            double from = double.Parse(Environment.GetEnvironmentVariable("DA") ?? "0", CultureInfo.InvariantCulture); if (from > 0) app.Player.Seek(from);
            // Di un lettore esterno come Spotify non si ha la traccia, quindi nemmeno il battito: è il caso di tutti i giorni.
            if (Environment.GetEnvironmentVariable("ESTERNO") != null) typeof(App).GetField("_audio", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(app, null);
            if (mode.StartsWith("overlay") || mode.StartsWith("insieme")) app.SetVisible(OutputKind.Overlay, true);
            if (mode.StartsWith("sfondo") || mode.StartsWith("insieme")) app.Wallpaper.Set(true);
            if (mode.EndsWith("pausa")) app.Post(() => app.Player.SetPlaying(false));
            string line = "";
            var watch = new Thread(() =>
            {
                Thread.Sleep(5500);
                using var me = Process.GetCurrentProcess();
                int id = me.Id;
                // Leggere i contatori della scheda video costa mezzo secondo di processore: si fa sempre fuori dal tratto misurato.
                double gpu = Busy(id); long read = Stopwatch.GetTimestamp();
                (double Cpu, int Turns, long Bytes, long At, int Wall, int Drawn, int Looked) Now() { return (Cycles, app.Turns, GC.GetTotalAllocatedBytes(), Stopwatch.GetTimestamp(), app.Wallpaper.Frames, app.Overlay.Drawn, app.Overlay.Looked); }
                double each = PerMillisecond();
                var a = Now();
                Thread.Sleep((int)(seconds * 1000));
                var b = Now();
                double cpu = (b.Cpu - a.Cpu) / each / Stopwatch.GetElapsedTime(a.At, b.At).TotalSeconds; me.Refresh();
                double during = Stopwatch.GetElapsedTime(read).TotalSeconds; gpu = Busy(id) - gpu;
                double passed = Stopwatch.GetElapsedTime(a.At, b.At).TotalSeconds;
                line = string.Create(CultureInfo.InvariantCulture, $"{mode,-14} giri/s {(b.Turns - a.Turns) / passed,6:0.0}  CPU {cpu / 10 / Environment.ProcessorCount,5:0.000}% ({cpu,5:0.0} ms/s)  GPU {gpu / during * 100,6:0.00}%  sfondo {(b.Wall - a.Wall) / passed,5:0.0} fps  RAM {me.PrivateMemorySize64 / 1048576.0,4:0} MB  VRAM {Video(id),4:0} MB  oggetti {(b.Bytes - a.Bytes) / passed / 1024,7:0.0} KB/s  overlay {(b.Drawn - a.Drawn) / passed,5:0.0} disegnati su {(b.Looked - a.Looked) / passed,5:0.0} calcolati al secondo");
            }) { IsBackground = true };
            watch.Start();
            app.Run();
            watch.Join(3000);
            Console.WriteLine(line);
            if (drum != null) { Volatile.Write(ref over, true); drum.Join(); Pulse.Pretend = null; Console.WriteLine(Meet(beats, log.Walls!)); }
            if (Environment.GetEnvironmentVariable("RAPPORTO") != null) Console.WriteLine(File.ReadAllText(report));
            return 0;
        }
        finally { Displays.Pretend = null; try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    /// <summary>
    /// Mette a confronto gli aggiornamenti dello schermo con i fotogrammi consegnati. Non si sa in quale punto tra un aggiornamento e l'altro Windows guardi se c'è qualcosa di nuovo:
    /// si provano tutti, e si dice il migliore, la media e il peggiore.
    /// </summary>
    static string Meet(List<double> beats, List<double> frames)
    {
        double from = Math.Max(beats[0], frames[0]) + 5, to = Math.Min(beats[^1], frames[^1]) - .1, period = (beats[^1] - beats[0]) / Math.Round((beats[^1] - beats[0]) * 60);
        var shares = new double[50]; int turns = (int)((to - from) / period);
        double origin = beats.Select(b => b - Math.Round((b - beats[0]) / period) * period).Order().ElementAt(beats.Count / 10);
        double first = origin + Math.Ceiling((from - origin) / period) * period;
        for (int k = 0; k < shares.Length; k++)
        {
            var got = new int[turns + 2]; double start = first + k * period / shares.Length;
            foreach (double f in frames) { int i = (int)Math.Floor((f - start) / period); if (i >= 0 && i < got.Length) got[i]++; }
            shares[k] = got.Take(turns - 1).Count(g => g != 1) * 100.0 / (turns - 1);
        }
        double Part(double f) { double p = (f - origin) / period; return p - Math.Floor(p); }
        var parts = frames.Where(f => f > from && f < to).Select(Part).Order().ToArray();
        return string.Create(CultureInfo.InvariantCulture, $"               aggiornamenti senza un fotogramma nuovo, o con due: {shares.Min():0.00}% / {shares.Average():0.00}% / {shares.Max():0.00}%  (se Windows guarda all'aggiornamento {shares[0]:0.00}%); consegne a {parts[parts.Length / 20]:0.00}-{parts[parts.Length / 2]:0.00}-{parts[parts.Length * 19 / 20]:0.00} del giro");
    }

    /// <summary>
    /// Quanto lavora Windows per comporre una nostra finestra: è lavoro che non si vede nei conti di Strofa. La finestra è vera ma del tutto trasparente, sotto alle altre,
    /// non riceve il mouse e non prende il primo piano: chi sta usando il computer non se ne accorge.
    /// </summary>
    public static int Composed(double seconds, int screen, int width, int height, double rate)
    {
        var place = Displays.All[screen].Area;
        nint window = Win32.CreateWindowExW(Win32.WS_EX_NOREDIRECTIONBITMAP | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE, "STATIC", "", Win32.WS_POPUP, place.Left, place.Top, width, height, 0, 0, 0, 0);
        Win32.SetLayeredWindowAttributes(window, 0, 255, 2);
        int dwm = Process.GetProcessesByName("dwm")[0].Id;
        using var gpu = new Gpu();
        using var surface = new Surface(gpu, window);
        gpu.SetTarget(surface.Back, width, height); gpu.Clear(surface.Back); surface.Present();
        if (rate > 0) { Win32.SetWindowPos(window, 1, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE); Win32.ShowWindow(window, 4); }
        Thread.Sleep(300);
        double before = Busy(dwm), mine = Busy(Environment.ProcessId); long start = Stopwatch.GetTimestamp(); int frames = 0;
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < seconds)
        {
            Win32.Message message; while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
            if (rate <= 0) { Thread.Sleep(20); continue; }
            gpu.SetTarget(surface.Back, width, height); gpu.Clear(surface.Back);
            surface.Present();
            frames++;
            double wait = frames / rate - Stopwatch.GetElapsedTime(start).TotalSeconds;
            if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
        }
        double passed = Stopwatch.GetElapsedTime(start).TotalSeconds, after = Busy(dwm), own = Busy(Environment.ProcessId);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"schermo {screen} {width}x{height} a {frames / passed,5:0.0}/s: Windows (dwm) GPU {(after - before) / passed * 100:0.00}%, noi {(own - mine) / passed * 100:0.00}%"));
        Win32.DestroyWindow(window);
        return 0;
    }

    /// <summary>Quanto tengono occupata la scheda video, e il ciclo del programma, i lavori fatti una volta sola: una copertina nuova e il passaggio dalla vecchia.</summary>
    public static int Bursts()
    {
        foreach (var display in Displays.All)
        {
            var all = new List<double>(); int count = 0;
            for (int i = 0; i < 60; i++) { long at = Stopwatch.GetTimestamp(); count = Surroundings.Opaque(display.Area).Count; all.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds); Thread.Sleep(25); }
            all.Sort();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"guardare le finestre su {display.Name}: {all[30]:0.000} ms, 90% {all[54]:0.000}, massimo {all[^1]:0.000} ({count} opache)"));
        }
        using var gpu = new Gpu();
        foreach (int side in new[] { 300, 640, 1000, 1920, 2048, 3840 })
        {
            int height = side == 1920 ? 1080 : side == 3840 ? 2160 : side;
            var pixels = new byte[side * height * 4];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i * 7 % 251);
            var image = new PixelImage(pixels, side, height);
            double Middle(Func<double> each) { var all = new List<double>(); for (int i = 0; i < 9; i++) { all.Add(each()); Thread.Sleep(20); } all.Sort(); return all[4]; }
            double cpu = 0, whole = Middle(() => { double spent = 0; double gone = gpu.Measure(() => { long at = Stopwatch.GetTimestamp(); Refiner.Prepare(gpu, image).Dispose(); spent = Stopwatch.GetElapsedTime(at).TotalMilliseconds; }); cpu = Math.Max(cpu, spent); return gone; });
            using var a = Refiner.Prepare(gpu, image); using var b = Refiner.Prepare(gpu, image); using var c = gpu.CreateTexture(a.Width, a.Height, Format.Deep, mips: true);
            double mix = Middle(() => gpu.Measure(() => Refiner.Mix(gpu, a, b, c, .5f)));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"immagine {side}x{height} -> {a.Width}x{a.Height}: preparazione GPU {whole:0.00} ms, CPU fino a {cpu:0.00} ms; ogni passo del passaggio GPU {mix:0.00} ms"));
        }
        return 0;
    }

    /// <summary>
    /// A che ritmo si aggiorna davvero uno schermo, e che cosa succede a chi disegna con un orologio suo al ritmo dichiarato: per ogni aggiornamento, quante volte
    /// gli arriva un fotogramma solo, quante nessuno (si rivede quello di prima) e quante due (uno non si vede mai).
    /// </summary>
    public static int Beats(double seconds, int screen)
    {
        var display = Displays.All[screen];
        void* output = Pulse.Output(display.Area);
        Thread.CurrentThread.Priority = ThreadPriority.Highest;
        var beats = new List<double>(); double start = Qpc.Now;
        while (Qpc.Now - start < seconds) { ((delegate* unmanaged<void*, int>)ComApi.Slot(output, 10))(output); beats.Add(Qpc.Now); }
        ComApi.Release(ref output);
        double nominal = 1 / display.Hertz, turns = Math.Round((beats[^1] - beats[0]) / nominal), real = turns / (beats[^1] - beats[0]);
        var off = beats.Select((b, i) => { double p = (b - beats[0]) * real; return (p - Math.Round(p)) / real * 1000; }).Order().ToArray();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"schermo {screen}: dichiarati {display.Hertz:0.0000} Hz, misurati {real:0.0000}; risvegli {beats.Count} su {turns:0}, scarto 1%-99% {off[off.Length / 100]:0.00} / {off[(int)(off.Length * .99)]:0.00} ms; un orologio a parte fa un giro intero ogni {1 / Math.Abs(display.Hertz - real):0.0} s"));
        return 0;
    }

    /// <summary>
    /// Quanti fotogrammi perde Windows su uno schermo. Una finestra invisibile chiede di cambiare a ogni aggiornamento, e ogni volta aspetta che Windows l'abbia mostrata:
    /// se tra una volta e l'altra passa più di un aggiornamento e mezzo, lì qualcosa è saltato, anche per tutti gli altri programmi.
    /// </summary>
    public static int Smooth(double seconds, int screen)
    {
        var display = Displays.All[screen];
        nint window = Win32.CreateWindowExW(Win32.WS_EX_NOREDIRECTIONBITMAP | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE, "STATIC", "", Win32.WS_POPUP, display.Area.Left + 200, display.Area.Top + 200, 64, 64, 0, 0, 0, 0);
        Win32.SetLayeredWindowAttributes(window, 0, 255, 2);
        using var gpu = new Gpu();
        using var surface = new Surface(gpu, window);
        void* swap = System.Reflection.Pointer.Unbox((System.Reflection.Pointer)typeof(Surface).GetField("_swap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(surface)!);
        gpu.SetTarget(surface.Back, 64, 64); gpu.Clear(surface.Back); surface.Present();
        Win32.SetWindowPos(window, -1, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE); Win32.ShowWindow(window, 4);
        Thread.CurrentThread.Priority = ThreadPriority.Highest;
        var gaps = new List<double>(); long start = Stopwatch.GetTimestamp(), last = start;
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < seconds)
        {
            Win32.Message message; while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
            gpu.SetTarget(surface.Back, 64, 64); gpu.Clear(surface.Back);
            ((delegate* unmanaged<void*, uint, uint, int>)ComApi.Slot(swap, 8))(swap, 1, 0);
            long now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(start).TotalSeconds > .5) gaps.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
            last = now;
        }
        Win32.DestroyWindow(window);
        double each = 1000 / display.Hertz, total = gaps.Sum();
        int lost = (int)gaps.Sum(g => Math.Max(0, Math.Round(g / each) - 1));
        gaps.Sort();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"schermo {screen} a {display.Hertz:0.0} Hz: {gaps.Count / total * 1000:0.0} al secondo, persi {lost} su {total / each:0} ({lost / (total / each) * 100:0.00}%), mediano {gaps[gaps.Count / 2]:0.00} ms, 99% {gaps[(int)(gaps.Count * .99)]:0.00}, massimo {gaps[^1]:0.0}"));
        return 0;
    }

    /// <summary>
    /// Un programma pesante finto: disegna senza sosta una scena grande e aspetta ogni volta che la scheda video abbia finito, come un gioco a fotogrammi liberi.
    /// Dice quanto dura ogni suo fotogramma: è ciò che cambia, per chi gioca, quando qualcos'altro usa la scheda video.
    /// </summary>
    public static int Heavy(double seconds, int layers)
    {
        using var gpu = new Gpu();
        using var target = gpu.CreateTexture(2560, 1440, Format.Half4);
        var times = new List<double>();
        var constants = new FrameConstants { Size = new(2560, 1440), BackScale = 1, BackLight = 1, LightA = new(.4f, .2f, .8f), LightB = new(.1f, .4f, .7f), Backdrop = 12 };
        long start = Stopwatch.GetTimestamp(), last = start;
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < seconds)
        {
            constants.BackTime = constants.Time = (float)Stopwatch.GetElapsedTime(start).TotalSeconds;
            gpu.Measure(() => { for (int i = 0; i < layers; i++) { gpu.SetTarget(target.Target, 2560, 1440); gpu.SetConstants(constants); gpu.Draw(Pass.Land); } });
            long now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(start).TotalSeconds > .5) times.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
            last = now;
        }
        double mean = times.Average();
        times.Sort();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"gioco finto: {times.Count} fotogrammi, medio {mean:0.000} ms, mediano {times[times.Count / 2]:0.000}, 99% {times[times.Count * 99 / 100]:0.000}, 99,9% {times[(int)(times.Count * .999)]:0.000}, massimo {times[^1]:0.000}"));
        return 0;
    }
}
