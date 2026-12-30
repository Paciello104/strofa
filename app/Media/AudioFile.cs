using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Strofa.Native;

namespace Strofa.Media;

/// <summary>Decodifica un file audio con i codec già presenti in Windows (Media Foundation).</summary>
sealed unsafe partial class AudioFile : IDisposable
{
    const uint AudioStream = 0xFFFFFFFD, AllStreams = 0xFFFFFFFE, MediaSource = 0xFFFFFFFF, EndOfStream = 2;
    static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid Audio = new("73647561-0000-0010-8000-00aa00389b71"), Float = new("00000003-0000-0010-8000-00aa00389b71");
    static readonly Guid ChannelCount = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), SampleRate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    static readonly Guid DurationKey = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public long Value; }

    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(void** type);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, void* attributes, void** reader);

    static bool _started;
    void* _reader, _sample, _buffer;

    public int Channels { get; private set; }
    public int Rate { get; private set; }
    public double Duration { get; private set; }

    /// <summary>Fotogrammi audio pronti in <see cref="Data"/>, a partire da <see cref="Time"/>.</summary>
    public float* Data { get; private set; }
    public int Frames { get; private set; }
    public double Time { get; private set; }

    public AudioFile(string path)
    {
        _reader = Open(path);
        void* type = null;
        try
        {
            ComApi.Check(MFCreateMediaType(&type), "Formato audio");
            SetGuid(type, MajorType, Audio);
            SetGuid(type, SubType, Float);
            ComApi.Check(((delegate* unmanaged<void*, uint, void*, void*, int>)ComApi.Slot(_reader, 7))(_reader, AudioStream, null, type), "Decodifica audio");
            ComApi.Release(ref type);

            ComApi.Check(((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(_reader, 6))(_reader, AudioStream, &type), "Formato decodificato");
            Channels = GetInt(type, ChannelCount);
            Rate = GetInt(type, SampleRate);
            Duration = ReadDuration(_reader);
        }
        catch { Dispose(); throw; }                       // un file che non si può suonare non deve restare occupato
        finally { ComApi.Release(ref type); }
    }

    static void* Open(string path)
    {
        if (!_started) { ComApi.Check(MFStartup(0x00020070, 1), "Media Foundation"); _started = true; }
        void* reader;
        ComApi.Check(MFCreateSourceReaderFromURL(path, null, &reader), "Apertura del file audio");
        var select = (delegate* unmanaged<void*, uint, int, int>)ComApi.Slot(reader, 4);
        select(reader, AllStreams, 0);
        int code = select(reader, AudioStream, 1);
        if (code < 0) ComApi.Release(ref reader);
        ComApi.Check(code, "Il file non contiene audio");
        return reader;
    }

    static double ReadDuration(void* reader)
    {
        PropVariant value = default;
        Guid key = DurationKey;
        int code = ((delegate* unmanaged<void*, uint, Guid*, PropVariant*, int>)ComApi.Slot(reader, 12))(reader, MediaSource, &key, &value);
        return code < 0 ? 0 : value.Value / 1e7;
    }

    /// <summary>
    /// Impronta calcolata sull'audio compresso, senza passare dai tag: rinominare il file o correggere
    /// titolo e copertina non fa perdere il profilo del brano. Oltre all'inizio si leggono altri tratti lungo tutto il file:
    /// due versioni con la stessa introduzione e la stessa durata, per esempio cantata e strumentale, sono brani diversi.
    /// </summary>
    /// <returns>L'impronta, e quella che dava la 0.6.3, che leggeva solo l'inizio: nulla se è la stessa.</returns>
    public static (string Print, string? Old) Fingerprint(string path)
    {
        const int Start = 1 << 20, Piece = 1 << 17, Pieces = 8;
        void* reader = Open(path), sample = null, buffer = null;
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[]? flac = null;
            double duration = ReadDuration(reader);
            hash.AppendData(BitConverter.GetBytes((long)Math.Round(duration * 100)));
            bool more = Add(Start);
            var old = Name();
            if (flac != null) return ("file-" + Convert.ToHexStringLower(SHA256.HashData(flac))[..24], old);
            if (!more) return (old, null);                // il file è finito: è già stato letto tutto
            for (int i = 1; i <= Pieces; i++) if (Move(reader, duration * i / (Pieces + .5)) >= 0) Add(Piece);
            return (Name(), old);

            string Name() => "file-" + Convert.ToHexStringLower(hash.GetCurrentHash())[..24];
            bool Add(int enough)
            {
                for (int total = 0; total < enough;)
                {
                    if (!Read(reader, out sample, out _)) return false;
                    Lock(sample, out buffer, out var data, out uint length);
                    var piece = new ReadOnlySpan<byte>(data, (int)length);
                    // Di un FLAC Windows passa il file com'è, etichette comprese. Il primo blocco però contiene la firma di tutto l'audio, se chi lo ha creato l'ha scritta.
                    if (total == 0 && flac == null && piece.Length > 42 && piece.StartsWith("fLaC"u8) && piece[26..42].ContainsAnyExcept((byte)0)) flac = piece[8..42].ToArray();
                    hash.AppendData(piece);
                    total += (int)length;
                    Unlock(ref buffer, ref sample);
                }
                return true;
            }
        }
        finally { Unlock(ref buffer, ref sample); ComApi.Release(ref reader); }
    }

    static int Move(void* reader, double position)
    {
        Guid none = default;
        var target = new PropVariant { Type = 20, Value = (long)(position * 1e7) };
        return ((delegate* unmanaged<void*, Guid*, PropVariant*, int>)ComApi.Slot(reader, 8))(reader, &none, &target);
    }

    /// <summary>Carica il blocco successivo in <see cref="Data"/>. Falso alla fine del file.</summary>
    public bool Next()
    {
        Unlock(ref _buffer, ref _sample);
        Data = null; Frames = 0;
        if (!Read(_reader, out _sample, out long time)) return false;
        byte* data; uint length;
        Lock(_sample, out _buffer, out data, out length);
        Data = (float*)data;
        Frames = (int)length / (Channels * sizeof(float));
        Time = time / 1e7;
        return true;
    }

    /// <summary>Si sposta al fotogramma esatto: i codec possono ripartire un po' prima, la parte in più si scarta.</summary>
    public void Seek(double position)
    {
        Unlock(ref _buffer, ref _sample);
        ComApi.Check(Move(_reader, position), "Spostamento nel brano");
        while (Next())
        {
            int skip = (int)Math.Round((position - Time) * Rate);
            if (skip < Frames) { if (skip > 0) Consume(skip); return; }
        }
    }

    public void Consume(int frames)
    {
        Data += frames * Channels;
        Frames -= frames;
        Time += (double)frames / Rate;
    }

    static bool Read(void* reader, out void* sample, out long time)
    {
        void* result = null; uint flags; long stamp;
        do
        {
            ComApi.Check(((delegate* unmanaged<void*, uint, uint, uint*, uint*, long*, void**, int>)ComApi.Slot(reader, 9))(reader, AudioStream, 0, null, &flags, &stamp, &result), "Lettura audio");
        }
        while (result == null && (flags & EndOfStream) == 0);
        sample = result; time = stamp;
        return result != null;
    }

    static void Lock(void* sample, out void* buffer, out byte* data, out uint length)
    {
        void* b; byte* d; uint max, l;
        ComApi.Check(((delegate* unmanaged<void*, void**, int>)ComApi.Slot(sample, 41))(sample, &b), "Blocco audio");
        ComApi.Check(((delegate* unmanaged<void*, byte**, uint*, uint*, int>)ComApi.Slot(b, 3))(b, &d, &max, &l), "Blocco audio");
        buffer = b; data = d; length = l;
    }

    static void Unlock(ref void* buffer, ref void* sample)
    {
        if (buffer != null) ((delegate* unmanaged<void*, int>)ComApi.Slot(buffer, 4))(buffer);
        ComApi.Release(ref buffer);
        ComApi.Release(ref sample);
    }

    static void SetGuid(void* attributes, Guid key, Guid value) =>
        ComApi.Check(((delegate* unmanaged<void*, Guid*, Guid*, int>)ComApi.Slot(attributes, 24))(attributes, &key, &value), "Attributo audio");

    static int GetInt(void* attributes, Guid key)
    {
        uint value;
        ComApi.Check(((delegate* unmanaged<void*, Guid*, uint*, int>)ComApi.Slot(attributes, 7))(attributes, &key, &value), "Attributo audio");
        return (int)value;
    }

    public void Dispose()
    {
        Unlock(ref _buffer, ref _sample);
        ComApi.Release(ref _reader);
    }
}
