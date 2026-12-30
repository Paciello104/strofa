using System.Runtime.InteropServices;

namespace Strofa.Native;

[StructLayout(LayoutKind.Sequential)]
struct Rect
{
    public int Left, Top, Right, Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
}

/// <summary>Le sole funzioni di Windows che il programma usa per finestre, menu e attese.</summary>
static unsafe partial class Win32
{
    public const uint
        WM_DESTROY = 0x2, WM_MOVE = 0x3, WM_SIZE = 0x5, WM_ACTIVATE = 0x6, WM_CLOSE = 0x10, WM_SYSCOLORCHANGE = 0x15, WM_SETTINGCHANGE = 0x1A, WM_FONTCHANGE = 0x1D, WM_SETCURSOR = 0x20, WM_GETMINMAXINFO = 0x24, WM_GETOBJECT = 0x3D, WM_DISPLAYCHANGE = 0x7E,
        WM_NCHITTEST = 0x84, WM_KEYDOWN = 0x100, WM_CHAR = 0x102, WM_TIMER = 0x113, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_MOUSEWHEEL = 0x20A, WM_CAPTURECHANGED = 0x215, WM_MOUSELEAVE = 0x2A3, WM_LBUTTONDBLCLK = 0x203, WM_RBUTTONUP = 0x205, WM_SYSKEYDOWN = 0x104,
        WM_ENTERMENULOOP = 0x211, WM_EXITMENULOOP = 0x212, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232, WM_DROPFILES = 0x233,
        WM_DPICHANGED = 0x2E0, WM_HOTKEY = 0x312, WM_POWERBROADCAST = 0x218, WM_WTSSESSION_CHANGE = 0x2B1, WM_QUIT = 0x12, WM_TRAY = 0x8001;

    public const uint
        WS_POPUP = 0x80000000, WS_OVERLAPPEDWINDOW = 0x00CF0000, WS_VISIBLE = 0x10000000,
        WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000,
        WS_EX_NOREDIRECTIONBITMAP = 0x200000, WS_EX_NOACTIVATE = 0x08000000;

    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
    public const uint MF_STRING = 0, MF_GRAYED = 1, MF_CHECKED = 8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800;

    [StructLayout(LayoutKind.Sequential)] public struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowClass { public uint Style; public delegate* unmanaged<nint, uint, nint, nint, nint> Proc; public int A, B; public nint Instance, Icon, Cursor, Background; public char* Menu, Name; }

    [StructLayout(LayoutKind.Sequential)] public struct MonitorInfo { public uint Size; public Rect Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] public struct MinMax { public int A, B, MaxW, MaxH, MaxX, MaxY, MinW, MinH, TrackW, TrackH; }

    [StructLayout(LayoutKind.Sequential)]
    public struct TrayIcon
    {
        public uint Size; public nint Window; public uint Id, Flags, Callback; public nint Icon; public fixed char Tip[128];
        public uint State, StateMask; public fixed char Info[256]; public uint Version; public fixed char InfoTitle[64]; public uint InfoFlags; public Guid Guid; public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct OpenFileName
    {
        public uint Size; public nint Owner, Instance; public char* Filter, CustomFilter; public uint MaxCustom, FilterIndex; public char* File; public uint MaxFile;
        public char* FileTitle; public uint MaxTitle; public char* InitialDir, Title; public uint Flags; public ushort FileOffset, Extension; public char* DefaultExt;
        public nint CustomData, Hook; public char* Template; public nint Reserved; public uint Reserved2, FlagsEx;
    }

    [DllImport("user32.dll")] public static extern ushort RegisterClassW(WindowClass* type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateWindowExW(uint extended, string type, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] public static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] public static extern bool PeekMessageW(Message* message, nint window, uint from, uint to, uint remove);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(Message* message);
    [DllImport("user32.dll")] public static extern nint DispatchMessageW(Message* message);
    [DllImport("user32.dll")] public static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] public static extern uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint milliseconds, uint mask, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetWindowTextW(nint window, string text);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint window, Rect* rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(nint window, Rect* rect);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] public static extern nint MonitorFromRect(Rect* rect, uint flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfoW(nint monitor, MonitorInfo* info);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern nint SetTimer(nint window, nint id, uint milliseconds, nint callback);
    [DllImport("user32.dll")] public static extern bool KillTimer(nint window, nint id);
    [DllImport("user32.dll")] public static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32.dll")] public static extern nint SetCursor(nint cursor);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(int* point);
    [DllImport("user32.dll")] public static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(nint menu, uint flags, nint id, string? text);
    [DllImport("user32.dll")] public static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, void* rect);
    [DllImport("user32.dll")] public static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(uint process);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string type, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int MessageBoxW(nint owner, string text, string title, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] public static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] public static extern nint LoadIconW(nint instance, nint name);
    [DllImport("shell32.dll")] public static extern bool Shell_NotifyIconW(uint action, TrayIcon* icon);
    [DllImport("shell32.dll")] public static extern void DragAcceptFiles(nint window, bool accept);
    [DllImport("shell32.dll")] public static extern uint DragQueryFileW(nint drop, uint index, char* path, uint size);
    [DllImport("shell32.dll")] public static extern void DragFinish(nint drop);
    [DllImport("comdlg32.dll")] static extern bool GetOpenFileNameW(OpenFileName* data);
    [DllImport("comdlg32.dll")] static extern bool GetSaveFileNameW(OpenFileName* data);
    [DllImport("user32.dll")] public static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern short GetKeyState(int key);
    [DllImport("user32.dll")] public static extern bool ScreenToClient(nint window, int* point);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] public static extern bool IsIconic(nint window);

    [StructLayout(LayoutKind.Sequential)] struct TrackMouse { public uint Size, Flags; public nint Window; public uint Time; }
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(TrackMouse* track);
    /// <summary>Chiede a Windows un solo WM_MOUSELEAVE, quando il mouse uscirà dalla finestra.</summary>
    public static bool TrackLeave(nint window) { const uint Leave = 2; var track = new TrackMouse { Size = (uint)sizeof(TrackMouse), Flags = Leave, Window = window }; return TrackMouseEvent(&track); }
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint window);
    [StructLayout(LayoutKind.Sequential)] public struct Placement { public uint Size, Flags, Show; public int MinX, MinY, MaxX, MaxY; public Rect Normal; }
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(nint window, Placement* placement);
    [DllImport("user32.dll")] public static extern nint WindowFromPoint(long point);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(nint window, int* point);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(int* state);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(nint dc, Rect* clip, delegate* unmanaged<nint, nint, Rect*, nint, int> each, nint data);
    [DllImport("user32.dll")] static extern bool OpenClipboard(nint window);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern nint GetClipboardData(uint format);
    [DllImport("kernel32.dll")] static extern void* GlobalLock(nint memory);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(nint memory);

    /// <summary>Testo negli appunti: si legge solo quando l'utente chiede di incollare.</summary>
    public static string? PasteText(nint window)
    {
        if (!OpenClipboard(window)) return null;
        try
        {
            nint memory = GetClipboardData(13);
            if (memory == 0) return null;
            var text = (char*)GlobalLock(memory);
            if (text == null) return null;
            var result = new string(text);
            GlobalUnlock(memory);
            return result;
        }
        finally { CloseClipboard(); }
    }

    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint window, uint attribute, int* value, uint size);
    [DllImport("kernel32.dll")] public static extern nint GetModuleHandleW(nint name);
    [DllImport("kernel32.dll")] public static extern nint CreateWaitableTimerExW(nint security, nint name, uint flags, uint access);
    [DllImport("kernel32.dll")] public static extern bool SetWaitableTimer(nint timer, long* due, int period, nint callback, nint argument, bool resume);

    /// <param name="filter">Coppie descrizione e modello separate da '|', per esempio "Audio|*.mp3;*.flac".</param>
    /// <param name="saveAs">Nome proposto per un file da scrivere: il percorso restituito ha sempre la sua estensione, e se il file esiste già l'utente ha accettato di sostituirlo.</param>
    public static string? ChooseFile(nint owner, string title, string filter, string? saveAs = null) => ChooseFiles(owner, title, filter, saveAs, false) is [var path, ..] ? path : null;

    /// <summary>Come <see cref="ChooseFile"/>, ma se ne possono scegliere tanti insieme. Vuoto se si annulla.</summary>
    public static string[] ChooseFiles(nint owner, string title, string filter, string? saveAs = null, bool many = true)
    {
        const uint MustExist = 0x1000, AskOverwrite = 2, KeepFolder = 0x8, HideReadOnly = 0x4, Many = 0x200, Explorer = 0x80000;
        const int Room = 65536, Plain = 1024;             // con centinaia di file scelti insieme i nomi occupano molto
        var buffer = new char[many ? Room : Plain];
        if (saveAs != null) (saveAs.Length > 255 ? saveAs[..255] : saveAs).CopyTo(buffer);
        var extension = Path.GetExtension(saveAs) ?? "";
        fixed (char* f = filter.Replace('|', '\0') + "\0\0", t = title, e = extension.TrimStart('.'), path = buffer)
        {
            var data = new OpenFileName { Size = (uint)sizeof(OpenFileName), Owner = owner, Filter = f, FilterIndex = 1, File = path, MaxFile = (uint)buffer.Length, Title = t, DefaultExt = extension.Length > 0 ? e : null, Flags = (saveAs == null ? MustExist : AskOverwrite) | KeepFolder | HideReadOnly | (many ? Many | Explorer : 0) };
            if (!(saveAs == null ? GetOpenFileNameW(&data) : GetSaveFileNameW(&data))) return [];
        }
        var parts = Chosen(buffer);
        return saveAs == null ? parts : Extended(parts[0], extension, name => MessageBoxW(owner, $"«{name}» esiste già.\nVuoi sostituirlo?", title, 0x134) == 6) is { } saved ? [saved] : [];
    }

    /// <summary>I percorsi scelti. Se sono più di uno Windows scrive prima la cartella e poi i nomi, ognuno chiuso da uno zero.</summary>
    internal static string[] Chosen(ReadOnlySpan<char> buffer)
    {
        var parts = new string(buffer).Split('\0').TakeWhile(p => p.Length > 0).ToArray();
        return parts.Length <= 1 ? parts : [.. parts[1..].Select(name => Path.Combine(parts[0], name))];
    }

    /// <summary>Il nome scritto dall'utente con l'estensione giusta. Windows ha già chiesto conferma, ma per il nome com'era: se diventa quello di un altro file che c'è già, si chiede di nuovo.</summary>
    internal static string? Extended(string path, string extension, Func<string, bool> replace)
    {
        if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return path;
        path += extension;
        return !File.Exists(path) || replace(Path.GetFileName(path)) ? path : null;
    }
}
