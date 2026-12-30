using System.Numerics;
using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Scenes;

namespace Strofa.Render;

/// <summary>Rettangolo dell'interfaccia, in pixel.</summary>
readonly record struct Box(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public bool Has(Vector2 p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;
    public Box Inset(float d) => new(X + d, Y + d, Math.Max(0, W - 2 * d), Math.Max(0, H - 2 * d));
    public Box Inset(float dx, float dy) => new(X + dx, Y + dy, Math.Max(0, W - 2 * dx), Math.Max(0, H - 2 * dy));
}

/// <summary>Disegna l'interfaccia con Direct2D su una texture. Si usa solo quando qualcosa cambia.</summary>
sealed unsafe class Painter(TextEngine text) : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct TargetProperties { public uint Type, Format, Alpha; public float DpiX, DpiY; public uint Usage, Level; }
    [StructLayout(LayoutKind.Sequential)] struct Round { public float L, T, R, B, X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Oval { public Vector2 Center; public float X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Stop { public float At; public Vector4 Color; }
    [StructLayout(LayoutKind.Sequential)] struct Axis { public Vector2 From, To; }

    readonly Dictionary<(string Text, FontSpec Font, float Size, float Most), (nint Layout, float Width, float Baseline)> _layouts = [];
    void* _target, _brush;

    // Windows 10 non ha i caratteri di Windows 11: al loro posto quelli da cui derivano, con gli stessi simboli.
    public static FontSpec Regular { get; private set; } = new("Segoe UI Variable Text", 400);
    public static FontSpec Strong { get; private set; } = new("Segoe UI Variable Text", 600);
    public static FontSpec Icons { get; private set; } = new("Segoe Fluent Icons", 400);
    static bool _checked;

    Dictionary<uint, uint>? _theme;
    /// <summary>I colori di un tema a contrasto elevato, al posto di quelli dell'interfaccia. Nulli: i colori restano com'erano.</summary>
    public Dictionary<uint, uint>? Theme { get => _theme; set => _theme = value; }
    public bool Themed => _theme != null;

    public void Begin(Gpu gpu, Texture surface)
    {
        if (!_checked)
        {
            _checked = true;
            if (!text.Has(Regular.Family)) (Regular, Strong) = (new("Segoe UI", 400), new("Segoe UI", 600));
            if (!text.Has(Icons.Family)) Icons = new("Segoe MDL2 Assets", 400);
        }
        void* dxgi = ComApi.Query(surface.Resource, new("cafcb56c-6ac3-4889-bf47-9e23bbd260ec")), target, brush;
        var properties = new TargetProperties { Format = (uint)Format.Bgra8, Alpha = 1, DpiX = 96, DpiY = 96 };
        int code = ((delegate* unmanaged<void*, void*, TargetProperties*, void**, int>)ComApi.Slot(gpu.Direct2D, 15))(gpu.Direct2D, dxgi, &properties, &target);
        ComApi.Release(ref dxgi);
        ComApi.Check(code, "Interfaccia");
        Vector4 white = Vector4.One, clear = default;
        ComApi.Check(((delegate* unmanaged<void*, Vector4*, void*, void**, int>)ComApi.Slot(target, 8))(target, &white, null, &brush), "Pennello");
        _target = target; _brush = brush;
        ((delegate* unmanaged<void*, uint, void>)ComApi.Slot(target, 34))(target, 2);        // scala di grigi, obbligatoria con la trasparenza
        ((delegate* unmanaged<void*, void>)ComApi.Slot(target, 48))(target);
        ((delegate* unmanaged<void*, Vector4*, void>)ComApi.Slot(target, 47))(target, &clear);
        if (_layouts.Count > 900 || _fonts != text.Version) Clear();
        Trim();
    }

    public void End()
    {
        int code = ((delegate* unmanaged<void*, void*, void*, int>)ComApi.Slot(_target, 49))(_target, null, null);
        ComApi.Release(ref _brush);
        ComApi.Release(ref _target);
        ComApi.Check(code, "Interfaccia");
    }

    void* Ink(uint argb)
    {
        if (_theme != null && _theme.TryGetValue(argb, out uint themed)) argb = themed;
        var color = new Vector4(argb >> 16 & 255, argb >> 8 & 255, argb & 255, argb >> 24) / 255f;
        ((delegate* unmanaged<void*, Vector4*, void>)ComApi.Slot(_brush, 8))(_brush, &color);
        return _brush;
    }

    public void Fill(Box b, uint argb, float radius = 0)
    {
        var r = new Round { L = b.X, T = b.Y, R = b.Right, B = b.Bottom, X = radius, Y = radius };
        if (radius > 0) ((delegate* unmanaged<void*, Round*, void*, void>)ComApi.Slot(_target, 19))(_target, &r, Ink(argb));
        else ((delegate* unmanaged<void*, Round*, void*, void>)ComApi.Slot(_target, 17))(_target, &r, Ink(argb));
    }

    public void Stroke(Box b, uint argb, float radius = 0, float width = 1)
    {
        var r = new Round { L = b.X + width / 2, T = b.Y + width / 2, R = b.Right - width / 2, B = b.Bottom - width / 2, X = radius, Y = radius };
        ((delegate* unmanaged<void*, Round*, void*, float, void*, void>)ComApi.Slot(_target, 18))(_target, &r, Ink(argb), width, null);
    }

    public void Circle(Vector2 center, float radius, uint argb)
    {
        var o = new Oval { Center = center, X = radius, Y = radius };
        ((delegate* unmanaged<void*, Oval*, void*, void>)ComApi.Slot(_target, 21))(_target, &o, Ink(argb));
    }

    public void Line(Vector2 from, Vector2 to, uint argb, float width = 1) =>
        ((delegate* unmanaged<void*, Vector2, Vector2, void*, float, void*, void>)ComApi.Slot(_target, 15))(_target, from, to, Ink(argb), width, null);

    /// <summary>Riempimento sfumato in orizzontale o in verticale, usato dal selettore dei colori.</summary>
    public void Gradient(Box b, bool vertical, params ReadOnlySpan<uint> colors)
    {
        Stop* stops = stackalloc Stop[colors.Length];
        for (int i = 0; i < colors.Length; i++) stops[i] = new Stop { At = i / Math.Max(1f, colors.Length - 1), Color = new Vector4(colors[i] >> 16 & 255, colors[i] >> 8 & 255, colors[i] & 255, colors[i] >> 24) / 255f };
        void* collection, brush;
        ComApi.Check(((delegate* unmanaged<void*, Stop*, uint, uint, uint, void**, int>)ComApi.Slot(_target, 9))(_target, stops, (uint)colors.Length, 0, 0, &collection), "Sfumatura");
        var axis = new Axis { From = new(b.X, b.Y), To = vertical ? new(b.X, b.Bottom) : new(b.Right, b.Y) };
        ComApi.Check(((delegate* unmanaged<void*, Axis*, void*, void*, void**, int>)ComApi.Slot(_target, 10))(_target, &axis, null, collection, &brush), "Sfumatura");
        var r = new Round { L = b.X, T = b.Y, R = b.Right, B = b.Bottom };
        ((delegate* unmanaged<void*, Round*, void*, void>)ComApi.Slot(_target, 17))(_target, &r, brush);
        ComApi.Release(ref brush);
        ComApi.Release(ref collection);
    }

    public void PushClip(Box b)
    {
        var r = new Round { L = b.X, T = b.Y, R = b.Right, B = b.Bottom };
        ((delegate* unmanaged<void*, Round*, uint, void>)ComApi.Slot(_target, 45))(_target, &r, 0);
    }
    public void PopClip() => ((delegate* unmanaged<void*, void>)ComApi.Slot(_target, 46))(_target);

    // ------------------------------------------------------------ testo

    (nint Layout, float Width, float Baseline) Prepare(string value, FontSpec font, float size, float most)
    {
        var key = (value, font, size, most);
        return _layouts.TryGetValue(key, out var ready) ? ready : _layouts[key] = Shape(value, font, size, most);
    }

    (nint Layout, float Width, float Baseline) Shape(string value, FontSpec font, float size, float most)
    {
        var box = text.Measure(value, font);
        if (box.Advance * size > most && value.Length > 1)
        {
            // Si accorcia con i puntini, cercando per bisezione quanti caratteri entrano.
            int low = 0, high = value.Length - 1;
            while (low < high) { int mid = (low + high + 1) / 2; if (text.Measure(value[..mid].TrimEnd() + "…", font).Advance * size <= most) low = mid; else high = mid - 1; }
            value = value[..low].TrimEnd() + "…";
            box = text.Measure(value, font);
        }
        return ((nint)text.CreateLayout(value, font, size), box.Advance * size, box.Baseline * size);
    }

    /// <summary>Quanto è largo un testo, senza prepararne il disegno.</summary>
    public float Measure(string value, FontSpec font, float size) => value.Length == 0 ? 0 : text.Measure(value, font).Advance * size;

    public float Width(string value, FontSpec font, float size) => value.Length == 0 ? 0 : Prepare(value, font, size, 1e6f).Width;

    /// <summary>Testo su una riga, centrato in verticale nel riquadro. Allineamento: 0 sinistra, .5 centro, 1 destra.</summary>
    public void Text(string value, Box b, uint argb, FontSpec font, float size, float align = 0)
    {
        if (value.Length == 0 || b.W <= 0) return;
        var (layout, width, baseline) = Prepare(value, font, size, MathF.Floor(b.W));
        var at = new Vector2(MathF.Round(b.X + (b.W - width) * align), MathF.Round(b.Y + b.H / 2 + size * .355f - baseline));
        ((delegate* unmanaged<void*, Vector2, void*, void*, uint, void>)ComApi.Slot(_target, 28))(_target, at, (void*)layout, Ink(argb), 0);
    }

    // Le anteprime dei font stanno a parte: sono tante, ognuna apre un font diverso, e si preparano poche alla volta perché l'elenco resti fluido.
    readonly Dictionary<(string Text, FontSpec Font, float Size, float Most), (nint Layout, float Width, float Baseline, int Used)> _samples = [];
    const int MostSamples = 160;
    int _frame, _fonts;
    long _spent;

    /// <summary>Riparte il tempo a disposizione per preparare anteprime nuove.</summary>
    public void Allow() => _spent = 0;

    /// <summary>Un esempio scritto davvero con il suo font. Falso se non è ancora pronto e per questo fotogramma si è già lavorato abbastanza.</summary>
    public bool Sample(string value, Box b, uint argb, FontSpec font, float size)
    {
        const double Budget = .006;
        var key = (value, font, size, MathF.Floor(b.W));
        if (!_samples.TryGetValue(key, out var ready))
        {
            if (_spent > Budget * System.Diagnostics.Stopwatch.Frequency) return false;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            var made = Shape(value, font, size, key.Item4);
            ready = (made.Layout, made.Width, made.Baseline, 0);
            _spent += System.Diagnostics.Stopwatch.GetTimestamp() - from;
        }
        _samples[key] = ready with { Used = _frame };
        var at = new Vector2(MathF.Round(b.X), MathF.Round(b.Y + b.H / 2 + size * .355f - ready.Baseline));
        ((delegate* unmanaged<void*, Vector2, void*, void*, uint, void>)ComApi.Slot(_target, 28))(_target, at, (void*)ready.Layout, Ink(argb), 0);
        return true;
    }

    /// <summary>Lascia andare le anteprime che non si vedono più.</summary>
    void Trim()
    {
        _frame++;
        if (_samples.Count <= MostSamples && _fonts == text.Version) return;
        foreach (var (key, sample) in _samples.OrderBy(s => s.Value.Used).Take(_fonts == text.Version ? _samples.Count - MostSamples / 2 : _samples.Count).ToArray())
        {
            void* l = (void*)sample.Layout; ComApi.Release(ref l);
            _samples.Remove(key);
        }
        _fonts = text.Version;
    }

    void Clear()
    {
        foreach (var (layout, _, _) in _layouts.Values) { void* l = (void*)layout; ComApi.Release(ref l); }
        _layouts.Clear();
    }

    public void Dispose()
    {
        Clear();
        foreach (var sample in _samples.Values) { void* l = (void*)sample.Layout; ComApi.Release(ref l); }
        _samples.Clear();
    }
}
