using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Scenes;

namespace Strofa.Render;

/// <summary>
/// Misura e disegna il testo con DirectWrite, che si occupa di accenti, legature, scritture da destra a sinistra
/// e caratteri mancanti nel font scelto.
/// </summary>
sealed unsafe partial class TextEngine : ITextMeasure, IDisposable
{
    [DllImport("dwrite.dll")] static extern int DWriteCreateFactory(uint type, Guid* iid, void** factory);

    [StructLayout(LayoutKind.Sequential)] struct Metrics { public float Left, Top, Width, WidthWithSpaces, Height, LayoutWidth, LayoutHeight; public uint Bidi, Lines; }
    [StructLayout(LayoutKind.Sequential)] struct Overhang { public float Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct LineMetrics { public uint Length, Trailing, NewLine; public float Height, Baseline; public int Trimmed; }
    [StructLayout(LayoutKind.Sequential)] struct Cluster { public float Width; public ushort Length, Flags; }
    [StructLayout(LayoutKind.Sequential)] struct Hit { public uint Position, Length; public float Left, Top, Width, Height; public uint Bidi; public int IsText, IsTrimmed; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public float X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct TargetProperties { public uint Type, Format, Alpha; public float DpiX, DpiY; public uint Usage, Level; }
    [StructLayout(LayoutKind.Sequential)] struct Color { public float R, G, B, A; }

    void* _factory;

    public TextEngine()
    {
        Guid iid = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
        void* factory;
        ComApi.Check(DWriteCreateFactory(0, &iid, &factory), "DirectWrite");
        _factory = factory;
    }

    public void* CreateLayout(string text, FontSpec font, float size)
    {
        void* format, layout;
        font = Local(font, text);
        // Due segni invisibili ai lati: la punteggiatura di una parola araba o ebraica va dalla parte giusta anche quando la parola è sola. Quelle lettere si legano tra loro, e distanziarle le spezzerebbe.
        if (Lyrics.SongNames.Leftward(text)) (text, font) = ("\u200F" + text + "\u200F", font with { Tracking = 0 });
        var (collection, name) = Source(font.Family);
        fixed (char* family = name, locale = font.Tongue switch { Tongue.Japanese => "ja-JP", Tongue.Korean => "ko-KR", Tongue.Chinese => "zh-CN", _ => "" }, t = text)
        {
            ComApi.Check(((delegate* unmanaged<void*, char*, void*, int, int, int, float, char*, void**, int>)ComApi.Slot(_factory, 15))(
                _factory, family, (void*)collection, font.Weight, font.Italic ? 2 : 0, font.Stretch, size, locale, &format), "Font");
            ((delegate* unmanaged<void*, int, int>)ComApi.Slot(format, 5))(format, 1);   // mai andare a capo: ci pensa il compositore
            int code = ((delegate* unmanaged<void*, char*, uint, void*, float, float, void**, int>)ComApi.Slot(_factory, 18))(
                _factory, t, (uint)text.Length, format, 0, 0, &layout);
            ComApi.Release(ref format);
            ComApi.Check(code, "Testo");
        }
        if (font.Tracking != 0)
        {
            // Spaziatura tra lettere: disponibile dalla seconda versione dell'interfaccia.
            void* spaced = ComApi.Query(layout, new("9064D822-80A7-465C-A986-DF65F78B8FEB"));
            ((delegate* unmanaged<void*, float, float, float, ulong, int>)ComApi.Slot(spaced, 69))(spaced, 0, font.Tracking * size, 0, (ulong)text.Length << 32);
            ComApi.Release(ref spaced);
        }
        return layout;
    }

    public TextBox Measure(string text, FontSpec font)
    {
        const float Em = 100;
        void* layout = CreateLayout(text, font, Em);
        Metrics metrics; Overhang over; LineMetrics line; uint lines;
        ((delegate* unmanaged<void*, Metrics*, int>)ComApi.Slot(layout, 60))(layout, &metrics);
        ((delegate* unmanaged<void*, Overhang*, int>)ComApi.Slot(layout, 61))(layout, &over);
        ((delegate* unmanaged<void*, LineMetrics*, uint, uint*, int>)ComApi.Slot(layout, 59))(layout, &line, 1, &lines);
        ComApi.Release(ref layout);
        // L'area di impaginazione è 0x0, quindi le sporgenze coincidono con i bordi dell'inchiostro.
        return new TextBox(metrics.WidthWithSpaces / Em, line.Baseline / Em, -over.Left / Em, -over.Top / Em, over.Right / Em, over.Bottom / Em);
    }

    /// <summary>Inizio orizzontale di ogni carattere visibile, in ordine di lettura e in pixel.</summary>
    public float[] LetterEdges(string text, FontSpec font, float size)
    {
        void* layout = CreateLayout(text, font, size);
        uint count;
        ((delegate* unmanaged<void*, Cluster*, uint, uint*, int>)ComApi.Slot(layout, 62))(layout, null, 0, &count);
        var clusters = new Cluster[count];
        var edges = new float[count];
        fixed (Cluster* c = clusters)
            ((delegate* unmanaged<void*, Cluster*, uint, uint*, int>)ComApi.Slot(layout, 62))(layout, c, count, &count);
        uint position = 0;
        for (int i = 0; i < edges.Length; i++)
        {
            float x, y; Hit hit;
            ((delegate* unmanaged<void*, uint, int, float*, float*, Hit*, int>)ComApi.Slot(layout, 65))(layout, position, 0, &x, &y, &hit);
            edges[i] = hit.Left;
            position += clusters[i].Length;
        }
        ComApi.Release(ref layout);
        return edges;
    }

    /// <summary>Apre una sessione di disegno su una tavola che contiene solo la copertura dei caratteri.</summary>
    public SheetPainter Paint(Gpu gpu, Texture sheet) => new(this, gpu, sheet);

    public ref struct SheetPainter
    {
        readonly TextEngine _engine;
        void* _target, _brush;

        public SheetPainter(TextEngine engine, Gpu gpu, Texture sheet)
        {
            _engine = engine;
            void* surface = ComApi.Query(sheet.Resource, new("cafcb56c-6ac3-4889-bf47-9e23bbd260ec")), target, brush;
            var properties = new TargetProperties { Format = (uint)Format.Alpha8, Alpha = 1, DpiX = 96, DpiY = 96 };
            int code = ((delegate* unmanaged<void*, void*, TargetProperties*, void**, int>)ComApi.Slot(gpu.Direct2D, 15))(gpu.Direct2D, surface, &properties, &target);
            ComApi.Release(ref surface);
            ComApi.Check(code, "Tavola dei caratteri");
            var white = new Color { R = 1, G = 1, B = 1, A = 1 };
            ComApi.Check(((delegate* unmanaged<void*, Color*, void*, void**, int>)ComApi.Slot(target, 8))(target, &white, null, &brush), "Pennello");
            _target = target; _brush = brush;
            ((delegate* unmanaged<void*, uint, void>)ComApi.Slot(target, 34))(target, 2);    // bordi in scala di grigi, obbligatori con la trasparenza
            ((delegate* unmanaged<void*, void>)ComApi.Slot(target, 48))(target);
            Color clear = default;
            ((delegate* unmanaged<void*, Color*, void>)ComApi.Slot(target, 47))(target, &clear);
        }

        public readonly void Draw(string text, FontSpec font, float size, float x, float y)
        {
            void* layout = _engine.CreateLayout(text, font, size);
            ((delegate* unmanaged<void*, Point, void*, void*, uint, void>)ComApi.Slot(_target, 28))(_target, new Point { X = x, Y = y }, layout, _brush, 0);
            ComApi.Release(ref layout);
        }

        public void Dispose()
        {
            int code = ((delegate* unmanaged<void*, void*, void*, int>)ComApi.Slot(_target, 49))(_target, null, null);
            ComApi.Release(ref _brush);
            ComApi.Release(ref _target);
            ComApi.Check(code, "Disegno dei caratteri");
        }
    }

    public void Dispose() { ComApi.Release(ref _private); ComApi.Release(ref _system); ComApi.Release(ref _factory); }
}
