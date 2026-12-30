using System.Diagnostics;
using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Il programma vero, su un desktop di Windows separato: ha le sue finestre, il suo Esplora risorse finto, e chi usa il PC non vede nulla.</summary>
static unsafe partial class Walls
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(nint desktop);
    [StructLayout(LayoutKind.Sequential)] struct Startup { public int Size; public nint Reserved, Desktop, Title; public int X, Y, W, H, Columns, Rows, Fill, Flags; public short Show, Extra; public nint Extra2, In, Out, Error; }
    [StructLayout(LayoutKind.Sequential)] struct Launched { public nint Process, Thread; public int Id, ThreadId; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string? exe, char* line, nint a, nint b, bool inherit, uint flags, nint environment, string? folder, Startup* startup, Launched* launched);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern nint GetParent(nint window);

    /// <summary>L'uso del programma vero, comandi e lettori di schermo compresi, dove chi usa il PC non lo vede.</summary>
    public static int Beside(string exe, string photos, string audio) => Apart((c, name, desktop, folder) =>
    {
        Directory.CreateDirectory(photos);
        Live.Desktop = name;
        try { Live.Using(exe, folder, photos, audio, c); } finally { Live.Desktop = null; }
    });

    internal static Process Launch(string desktop, string exe, params string[] args)
    {
        string line = $"\"{exe}\" " + string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
        nint name = Marshal.StringToHGlobalUni(desktop);
        var startup = new Startup { Size = sizeof(Startup), Desktop = name };
        Launched launched;
        bool ok;
        fixed (char* text = (line + "\0").ToCharArray()) ok = CreateProcessW(null, text, 0, 0, false, 0, 0, null, &startup, &launched);
        Marshal.FreeHGlobal(name);
        if (!ok) throw new InvalidOperationException("Avvio non riuscito: " + Marshal.GetLastPInvokeError());
        CloseHandle(launched.Thread); CloseHandle(launched.Process);
        return Process.GetProcessById(launched.Id);
    }

    public static int Isolated(string exe, string audio) => Apart((c, name, desktop, folder) => OnIt(c, name, desktop, exe, audio, folder));

    /// <summary>Un brano ogni sei secondi, con la sua copertina: in venti minuti ne passano quanti in una giornata. Memoria e risorse non devono crescere.</summary>
    public static int Long(string exe, double minutes, string log)
    {
        // Windows pubblica solo i lettori che hanno la finestra sul desktop di chi usa il PC: quello finto sta lì, invisibile.
        var fake = new Sessions.FakePlayer();
        try { return Apart((c, name, desktop, folder) => LongOn(c, name, desktop, folder, exe, minutes, log, fake)); }
        finally { fake.Close(); }
    }

    static void LongOn(Checks c, string name, nint desktop, string folder, string exe, double minutes, string log, Sessions.FakePlayer fake)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "impostazioni.json"), """{ "version": 2, "spotify": true, "onlineLyrics": false, "wallpaper": { "on": true, "whenIdle": false } }""");
        using var shell = new Shell(desktop: desktop);
        var random = new Random(7);
        byte[] Art(int n)
        {
            var pixels = new byte[300 * 300 * 4]; var (r, g, b) = (random.Next(256), random.Next(256), random.Next(256));
            for (int i = 0; i < pixels.Length; i += 4) { int x = i / 4 % 300, y = i / 1200; bool a = (x / 60 + y / 60 + n) % 3 == 0; pixels[i] = (byte)(a ? b : x * b / 300); pixels[i + 1] = (byte)(a ? g : y * g / 300); pixels[i + 2] = (byte)(a ? r : 255 - r); pixels[i + 3] = 255; }
            string path = Path.Combine(folder, "copertina.png"); Png.Write(path, pixels, 300, 300); return File.ReadAllBytes(path);
        }
        void Next(int n) { fake.Cover(Art(n)); fake.Title("Brano sintetico " + n, "Prove", 120 + n % 60); fake.Set(n % 3 == 0 ? 40 : 1, true); }
        Next(0);
        using var run = new Live.Run(Launch(name, exe, "--dati", folder, "--soltanto", Path.GetFileNameWithoutExtension(Environment.ProcessPath)!, "--area-notifica"));
        Console.WriteLine("programma " + run.Process.Id); Console.Out.Flush();
        c.That(Live.Until(() => Children(shell).Any(), 8), "Wallpaper acceso");
        string kept = Path.Combine(folder, "sfondo.json"), cover = Path.Combine(folder, "sfondo.copertina");
        c.That(Live.Until(() => File.Exists(kept) && File.Exists(cover), 10), "L'ultima scena è su disco, con la copertina passata dal lettore" + (File.Exists(kept) ? File.Exists(cover) ? "" : ": manca la copertina" : ": manca la scena"));
        string Saved() { try { return File.Exists(kept) ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText(kept), "\"title\": *\"([^\"]*)").Groups[1].Value : ""; } catch (IOException) { return ""; } }
        // Mentre i brani cambiano la memoria va su e giù con le scene. Per sapere se qualcosa resta indietro si confronta lo stesso stato di riposo, prima e dopo.
        (double Private, int Handles, uint User) Resting()
        {
            nint tray = FindWindowW(Strofa.App.WindowClassName, null);
            Win32.PostMessageW(tray, Win32.WM_WTSSESSION_CHANGE, 7, 0);
            Thread.Sleep(13000);                          // dopo dieci secondi da fermo rende la memoria della scheda video
            run.Process.Refresh();
            var now = (run.Process.PrivateMemorySize64 / 1048576.0, run.Process.HandleCount, GetGuiResources(run.Process.Handle, 1));
            Win32.PostMessageW(tray, Win32.WM_WTSSESSION_CHANGE, 8, 0);
            return now;
        }
        for (int i = 0; i < 8; i++) { Next(1000 + i); Thread.Sleep(2500); }        // si scalda: ciò che si carica una volta sola non conta
        double Steady() { Next(2000); Thread.Sleep(8000); run.Process.Refresh(); return run.Process.PrivateMemorySize64 / 1048576.0; }
        double alone = Steady();
        var calm = Resting();
        int looked = 0;
        var seen = new HashSet<string>();
        var rows = new List<(double At, double Private, int Handles, uint Gdi, uint User)>();
        double from = Qpc.Now, sample = from + 60; int songs = 0;
        TimeSpan cpu = default;
        while (Qpc.Now - from < minutes * 60 && !run.Process.HasExited)
        {
            songs++; Next(songs);
            Thread.Sleep(4000);
            seen.Add(Saved()); looked++;
            if (songs % 4 == 0) { fake.Set(20, false); Thread.Sleep(2500); fake.Set(20, true); }
            if (songs % 7 == 0) for (int i = 0; i < 6; i++) { songs++; Next(songs); Thread.Sleep(180); }
            if (songs % 9 == 0) { fake.Set(fake.Duration, false); Thread.Sleep(3000); }                 // finito
            Thread.Sleep(2000);
            if (Qpc.Now < sample) continue;
            sample += 20;
            run.Process.Refresh();
            if (rows.Count == 0) cpu = run.Process.TotalProcessorTime;
            rows.Add((Qpc.Now - from, run.Process.PrivateMemorySize64 / 1048576.0, run.Process.HandleCount, GetGuiResources(run.Process.Handle, 0), GetGuiResources(run.Process.Handle, 1)));
            File.AppendAllText(log, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{rows[^1].At:0};{songs};{rows[^1].Private:0.0};{rows[^1].Handles};{rows[^1].Gdi};{rows[^1].User}\n"));
        }
        c.That(!run.Process.HasExited, $"Ancora in funzione dopo {(Qpc.Now - from) / 60:0.0} minuti e {songs} brani");
        c.That(seen.Count > looked * .8, $"I brani arrivano davvero sullo sfondo: guardando {looked} volte ne ha ricordati {seen.Count} diversi");
        double alone2 = Steady();
        var after2 = Resting();
        Console.WriteLine($"       fermo su un brano, prima e dopo: {alone:0} e {alone2:0} MB (dipende anche dalla scena estratta)");
        // .NET libera i fili di esecuzione conclusi solo quando ne ha qualche decina: fino a lì gli handle salgono, poi oscillano.
        // A riposo la memoria oscilla di una decina di MB da sola: la tendenza, con precisione, la misura «sfondo riposo».
        c.That(after2.Private < calm.Private + 20 && after2.Handles < calm.Handles + 80 && after2.User <= calm.User + 10,
            $"A riposo, prima e dopo {songs} brani: memoria privata {calm.Private:0} e {after2.Private:0} MB, handle {calm.Handles} e {after2.Handles}, finestre e simili {calm.User} e {after2.User}");
        if (rows.Count < 8) { c.That(false, "Troppo poche misure"); return; }
        double used = (run.Process.TotalProcessorTime - cpu).TotalSeconds / (Qpc.Now - from - rows[0].At) / Environment.ProcessorCount * 100;
        var (first, last) = (rows[..(rows.Count / 4)], rows[^(rows.Count / 4)..]);
        double before = first.Average(r => r.Private), after = last.Average(r => r.Private);
        // Qui contano le scene in dissolvenza in quell'istante, non ciò che si accumula: per questo il confronto vero è quello a riposo.
        c.That(rows.Max(r => r.Private) < 350, $"Mentre i brani cambiano di continuo: memoria privata {before:0} MB nel primo quarto, {after:0} nell'ultimo, al massimo {rows.Max(r => r.Private):0}; CPU media {used:0.00}%");
        c.That(last.Average(r => r.Handles) < first.Average(r => r.Handles) + 80, $"Handle: {first.Average(r => r.Handles):0} e poi {last.Average(r => r.Handles):0}");
        c.That(last.Max(r => r.Gdi) <= first.Max(r => r.Gdi) + 3 && last.Max(r => r.User) <= first.Max(r => r.User) + 10, $"Oggetti grafici di Windows: da {first.Max(r => r.Gdi)} e {first.Max(r => r.User)} a {last.Max(r => r.Gdi)} e {last.Max(r => r.User)}");
        c.That(Children(shell).Count() == 1, "Sul desktop c'è sempre una sola finestra");
        run.Process.Kill();                               // non ha finestre da chiudere: la chiusura regolare si prova altrove
    }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, uint* process);
    [DllImport("user32.dll")] static extern uint GetGuiResources(nint process, uint kind);

    internal static int Apart(Action<Checks, string, nint, string> body)
    {
        var checks = new Checks();
        string name = "StrofaProva" + Environment.ProcessId;
        const uint All = 0x10000000;
        nint desktop = CreateDesktopW(name, 0, 0, 0, All, 0);
        if (desktop == 0) { checks.That(false, "Il desktop di prova non si crea: " + Marshal.GetLastPInvokeError()); return checks.Result(); }
        string folder = Path.Combine(Path.GetTempPath(), "strofa-prove-i" + Environment.ProcessId);
        nint front = Win32.GetForegroundWindow();
        Exception? broken = null;
        // Un thread appartiene a un desktop: da qui in poi tutto ciò che cerca, preme e crea sta su quello di prova.
        var thread = new Thread(() =>
        {
            if (!Shell.SetThreadDesktop(desktop)) { broken = new InvalidOperationException("Il thread non cambia desktop"); return; }
            try { body(checks, name, desktop, folder); } catch (Exception error) { broken = error; }
        });
        thread.Start(); thread.Join();
        CloseDesktop(desktop);
        checks.That(broken == null, "La prova è arrivata in fondo" + (broken == null ? "" : ": " + broken));
        // Su un altro desktop non può prenderla: se è cambiata, qualcuno sta usando il PC.
        Console.WriteLine("       sul desktop vero la finestra attiva " + (Win32.GetForegroundWindow() == front ? "è rimasta la stessa" : "è cambiata: il PC è in uso"));
        try { Directory.Delete(folder, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return checks.Result();
    }

    /// <summary>
    /// Sul desktop vero, per pochi secondi. Dell'immagine del desktop si contano soltanto dei punti: non si salva e non si mostra nulla. Non si clicca,
    /// non si preme alcun tasto e non si spostano finestre: Win+D, trascinamenti e menu delle icone restano da provare a mano.
    /// </summary>
    public static int OnDesktop(string exe, string where)
    {
        var c = new Checks();
        string folder = Path.Combine(Path.GetTempPath(), "strofa-prove-v" + Environment.ProcessId), log = Path.Combine(folder, "misura.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "impostazioni.json"), $$"""{ "version": 2, "spotify": true, "onlineLyrics": false, "wallpaper": { "on": true, "where": "{{where}}", "whenIdle": false, "whenCovered": false } }""");
        var chosen = Displays.All.Where(d => where == "All" || d.Primary == (where == "Main")).ToList();
        if (chosen.Count == 0) { Console.WriteLine("non c'è uno schermo così"); return 1; }
        nint desktop = FindWindowW("Progman", null), front = Win32.GetForegroundWindow();
        List<string> Order() { var list = new List<string>(); for (nint at = GetWindow(desktop, 5); at != 0; at = GetWindow(at, 2)) list.Add(ClassOf(at)); return list; }
        var before = Order(); var area = (chosen.Find(d => d.Primary) ?? chosen[0]).Area;
        Console.WriteLine($"       schermi: {string.Join(", ", Displays.All.Select(d => d.Size + (d.Primary ? " principale" : "")))}; prima: {string.Join(" › ", before)}; altro sfondo animato: {DesktopLayer.Rival ?? "nessuno"}");
        var windows = Surroundings.Opaque(new() { Left = -32768, Top = -32768, Right = 32767, Bottom = 32767 });
        Console.WriteLine($"       finestre che coprono: {windows.Count}; schermo principale coperto: {Surroundings.Covers(windows, Displays.Main.Work)}; programma a schermo intero: {Surroundings.Game()}; inattivo da {Surroundings.Idle:0} s; a batteria: {Surroundings.OnBattery}");
        var empty = Capture(desktop, area);
        var fake = new Sessions.FakePlayer();
        fake.Title("Brano sintetico", "Prove", 60); fake.Set(5, true);
        using (var run = new Live.Run(exe, folder, "--area-notifica", "--misura", "7", log))
        {
            c.That(Live.Until(() => Order().Contains("Strofa.Sfondo"), 6), "Avviato: la finestra è nel desktop di Windows");
            Thread.Sleep(3500);
            var order = Order();
            c.That(order.IndexOf("SHELLDLL_DefView") is >= 0 and var icons && order.IndexOf("Strofa.Sfondo") == icons + 1 && order.Count(o => o == "Strofa.Sfondo") == chosen.Count && order.IndexOf("WorkerW") > icons, "Subito dietro alle icone: " + string.Join(" › ", order));
            Rect all; Win32.GetWindowRect(desktop, &all);
            var places = new List<string>();
            for (nint at = GetWindow(desktop, 5); at != 0; at = GetWindow(at, 2)) if (ClassOf(at) == "Strofa.Sfondo") { Rect r; Win32.GetWindowRect(at, &r); places.Add($"{r.Width}×{r.Height} a {r.Left},{r.Top}"); }
            c.That(places.Order().SequenceEqual(chosen.Select(d => $"{d.Area.Width}×{d.Area.Height} a {d.Area.Left},{d.Area.Top}").Order()), "Ogni schermo scelto è coperto per intero: " + string.Join(" e ", places));
            var one = Capture(desktop, area); Thread.Sleep(1200); var two = Capture(desktop, area);
            double changed = Changed(empty, one), moving = Changed(one, two);
            c.That(changed > .6, $"Il desktop mostra la scena: {changed * 100:0}% dei punti è diverso da prima");
            c.That(moving > .02, $"E si muove: {moving * 100:0}% dei punti cambia in poco più di un secondo");
            // Le icone e i loro nomi sono la parte che non cambia né accendendo né col passare del tempo, e che non è scura come la scena.
            int width = area.Width, kept = 0;
            for (int i = 0; i < one.Length; i += 4) if (one[i] + one[i + 1] + one[i + 2] > 420 && Near(empty, one, i) && Near(one, two, i)) kept++;
            Console.WriteLine($"       punti chiari rimasti identici, cioè icone e nomi ancora davanti: {kept}");
            // Su uno schermo secondario di solito non ci sono icone: lì contano l'ordine delle finestre e che cosa trova il mouse.
            if (where != "Second") c.That(kept > 200, "Le icone sono ancora davanti");
            var under = new Dictionary<string, int>();
            for (int y = 20; y < area.Height; y += 40)
                for (int x = 20; x < area.Width; x += 40) { string at = ClassOf(WindowFromPoint((long)(area.Top + y) << 32 | (uint)(area.Left + x))); under[at] = under.GetValueOrDefault(at) + 1; }
            c.That(!under.ContainsKey("Strofa.Sfondo") && under.GetValueOrDefault("SysListView32") > 0, "Che cosa trova il mouse, su una griglia di punti: " + string.Join(", ", under.OrderByDescending(u => u.Value).Select(u => u.Key + " " + u.Value)) + ". Mai lo sfondo; sul desktop libero, le icone");
            uint active; GetWindowThreadProcessId(Win32.GetForegroundWindow(), &active);
            c.That(active != run.Process.Id, Win32.GetForegroundWindow() == front ? "La finestra attiva è rimasta la stessa" : "La finestra attiva è cambiata, ma non è di Strofa: qualcuno sta usando il PC");
            c.That(run.Process.WaitForExit(12000), "Si chiude da solo");
        }
        Thread.Sleep(300);
        c.That(!Order().Contains("Strofa.Sfondo") && Order().SequenceEqual(before), "Il desktop ha di nuovo solo le finestre di prima");
        double left = Changed(empty, Capture(desktop, area));
        Console.WriteLine($"       differenza da prima, a programma chiuso: {left * 100:0}% (un altro sfondo animato si muove da sé)");
        foreach (var line in File.ReadAllLines(log).Where(l => l.StartsWith("CPU") || l.StartsWith("wallpaper"))) Console.WriteLine("       " + line);
        fake.Close();
        Directory.Delete(folder, true);
        return c.Result();
    }

    static bool Near(byte[] a, byte[] b, int i) => Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) < 12;
    static double Changed(byte[] a, byte[] b) { int n = 0; for (int i = 0; i < a.Length; i += 4) if (!Near(a, b, i)) n++; return n / (a.Length / 4.0); }

    /// <summary>I punti di un'area del desktop, in memoria e basta.</summary>
    static byte[] Capture(nint shell, Rect area)
    {
        Rect all; Win32.GetWindowRect(shell, &all);
        var info = new Header { Size = sizeof(Header), Width = all.Width, Height = -all.Height, Planes = 1, Bits = 32 };
        void* bits;
        nint dc = CreateCompatibleDC(0), image = CreateDIBSection(dc, &info, 0, &bits, 0, 0), old = SelectObject(dc, image);
        PrintWindow(shell, dc, 2);
        var pixels = new byte[area.Width * area.Height * 4];
        for (int y = 0; y < area.Height; y++) Marshal.Copy((nint)bits + (int)(((y + area.Top - all.Top) * (long)all.Width + area.Left - all.Left) * 4), pixels, y * area.Width * 4, area.Width * 4);
        SelectObject(dc, old); DeleteObject(image); DeleteDC(dc);
        return pixels;
    }

    static void OnIt(Checks c, string name, nint desktop, string exe, string audio, string folder)
    {
        Directory.CreateDirectory(folder);
        string settings = Path.Combine(folder, "impostazioni.json"), log = Path.Combine(folder, "misura.txt");
        File.WriteAllText(settings, """{ "version": 2, "spotify": false, "onlineLyrics": false, "wallpaper": { "whenIdle": false } }""");      // chi prova può non essere al PC
        bool Kept(string what) => string.Concat(File.ReadAllText(settings).Where(x => !char.IsWhiteSpace(x))).Contains(what);
        using var shell = new Shell(desktop: desktop);
        nint[] Ours() => [.. Children(shell)];
        bool Placed() => Order(shell) == "SHELLDLL_DefView › Strofa.Sfondo › WorkerW";

        // ---- con il pannello, come la prima volta
        using (var run = new Live.Run(Launch(name, exe, "--dati", folder, "--soltanto", "Prove", audio)))
        {
            var panel = run.Await(Live.PanelTitle, 10);
            c.That(panel != null && Ours().Length == 0, "Primo avvio: si apre il pannello, e nessuno sfondo");
            if (panel == null) return;
            panel.Click("Impostazioni"); Live.Until(() => panel.Find("Wallpaper") != null, 3);
            panel.Click("Wallpaper"); Live.Until(() => panel.Find("Wallpaper attivo") != null, 3);
            panel.Click("Wallpaper attivo");
            c.That(Live.Until(Placed, 5), "Un clic sull'interruttore: " + Order(shell));
            nint window = Ours()[0];
            Live.Until(() => IsWindowVisible(window), 3);
            Rect r; Win32.GetWindowRect(window, &r);
            var main = Displays.Main.Area;
            c.That((r.Left, r.Top, r.Width, r.Height) == (main.Left, main.Top, main.Width, main.Height) && IsWindowVisible(window), $"Visibile, grande quanto lo schermo principale: {r.Width}×{r.Height}");
            uint ex = (uint)Win32.GetWindowLongPtrW(window, Win32.GWL_EXSTYLE);
            c.That((ex & Win32.WS_EX_NOACTIVATE) != 0 && (ex & Win32.WS_EX_TRANSPARENT) != 0 && GetParent(window) == shell.Desktop, "Figlia del desktop, trasparente al mouse e non attivabile: fuori da barra delle applicazioni e Alt+Tab");
            c.That(!run.Windows().Exists(w => w.Handle == window), "Non compare tra le finestre del programma");
            c.That(Live.Until(() => Kept("\"wallpaper\":{\"on\":true"), 3), "La scelta è su disco");
            panel.Close(); Thread.Sleep(800);
            c.That(!run.Process.HasExited && Placed() && run.Find(Live.PanelTitle) == null, "Chiuso il pannello, il wallpaper continua");
            // Un secondo avvio riapre il pannello di quello in funzione.
            using (var again = Launch(name, exe, "--dati", folder, "--soltanto", "Prove")) c.That(again.WaitForExit(8000) && run.Await(Live.PanelTitle, 4) != null, "Avviato di nuovo: ricompare il pannello, senza una seconda copia");
            using (var quiet = Launch(name, exe, "--dati", folder, "--soltanto", "Prove", "--area-notifica")) c.That(quiet.WaitForExit(8000) && Ours().Length == 1, "Avviato da Windows quando è già aperto: non succede nulla");
            panel = run.Await(Live.PanelTitle, 3);
            panel?.Click("Wallpaper attivo");
            c.That(Live.Until(() => Ours().Length == 0, 2), "Spento dal pannello: la finestra non c'è più");
            panel?.Click("Wallpaper attivo"); Live.Until(Placed, 5);
            Thread.Sleep(3500);                            // l'ultima scena arriva su disco
            // Si toglie la corrente al programma: il desktop deve restare pulito e la prossima volta si riparte.
            run.Process.Kill(); run.Process.WaitForExit(3000);
            c.That(Live.Until(() => Ours().Length == 0, 3), "Interrotto di colpo: sul desktop non resta nulla");
        }

        // ---- avviato da Windows, solo accanto all'orologio, mentre il desktop cambia
        using (var run = new Live.Run(Launch(name, exe, "--dati", folder, "--soltanto", "Prove", "--area-notifica", "--misura", "34", log)))
        {
            double begun = Qpc.Now;
            void At(double seconds) { while (Qpc.Now - begun < seconds) Thread.Sleep(10); }
            c.That(Live.Until(Placed, 8), $"Avvio silenzioso: lo sfondo torna dopo {Qpc.Now - begun:0.0} s");
            c.That(run.Find(Live.PanelTitle) == null, "Nessun pannello");
            At(12);
            shell.Crash();
            c.That(Live.Until(() => Ours().Length == 0, 2) && !run.Process.HasExited, "Esplora risorse si chiude: il programma resta vivo");
            At(15);
            shell.Return();
            nint tray = FindWindowW(Strofa.App.WindowClassName, null);
            Win32.PostMessageW(tray, Win32.RegisterWindowMessageW("TaskbarCreated"), 0, 0);
            double back = Qpc.Now;
            c.That(Live.Until(Placed, 5), $"Riparte: lo sfondo torna da solo dopo {(Qpc.Now - back) * 1000:0} ms");
            At(20);
            // Una finestra vera grande quanto ogni schermo: da lì in poi si copre tutto, un gioco compreso.
            var over = new List<nint>();
            foreach (var d in Displays.All) over.Add(Win32.CreateWindowExW(Win32.WS_EX_TOOLWINDOW, "Static", "copertura", Win32.WS_POPUP | 0x10000000, d.Area.Left, d.Area.Top, d.Area.Width, d.Area.Height, 0, 0, 0, 0));
            At(26);
            foreach (nint w in over) Win32.DestroyWindow(w);
            At(31);
            Win32.PostMessageW(tray, Win32.WM_WTSSESSION_CHANGE, 7, 0);     // blocco della sessione
            At(36);
            Win32.PostMessageW(tray, Win32.WM_WTSSESSION_CHANGE, 8, 0);
            c.That(run.Process.WaitForExit(12000), "Finita la misura, si chiude da solo");
            c.That(Ours().Length == 0 && Kept("\"wallpaper\":{\"on\":true"), "Chiudendo, il desktop è pulito e la preferenza resta accesa");
            var line = File.ReadAllLines(log).First(l => l.StartsWith("wallpaper"));
            var perSecond = line[(line.IndexOf(':') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            Console.WriteLine("       " + line + "\n       " + File.ReadAllLines(log).First(l => l.StartsWith("CPU")));
            // La misura parte 5 secondi dopo l'avvio del programma: gli istanti qui sotto hanno un secondo di margine per lato.
            int Between(double from, double to) => perSecond.Skip((int)(from - 5)).Take((int)(to - from)).Sum();
            double fine = Between(7, 11) / 4.0;
            c.That(fine is > 24 and < 31, $"A desktop libero: {fine:0.0} fotogrammi al secondo");
            c.That(Between(13, 14) == 0, "Senza desktop: nessun fotogramma");
            c.That(Between(17, 19) > 40, "Con il desktop nuovo riprende");
            c.That(Between(22, 25) == 0, "Schermi coperti: nessun fotogramma");
            c.That(Between(28, 30) > 40, "Scoperti: riprende");
            c.That(Between(33, 35) == 0, "Sessione bloccata: nessun fotogramma");
            c.That(perSecond[^2] > 15, "Sbloccata: riprende");
        }
    }
}
