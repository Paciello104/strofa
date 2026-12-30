using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using static Strofa.Native.Win32;

namespace Strofa.Native;

/// <summary>
/// Il posto tra lo sfondo di Windows e le icone del desktop. Windows non ne documenta l'uso: ciò che si fa qui è ciò che fanno i programmi di sfondi animati,
/// cioè chiedere a Esplora risorse di separare le icone dallo sfondo e mettere una finestra in mezzo. Niente registro, niente codice in altri processi,
/// nessuna immagine di sfondo cambiata: quando la finestra sparisce, sotto c'è ancora lo sfondo di prima.
/// </summary>
/// <remarks>
/// Essere figli di una finestra di un altro programma unisce le code dei messaggi dei due thread: se uno si blocca, si blocca anche l'altro. Per questo le
/// finestre vivono in un thread tutto loro, che non fa altro: un ritardo di Strofa non ferma il desktop, e un blocco di Esplora risorse non ferma Strofa.
/// </remarks>
sealed unsafe class DesktopLayer : IDisposable
{
    const string ClassName = "Strofa.Sfondo", Icons = "SHELLDLL_DefView", Back = "WorkerW";
    const uint Split = 0x052C, Work = 0x8002;             // messaggio con cui Progman separa le icone; messaggio per questo thread
    const uint WS_CHILD = 0x40000000, WS_DISABLED = 0x08000000, WS_CLIPSIBLINGS = 0x04000000, WS_EX_NOPARENTNOTIFY = 4, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string type, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string type, string? title);
    [DllImport("user32.dll")] static extern nint SendMessageTimeoutW(nint window, uint message, nint w, nint l, uint flags, uint milliseconds, nint* result);
    [DllImport("user32.dll")] static extern bool EnumWindows(delegate* unmanaged<nint, nint, int> each, nint data);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window, uint which);
    [DllImport("user32.dll")] static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] static extern int GetClassNameW(nint window, char* name, int size);
    [DllImport("user32.dll")] static extern int GetMessageW(Message* message, nint window, uint from, uint to);
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    /// <summary>Dove si aggancia una finestra. <paramref name="Icons"/> è ciò che le deve restare davanti, zero se sta già in un'altra finestra.</summary>
    internal readonly record struct Host(nint Parent, nint Icons)
    {
        /// <summary>Vero dalle versioni di Windows 11 in cui icone e sfondo sono figli della stessa finestra.</summary>
        public bool Merged => Icons != 0;
    }

    /// <summary>Solo per le prove: un'altra finestra al posto di quella di Esplora risorse.</summary>
    internal static Func<nint>? Pretend { get; set; }

    sealed class Pane { public Rect Area; public bool Shown; }

    readonly Thread _thread;
    readonly ConcurrentQueue<Action> _work = new();
    readonly ManualResetEventSlim _started = new();
    readonly Dictionary<nint, Pane> _panes = [];          // solo del thread delle finestre
    readonly Action _lost;
    Host _host;
    uint _id;
    bool _closing;
    int _strikes;                                         // controlli di fila in cui qualcosa era fuori posto

    /// <summary>Che disposizione ha il desktop, in parole: serve alla diagnostica.</summary>
    public string Layout => _host.Parent == 0 ? "desktop non trovato" : _host.Merged ? "icone e sfondo nella stessa finestra (Windows 11 recente)" : "sfondo in una finestra sua";
    /// <summary>Perché l'ultima finestra non è andata al suo posto.</summary>
    public string Failure { get; private set; } = "";
    /// <summary>Quante volte si è dovuto rimettere a posto l'ordine o la misura delle finestre.</summary>
    public int Repairs { get; private set; }

    /// <param name="lost">Chiamato, da un altro thread, quando il desktop a cui si era agganciati non c'è più.</param>
    public DesktopLayer(Action lost)
    {
        _lost = lost;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Finestre dello sfondo" };
        _thread.Start();
        _started.Wait();
    }

    // ------------------------------------------------------------ trovare il posto

    /// <summary>Il posto adatto, se il desktop è pronto. Se le icone non sono ancora separate dallo sfondo lo chiede a Esplora risorse.</summary>
    internal static Host Find()
    {
        nint shell = Pretend?.Invoke() ?? FindWindowW("Progman", null);
        if (shell == 0) return default;
        // Dalla 24H2 Progman non ha un'immagine sua: icone e sfondo sono suoi figli, e in mezzo c'è il nostro posto.
        if (((uint)GetWindowLongPtrW(shell, GWL_EXSTYLE) & WS_EX_NOREDIRECTIONBITMAP) != 0 && FindWindowExW(shell, 0, Icons, null) is not 0 and var icons)
        {
            if (FindWindowExW(shell, 0, Back, null) == 0) Ask(shell);
            return new(shell, icons);
        }
        if (Behind(shell) is not 0 and var there) return new(there, 0);
        Ask(shell);
        return new(Behind(shell), 0);
    }

    static void Ask(nint shell)
    {
        const uint OrGiveUp = 2;
        nint result;
        SendMessageTimeoutW(shell, Split, 0xD, 1, OrGiveUp, 1000, &result);
    }

    /// <summary>Fino a Windows 11 23H2: la finestra dello sfondo viene subito dopo quella che contiene le icone.</summary>
    static nint Behind(nint shell)
    {
        GetWindowThreadProcessId(shell, out uint process);
        (s_process, s_found) = (process, 0);
        EnumWindows(&Holder, 0);
        return s_found;
    }
    [ThreadStatic] static uint s_process;
    [ThreadStatic] static nint s_found;

    [UnmanagedCallersOnly]
    static int Holder(nint window, nint _)
    {
        GetWindowThreadProcessId(window, out uint process);
        if (process != s_process || FindWindowExW(window, 0, Icons, null) == 0) return 1;
        for (nint next = FindWindowExW(0, window, Back, null); next != 0; next = FindWindowExW(0, next, Back, null))
        {
            GetWindowThreadProcessId(next, out uint owner);
            if (owner != s_process) continue;
            s_found = next;
            break;
        }
        return 0;
    }

    // ------------------------------------------------------------ comandi, da qualsiasi thread

    /// <summary>
    /// Si aggancia al desktop e crea una finestra invisibile per ogni area dello schermo. Chi chiama non aspetta: Esplora risorse potrebbe non rispondere.
    /// </summary>
    /// <param name="done">Chiamato dal thread delle finestre. Riceve nullo se anche una sola non è andata al suo posto: allora non ne resta nessuna.</param>
    public void Open(Rect[] areas, Action<nint[]?> done) => Post(() =>
    {
        _host = Find();
        var made = new List<nint>();
        if (_host.Parent == 0) Failure = "il desktop non è pronto";
        else foreach (var area in areas) if (Create(area) is not 0 and var window) made.Add(window); else break;
        _strikes = 0;
        if (made.Count == areas.Length) { done([.. made]); return; }
        foreach (nint window in made) Remove(window);
        done(null);
    });

    nint Create(Rect area)
    {
        var at = Inside(area);
        // Trasparente al mouse, disattivata e mai attivabile: clic, trascinamenti e menu restano del desktop.
        nint window = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_NOPARENTNOTIFY, ClassName, "", WS_CHILD | WS_DISABLED | WS_CLIPSIBLINGS,
            at.Left, at.Top, area.Width, area.Height, _host.Parent, 0, GetModuleHandleW(0), 0);
        Failure = window == 0 ? "creazione, errore " + Marshal.GetLastPInvokeError() : "";
        if (window == 0) return 0;
        SetLayeredWindowAttributes(window, 0, 255, 2);
        _panes[window] = new() { Area = area };
        Put(window, 0);
        if (Right(window)) return window;
        Failure = Describe(window);
        Remove(window);
        return 0;
    }

    public void Show(nint window) => Post(() => { if (_panes.TryGetValue(window, out var pane)) { pane.Shown = true; Put(window, SWP_SHOWWINDOW); } });
    /// <summary>Toglie le finestre: da subito si vede ciò che c'era sotto.</summary>
    public void Close(nint[] windows) => Post(() => { foreach (nint window in windows) Remove(window); });
    /// <summary>Controlla adesso ordine e misure, senza aspettare il prossimo giro.</summary>
    public void Look() => Post(Watch);
    /// <summary>Per le prove: vero se tutte le finestre sono dietro alle icone e davanti allo sfondo.</summary>
    internal bool Settled { get { bool settled = false; using var done = new ManualResetEventSlim(); Post(() => { settled = _panes.Count > 0 && _panes.Keys.All(Right); done.Set(); }); return done.Wait(3000) && settled; } }

    void Remove(nint window) { if (_panes.Remove(window) && IsWindow(window)) DestroyWindow(window); }

    void Post(Action action) { _work.Enqueue(action); PostThreadMessageW(_id, Work, 0, 0); }

    // ------------------------------------------------------------ nel thread delle finestre

    void Loop()
    {
        fixed (char* name = ClassName)
        {
            var type = new WindowClass { Proc = &OnMessage, Instance = GetModuleHandleW(0), Name = name };
            RegisterClassW(&type);
        }
        Message message;
        PeekMessageW(&message, 0, 0, 0, 0);               // crea la coda dei messaggi prima che qualcuno ne mandi
        _id = GetCurrentThreadId();
        SetTimer(0, 0, 1000, 0);
        _started.Set();
        while (GetMessageW(&message, 0, 0, 0) > 0)
        {
            if (message.Window == 0 && message.Id == Work) { while (_work.TryDequeue(out var action)) action(); continue; }
            if (message.Window == 0 && message.Id == WM_TIMER) { Watch(); continue; }
            DispatchMessageW(&message);
        }
        foreach (nint window in _panes.Keys.ToArray()) Remove(window);
    }

    [UnmanagedCallersOnly]
    static nint OnMessage(nint window, uint message, nint w, nint l)
    {
        const uint MouseActivate = 0x21, Erase = 0x14;
        const nint Through = -1, NoActivate = 3;
        return message switch { WM_NCHITTEST => Through, MouseActivate => NoActivate, Erase => 1, _ => DefWindowProcW(window, message, w, l) };
    }

    /// <summary>Esplora risorse riordina i suoi figli quando cambia lo sfondo o la disposizione degli schermi, e quando si riavvia si porta via anche le nostre finestre.</summary>
    void Watch()
    {
        if (_closing || _panes.Count == 0) return;
        bool gone = !IsWindow(_host.Parent) || _host.Merged && !IsWindow(_host.Icons) || !_panes.Keys.All(IsWindow);
        // Se rimetterle a posto non basta mai, qualcun altro vuole quel posto: non si litiga con il desktop.
        if (gone || _strikes >= 10)
        {
            foreach (nint window in _panes.Keys.ToArray()) Remove(window);
            _host = default;
            _lost();
            return;
        }
        bool wrong = false;
        foreach (nint window in _panes.Keys) if (!Right(window)) { wrong = true; Repairs++; Put(window, 0); }
        _strikes = wrong ? _strikes + 1 : 0;
    }

    Rect Inside(Rect area)
    {
        Rect parent;
        GetWindowRect(_host.Parent, &parent);
        return new() { Left = area.Left - parent.Left, Top = area.Top - parent.Top, Right = area.Right - parent.Left, Bottom = area.Bottom - parent.Top };
    }

    /// <summary>Mette una finestra al suo posto, subito sotto le icone.</summary>
    void Put(nint window, uint flags)
    {
        var at = Inside(_panes[window].Area);
        SetWindowPos(window, _host.Icons, at.Left, at.Top, at.Width, at.Height, SWP_NOACTIVATE | flags);
    }

    /// <summary>Vero se la finestra è figlia del desktop, grande quanto deve, dietro alle icone e davanti allo sfondo.</summary>
    bool Right(nint window)
    {
        const uint Parent = 1, First = 5, Next = 2;
        if (GetAncestor(window, Parent) != _host.Parent) return false;
        Rect now;
        var area = _panes[window].Area;
        if (!GetWindowRect(window, &now) || (now.Left, now.Top, now.Right, now.Bottom) != (area.Left, area.Top, area.Right, area.Bottom)) return false;
        if (!_host.Merged) return true;
        bool icons = false;
        for (nint at = GetWindow(_host.Parent, First); at != 0; at = GetWindow(at, Next))
        {
            if (at == window) return icons;
            if (at == _host.Icons) icons = true;
            else if (Named(at, Back)) return false;
        }
        return false;
    }

    string Describe(nint window)
    {
        const uint Parent = 1, First = 5, Next = 2;
        Rect now;
        GetWindowRect(window, &now);
        var text = new System.Text.StringBuilder($"genitore {(GetAncestor(window, Parent) == _host.Parent ? "giusto" : "sbagliato")}, area {now.Left},{now.Top} {now.Width}x{now.Height}, ordine:");
        char* name = stackalloc char[64];
        for (nint at = GetWindow(_host.Parent, First); at != 0; at = GetWindow(at, Next)) text.Append(at == window ? " [nostra]" : " " + new string(name, 0, GetClassNameW(at, name, 64)));
        return text.ToString();
    }

    /// <summary>Un altro programma che mette uno sfondo animato nello stesso posto, se ce n'è uno aperto che si riconosce.</summary>
    public static string? Rival
    {
        get
        {
            s_rival = false;
            if (Pretend == null && FindWindowW("Progman", null) is not 0 and var shell) { EnumChildWindows(shell, &Search, 0); if (!s_rival && Behind(shell) is not 0 and var back) EnumChildWindows(back, &Search, 0); }
            return s_rival ? "Wallpaper Engine" : null;
        }
    }
    [ThreadStatic] static bool s_rival;
    [DllImport("user32.dll")] static extern bool EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> each, nint data);

    [UnmanagedCallersOnly]
    static int Search(nint window, nint _)
    {
        char* name = stackalloc char[64];
        s_rival = new ReadOnlySpan<char>(name, GetClassNameW(window, name, 64)).StartsWith("WPEDesktop");
        return s_rival ? 0 : 1;
    }

    static bool Named(nint window, string type)
    {
        char* name = stackalloc char[64];
        return new ReadOnlySpan<char>(name, GetClassNameW(window, name, 64)).SequenceEqual(type);
    }

    public void Dispose()
    {
        _closing = true;
        PostThreadMessageW(_id, WM_QUIT, 0, 0);
        _thread.Join(3000);
    }
}
