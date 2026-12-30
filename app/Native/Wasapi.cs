using System.Runtime.InteropServices;

namespace Strofa.Native;

/// <summary>Flusso audio condiviso di Windows, in riproduzione oppure in ascolto dell'uscita (solo per le prove).</summary>
sealed unsafe class Wasapi : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormat
    {
        public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, ExtraSize;
        public ushort ValidBits; public uint ChannelMask; public Guid SubFormat;
    }

    [DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* type, void* outer, uint context, Guid* iid, void** result);
    [DllImport("ole32.dll")] static extern void CoTaskMemFree(void* memory);

    const uint EventDriven = 0x00040000, Loopback = 0x00020000, ConvertFormat = 0x80000000, GoodConversion = 0x08000000;

    void* _client, _service, _clock;
    readonly ulong _frequency;

    public int BufferFrames { get; }
    public int Channels { get; }
    public int Rate { get; }

    /// <param name="ready">Segnalato quando il dispositivo chiede o offre altri campioni.</param>
    /// <param name="loopback">Vero per ascoltare ciò che il dispositivo sta riproducendo, nel suo formato.</param>
    public Wasapi(int channels, int rate, EventWaitHandle ready, bool loopback = false)
    {
        void* enumerator, device = null, client = null;
        Guid type = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), iid = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
        ComApi.Check(CoCreateInstance(&type, null, 23, &iid, &enumerator), "Dispositivi audio");
        try
        {
            ComApi.Check(((delegate* unmanaged<void*, int, int, void**, int>)ComApi.Slot(enumerator, 4))(enumerator, 0, 1, &device), "Nessuna uscita audio");
            iid = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
            ComApi.Check(((delegate* unmanaged<void*, Guid*, uint, void*, void**, int>)ComApi.Slot(device, 3))(device, &iid, 23, null, &client), "Uscita audio");
        }
        finally { ComApi.Release(ref device); ComApi.Release(ref enumerator); }
        _client = client;
        try { (Channels, Rate, BufferFrames, _frequency) = Prepare(channels, rate, ready, loopback); }
        catch { Dispose(); throw; }                       // senza formato o servizi l'uscita non serve: non deve restare aperta
    }

    (int Channels, int Rate, int Frames, ulong Frequency) Prepare(int channels, int rate, EventWaitHandle ready, bool loopback)
    {
        void* client = _client;
        WaveFormat format;
        uint flags = EventDriven;
        if (loopback)
        {
            WaveFormat* mix;
            ComApi.Check(((delegate* unmanaged<void*, WaveFormat**, int>)ComApi.Slot(client, 8))(client, &mix), "Formato del dispositivo");
            format = *mix;
            CoTaskMemFree(mix);
            flags |= Loopback;
        }
        else
        {
            format = new WaveFormat
            {
                Tag = 0xFFFE, Channels = (ushort)channels, Rate = (uint)rate, Bits = 32, ValidBits = 32, ExtraSize = 22,
                BlockAlign = (ushort)(channels * 4), BytesPerSecond = (uint)(rate * channels * 4),
                ChannelMask = channels switch { 1 => 0x4, 2 => 0x3, 6 => 0x3F, 8 => 0x63F, _ => 0u },
                SubFormat = new("00000003-0000-0010-8000-00aa00389b71"),
            };
            flags |= ConvertFormat | GoodConversion;
        }
        // 100 ms di riserva: abbastanza per non interrompersi quando il gioco occupa la CPU.
        ComApi.Check(((delegate* unmanaged<void*, int, uint, long, long, WaveFormat*, void*, int>)ComApi.Slot(client, 3))(client, 0, flags, 1_000_000, 0, &format, null), "Avvio del flusso audio");
        ComApi.Check(((delegate* unmanaged<void*, void*, int>)ComApi.Slot(client, 13))(client, (void*)ready.SafeWaitHandle.DangerousGetHandle()), "Evento audio");
        uint size;
        ComApi.Check(((delegate* unmanaged<void*, uint*, int>)ComApi.Slot(client, 4))(client, &size), "Buffer audio");
        _service = Service(loopback ? new("C8ADBD64-E71E-48a0-A4DE-185C395CD317") : new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"));
        _clock = Service(new("CD63314F-3FBA-4a1b-812C-EF96358728E7"));
        ulong frequency;
        ComApi.Check(((delegate* unmanaged<void*, ulong*, int>)ComApi.Slot(_clock, 3))(_clock, &frequency), "Clock audio");
        return (format.Channels, (int)format.Rate, (int)size, frequency);
    }

    void* Service(Guid iid)
    {
        void* result;
        ComApi.Check(((delegate* unmanaged<void*, Guid*, void**, int>)ComApi.Slot(_client, 14))(_client, &iid, &result), "Servizio audio");
        return result;
    }

    int Call(int slot) => ((delegate* unmanaged<void*, int>)ComApi.Slot(_client, slot))(_client);
    public void Start() => ComApi.Check(Call(10), "Avvio audio");
    public void Stop() => ComApi.Check(Call(11), "Arresto audio");
    /// <summary>Svuota il buffer e riporta il clock a zero.</summary>
    public void Reset() => ComApi.Check(Call(12), "Azzeramento audio");

    public int Padding
    {
        get
        {
            uint value;
            ComApi.Check(((delegate* unmanaged<void*, uint*, int>)ComApi.Slot(_client, 6))(_client, &value), "Buffer audio");
            return (int)value;
        }
    }

    /// <summary>Secondi realmente usciti dal dispositivo e istante (QPC, in secondi) a cui si riferiscono.</summary>
    public (double Position, double At) Clock()
    {
        ulong position, at;
        ComApi.Check(((delegate* unmanaged<void*, ulong*, ulong*, int>)ComApi.Slot(_clock, 4))(_clock, &position, &at), "Clock audio");
        return ((double)position / _frequency, at / 1e7);
    }

    public float* GetRenderBuffer(int frames)
    {
        byte* data;
        ComApi.Check(((delegate* unmanaged<void*, uint, byte**, int>)ComApi.Slot(_service, 3))(_service, (uint)frames, &data), "Buffer audio");
        return (float*)data;
    }

    public void ReleaseRenderBuffer(int frames) =>
        ComApi.Check(((delegate* unmanaged<void*, uint, uint, int>)ComApi.Slot(_service, 4))(_service, (uint)frames, 0), "Buffer audio");

    /// <summary>Pacchetto successivo in ascolto. <paramref name="at"/> è l'istante QPC del suo primo campione.</summary>
    public bool TryCapture(out float* data, out int frames, out bool silent, out double at)
    {
        byte* d; uint n, flags; ulong devicePosition, stamp;
        int code = ((delegate* unmanaged<void*, byte**, uint*, uint*, ulong*, ulong*, int>)ComApi.Slot(_service, 3))(_service, &d, &n, &flags, &devicePosition, &stamp);
        ComApi.Check(code, "Ascolto audio");
        data = (float*)d; frames = (int)n; silent = (flags & 2) != 0; at = stamp / 1e7;
        return code == 0 && n > 0;
    }

    public void ReleaseCapture(int frames) =>
        ComApi.Check(((delegate* unmanaged<void*, uint, int>)ComApi.Slot(_service, 4))(_service, (uint)frames), "Ascolto audio");

    public void Dispose()
    {
        if (_client != null) Call(11);
        ComApi.Release(ref _clock);
        ComApi.Release(ref _service);
        ComApi.Release(ref _client);
    }
}
