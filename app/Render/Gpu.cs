using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Strofa.Native;

namespace Strofa.Render;

/// <summary>Costanti condivise dagli shader. Stesso ordine del blocco Frame in Shaders.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
struct FrameConstants
{
    public Vector2 Size; public float Time, Seed;
    public Vector3 Base; public float Grain;
    public Vector3 LightA; public float Vignette;
    public Vector3 LightB; public float Shadow;
    public Vector3 Dust; public float DustScale;
    public Vector3 Tint; public float LinearAlpha;
    public Vector2 Camera; public float Backdrop, BackLight;
    public float BackTime, BackScale, BackBlur, Paper;
    public float Bolt, Bloom, PhotoLight, Gradient;
    public Vector2 Tilt; public float Mirror, MirrorAlpha;
    public Vector4 Audio, FxA, FxB, PropBox, PropFx, PropLook, PropLight, PropSize, Picture, Photo, Air, LayerA, LayerB, LayerC, WaveBox, WaveFx, WaveMore, WaveHole, Area, Printed, Urban, Rhythm, Plate, PlateFx, PlateTone, Edge, HitsA, HitsB;
    public Heard Heard;
}

/// <summary>I campioni di <see cref="Media.Sound"/>, scritti uno dopo l'altro nel blocco delle costanti.</summary>
[InlineArray(Media.Sound.Count)]
struct Heard { Vector4 _first; }

/// <summary>Un quadrilatero di testo. Stesso ordine della struttura Item in Shaders.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
struct GpuItem { public Vector4 Box, Uv, Turn, Lit, Unlit, Fx, Clip, More; }

enum Format : uint { Rgba8 = 28, Bgra8 = 87, Alpha8 = 65, Red8 = 61, Half4 = 10, Deep = 24 }

enum Pass { Field, Back, Dust, Text, BlurH, BlurV, Frame, Prop, Post, Copy, Land, Photo, Pane, Soft, Wave, Fade, Refine, Halo, Plate }

sealed unsafe class Texture : IDisposable
{
    void* _resource, _view, _target;
    int _holders = 1;
    public void* Resource => _resource;
    public void* View => _view;
    public void* Target => _target;
    public int Width { get; }
    public int Height { get; }
    public Format Format { get; }
    /// <summary>Vero se la texture ha anche le sue riduzioni.</summary>
    public bool Mips { get; }

    public Texture(void* resource, void* view, void* target, int width, int height, Format format, bool mips)
    {
        _resource = resource; _view = view; _target = target; Width = width; Height = height; Format = format; Mips = mips;
    }

    /// <summary>La stessa texture per qualcun altro, che la libera per conto suo: sparisce quando nessuno la tiene più.</summary>
    public Texture Share() { _holders++; return this; }

    public void Dispose()
    {
        if (--_holders > 0) return;
        ComApi.Release(ref _target);
        ComApi.Release(ref _view);
        ComApi.Release(ref _resource);
    }
}

/// <summary>Un solo dispositivo Direct3D 11 per tutte le finestre, con i pochi passaggi che il programma usa.</summary>
sealed unsafe class Gpu : IDisposable
{
    public const int MaxItems = 2048;

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(void* adapter, uint driver, void* software, uint flags, void* levels, uint levelCount, uint sdk, void** device, uint* level, void** context);
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(Guid* iid, void** factory);
    [DllImport("dcomp.dll")] static extern int DCompositionCreateDevice(void* dxgiDevice, Guid* iid, void** device);
    [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(uint type, Guid* iid, void* options, void** factory);
    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(byte* source, nuint length, byte* name, void* defines, void* include, byte* entry, byte* target, uint flags, uint flags2, void** code, void** errors);

    [StructLayout(LayoutKind.Sequential)] struct TextureDesc { public uint Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    [StructLayout(LayoutKind.Sequential)] struct BufferDesc { public uint Bytes, Usage, Bind, Cpu, Misc, Stride; }
    [StructLayout(LayoutKind.Sequential)] struct Mapped { public void* Data; public uint RowPitch, DepthPitch; }
    [StructLayout(LayoutKind.Sequential)] struct Viewport { public float X, Y, W, H, Near, Far; }

    void* _device, _context, _factory, _composition, _d2d;
    void* _constants, _items, _itemsView, _blend, _raster, _sampler;
    readonly void*[] _vertex = new void*[5], _pixel = new void*[19];
    static readonly int[] VertexOf = [0, 0, 1, 2, 2, 2, 0, 3, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0];

    /// <summary>Dove si preparano le parole prima di mandarle alla scheda video. Si disegna sempre da un thread solo, quindi ne basta uno per tutte le finestre.</summary>
    public GpuItem[] Scratch { get; } = new GpuItem[MaxItems];

    public void* Device => _device;
    public void* Context => _context;
    public void* Factory => _factory;
    public void* Composition => _composition;
    public void* Direct2D => _d2d;

    /// <summary>Restituisce subito alla scheda video la memoria già liberata: di solito succede da sé, al fotogramma dopo.</summary>
    public void Flush()
    {
        ((delegate* unmanaged<void*, void>)ComApi.Slot(_context, 110))(_context);      // stacca le texture rimaste collegate
        ((delegate* unmanaged<void*, void>)ComApi.Slot(_context, 111))(_context);
        Bind();
    }

    public Gpu()
    {
        void* device, context, dxgi, factory, composition, d2d; uint level;
        // Qui si danno pochi comandi per fotogramma: i thread con cui il driver li ripartisce costano più del lavoro che tolgono. Misurato: un terzo del processore in meno.
        const uint Bgra = 0x20, SingleHand = 8;
        int code = D3D11CreateDevice(null, 1, null, Bgra | SingleHand, null, 0, 7, &device, &level, &context);
        if (code < 0) code = D3D11CreateDevice(null, 1, null, Bgra, null, 0, 7, &device, &level, &context);
        if (code < 0) code = D3D11CreateDevice(null, 5, null, 0x20, null, 0, 7, &device, &level, &context);   // senza scheda video: resa via CPU
        ComApi.Check(code, "Direct3D 11");
        _device = device; _context = context;

        dxgi = ComApi.Query(device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
        Guid iid = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
        ComApi.Check(CreateDXGIFactory1(&iid, &factory), "DXGI");
        iid = new("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
        ComApi.Check(DCompositionCreateDevice(dxgi, &iid, &composition), "DirectComposition");
        iid = new("06152247-6f50-465a-9245-118bfd3b6007");
        ComApi.Check(D2D1CreateFactory(0, &iid, null, &d2d), "Direct2D");
        Ample = Dedicated(dxgi) >= 4L << 30;
        ComApi.Release(ref dxgi);
        _factory = factory; _composition = composition; _d2d = d2d;

        CreateShaders();
        _constants = CreateBuffer((sizeof(FrameConstants) + 15) & ~15, bind: 4, misc: 0, stride: 0);
        _items = CreateBuffer(MaxItems * sizeof(GpuItem), bind: 8, misc: 0x40, stride: sizeof(GpuItem));
        void* view;
        ComApi.Check(((delegate* unmanaged<void*, void*, void*, void**, int>)ComApi.Slot(_device, 7))(_device, _items, null, &view), "Vista del buffer");
        _itemsView = view;
        CreateStates();
        Bind();
    }

    // ------------------------------------------------------------ risorse

    static readonly string[] Entries = ["FullVS", "DustVS", "TextVS", "PropVS", "WaveVS", "FieldPS", "BackPS", "DustPS", "TextPS", "BlurHPS", "BlurVPS", "FramePS", "PropPS", "PostPS", "CopyPS", "LandPS", "PhotoPS", "PanePS", "SoftPS", "WavePS", "FadePS", "RefinePS", "HaloPS", "PlatePS"];

    void CreateShaders()
    {
        var codes = ReadyShaders() ?? CompileShaders();
        for (int i = 0; i < _vertex.Length; i++) _vertex[i] = CreateShader(codes[i], 12);
        for (int i = 0; i < _pixel.Length; i++) _pixel[i] = CreateShader(codes[_vertex.Length + i], 15);
    }

    static byte[]? Resource(string name)
    {
        using var stream = typeof(Gpu).Assembly.GetManifestResourceStream(name);
        if (stream == null) return null;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    /// Gli shader già compilati, se corrispondono al sorgente: compilarli a ogni avvio costerebbe secondi.
    /// Li prepara il comando "shader" delle prove. Il file contiene l'impronta del sorgente e poi, per ogni shader, lunghezza e codice.
    /// </summary>
    public static byte[][]? ReadyShaders()
    {
        if (Resource("Shaders.bin") is not { } ready || !SHA256.HashData(Resource("Shaders.hlsl")!).AsSpan().SequenceEqual(ready.AsSpan(0, 32))) return null;
        var codes = new byte[Entries.Length][];
        int at = 32;
        for (int i = 0; i < codes.Length; i++)
        {
            int length = BitConverter.ToInt32(ready, at);
            codes[i] = ready[(at + 4)..(at + 4 + length)];
            at += 4 + length;
        }
        return codes;
    }

    /// <summary>Compila gli shader e li scrive nel file che il programma incorpora.</summary>
    public static void WriteShaders(string path)
    {
        using var file = new BinaryWriter(File.Create(path));
        file.Write(SHA256.HashData(Resource("Shaders.hlsl")!));
        foreach (var code in CompileShaders()) { file.Write(code.Length); file.Write(code); }
    }

    /// <summary>Ogni shader è indipendente: si compilano insieme.</summary>
    static byte[][] CompileShaders()
    {
        var source = Resource("Shaders.hlsl")!;
        var codes = new byte[Entries.Length][];
        Parallel.For(0, codes.Length, i => codes[i] = Compile(source, Entries[i], Entries[i].EndsWith("VS") ? "vs_5_0" : "ps_5_0"));
        return codes;
    }

    static byte[] Compile(byte[] source, string entry, string target)
    {
        void* code = null, errors = null;
        fixed (byte* s = source, e = Encoding.ASCII.GetBytes(entry + '\0'), t = Encoding.ASCII.GetBytes(target + '\0'))
        {
            const uint Optimize = 1 << 15;
            if (D3DCompile(s, (nuint)source.Length, null, null, null, e, t, Optimize, 0, &code, &errors) < 0)
                throw new InvalidOperationException($"{entry}: {Encoding.ASCII.GetString(Bytes(errors))}");
        }
        var bytes = Bytes(code);
        ComApi.Release(ref errors);
        ComApi.Release(ref code);
        return bytes;

        static byte[] Bytes(void* blob) => new ReadOnlySpan<byte>(((delegate* unmanaged<void*, void*>)ComApi.Slot(blob, 3))(blob), (int)((delegate* unmanaged<void*, nuint>)ComApi.Slot(blob, 4))(blob)).ToArray();
    }

    void* CreateShader(byte[] code, int slot)
    {
        void* shader;
        fixed (byte* bytes = code)
            ComApi.Check(((delegate* unmanaged<void*, void*, nuint, void*, void**, int>)ComApi.Slot(_device, slot))(_device, bytes, (nuint)code.Length, null, &shader), "Shader");
        return shader;
    }

    void* CreateBuffer(int bytes, uint bind, uint misc, int stride)
    {
        const uint Dynamic = 2, CpuWrite = 0x10000;
        var desc = new BufferDesc { Bytes = (uint)bytes, Usage = Dynamic, Bind = bind, Cpu = CpuWrite, Misc = misc, Stride = (uint)stride };
        void* buffer;
        ComApi.Check(((delegate* unmanaged<void*, BufferDesc*, void*, void**, int>)ComApi.Slot(_device, 3))(_device, &desc, null, &buffer), "Buffer");
        return buffer;
    }

    void CreateStates()
    {
        void* state;
        uint* blend = stackalloc uint[66];
        new Span<uint>(blend, 66).Clear();
        // Alfa premoltiplicato: sorgente + destinazione * (1 - alfa).
        ReadOnlySpan<uint> premultiplied = [1, 2, 6, 1, 2, 6, 1, 15];
        premultiplied.CopyTo(new Span<uint>(blend + 2, 8));
        ComApi.Check(((delegate* unmanaged<void*, void*, void**, int>)ComApi.Slot(_device, 20))(_device, blend, &state), "Fusione");
        _blend = state;

        uint* raster = stackalloc uint[10] { 3, 1, 0, 0, 0, 0, 1, 0, 0, 0 };
        ComApi.Check(((delegate* unmanaged<void*, void*, void**, int>)ComApi.Slot(_device, 22))(_device, raster, &state), "Rasterizzatore");
        _raster = state;

        uint* sampler = stackalloc uint[13] { 0x15, 3, 3, 3, 0, 1, 1, 0, 0, 0, 0, 0, BitConverter.SingleToUInt32Bits(float.MaxValue) };
        ComApi.Check(((delegate* unmanaged<void*, void*, void**, int>)ComApi.Slot(_device, 23))(_device, sampler, &state), "Campionatore");
        _sampler = state;
    }

    /// <summary>Stato comune a tutti i passaggi: si imposta una volta sola.</summary>
    void Bind()
    {
        fixed (void** constants = &_constants, view = &_itemsView, sampler = &_sampler)
        {
            ((delegate* unmanaged<void*, uint, uint, void**, void>)ComApi.Slot(_context, 7))(_context, 0, 1, constants);
            ((delegate* unmanaged<void*, uint, uint, void**, void>)ComApi.Slot(_context, 16))(_context, 0, 1, constants);
            ((delegate* unmanaged<void*, uint, uint, void**, void>)ComApi.Slot(_context, 25))(_context, 0, 1, view);
            ((delegate* unmanaged<void*, uint, uint, void**, void>)ComApi.Slot(_context, 8))(_context, 0, 1, view);
            ((delegate* unmanaged<void*, uint, uint, void**, void>)ComApi.Slot(_context, 10))(_context, 0, 1, sampler);
        }
        ((delegate* unmanaged<void*, void*, void>)ComApi.Slot(_context, 43))(_context, _raster);
        ((delegate* unmanaged<void*, void*, float*, uint, void>)ComApi.Slot(_context, 35))(_context, _blend, null, 0xFFFFFFFF);
        ((delegate* unmanaged<void*, uint, void>)ComApi.Slot(_context, 24))(_context, 5);   // strisce di triangoli
    }

    /// <param name="mips">Con le riduzioni, da aggiornare con <see cref="Reduce"/> dopo averci disegnato.</param>
    public Texture CreateTexture(int width, int height, Format format, bool target = true, bool mips = false)
    {
        var desc = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = mips ? 0u : 1, Array = 1, Format = (uint)format, Samples = 1, Bind = target ? 0x28u : 8u, Misc = mips ? 1u : 0 };
        void* resource, view, rendered = null;
        ComApi.Check(((delegate* unmanaged<void*, TextureDesc*, void*, void**, int>)ComApi.Slot(_device, 5))(_device, &desc, null, &resource), "Texture");
        ComApi.Check(((delegate* unmanaged<void*, void*, void*, void**, int>)ComApi.Slot(_device, 7))(_device, resource, null, &view), "Vista della texture");
        if (target) rendered = CreateTarget(resource);
        return new Texture(resource, view, rendered, width, height, format, mips);
    }

    /// <summary>Immagine con tutte le riduzioni, usate per sfocarla senza costi.</summary>
    public Texture CreateImage(ReadOnlySpan<byte> bgra, int width, int height)
    {
        var desc = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = 0, Array = 1, Format = (uint)Format.Bgra8, Samples = 1, Bind = 0x28, Misc = 1 };
        void* resource, view;
        ComApi.Check(((delegate* unmanaged<void*, TextureDesc*, void*, void**, int>)ComApi.Slot(_device, 5))(_device, &desc, null, &resource), "Immagine");
        ComApi.Check(((delegate* unmanaged<void*, void*, void*, void**, int>)ComApi.Slot(_device, 7))(_device, resource, null, &view), "Vista della immagine");
        fixed (byte* pixels = bgra)
            ((delegate* unmanaged<void*, void*, uint, void*, void*, uint, uint, void>)ComApi.Slot(_context, 48))(_context, resource, 0, null, pixels, (uint)width * 4, 0);
        var image = new Texture(resource, view, null, width, height, Format.Bgra8, true);
        Reduce(image);
        return image;
    }

    /// <summary>
    /// Copia una texture in un'altra della stessa misura e ne ricalcola le riduzioni. Serve ai fotogrammi di un video:
    /// chi li consegna può aver usato lo stesso contesto, quindi lo stato comune si imposta di nuovo.
    /// </summary>
    public void CopyTo(Texture from, Texture to)
    {
        Bind();
        ((delegate* unmanaged<void*, void*, uint, uint, uint, uint, void*, uint, void*, void>)ComApi.Slot(_context, 46))(_context, to.Resource, 0, 0, 0, 0, from.Resource, 0, null);
        if (to.Mips) Reduce(to);
    }

    /// <summary>Ricalcola le riduzioni di un'immagine.</summary>
    public void Reduce(Texture texture) => ((delegate* unmanaged<void*, void*, void>)ComApi.Slot(_context, 54))(_context, texture.View);

    public void* CreateTarget(void* resource)
    {
        void* target;
        ComApi.Check(((delegate* unmanaged<void*, void*, void*, void**, int>)ComApi.Slot(_device, 9))(_device, resource, null, &target), "Destinazione");
        return target;
    }

    // ------------------------------------------------------------ disegno

    public void SetTarget(void* target, int width, int height, int x = 0, int y = 0)
    {
        ((delegate* unmanaged<void*, uint, void**, void*, void>)ComApi.Slot(_context, 33))(_context, 1, &target, null);
        var viewport = new Viewport { X = x, Y = y, W = width, H = height, Far = 1 };
        ((delegate* unmanaged<void*, uint, Viewport*, void>)ComApi.Slot(_context, 44))(_context, 1, &viewport);
    }

    /// <summary>Smette di disegnare su ciò che si è appena finito: una texture ancora in uso come destinazione non si può leggere, e chi la legge vede nero.</summary>
    public void Release()
    {
        void* none = null;
        ((delegate* unmanaged<void*, uint, void**, void*, void>)ComApi.Slot(_context, 33))(_context, 1, &none, null);
    }

    public void Clear(void* target)
    {
        Vector4 transparent = default;
        ((delegate* unmanaged<void*, void*, Vector4*, void>)ComApi.Slot(_context, 50))(_context, target, &transparent);
    }

    public void SetConstants(in FrameConstants constants) => Upload(_constants, new ReadOnlySpan<byte>(Unsafe.AsPointer(ref Unsafe.AsRef(in constants)), sizeof(FrameConstants)));
    public void SetItems(ReadOnlySpan<GpuItem> items) => Upload(_items, MemoryMarshal.AsBytes(items));

    void Upload(void* buffer, ReadOnlySpan<byte> data)
    {
        const uint Discard = 4;
        Mapped mapped;
        ComApi.Check(((delegate* unmanaged<void*, void*, uint, uint, uint, Mapped*, int>)ComApi.Slot(_context, 14))(_context, buffer, 0, Discard, 0, &mapped), "Aggiornamento");
        data.CopyTo(new Span<byte>(mapped.Data, data.Length));
        ((delegate* unmanaged<void*, void*, uint, void>)ComApi.Slot(_context, 15))(_context, buffer, 0);
    }

    /// <param name="slot">1: tavola dei caratteri, 2: aloni, 3: fondo, 4: copertina, 5: scena da elaborare, 6: foto di sottofondo, 7: livelli morbidi, 8: vetro bagnato.</param>
    public void SetTexture(int slot, Texture? texture)
    {
        void* view = texture == null ? null : texture.View;
        ((delegate* unmanaged<void*, uint, uint, void**, void>)ComApi.Slot(_context, 8))(_context, (uint)slot, 1, &view);
    }

    public void Draw(Pass pass, int instances = 1)
    {
        ((delegate* unmanaged<void*, void*, void*, uint, void>)ComApi.Slot(_context, 11))(_context, _vertex[VertexOf[(int)pass]], null, 0);
        ((delegate* unmanaged<void*, void*, void*, uint, void>)ComApi.Slot(_context, 9))(_context, _pixel[(int)pass], null, 0);
        uint vertices = VertexOf[(int)pass] == 0 ? 3u : 4u;
        ((delegate* unmanaged<void*, uint, uint, uint, uint, void>)ComApi.Slot(_context, 21))(_context, vertices, (uint)instances, 0, 0);
    }

    /// <summary>Vero se la scheda video ha almeno quattro gigabyte suoi: una grafica integrata non li ha.</summary>
    public bool Ample { get; }

    static long Dedicated(void* dxgi)
    {
        void* adapter;
        if (((delegate* unmanaged<void*, void**, int>)ComApi.Slot(dxgi, 7))(dxgi, &adapter) < 0) return 0;
        byte* about = stackalloc byte[304];              // DXGI_ADAPTER_DESC: nome, quattro numeri, poi la memoria
        long memory = ((delegate* unmanaged<void*, byte*, int>)ComApi.Slot(adapter, 8))(adapter, about) < 0 ? 0 : *(long*)(about + 272);
        ComApi.Release(ref adapter);
        return memory;
    }

    // ------------------------------------------------------------ misure e letture, usate dalle prove

    /// <summary>Copia i pixel in memoria. Lento: serve alle prove, mai durante la riproduzione.</summary>
    public byte[] Read(Texture texture)
    {
        var desc = new TextureDesc { Width = (uint)texture.Width, Height = (uint)texture.Height, Mips = 1, Array = 1, Format = (uint)Format.Bgra8, Samples = 1, Usage = 3, Cpu = 0x20000 };
        void* staging; Mapped mapped;
        ComApi.Check(((delegate* unmanaged<void*, TextureDesc*, void*, void**, int>)ComApi.Slot(_device, 5))(_device, &desc, null, &staging), "Copia");
        ((delegate* unmanaged<void*, void*, uint, uint, uint, uint, void*, uint, void*, void>)ComApi.Slot(_context, 46))(_context, staging, 0, 0, 0, 0, texture.Resource, 0, null);
        ComApi.Check(((delegate* unmanaged<void*, void*, uint, uint, uint, Mapped*, int>)ComApi.Slot(_context, 14))(_context, staging, 0, 1, 0, &mapped), "Copia");
        var pixels = new byte[texture.Width * texture.Height * 4];
        for (int y = 0; y < texture.Height; y++)
            new ReadOnlySpan<byte>((byte*)mapped.Data + y * mapped.RowPitch, texture.Width * 4).CopyTo(pixels.AsSpan(y * texture.Width * 4));
        ((delegate* unmanaged<void*, void*, uint, void>)ComApi.Slot(_context, 15))(_context, staging, 0);
        ComApi.Release(ref staging);
        return pixels;
    }

    /// <summary>Copia un rettangolo da un'immagine a un'altra senza passare dalla memoria. Solo per le prove.</summary>
    public void Copy(Texture from, uint left, uint top, uint right, uint bottom, Texture to, uint x, uint y)
    {
        uint* box = stackalloc uint[6] { left, top, 0, right, bottom, 1 };
        ((delegate* unmanaged<void*, void*, uint, uint, uint, uint, void*, uint, void*, void>)ComApi.Slot(_context, 46))(_context, to.Resource, 0, x, y, 0, from.Resource, 0, box);
    }

    /// <summary>Tempo GPU di un gruppo di comandi, in millisecondi. Attende la fine: solo per le prove.</summary>
    public double Measure(Action commands)
    {
        void* disjoint = Query(3), begin = Query(2), end = Query(2);
        var mark = (delegate* unmanaged<void*, void*, void>)ComApi.Slot(_context, 28);
        ((delegate* unmanaged<void*, void*, void>)ComApi.Slot(_context, 27))(_context, disjoint);
        mark(_context, begin);
        commands();
        mark(_context, end);
        mark(_context, disjoint);
        ulong from = 0, to = 0; ulong* clock = stackalloc ulong[2];
        Wait(begin, &from, 8); Wait(end, &to, 8); Wait(disjoint, clock, 16);
        ComApi.Release(ref disjoint); ComApi.Release(ref begin); ComApi.Release(ref end);
        return clock[1] != 0 ? double.NaN : (to - from) * 1000.0 / clock[0];
    }

    void* Query(uint type)
    {
        uint* desc = stackalloc uint[2] { type, 0 };
        void* query;
        ComApi.Check(((delegate* unmanaged<void*, void*, void**, int>)ComApi.Slot(_device, 24))(_device, desc, &query), "Misura GPU");
        return query;
    }

    void Wait(void* query, void* data, uint size)
    {
        while (((delegate* unmanaged<void*, void*, void*, uint, uint, int>)ComApi.Slot(_context, 29))(_context, query, data, size, 0) != 0) Thread.Yield();
    }

    public void Dispose()
    {
        ((delegate* unmanaged<void*, void>)ComApi.Slot(_context, 110))(_context);
        for (int i = 0; i < _vertex.Length; i++) ComApi.Release(ref _vertex[i]);
        for (int i = 0; i < _pixel.Length; i++) ComApi.Release(ref _pixel[i]);
        ComApi.Release(ref _itemsView); ComApi.Release(ref _items); ComApi.Release(ref _constants);
        ComApi.Release(ref _blend); ComApi.Release(ref _raster); ComApi.Release(ref _sampler);
        ComApi.Release(ref _d2d); ComApi.Release(ref _composition); ComApi.Release(ref _factory);
        ComApi.Release(ref _context); ComApi.Release(ref _device);
    }
}
