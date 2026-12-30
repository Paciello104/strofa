using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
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

/// <summary>Il programma intero con lo sfondo acceso, su un desktop finto fuori dagli schermi: quello vero non si tocca.</summary>
static unsafe partial class Walls
{
    [DllImport("user32.dll")] static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll")] static extern int GetMessageW(Win32.Message* message, nint window, uint from, uint to);
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    /// <summary>
    /// Fa la parte di Esplora risorse, nel suo thread: una finestra con le icone e lo sfondo di Windows. Si può far sparire e ricomparire, cosa che con quello
    /// vero vorrebbe dire chiudere il desktop di chi lavora.
    /// </summary>
    internal sealed class Shell : IDisposable
    {
        const uint WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000;
        public const int Away = -30000;                   // lontano da ogni schermo vero
        readonly Thread _thread;
        readonly System.Collections.Concurrent.ConcurrentQueue<Action> _work = new();
        uint _id;
        public nint Desktop, Icons, Back, Holder;
        /// <summary>La finestra in cui deve finire lo sfondo.</summary>
        public nint Parent => _merged ? Desktop : Back;
        readonly bool _merged, _isolated;
        [DllImport("user32.dll")] public static extern bool SetThreadDesktop(nint desktop);

        /// <param name="merged">Vero per la disposizione di Windows 11 24H2 e successivi; falso per quella di prima.</param>
        /// <param name="desktop">Il desktop di Windows in cui farle vivere; zero per quello di chi chiama, e allora stanno fuori dagli schermi.</param>
        public Shell(bool merged = true, nint desktop = 0)
        {
            (_merged, _isolated) = (merged, desktop != 0);
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                if (desktop != 0) SetThreadDesktop(desktop);
                foreach (var name in new[] { "SHELLDLL_DefView", "WorkerW", "Progman" })
                    fixed (char* n = name) { var type = new Win32.WindowClass { Proc = &Proc, Instance = Win32.GetModuleHandleW(0), Name = n }; Win32.RegisterClassW(&type); }
                Win32.Message message;
                Win32.PeekMessageW(&message, 0, 0, 0, 0);
                _id = GetCurrentThreadId();
                Make();
                ready.Set();
                while (GetMessageW(&message, 0, 0, 0) > 0)
                {
                    if (message.Window == 0) { while (_work.TryDequeue(out var action)) action(); continue; }
                    Win32.DispatchMessageW(&message);
                }
                Break();
            }) { IsBackground = true, Name = "Desktop finto" };
            _thread.Start();
            ready.Wait();
            if (!_isolated) DesktopLayer.Pretend = () => Desktop;
        }

        void Make()
        {
            nint Child(string type, nint parent) => Win32.CreateWindowExW(0, type, "", WS_CHILD | WS_VISIBLE, 0, 0, 6000, 3000, parent, 0, Win32.GetModuleHandleW(0), 0);
            nint Top(string type, uint more = 0) => Win32.CreateWindowExW(more | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW, type, "Desktop finto", Win32.WS_POPUP | (_isolated ? WS_VISIBLE : 0), _isolated ? 0 : Away, _isolated ? 0 : Away, 6000, 3000, 0, 0, Win32.GetModuleHandleW(0), 0);
            if (!_merged)
            {
                // Com'era prima della 24H2: tre finestre separate, con quella dello sfondo subito dietro a quella delle icone.
                (Desktop, Back, Holder) = (Top("Progman"), Top("WorkerW"), Top("WorkerW"));
                Win32.SetWindowPos(Back, Holder, 0, 0, 0, 0, 0x13);
                Icons = Child("SHELLDLL_DefView", Holder);
                return;
            }
            Desktop = Top("Progman", Win32.WS_EX_NOREDIRECTIONBITMAP);
            Back = Child("WorkerW", Desktop);
            Icons = Child("SHELLDLL_DefView", Desktop);
            Win32.SetWindowPos(Icons, 0, 0, 0, 0, 0, 0x13);
        }

        public void Do(Action action) { using var done = new ManualResetEventSlim(); _work.Enqueue(() => { action(); done.Set(); }); PostThreadMessageW(_id, 0x8001, 0, 0); done.Wait(3000); }
        /// <summary>Esplora risorse si chiude: con il desktop se ne vanno anche le finestre che ci stanno dentro.</summary>
        public void Crash() => Do(Break);
        void Break() { if (!_merged) { Win32.DestroyWindow(Holder); Win32.DestroyWindow(Back); } Win32.DestroyWindow(Desktop); Desktop = 0; }
        public void Return() => Do(Make);
        public void Dispose() { DesktopLayer.Pretend = null; PostThreadMessageW(_id, Win32.WM_QUIT, 0, 0); _thread.Join(2000); }

        [UnmanagedCallersOnly] static nint Proc(nint window, uint message, nint w, nint l) => Win32.DefWindowProcW(window, message, w, l);
    }

    internal static Display Fake(string id, int x, int y, int w, int h, bool primary = false, double hertz = 60) =>
        new(id, id, new() { Left = Shell.Away + x, Top = Shell.Away + y, Right = Shell.Away + x + w, Bottom = Shell.Away + y + h },
            new() { Left = Shell.Away + x, Top = Shell.Away + y, Right = Shell.Away + x + w, Bottom = Shell.Away + y + h - 40 }, primary, hertz);

    /// <summary>Il programma con lo sfondo, su schermi e desktop finti.</summary>
    internal sealed class Rig : IDisposable
    {
        public readonly string Folder;
        public readonly Store Store;
        public readonly Shell Shell;
        public App App;
        public Wallpaper Wall => App.Wallpaper;
        public WallSettings S => App.Settings.Wallpaper;
        public List<Display> Screens = [Fake("uno", 0, 0, 1280, 720, true)];
        readonly string _name = "Strofa · prova sfondo " + Environment.ProcessId;
        /// <summary>Manda al programma un messaggio come farebbe Windows.</summary>
        public void Say(uint message, nint w = 0, nint l = 0) => Win32.PostMessageW(FindWindowW(App.WindowClassName, _name), message, w, l);

        public Rig(string name, bool merged = true, Action<Settings>? more = null, string[]? players = null, nint desktop = 0)
        {
            Folder = Path.Combine(Path.GetTempPath(), $"strofa-prove-w{Environment.ProcessId}-{name}");
            Store = new Store(Folder);
            var settings = new Settings { Spotify = players != null, OnlineLyrics = false, Studio = new() { Visible = false } };
            more?.Invoke(settings);
            Store.Save(settings);
            Shell = new(merged, desktop);
            Displays.Pretend = () => Screens;
            Displays.Forget();
            Surroundings.PretendWindows = () => [];
            (Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (false, 0, false);
            App = new App(Store, players ?? [], null, _name);
            App.Player.Silent = true;
        }

        /// <summary>Un'altra copia del programma sugli stessi dati, come dopo un riavvio.</summary>
        public void Restart(string[]? players = null) { App.Dispose(); App = new App(Store, players ?? [], null, _name); App.Player.Silent = true; }

        /// <summary>Fa girare il programma come il suo ciclo: dorme quanto gli si dice di dormire.</summary>
        public void Turn(double seconds, Action? each = null)
        {
            Win32.Message message;
            for (double until = Qpc.Now + seconds; Qpc.Now < until;)
            {
                while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                double wait = App.Tick();
                each?.Invoke();
                Thread.Sleep((int)Math.Clamp(wait * 1000, 1, 15));
            }
        }
        public bool Until(Func<bool> reached, double seconds = 4)
        {
            for (double until = Qpc.Now + seconds; Qpc.Now < until;) { Turn(.03); if (reached()) return true; }
            return reached();
        }
        public void On() { Wall.Set(true); Until(() => Wall.State != WallState.Waiting); }
        /// <summary>Fotogrammi disegnati in un certo tempo.</summary>
        public double Rate(double seconds) { int from = Wall.Frames; double at = Qpc.Now; Turn(seconds); return (Wall.Frames - from) / (Qpc.Now - at); }

        public void Dispose()
        {
            App.Dispose();
            Shell.Dispose();
            Displays.Pretend = null; Displays.Forget();
            (Surroundings.PretendWindows, Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (null, null, null, null);
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }

    // ------------------------------------------------------------ immagini a confronto

    static double Average(byte[] image) { double sum = 0; for (int i = 0; i < image.Length; i += 4) sum += image[i] + image[i + 1] + image[i + 2]; return sum / (image.Length / 4 * 3); }
    internal static double Differs(byte[] a, byte[] b) { double sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]); return sum / a.Length; }
    /// <summary>Il canale più forte, in media: per una copertina di un colore solo, dice di chi è la scena.</summary>
    static Vector3 Tint(byte[] image) { Vector3 sum = default; for (int i = 0; i < image.Length; i += 4) sum += new Vector3(image[i + 2], image[i + 1], image[i]); return sum / (image.Length / 4); }

    /// <summary>Un brano di prova: silenzio, qualche frase inventata, una copertina di un colore solo.</summary>
    internal static string Track(string folder, string name, (byte R, byte G, byte B) color, double seconds, string? lyrics = null)
    {
        folder = Path.Combine(folder, name);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + ".wav");
        Song.WriteSignals(path, (int)Math.Ceiling(seconds), 44100);
        File.WriteAllText(Path.ChangeExtension(path, ".lrc"), lyrics ?? $"[ti:{name}]\n[ar:Prove]\n[00:01.00]la prima frase di {name}\n[00:04.00]la seconda frase\n[00:07.00]la terza frase\n[00:10.00]la quarta frase\n");
        var pixels = new byte[256 * 256 * 4];
        for (int i = 0; i < pixels.Length; i += 4) { float k = .6f + .4f * (i / 4 % 256) / 255f; (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)(color.B * k), (byte)(color.G * k), (byte)(color.R * k), 255); }
        Png.Write(Path.Combine(folder, "cover.png"), pixels, 256, 256);
        return path;
    }

    static readonly (byte, byte, byte) Red = (230, 40, 30), Blue = (30, 60, 235), Green = (30, 200, 60);
}
