using System.Runtime.InteropServices;
using static Strofa.Native.Win32;

namespace Strofa.Native;

/// <summary>Uno schermo collegato.</summary>
/// <param name="Id">Resta lo stesso anche se Windows cambia numero allo schermo, o se lo si scollega e ricollega.</param>
/// <param name="Name">Come si chiama davvero, per esempio "LG TV". Se non lo dice, un numero.</param>
/// <param name="Hertz">Quante volte al secondo si aggiorna.</param>
sealed record Display(string Id, string Name, Rect Area, Rect Work, bool Primary, double Hertz)
{
    public string Size => $"{Area.Width}×{Area.Height}";
    public string About => Primary ? $"{Size}, principale" : Size;
    public bool Has(int x, int y) => x >= Area.Left && x < Area.Right && y >= Area.Top && y < Area.Bottom;
}

/// <summary>Gli schermi collegati adesso, con il loro nome. Si chiedono a Windows solo quando qualcosa è cambiato.</summary>
static unsafe partial class Displays
{
    static List<Display>? _known;

    /// <summary>Solo per le prove: finge altri schermi.</summary>
    internal static Func<List<Display>>? Pretend { get; set; }

    /// <summary>Da sinistra a destra. Mai vuoto.</summary>
    public static List<Display> All => _known ??= (Pretend ?? Read)();
    /// <summary>Windows ha detto che gli schermi sono cambiati.</summary>
    public static void Forget() => _known = null;

    public static Display? Find(string? id) => id == null ? null : All.Find(d => d.Id == id);
    public static Display Main => All.Find(d => d.Primary) ?? All[0];

    public static long Shared(Rect a, Rect b) => (long)Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)) * Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top));

    /// <summary>
    /// Lo stesso rettangolo, se la sua barra del titolo si può afferrare; altrimenti spostato, e se serve ristretto, quanto basta per stare in uno schermo.
    /// Una finestra a cavallo di due schermi resta dov'è.
    /// </summary>
    public static Rect Visible(Rect r, Display screen)
    {
        const int Bar = 32, Handle = 120;
        var title = new Rect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Top + Bar };
        if (All.Sum(d => Shared(title, d.Work)) >= (long)Math.Min(Handle, r.Width) * Bar * 3 / 4 && r.Width <= screen.Work.Width * 3 && r.Height <= screen.Work.Height + Bar) return r;
        var w = screen.Work;
        int width = Math.Min(r.Width, w.Width), height = Math.Min(r.Height, w.Height), left = Math.Clamp(r.Left, w.Left, w.Right - width), top = Math.Clamp(r.Top, w.Top, w.Bottom - height);
        return new() { Left = left, Top = top, Right = left + width, Bottom = top + height };
    }

    /// <summary>Lo schermo che contiene la parte più grande di un rettangolo, altrimenti il più vicino.</summary>
    public static Display Of(Rect r)
    {
        long Far(Display d) { long x = Math.Max(0, Math.Max(d.Area.Left - r.Right, r.Left - d.Area.Right)), y = Math.Max(0, Math.Max(d.Area.Top - r.Bottom, r.Top - d.Area.Bottom)); return x * x + y * y; }
        return All.OrderByDescending(d => Shared(r, d.Area)).ThenBy(Far).First();
    }
    public static Display Of(nint window) { Rect r; return window != 0 && GetWindowRect(window, &r) ? Of(r) : Main; }

    // ------------------------------------------------------------ ciò che dice Windows

    static List<Display> Read()
    {
        var names = Names();
        var found = new List<Display>();
        foreach (var monitor in Monitors())
        {
            var (info, name) = monitor;
            var (id, title, hertz) = names.GetValueOrDefault(name);
            found.Add(new(id ?? name, string.IsNullOrWhiteSpace(title) ? $"Schermo {found.Count + 1}" : title, info.Monitor, info.Work, (info.Flags & 1) != 0, hertz is > 20 and < 1000 ? hertz : 60));
        }
        if (found.Count == 0) found.Add(new("", "Schermo", new() { Right = 1280, Bottom = 720 }, new() { Right = 1280, Bottom = 720 }, true, 60));
        // Due schermi uguali si chiamano allo stesso modo: si distinguono con un numero.
        foreach (var twins in found.GroupBy(d => d.Name).Where(g => g.Count() > 1).ToArray())
            foreach (var (twin, i) in twins.Select((t, i) => (t, i))) found[found.IndexOf(twin)] = twin with { Name = $"{twin.Name} {i + 1}" };
        return found;
    }

    [StructLayout(LayoutKind.Sequential)] struct Source { public long Adapter; public uint Id, Mode, Status; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Target { public long Adapter; public uint Id, Mode, Technology, Rotation, Scaling, Numerator, Denominator, Lines; public int Available; public uint Status; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PathInfo { public long SourceAdapter; public uint SourceId, SourceMode, SourceStatus; public Target Target; public uint Flags; }
    [StructLayout(LayoutKind.Sequential, Size = 64)] struct ModeInfo { public long A; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct SourceName { public uint Type, Size; public long Adapter; public uint Id; public fixed char Device[32]; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TargetName { public uint Type, Size; public long Adapter; public uint Id, Flags, Technology; public ushort Maker, Product; public uint Connector; public fixed char Friendly[64]; public fixed char Path[128]; }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, uint* paths, uint* modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, uint* pathCount, PathInfo* paths, uint* modeCount, ModeInfo* modes, void* topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(void* request);

    /// <summary>Per ogni uscita video (\\.\DISPLAY1…) un identificativo stabile, il nome dello schermo e la sua frequenza.</summary>
    static Dictionary<string, (string? Id, string? Name, double Hertz)> Names()
    {
        const uint Active = 2, Internal = 0x80000000, Embedded = 11;
        var names = new Dictionary<string, (string?, string?, double)>();
        uint count, modes;
        if (GetDisplayConfigBufferSizes(Active, &count, &modes) != 0) return names;
        var paths = new PathInfo[count]; var rest = new ModeInfo[modes];
        fixed (PathInfo* p = paths) fixed (ModeInfo* m = rest)
            if (QueryDisplayConfig(Active, &count, p, &modes, m, null) != 0) return names;
        foreach (var path in paths.AsSpan(0, (int)count))
        {
            var source = new SourceName { Type = 1, Size = (uint)sizeof(SourceName), Adapter = path.SourceAdapter, Id = path.SourceId };
            var target = new TargetName { Type = 2, Size = (uint)sizeof(TargetName), Adapter = path.Target.Adapter, Id = path.Target.Id };
            if (DisplayConfigGetDeviceInfo(&source) != 0 || DisplayConfigGetDeviceInfo(&target) != 0) continue;
            string name = new string(target.Friendly).Trim(), id = new(target.Path);
            if (name.Length == 0 && target.Technology is Internal or Embedded) name = "Schermo del PC";
            names[new(source.Device)] = (id.Length > 0 ? id : null, name, path.Target.Denominator == 0 ? 0 : (double)path.Target.Numerator / path.Target.Denominator);
        }
        return names;
    }

    [StructLayout(LayoutKind.Sequential)] struct NamedMonitor { public MonitorInfo Info; public fixed char Device[32]; }
    static readonly List<(MonitorInfo Info, string Name)> _found = [];

    static List<(MonitorInfo Info, string Name)> Monitors()
    {
        _found.Clear();
        EnumDisplayMonitors(0, null, &OnMonitor, 0);
        return [.. _found.OrderBy(m => m.Info.Monitor.Left).ThenBy(m => m.Info.Monitor.Top)];
    }

    [UnmanagedCallersOnly]
    static int OnMonitor(nint monitor, nint dc, Rect* area, nint data)
    {
        var info = new NamedMonitor();
        info.Info.Size = (uint)sizeof(NamedMonitor);
        if (GetMonitorInfoW(monitor, &info.Info)) _found.Add((info.Info, new(info.Device)));
        return 1;
    }
}

/// <summary>Le preferenze di Windows che cambiano il modo di muoversi e di leggere.</summary>
static unsafe class Preferences
{
    [StructLayout(LayoutKind.Sequential)] struct HighContrast { public uint Size, Flags; public nint Scheme; }
    [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint what, uint a, void* b, uint flags);
    [DllImport("user32.dll")] static extern uint GetSysColor(int index);

    /// <summary>Quante righe scorre uno scatto di rotella; meno di zero: una pagina.</summary>
    public static int WheelLines { get; private set; }
    /// <summary>Vero se in Windows gli effetti di animazione sono spenti.</summary>
    public static bool Still { get; private set; }
    public static bool Contrast { get; private set; }
    /// <summary>Colori del tema a contrasto elevato: sfondo, testo, testo spento, selezione, testo selezionato, collegamenti, pulsanti, testo dei pulsanti.</summary>
    public static uint[] Colors { get; private set; } = [];

    /// <summary>Solo per le prove: finge il contrasto elevato o le animazioni spente.</summary>
    internal static bool? PretendContrast { get; set; }
    internal static bool? PretendStill { get; set; }

    static Preferences() => Read();

    public static void Read()
    {
        int lines = 3, animated = 1;
        var contrast = new HighContrast { Size = (uint)sizeof(HighContrast) };
        SystemParametersInfoW(0x68, 0, &lines, 0);
        SystemParametersInfoW(0x1042, 0, &animated, 0);
        SystemParametersInfoW(0x42, (uint)sizeof(HighContrast), &contrast, 0);
        (WheelLines, Still, Contrast) = (lines, PretendStill ?? animated == 0, PretendContrast ?? (contrast.Flags & 1) != 0);
        Colors = PretendContrast == true ? [0xFF000000, 0xFFFFFFFF, 0xFFA6A6A6, 0xFFD6B4FD, 0xFF2B2B2B, 0xFF75E9FC, 0xFF000000, 0xFFFFFFFF] : Array.ConvertAll([5, 8, 17, 13, 14, 26, 15, 18], System);
    }

    static uint System(int index) { uint c = GetSysColor(index); return 0xFF000000 | (c & 255) << 16 | c & 0xFF00 | c >> 16 & 255; }
}
