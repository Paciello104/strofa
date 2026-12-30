using System.Runtime.InteropServices;
using static Strofa.Native.Win32;

namespace Strofa.Native;

/// <summary>
/// Che cosa succede attorno allo sfondo: quali schermi sono coperti, se si gioca, se il PC va a batteria. Si guarda soltanto dove stanno le finestre,
/// mai che cosa contengono, e non si tocca nessun altro programma.
/// </summary>
static unsafe class Surroundings
{
    [DllImport("user32.dll")] static extern bool EnumWindows(delegate* unmanaged<nint, nint, int> each, nint data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, uint attribute, void* value, uint size);
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(LastInput* info);
    [DllImport("kernel32.dll")] static extern uint GetTickCount();
    [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte Line, Battery, Percent, Saver; public uint Life, Full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(PowerStatus* status);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, char* name, int size);

    static readonly List<Rect> _opaque = [];
    static Rect _near;

    /// <summary>Solo per le prove: finge finestre, batteria e inattività.</summary>
    internal static Func<List<Rect>>? PretendWindows { get; set; }
    internal static bool? PretendBattery { get; set; }
    internal static double? PretendIdle { get; set; }
    internal static bool? PretendGame { get; set; }

    /// <summary>I rettangoli delle finestre che nascondono davvero ciò che hanno dietro.</summary>
    /// <param name="near">La zona che interessa: delle finestre che stanno altrove non si chiede altro.</param>
    public static List<Rect> Opaque(Rect near)
    {
        if (PretendWindows is { } pretend) return pretend();
        _opaque.Clear();
        _near = near;
        EnumWindows(&Each, 0);
        return _opaque;
    }

    [UnmanagedCallersOnly]
    static int Each(nint window, nint _)
    {
        const uint Cloaked = 14, Frame = 9;
        Rect rect;
        // Prima ciò che costa poco: chiedere al compositore di Windows è di gran lunga la parte più lenta, e quasi nessuna finestra ci arriva.
        if (!IsWindowVisible(window) || IsIconic(window) || !GetWindowRect(window, &rect) || !Wide(rect) || Displays.Shared(rect, _near) == 0) return 1;
        if (!Solid((uint)GetWindowLongPtrW(window, GWL_EXSTYLE), (uint)GetWindowLongPtrW(window, GWL_STYLE), Fixed(window))) return 1;
        int cloaked = 0;
        if (DwmGetWindowAttribute(window, Cloaked, &cloaked, 4) == 0 && cloaked != 0) return 1;       // su un altro desktop virtuale, o un'app sospesa
        Rect inner;
        if (DwmGetWindowAttribute(window, Frame, &inner, (uint)sizeof(Rect)) == 0) rect = inner;
        if (!Wide(rect) || IsShell(window)) return 1;
        _opaque.Add(rect);
        return 1;
    }

    static bool Wide(Rect r) => r.Width >= 200 && r.Height >= 150;

    /// <summary>
    /// Vero se una finestra con questi stili nasconde ciò che ha dietro. Nel dubbio no, e si continua a disegnare: uno sfondo fermo dietro a un overlay
    /// trasparente si vedrebbe, qualche fotogramma in più no.
    /// </summary>
    /// <param name="plain">Per una finestra a strati: vero se Windows la compone tutta con la stessa opacità, piena.</param>
    internal static bool Solid(uint ex, uint style, bool plain)
    {
        const uint Caption = 0x00C00000;
        if ((ex & WS_EX_TRANSPARENT) != 0) return false;                       // il mouse la attraversa: è un overlay
        // Diversi programmi normali si dichiarano a strati pur essendo opachi: li si riconosce dalla barra del titolo.
        if ((ex & WS_EX_LAYERED) != 0) return plain && (style & Caption) == Caption;
        return (ex & WS_EX_NOREDIRECTIONBITMAP) == 0 || (ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) == 0;
    }

    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(nint window, uint* key, byte* alpha, uint* flags);
    static bool Fixed(nint window) { uint key, flags; byte alpha; return GetLayeredWindowAttributes(window, &key, &alpha, &flags) && flags == 2 && alpha == 255; }

    /// <summary>Il desktop stesso, che è una finestra grande quanto tutti gli schermi.</summary>
    static bool IsShell(nint window)
    {
        char* name = stackalloc char[32];
        var type = new ReadOnlySpan<char>(name, GetClassNameW(window, name, 32));
        return type.SequenceEqual("Progman") || type.SequenceEqual("WorkerW");
    }

    /// <summary>Vero se quei rettangoli, insieme, non lasciano vedere nulla di un'area.</summary>
    public static bool Covers(IReadOnlyList<Rect> windows, Rect area)
    {
        // Si toglie ogni finestra da ciò che resta scoperto: quando non resta nulla, l'area è coperta.
        var left = new List<Rect> { area };
        foreach (var w in windows)
        {
            for (int i = left.Count - 1; i >= 0; i--)
            {
                var r = left[i];
                if (w.Left >= r.Right || w.Right <= r.Left || w.Top >= r.Bottom || w.Bottom <= r.Top) continue;
                left.RemoveAt(i);
                int top = Math.Max(r.Top, w.Top), bottom = Math.Min(r.Bottom, w.Bottom);
                if (top > r.Top) left.Add(r with { Bottom = top });
                if (bottom < r.Bottom) left.Add(r with { Top = bottom });
                if (w.Left > r.Left) left.Add(new() { Left = r.Left, Top = top, Right = w.Left, Bottom = bottom });
                if (w.Right < r.Right) left.Add(new() { Left = w.Right, Top = top, Right = r.Right, Bottom = bottom });
            }
            // Le finestre ingrandite lasciano a volte una fessura di pochi punti: non è uno schermo visibile.
            if (left.TrueForAll(r => r.Width < 4 || r.Height < 4)) return true;
        }
        return false;
    }

    /// <summary>Vero se in primo piano c'è un programma a schermo intero. Windows non dice se è un gioco o un video.</summary>
    /// <param name="own">Finestre di Strofa: il suo visualizzatore a schermo intero non conta.</param>
    public static bool Game(params nint[] own)
    {
        if (PretendGame is { } pretend) return pretend;
        const int Busy = 2, Exclusive = 3;
        int state;
        return SHQueryUserNotificationState(&state) == 0 && state is Busy or Exclusive && Array.IndexOf(own, GetForegroundWindow()) < 0;
    }

    /// <summary>Da quanti secondi nessuno tocca mouse e tastiera.</summary>
    public static double Idle
    {
        get
        {
            if (PretendIdle is { } pretend) return pretend;
            var info = new LastInput { Size = (uint)sizeof(LastInput) };
            return GetLastInputInfo(&info) ? (GetTickCount() - info.Time) / 1000.0 : 0;
        }
    }

    /// <summary>Vero se il PC va a batteria, o se in Windows è acceso il risparmio energetico.</summary>
    public static bool OnBattery
    {
        get
        {
            if (PretendBattery is { } pretend) return pretend;
            PowerStatus status;
            return GetSystemPowerStatus(&status) && (status.Line == 0 || status.Saver == 1);
        }
    }

    // ------------------------------------------------------------ quando guardare di nuovo

    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint from, uint to, nint module, delegate* unmanaged<nint, uint, nint, int, int, uint, uint, void> proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    static readonly nint[] _hooks = new nint[2];
    static Action? _changed;

    /// <summary>
    /// Avvisa quando passa in primo piano un'altra finestra, o quando se ne riduce una a icona: il desktop può essere tornato visibile. Windows manda l'avviso
    /// a questo programma, senza inserire nulla negli altri.
    /// </summary>
    public static void Watch(Action? changed)
    {
        const uint Foreground = 3, Minimize = 0x16, Restore = 0x17, OutOfContext = 0;
        for (int i = 0; i < 2; i++) { if (_hooks[i] != 0) UnhookWinEvent(_hooks[i]); _hooks[i] = 0; }
        if ((_changed = changed) == null) return;
        _hooks[0] = SetWinEventHook(Foreground, Foreground, 0, &OnEvent, 0, 0, OutOfContext);
        _hooks[1] = SetWinEventHook(Minimize, Restore, 0, &OnEvent, 0, 0, OutOfContext);
    }

    [UnmanagedCallersOnly]
    static void OnEvent(nint hook, uint what, nint window, int item, int child, uint thread, uint time) => _changed?.Invoke();

    // ------------------------------------------------------------ sessione e schermi spenti

    [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(nint window, uint flags);
    [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(nint window);
    [DllImport("user32.dll")] static extern nint RegisterPowerSettingNotification(nint recipient, Guid* setting, uint flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(nint handle);
    static nint _power;

    /// <summary>Chiede a Windows di dire a una finestra quando si blocca la sessione e quando si spengono gli schermi.</summary>
    public static void Tell(nint window)
    {
        Guid display = new("6fe69556-704a-47a0-8f24-c28d936fda47");
        WTSRegisterSessionNotification(window, 0);
        _power = RegisterPowerSettingNotification(window, &display, 0);
    }

    public static void Hush(nint window)
    {
        WTSUnRegisterSessionNotification(window);
        if (_power != 0) UnregisterPowerSettingNotification(_power);
        _power = 0;
    }
}
