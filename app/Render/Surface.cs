using System.Runtime.InteropServices;
using Strofa.Native;

namespace Strofa.Render;

/// <summary>Superficie trasparente di una finestra, composta da Windows senza copie intermedie.</summary>
sealed unsafe class Surface : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct SwapDesc { public uint Width, Height, Format; public int Stereo; public uint Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }

    readonly Gpu _gpu;
    readonly nint _window;
    void* _swap, _target, _visual, _back;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public void* Back => _back;

    public Surface(Gpu gpu, nint window)
    {
        (_gpu, _window) = (gpu, window);
        Rect client;
        Win32.GetClientRect(window, &client);
        (Width, Height) = (Math.Max(16, client.Width), Math.Max(16, client.Height));
        var desc = new SwapDesc { Width = (uint)Width, Height = (uint)Height, Format = (uint)Format.Bgra8, Samples = 1, Usage = 0x20, Buffers = 2, Effect = 4, Alpha = 1 };
        void* swap, target, visual, composition = gpu.Composition;
        ComApi.Check(((delegate* unmanaged<void*, void*, SwapDesc*, void*, void**, int>)ComApi.Slot(gpu.Factory, 24))(gpu.Factory, gpu.Device, &desc, null, &swap), "Superficie");
        _swap = swap;
        ComApi.Check(((delegate* unmanaged<void*, nint, int, void**, int>)ComApi.Slot(composition, 6))(composition, window, 1, &target), "Composizione");
        ComApi.Check(((delegate* unmanaged<void*, void**, int>)ComApi.Slot(composition, 7))(composition, &visual), "Composizione");
        _target = target; _visual = visual;
        ComApi.Check(((delegate* unmanaged<void*, void*, int>)ComApi.Slot(visual, 15))(visual, swap), "Composizione");
        ComApi.Check(((delegate* unmanaged<void*, void*, int>)ComApi.Slot(target, 3))(target, visual), "Composizione");
        ComApi.Check(((delegate* unmanaged<void*, int>)ComApi.Slot(composition, 3))(composition), "Composizione");
        CreateBackBuffer();
    }

    void CreateBackBuffer()
    {
        Guid iid = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        void* texture;
        ComApi.Check(((delegate* unmanaged<void*, uint, Guid*, void**, int>)ComApi.Slot(_swap, 9))(_swap, 0, &iid, &texture), "Superficie");
        _back = _gpu.CreateTarget(texture);
        ComApi.Release(ref texture);
    }

    /// <summary>Adegua la superficie alla finestra. Falso se la misura non è cambiata o la finestra è ridotta a icona.</summary>
    public bool Resize()
    {
        Rect client;
        Win32.GetClientRect(_window, &client);
        if (client.Width < 16 || client.Height < 16 || client.Width == Width && client.Height == Height) return false;
        (Width, Height) = (client.Width, client.Height);
        _gpu.SetTarget(null, Width, Height);
        ComApi.Release(ref _back);
        ComApi.Check(((delegate* unmanaged<void*, uint, uint, uint, uint, uint, int>)ComApi.Slot(_swap, 13))(_swap, 0, (uint)Width, (uint)Height, 0, 0), "Ridimensionamento");
        CreateBackBuffer();
        return true;
    }

    /// <summary>Intervallo 0: ogni fotogramma sostituisce quello in coda, quindi non si accumula ritardo sui monitor lenti.</summary>
    public void Present() => ComApi.Check(((delegate* unmanaged<void*, uint, uint, int>)ComApi.Slot(_swap, 8))(_swap, 0, 0), "Presentazione");

    public void Dispose()
    {
        _gpu.SetTarget(null, 1, 1);
        ComApi.Release(ref _back);
        ComApi.Release(ref _visual);
        ComApi.Release(ref _target);
        ComApi.Release(ref _swap);
    }
}
