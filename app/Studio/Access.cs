using System.Numerics;
using System.Runtime.InteropServices;
using Strofa.Native;
using static Strofa.Native.Win32;

namespace Strofa.Studio;

/// <summary>
/// Racconta il pannello, o i comandi del visualizzatore, a un lettore dello schermo. I controlli sono disegnati, quindi Windows non li conosce: qui si elencano quelli dell'ultimo disegno,
/// con nome, tipo, stato e posto. È l'interfaccia IAccessible, scritta a mano: chi usa UI Automation la vede attraverso il ponte di Windows.
/// </summary>
sealed unsafe class Access : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Value { public ushort Type; public ushort A, B, C; public nint Data, More; }
    /// <summary>L'oggetto come lo vede COM: la tabella delle funzioni e il legame con questa classe.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Shell { public void** Table; public nint Self; public int Count; }

    const int Ok = 0, False = 1, NotFound = unchecked((int)0x80020003), NoInterface = unchecked((int)0x80004002), NotImplemented = unchecked((int)0x80004001), Bad = unchecked((int)0x80070057);
    const ushort Integer = 3;
    const int Client = -4, Pane = 10;

    static readonly void** Table = Build();
    static readonly Guid Unknown = new("00000000-0000-0000-C000-000000000046"), Dispatch = new("00020400-0000-0000-C000-000000000046"), Accessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    readonly nint _window;
    readonly Ui _ui;
    readonly string _title;
    readonly Action<Node> _act, _go;
    readonly Shell* _shell;
    /// <summary>Dove comincia, nella finestra, l'area in cui sono disegnati i controlli.</summary>
    public Vector2 Origin;
    int _told;
    bool _asked;                                          // finché nessuno lo chiede non c'è nulla da annunciare

    /// <param name="act">Attiva un controllo, come farebbe un clic.</param>
    /// <param name="go">Vi porta la tastiera, e ridisegna: senza, il controllo resterebbe fuori vista e nessuno verrebbe avvisato.</param>
    public Access(nint window, string title, Ui ui, Action<Node> act, Action<Node> go)
    {
        (_window, _title, _ui, _act, _go) = (window, title, ui, act, go);
        _shell = (Shell*)NativeMemory.AllocZeroed((nuint)sizeof(Shell));
        _shell->Table = Table;
        _shell->Self = GCHandle.ToIntPtr(GCHandle.Alloc(this, GCHandleType.Weak));
        _shell->Count = 1;
    }

    /// <summary>Risponde a WM_GETOBJECT. Nullo se si chiede altro.</summary>
    public nint? Answer(nint w, nint l)
    {
        if ((int)l != Client) return null;
        _asked = true;
        Guid id = Accessible;
        return LresultFromObject(&id, w, _shell);
    }

    /// <summary>Dopo ogni disegno: se la tastiera è passata a un altro controllo, lo si annuncia.</summary>
    public void Announce()
    {
        if (!_asked) return;
        int now = Focused();
        int id = now > 0 ? HashCode.Combine(_ui.Nodes[now - 1].Id, _ui.Nodes[now - 1].Name) : 0;
        if (id == _told) return;
        _told = id;
        const uint Focus = 0x8005;
        if (now > 0) NotifyWinEvent(Focus, _window, Client, now);
    }

    int Focused()
    {
        var nodes = _ui.Nodes;
        int id = _ui.Focus != 0 ? _ui.Focus : _ui.At;
        if (id == 0) return 0;
        // In un elenco conta la voce su cui si è arrivati con le frecce, in un gruppo di scelte quella selezionata.
        int first = nodes.FindIndex(n => n.Id == id), chosen = nodes.FindIndex(n => n.Id == id && n.On), here = nodes.FindIndex(n => n.Id == id && n.Here);
        return (here >= 0 ? here : chosen >= 0 ? chosen : first) + 1;
    }

    public void Dispose()
    {
        // Chi tiene ancora l'oggetto trova un pannello che non c'è più, non memoria liberata.
        var handle = GCHandle.FromIntPtr(_shell->Self);
        handle.Target = null;
        CoDisconnectObject(_shell, 0);
        Drop(_shell);
    }

    // ------------------------------------------------------------ interfaccia COM

    static Access? Of(Shell* shell) => (Access?)GCHandle.FromIntPtr(shell->Self).Target;
    /// <summary>Il controllo con quel numero; zero è il pannello intero.</summary>
    bool Has(in Value child, out int number, out Node node)
    {
        number = child.Type == Integer ? (int)child.Data : 0;
        node = number > 0 && number <= _ui.Nodes.Count ? _ui.Nodes[number - 1] : default;
        return number == 0 || node.Name != null;
    }

    static int Drop(Shell* shell)
    {
        int left = Interlocked.Decrement(ref shell->Count);
        if (left == 0) { GCHandle.FromIntPtr(shell->Self).Free(); NativeMemory.Free(shell); }
        return left;
    }

    [UnmanagedCallersOnly] static int QueryInterface(Shell* me, Guid* id, void** result)
    {
        *result = null;
        if (*id != Unknown && *id != Dispatch && *id != Accessible) return NoInterface;
        *result = me;
        Interlocked.Increment(ref me->Count);
        return Ok;
    }
    [UnmanagedCallersOnly] static int AddRef(Shell* me) => Interlocked.Increment(ref me->Count);
    [UnmanagedCallersOnly] static int Release(Shell* me) => Drop(me);
    [UnmanagedCallersOnly] static int TypeCount(Shell* me, uint* count) { *count = 0; return Ok; }
    [UnmanagedCallersOnly] static int TypeInfo(Shell* me, uint a, uint b, void** info) { *info = null; return NotImplemented; }
    [UnmanagedCallersOnly] static int Names(Shell* me, Guid* a, void* b, uint c, uint d, int* e) => NotImplemented;
    [UnmanagedCallersOnly] static int Invoke(Shell* me, int a, Guid* b, uint c, ushort d, void* e, void* f, void* g, void* h) => NotImplemented;

    [UnmanagedCallersOnly] static int Parent(Shell* me, void** parent)
    {
        *parent = null;
        if (Of(me) is not { } access) return Bad;
        Guid id = Accessible;
        const int Window = 0;
        return AccessibleObjectFromWindow(access._window, Window, &id, parent);
    }
    [UnmanagedCallersOnly] static int ChildCount(Shell* me, int* count) { *count = Of(me)?._ui.Nodes.Count ?? 0; return Ok; }
    [UnmanagedCallersOnly] static int Child(Shell* me, Value child, void** result) { *result = null; return False; }

    [UnmanagedCallersOnly] static int Name(Shell* me, Value child, nint* text)
    {
        *text = 0;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        *text = Marshal.StringToBSTR(n == 0 ? access._title : node.Name);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Worth(Shell* me, Value child, nint* text)
    {
        *text = 0;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        if (n == 0 || node.Value == null) return False;
        *text = Marshal.StringToBSTR(node.Value);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Nothing(Shell* me, Value child, nint* text) { *text = 0; return False; }

    [UnmanagedCallersOnly] static int RoleOf(Shell* me, Value child, Value* role)
    {
        *role = default;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        (role->Type, role->Data) = (Integer, n == 0 ? Pane : node.Role);
        return Ok;
    }
    [UnmanagedCallersOnly] static int State(Shell* me, Value child, Value* state)
    {
        const int Unavailable = 1, Selected = 2, Focused = 4, Checked = 0x10, Expanded = 0x200, Collapsed = 0x400, Offscreen = 0x10000, Focusable = 0x100000, Selectable = 0x200000, ReadOnly = 0x40;
        *state = default;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        int flags = 0;
        if (n == 0) flags = Focusable;
        else
        {
            if (!node.Enabled) flags |= Unavailable;
            if (node.Role == Role.Text) flags |= ReadOnly; else if (node.Enabled) flags |= Focusable;
            if (node.On) flags |= node.Role is Role.Check or Role.Radio ? Checked : Selected;
            if (node.Role is Role.Tab or Role.Item) flags |= Selectable;
            if (node.Role == Role.Combo) flags |= access._ui.OpenedBy(node.Id) ? Expanded : Collapsed;
            if (node.Box.W <= 0) flags |= Offscreen;
            if (access.Focused() == n && GetForegroundWindow() == access._window) flags |= Focused;
        }
        (state->Type, state->Data) = (Integer, flags);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Topic(Shell* me, nint* file, Value child, int* topic) { *file = 0; *topic = 0; return NotFound; }
    [UnmanagedCallersOnly] static int FocusOf(Shell* me, Value* child)
    {
        *child = default;
        if (Of(me) is not { } access) return Bad;
        if (GetForegroundWindow() != access._window) return False;
        (child->Type, child->Data) = (Integer, access.Focused());
        return Ok;
    }
    [UnmanagedCallersOnly] static int Selection(Shell* me, Value* child) { *child = default; return False; }
    [UnmanagedCallersOnly] static int Action(Shell* me, Value child, nint* text)
    {
        *text = 0;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        string? does = n == 0 || !node.Enabled ? null : node.Role switch { Role.Text or Role.Alert or Role.Slider => null, Role.Edit => "Scrivi", Role.Check => node.On ? "Disattiva" : "Attiva", Role.Combo => "Apri", _ => "Premi" };
        if (does == null) return False;
        *text = Marshal.StringToBSTR(does);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Select(Shell* me, int how, Value child)
    {
        const int TakeFocus = 1;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        if (n == 0 || (how & TakeFocus) == 0 || node.Role == Role.Text) return False;
        SetForegroundWindow(access._window);
        access._go(node);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Location(Shell* me, int* x, int* y, int* w, int* h, Value child)
    {
        *x = *y = *w = *h = 0;
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        Rect client;
        GetClientRect(access._window, &client);
        int* corner = stackalloc int[2] { 0, 0 };
        ClientToScreen(access._window, corner);
        var box = n == 0 ? new Render.Box(0, 0, client.Width, client.Height) : node.Box with { X = node.Box.X + access.Origin.X, Y = node.Box.Y + access.Origin.Y };
        (*x, *y, *w, *h) = (corner[0] + (int)box.X, corner[1] + (int)box.Y, (int)box.W, (int)box.H);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Navigate(Shell* me, int way, Value from, Value* to)
    {
        const int Next = 5, Previous = 6, First = 7, Last = 8;
        *to = default;
        if (Of(me) is not { } access || !access.Has(from, out int n, out _)) return Bad;
        int count = access._ui.Nodes.Count, target = way switch { First when n == 0 => 1, Last when n == 0 => count, Next when n > 0 => n + 1, Previous when n > 0 => n - 1, _ => 0 };
        if (target < 1 || target > count) return False;
        (to->Type, to->Data) = (Integer, target);
        return Ok;
    }
    [UnmanagedCallersOnly] static int HitTest(Shell* me, int x, int y, Value* child)
    {
        *child = default;
        if (Of(me) is not { } access) return Bad;
        int* point = stackalloc int[2] { x, y };
        ScreenToClient(access._window, point);
        var at = new Vector2(point[0], point[1]) - access.Origin;
        // L'ultimo disegnato sta sopra; un controllo vale più della scritta che contiene.
        var nodes = access._ui.Nodes;
        bool popup = access._ui.PopupOpen;
        int found = nodes.FindLastIndex(n => n.Popup == popup && n.Role != Role.Text && n.Box.Has(at));
        if (found < 0) found = nodes.FindLastIndex(n => n.Popup == popup && n.Box.Has(at));
        (child->Type, child->Data) = (Integer, found + 1);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Do(Shell* me, Value child)
    {
        if (Of(me) is not { } access || !access.Has(child, out int n, out var node)) return Bad;
        if (n == 0 || !node.Enabled || node.Role is Role.Text or Role.Alert) return NotFound;
        access._act(node);
        return Ok;
    }
    [UnmanagedCallersOnly] static int Put(Shell* me, Value child, nint text) => NotFound;

    static void** Build()
    {
        var table = (void**)NativeMemory.Alloc(28, (nuint)sizeof(void*));
        table[0] = (delegate* unmanaged<Shell*, Guid*, void**, int>)&QueryInterface;
        table[1] = (delegate* unmanaged<Shell*, int>)&AddRef;
        table[2] = (delegate* unmanaged<Shell*, int>)&Release;
        table[3] = (delegate* unmanaged<Shell*, uint*, int>)&TypeCount;
        table[4] = (delegate* unmanaged<Shell*, uint, uint, void**, int>)&TypeInfo;
        table[5] = (delegate* unmanaged<Shell*, Guid*, void*, uint, uint, int*, int>)&Names;
        table[6] = (delegate* unmanaged<Shell*, int, Guid*, uint, ushort, void*, void*, void*, void*, int>)&Invoke;
        table[7] = (delegate* unmanaged<Shell*, void**, int>)&Parent;
        table[8] = (delegate* unmanaged<Shell*, int*, int>)&ChildCount;
        table[9] = (delegate* unmanaged<Shell*, Value, void**, int>)&Child;
        table[10] = (delegate* unmanaged<Shell*, Value, nint*, int>)&Name;
        table[11] = (delegate* unmanaged<Shell*, Value, nint*, int>)&Worth;
        table[12] = (delegate* unmanaged<Shell*, Value, nint*, int>)&Nothing;       // descrizione
        table[13] = (delegate* unmanaged<Shell*, Value, Value*, int>)&RoleOf;
        table[14] = (delegate* unmanaged<Shell*, Value, Value*, int>)&State;
        table[15] = (delegate* unmanaged<Shell*, Value, nint*, int>)&Nothing;       // aiuto
        table[16] = (delegate* unmanaged<Shell*, nint*, Value, int*, int>)&Topic;
        table[17] = (delegate* unmanaged<Shell*, Value, nint*, int>)&Nothing;       // scorciatoia
        table[18] = (delegate* unmanaged<Shell*, Value*, int>)&FocusOf;
        table[19] = (delegate* unmanaged<Shell*, Value*, int>)&Selection;
        table[20] = (delegate* unmanaged<Shell*, Value, nint*, int>)&Action;
        table[21] = (delegate* unmanaged<Shell*, int, Value, int>)&Select;
        table[22] = (delegate* unmanaged<Shell*, int*, int*, int*, int*, Value, int>)&Location;
        table[23] = (delegate* unmanaged<Shell*, int, Value, Value*, int>)&Navigate;
        table[24] = (delegate* unmanaged<Shell*, int, int, Value*, int>)&HitTest;
        table[25] = (delegate* unmanaged<Shell*, Value, int>)&Do;
        table[26] = (delegate* unmanaged<Shell*, Value, nint, int>)&Put;
        table[27] = (delegate* unmanaged<Shell*, Value, nint, int>)&Put;
        return table;
    }

    [DllImport("oleacc.dll")] static extern nint LresultFromObject(Guid* id, nint w, void* unknown);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(nint window, int id, Guid* type, void** result);
    [DllImport("ole32.dll")] static extern int CoDisconnectObject(void* unknown, uint reserved);
    [DllImport("user32.dll")] static extern void NotifyWinEvent(uint id, nint window, int thing, int child);
}
