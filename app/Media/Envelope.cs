using System.Numerics;

namespace Strofa.Media;

/// <summary>
/// Andamento dell'audio di un file dell'utente: battiti, bassi, alti e livello, cento volte al secondo.
/// Si calcola una volta sola leggendo il file: durante la riproduzione è una tabella, quindi non costa nulla e segue anche gli spostamenti.
/// </summary>
sealed class Envelope
{
    public const int Rate = 100;
    const int Window = 1024;

    readonly byte[] _beat, _bass, _middle, _high, _level;

    /// <summary>Intensità media del brano, da 0 (calmo) a 1 (energico): orienta la modalità adattiva.</summary>
    public float Loudness { get; }
    public int Beats { get; }
    public double Duration => _beat.Length / (double)Rate;

    Envelope(byte[] beat, byte[] bass, byte[] middle, byte[] high, byte[] level, float loudness, int beats)
    {
        (_beat, _bass, _middle, _high, _level, Loudness, Beats) = (beat, bass, middle, high, level, loudness, beats);
    }

    /// <summary>Battito, bassi, alti e livello, ciascuno da 0 a 1.</summary>
    public Vector4 At(double time)
    {
        double at = time * Rate;
        int i = (int)at;
        if (i < 0 || i + 1 >= _beat.Length) return default;
        float t = (float)(at - i);
        return new(Read(_beat), Read(_bass), Read(_high), Read(_level));
        float Read(byte[] band) => float.Lerp(band[i], band[i + 1], t) / 255f;
    }

    /// <summary>Bassi, medi, alti e insieme, ciascuno da 0 a 1, senza il tremolio tra un centesimo di secondo e l'altro: per le onde.</summary>
    public Vector4 Bands(double time)
    {
        const int Wide = 2;
        double at = time * Rate - Wide / 2.0;
        int i = (int)Math.Floor(at);
        if (i < 0 || i + Wide >= _beat.Length) return default;
        float t = (float)(at - i);
        float bass = Read(_bass), middle = Read(_middle);
        return new(bass, middle, Read(_high), (bass + middle) / 2);

        // Media mobile: il primo e l'ultimo valore entrano per la parte che sta nella finestra.
        float Read(byte[] band)
        {
            float sum = band[i] * (1 - t) + band[i + Wide] * t;
            for (int k = 1; k < Wide; k++) sum += band[i + k];
            return sum / (Wide * 255f);
        }
    }

    /// <param name="stop">Annulla la lettura: intanto si ascolta altro.</param>
    public static unsafe Envelope Analyze(string path, CancellationToken stop = default)
    {
        using var file = new AudioFile(path);
        int hop = file.Rate / Rate;
        var ring = new float[Window];
        var bass = new List<float>(); var middle = new List<float>(); var high = new List<float>(); var level = new List<float>(); var flux = new List<float>();
        var re = new float[Window]; var im = new float[Window]; var last = new float[Window / 2];
        var shape = new float[Window]; var line = new float[Window];
        for (int i = 0; i < Window; i++) shape[i] = .5f - .5f * MathF.Cos(2 * MathF.PI * i / Window);
        int filled = 0, at = 0;
        float bin = (float)file.Rate / Window;
        while (file.Next())
        {
            stop.ThrowIfCancellationRequested();
            for (int f = 0; f < file.Frames; f++)
            {
                float mono = 0;
                for (int c = 0; c < file.Channels; c++) mono += file.Data[f * file.Channels + c];
                ring[at] = mono / file.Channels;
                at = (at + 1) % Window;
                if (++filled < hop) continue;
                filled = 0;
                float power = 0;
                ring.AsSpan(at).CopyTo(line); ring.AsSpan(0, at).CopyTo(line.AsSpan(Window - at));
                for (int i = 0; i < Window; i++) { float v = line[i]; power += v * v; re[i] = v * shape[i]; im[i] = 0; }
                Transform(re, im);
                float low = 0, mid = 0, top = 0, rise = 0;
                for (int i = 1; i < Window / 2; i++)
                {
                    float size = MathF.Sqrt(re[i] * re[i] + im[i] * im[i]), hz = i * bin, log = MathF.Log(1 + 20 * size);
                    if (hz < 160) low += size; else if (hz <= 3000) mid += size; else if (hz < 14000) top += size;
                    if (hz < 6000) rise += Math.Max(0, log - last[i]) * (hz < 160 ? 3 : 1);
                    last[i] = log;
                }
                bass.Add(low); middle.Add(mid); high.Add(top); flux.Add(rise); level.Add(MathF.Sqrt(power / Window));
            }
        }

        // Un battito è un aumento netto rispetto a ciò che lo circonda, a non meno di 0,18 s dal precedente.
        int n = flux.Count, previous = -99, beats = 0;
        var beat = new float[n];
        for (int i = 0; i < n; i++)
        {
            int from = Math.Max(0, i - 40), to = Math.Min(n, i + 40);
            float mean = 0;
            for (int k = from; k < to; k++) mean += flux[k];
            mean /= Math.Max(1, to - from);
            bool peak = flux[i] > mean * 1.7f + 2 && (i == 0 || flux[i] >= flux[i - 1]) && (i + 1 >= n || flux[i] > flux[i + 1]);
            if (peak && i - previous >= 18) { previous = i; beats++; }
            beat[i] = MathF.Exp(-(i - previous) * .055f);
        }
        // La finestra guarda 1024 campioni all'indietro: il centro dell'evento è mezza finestra prima.
        int delay = (int)MathF.Round(Window * .5f / hop);
        var smooth = new float[n];
        float slow = 0;
        for (int i = 0; i < n; i++) smooth[i] = slow += (level[i] - slow) * .012f;
        var sorted = level.Order().ToArray();
        float loud = n == 0 ? 0 : 20 * MathF.Log10(Math.Max(1e-5f, sorted[n * 7 / 10]));
        float pace = n == 0 ? 0 : beats / (n / (float)Rate);
        return new(Pack(beat, 1, delay), Pack(bass, Top(bass), delay), Pack(middle, Top(middle), delay), Pack(high, Top(high), delay), Pack(smooth, Top(smooth), delay),
            Math.Clamp((loud + 32) / 22, 0, 1) * .6f + Math.Clamp((pace - .8f) / 2.4f, 0, 1) * .4f, beats);
    }

    static float Top(IEnumerable<float> values) { var sorted = values.Order().ToArray(); return sorted.Length == 0 ? 1 : Math.Max(1e-5f, sorted[sorted.Length * 97 / 100]); }

    static byte[] Pack(IReadOnlyList<float> values, float top, int delay)
    {
        var result = new byte[values.Count];
        for (int i = 0; i < result.Length; i++) result[i] = (byte)(Math.Clamp(values[Math.Min(values.Count - 1, i + delay)] / top, 0, 1) * 255);
        return result;
    }

    /// <summary>Seno e coseno di ogni passo della trasformata: calcolati una volta, erano metà del suo costo.</summary>
    static readonly (float Sin, float Cos)[] Turns = MakeTurns();
    static (float, float)[] MakeTurns()
    {
        var turns = new (float, float)[Window];
        for (int size = 2; size <= Window; size <<= 1)
        {
            float angle = -2 * MathF.PI / size;
            for (int k = 0; k < size / 2; k++) turns[size / 2 + k] = MathF.SinCos(angle * k);
        }
        return turns;
    }

    /// <summary>Trasformata di Fourier veloce sul posto, lunghezza potenza di due.</summary>
    internal static void Transform(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int size = 2; size <= n; size <<= 1)
        {
            for (int k = 0; k < size / 2; k++)
            {
                var (s, c) = Turns[size / 2 + k];
                for (int i = k; i < n; i += size)
                {
                    int j = i + size / 2;
                    float x = re[j] * c - im[j] * s, y = re[j] * s + im[j] * c;
                    re[j] = re[i] - x; im[j] = im[i] - y;
                    re[i] += x; im[i] += y;
                }
            }
        }
    }
}
