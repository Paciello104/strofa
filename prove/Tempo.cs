using System.Numerics;
using Strofa.Media;

namespace Strofa.Prove;

/// <summary>
/// Quanto la barra audio va a tempo. I colpi veri si ricavano dallo spettro completo del file, guardando anche avanti; la barra riceve invece solo ciò che avrebbe
/// davvero: con un altro lettore, il livello di picco che Windows aggiorna ogni centesimo di secondo. Si confrontano i suoi movimenti con quei colpi.
/// </summary>
static unsafe class Tempo
{
    /// <summary>Un brano ridotto a ciò che serve: il livello di picco ogni centesimo di secondo e gli istanti dei colpi, forti e di ogni genere.</summary>
    internal sealed record Piece(string Name, float[] Peak, double[] Strong, double[] Any);

    /// <summary>I brani della cartella, letti una volta sola: l'analisi di ognuno resta in un file accanto.</summary>
    internal static Piece[] Load(string folder, double seconds = 90)
    {
        string cache = Path.Combine(Path.GetTempPath(), "strofa-ritmo"); Directory.CreateDirectory(cache);
        var pieces = new System.Collections.Concurrent.ConcurrentBag<Piece>();
        Parallel.ForEach(Directory.GetFiles(folder), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, path =>
        {
            string saved = Path.Combine(cache, Path.GetFileNameWithoutExtension(path) + $".{seconds:0}.2.bin");
            if (File.Exists(saved))
            {
                using var read = new BinaryReader(File.OpenRead(saved));
                float[] peak = new float[read.ReadInt32()]; for (int i = 0; i < peak.Length; i++) peak[i] = read.ReadSingle();
                double[] Times() { var t = new double[read.ReadInt32()]; for (int i = 0; i < t.Length; i++) t[i] = read.ReadDouble(); return t; }
                pieces.Add(new(Path.GetFileNameWithoutExtension(path), peak, Times(), Times()));
                return;
            }
            var piece = Analyze(path, seconds);
            using (var write = new BinaryWriter(File.Create(saved)))
            {
                write.Write(piece.Peak.Length); foreach (float v in piece.Peak) write.Write(v);
                foreach (var times in new[] { piece.Strong, piece.Any }) { write.Write(times.Length); foreach (double t in times) write.Write(t); }
            }
            pieces.Add(piece);
        });
        return [.. pieces.Where(p => p.Strong.Length > 20).OrderBy(p => p.Name, StringComparer.Ordinal)];
    }

    static Piece Analyze(string path, double seconds)
    {
        const int Window = 1024;
        using var file = new AudioFile(path);
        int hop = file.Rate / 100, filled = 0, at = 0;
        var ring = new float[Window]; var re = new float[Window]; var im = new float[Window]; var last = new float[Window / 2];
        var peaks = new List<float>(); var flux = new List<float>();
        float peak = 0, bin = (float)file.Rate / Window;
        while (file.Next() && peaks.Count < seconds * 100)
            for (int f = 0; f < file.Frames; f++)
            {
                float mono = 0;
                for (int c = 0; c < file.Channels; c++) { float v = file.Data[f * file.Channels + c]; mono += v; peak = Math.Max(peak, Math.Abs(v)); }
                ring[at] = mono / file.Channels; at = (at + 1) % Window;
                if (++filled < hop) continue;
                filled = 0;
                peaks.Add(Math.Min(1, peak)); peak = 0;
                for (int i = 0; i < Window; i++) { re[i] = ring[(at + i) % Window] * (.5f - .5f * MathF.Cos(2 * MathF.PI * i / Window)); im[i] = 0; }
                Envelope.Transform(re, im);
                float rise = 0;
                for (int i = 1; i < Window / 2; i++)
                {
                    float hz = i * bin, log = MathF.Log(1 + 20 * MathF.Sqrt(re[i] * re[i] + im[i] * im[i]));
                    if (hz < 6000) rise += Math.Max(0, log - last[i]) * (hz < 160 ? 3 : 1);
                    last[i] = log;
                }
                flux.Add(rise);
            }
        // Un colpo è un aumento netto rispetto a ciò che lo circonda, prima e dopo. La finestra guarda indietro: il centro sta mezza finestra prima.
        double[] Pick(float over, float floor, int apart)
        {
            var times = new List<double>(); int previous = -99;
            for (int i = 1; i + 1 < flux.Count; i++)
            {
                int from = Math.Max(0, i - 40), to = Math.Min(flux.Count, i + 40); float mean = 0;
                for (int k = from; k < to; k++) mean += flux[k];
                if (flux[i] > mean / (to - from) * over + floor && flux[i] >= flux[i - 1] && flux[i] > flux[i + 1] && i - previous >= apart) { previous = i; times.Add((i + 1) / 100.0 - Window * .5 / file.Rate); }
            }
            return [.. times];
        }
        return new(Path.GetFileNameWithoutExtension(path), [.. peaks], Pick(1.7f, 2, 18), Pick(1.35f, 1, 6));
    }

    /// <summary>Quanto è alta in media la fila di barre, senza la sua parte che non dipende dal suono. Copia in piccolo della formula dello shader per le barre.</summary>
    const float Near = .25f, Across = .5f, Trail = .4f;           // come nello shader
    internal static float Shown(Vector4[] heard, int way)
    {
        const int Points = 24; float sum = 0;
        for (int i = 0; i < Points; i++)
        {
            float x = (i + .5f) / Points * 2 - 1, d = Math.Abs(x), at = (way == 1 ? (1 - x) * .5f * Across : way == 2 ? (1 + x) * .5f * Across : way == 3 ? 0 : d * Near) * (Media.Sound.Count - 2);
            int k = (int)at; var now = Vector4.Lerp(heard[0], Vector4.Lerp(heard[k], heard[k + 1], at - k), way == 3 ? 0 : Trail);
            float Mix(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0, 1);
            float power = way == 0 ? Mix(Mix(now.X, now.Y, d * 2.2f), Mix(now.Y, now.Z, .55f), d * 2.2f - 1.1f) : way == 3 ? Mix(Mix(now.X, now.Y, x + 1), now.Z, x) : now.W * .55f + .45f * (now.X + now.Z) / 2;
            sum += power * (way == 0 ? 1 - d * d : 1 - x * x * x * x);
        }
        return sum / Points;
    }

    /// <summary>Il giudizio su un movimento, campionato cento volte al secondo.</summary>
    /// <param name="Seen">Quota dei colpi forti a cui la barra si alza entro un decimo di secondo.</param>
    /// <param name="Own">Quota delle salite della barra che cadono su un suono vero. Tra parentesi quanto darebbe il caso.</param>
    /// <param name="Punch">Di quanto si alza ai colpi, in quote della sua corsa.</param>
    /// <param name="Late">Ritardo medio della salita sul colpo, in millisecondi.</param>
    internal readonly record struct Verdict(double Seen, double Own, double Chance, double Punch, double Late);

    internal static Verdict Judge(float[] h, Piece piece)
    {
        var sorted = h.Skip(300).Order().ToArray();
        float range = Math.Max(1e-4f, sorted[sorted.Length * 97 / 100] - sorted[sorted.Length * 3 / 100]), need = range * .25f;
        float Highest(int from, int to) { float v = 0; for (int i = Math.Max(0, from); i < Math.Min(h.Length, to); i++) v = Math.Max(v, h[i]); return v; }
        float Lowest(int from, int to) { float v = float.MaxValue; for (int i = Math.Max(0, from); i < Math.Min(h.Length, to); i++) v = Math.Min(v, h[i]); return v; }
        int seen = 0, total = 0; double punch = 0;
        foreach (double t in piece.Strong)
        {
            int i = (int)Math.Round(t * 100); if (i < 310 || i + 15 > h.Length) continue;
            total++;
            float up = Highest(i, i + 11) - Lowest(i - 5, i + 3);
            punch += up / range; if (up >= need) seen++;
        }
        // Le salite: da un minimo a un massimo, di almeno un quarto della corsa.
        var rises = new List<int>(); int low = 300; float top = h[300]; bool up_ = false;
        for (int i = 301; i < h.Length; i++)
        {
            if (!up_) { if (h[i] < h[low]) low = i; else if (h[i] - h[low] >= need) { int half = low; while (h[half] < h[low] + need * .5f) half++; rises.Add(half); up_ = true; top = h[i]; } }
            else { top = Math.Max(top, h[i]); if (top - h[i] >= need * .6f) { up_ = false; low = i; } }
        }
        double Near(double shift) => rises.Count == 0 ? 0 : rises.Count(r => { double t = r / 100.0 + shift; int k = Array.BinarySearch(piece.Any, t); if (k < 0) k = ~k; double gap = 9; if (k < piece.Any.Length) gap = Math.Min(gap, Math.Abs(piece.Any[k] - t)); if (k > 0) gap = Math.Min(gap, Math.Abs(piece.Any[k - 1] - t)); return gap <= .045; }) / (double)rises.Count;
        double chance = Enumerable.Range(1, 12).Average(k => Near(k * .137 + 1.013));
        var late = piece.Strong.Select(t => rises.Where(r => r / 100.0 - t is > -.05 and < .2).Select(r => r * 10.0 - t * 1000).DefaultIfEmpty(double.NaN).First()).Where(x => !double.IsNaN(x)).Order().ToArray();
        return new(total == 0 ? 0 : (double)seen / total, Near(0), chance, total == 0 ? 0 : punch / total, late.Length == 0 ? 999 : late[late.Length / 2]);
    }

    /// <summary>Un altro lettore: il livello del mixer letto una volta per fotogramma, 55 volte al secondo.</summary>
    internal static float[] ByFrame(Piece piece, int way, bool calm)
    {
        var sound = new Media.Sound(); var h = new float[piece.Peak.Length]; var level = Hold(piece.Peak); double next = 0; float shown = 0;
        for (int i = 0; i < h.Length; i++)
        {
            double now = i / 100.0;
            if (now >= next) { next += 1 / 55.0; sound.Hear(level[i], 1000 + now); shown = Shown(calm ? sound.Calm : sound.Recent, way); }
            h[i] = shown;
        }
        return h;
    }

    public static int Try(string folder)
    {
        var checks = new Checks();
        var pieces = Load(folder);
        Console.WriteLine($"{pieces.Length} brani, {pieces.Sum(p => p.Strong.Length)} colpi forti, {pieces.Sum(p => p.Any.Length)} di ogni genere");
        Tell("livello del mixer, com'è", pieces, p => Hold(p.Peak));
        string[] ways = Styles.Params.Of(Styles.P.WaveMove).Options!;
        foreach (bool calm in new[] { false, true })
            for (int way = 0; way < 4; way++)
            {
                int w = way; string name = ways[w] + (calm ? ", senza lampi" : "");
                var v = Tell(name, pieces, p => ByFrame(p, w, calm));
                checks.That(v.Seen > (calm ? .42 : .55) && v.Late < 25, $"{name}: segue il ritmo {(calm ? "anche con al massimo tre salite al secondo" : "almeno quanto il livello da cui parte")}");
            }
        var few = pieces.Where((_, i) => i % 5 == 0).ToArray();
        foreach (int way in new[] { 0, 3 }) { var v = Tell($"File audio, {ways[way].ToLowerInvariant()}", few, p => ByFile(p, folder, way)); checks.That(v.Seen > .7, "Con un file si vedono quasi tutti i colpi"); }
        return checks.Result();
    }

    /// <summary>Tutte le forme, disegnate davvero: quanta luce c'è nell'immagine, istante per istante, confrontata con i colpi del brano.</summary>
    public static int Forms(string folder, int part)
    {
        var checks = new Checks();
        var pieces = Load(folder).Where((_, i) => i % 8 == 3).Select(p => p with { Peak = p.Peak[2000..3300], Strong = [.. p.Strong.Select(t => t - 20)], Any = [.. p.Any.Select(t => t - 20)] }).ToArray();
        string[] names = Styles.Params.Of(Styles.P.Wave).Options!, ways = Styles.Params.Of(Styles.P.WaveMove).Options!;
        using var gpu = new Render.Gpu(); using var text = new Render.TextEngine();
        using var target = gpu.CreateTexture(320, 180, Render.Format.Bgra8);
        foreach (bool guard in new[] { true, false })
        foreach (int place in new[] { 0, 1 })
            for (int kind = 1; kind < names.Length; kind++)
            {
                if (part > 0 && kind % 4 != part - 1) continue;
                var all = new List<Verdict>(); double still = 0;
                // Con un livello fermo può assestarsi piano: quello che non deve fare è andare su e giù.
                foreach (bool flat in new[] { false, true })
                    foreach (var piece in flat ? pieces[..1] : pieces)
                    {
                        var level = Hold(piece.Peak); if (flat) Array.Fill(level, .6f);
                        var light = Swell.Lights(gpu, text, target, kind, place, 0, level, !guard);
                        if (flat) { var end = light[900..]; still = (end.Zip(end.Skip(1), (a, b) => Math.Abs(b - a)).Sum() - Math.Abs(end[^1] - end[0])) / 2 / Math.Max(1e-6, Range); continue; }
                        var sorted = light[300..].Order().ToArray(); Range = sorted[sorted.Length * 97 / 100] - sorted[sorted.Length * 3 / 100];
                        all.Add(Judge(light, piece));
                    }
                if (kind == 3 && place == 0 && !guard) Console.WriteLine($"    gli stessi {pieces.Length} brani con la sola formula: {pieces.Average(p => Judge(ByFrame(p, 0, false), p).Seen) * 100:0}%");
                double seen = all.Average(v => v.Seen), own = all.Average(v => Math.Max(0, (v.Own - v.Chance) / (1 - v.Chance))), late = all.Select(v => v.Late).Order().ElementAt(all.Count / 2);
                checks.That(seen > (guard ? .35 : .45) && own > .45 && late < 50 && still < .25, $"{names[kind]}: si alza con i colpi e non va su e giù con un suono fermo");
                Console.WriteLine($"{names[kind],-15} {(place == 1 ? "nello sfondo   " : "in primo piano ")}{(guard ? "protetta" : "libera  ")} colpi visti {seen * 100,3:0}% | salite dovute al suono {own * 100,3:0}% | ritardo {late,4:0} ms | con un suono fermo va su e giù del {still * 100:0.0}%");
            }
        return checks.Result();
    }
    static float Range;

    static float[] ByFile(Piece piece, string folder, int way)
    {
        var audio = Files.GetOrAdd(piece.Name, _ => new(() => Envelope.Analyze(Directory.GetFiles(folder).First(f => Path.GetFileNameWithoutExtension(f) == piece.Name)))).Value;
        var sound = new Media.Sound(); var h = new float[piece.Peak.Length];
        for (int i = 0; i < h.Length; i++) { sound.Follow(audio, i / 100.0); h[i] = Shown(sound.Recent, way); }
        return h;
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Envelope>> Files = new();

    /// <summary>Un pezzo di un brano, a un volume scelto, in un file provvisorio.</summary>
    static string Excerpt(string path, double from, double seconds, float volume)
    {
        string wav = Path.Combine(Path.GetTempPath(), "strofa-ritmo", "pezzo.wav"); Directory.CreateDirectory(Path.GetDirectoryName(wav)!);
        using var file = new AudioFile(path); var data = new List<short>(); long skip = (long)(from * file.Rate), left = (long)(seconds * file.Rate);
        while (left > 0 && file.Next())
            for (int f = 0; f < file.Frames && left > 0; f++)
            {
                if (skip-- > 0) continue;
                left--;
                for (int c = 0; c < file.Channels; c++) data.Add((short)Math.Clamp(file.Data[f * file.Channels + c] * volume * 32767, -32768, 32767));
            }
        using var write = new BinaryWriter(File.Create(wav));
        write.Write("RIFF"u8); write.Write(36 + data.Count * 2); write.Write("WAVEfmt "u8); write.Write(16); write.Write((short)1); write.Write((short)file.Channels); write.Write(file.Rate);
        write.Write(file.Rate * file.Channels * 2); write.Write((short)(file.Channels * 2)); write.Write((short)16); write.Write("data"u8); write.Write(data.Count * 2);
        foreach (short v in data) write.Write(v);
        return wav;
    }

    [System.Runtime.InteropServices.DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* type, void* outer, uint context, Guid* iid, void** result);

    /// <summary>I misuratori di livello che Windows offre, letti di continuo mentre suona il lettore interno: ogni quanto cambiano e quanto somigliano a ciò che il file contiene.</summary>
    public static int Meter(string path, double from)
    {
        path = Excerpt(path, from, 12, .04f);       // appena udibile
        var peaks = Analyze(path, 12).Peak;
        using var player = new AudioPlayer(() => { });
        using var meter = new Native.SoundMeter([System.Diagnostics.Process.GetCurrentProcess().ProcessName]);
        // L'uscita audio predefinita, tutta insieme.
        void* enumerator, device, whole; Guid type = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), iid = new("A95664D2-9614-4F35-A746-DE8DB63617E6"), meterId = new("C02216F6-8C67-4B5B-9D00-D008E73E0064"), client = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        CoCreateInstance(&type, null, 23, &iid, &enumerator);
        ((delegate* unmanaged<void*, int, int, void**, int>)Native.ComApi.Slot(enumerator, 4))(enumerator, 0, 1, &device);
        ((delegate* unmanaged<void*, Guid*, uint, void*, void**, int>)Native.ComApi.Slot(device, 3))(device, &meterId, 23, null, &whole);
        void* output; ((delegate* unmanaged<void*, Guid*, uint, void*, void**, int>)Native.ComApi.Slot(device, 3))(device, &client, 23, null, &output);
        long usual, least; ((delegate* unmanaged<void*, long*, long*, int>)Native.ComApi.Slot(output, 9))(output, &usual, &least);
        Console.WriteLine($"periodo dell'uscita audio: {usual / 1e4:0.00} ms, minimo {least / 1e4:0.00} ms");
        static float Left(void* m) { int count = 0; ((delegate* unmanaged<void*, int*, int>)Native.ComApi.Slot(m, 4))(m, &count); float* v = stackalloc float[16]; return ((delegate* unmanaged<void*, int, float*, int>)Native.ComApi.Slot(m, 5))(m, count, v) < 0 ? -1 : Math.Max(v[0], v[1]); }
        static float Peak(void* m) { float v; ((delegate* unmanaged<void*, float*, int>)Native.ComApi.Slot(m, 3))(m, &v); return v; }

        player.Open(path); player.SetPlaying(true);
        string[] names = ["programma, picco", "programma, canali", "uscita, picco", "uscita, canali"];
        var seen = names.Select(_ => new List<(double At, float Level)>()).ToArray();
        double begun = Sync.Qpc.Now;
        while (Sync.Qpc.Now - begun < 9)
        {
            double now = Sync.Qpc.Now; float level = meter.Read(now);
            if (now - begun > 2 && meter.Any != 0) { double at = player.PositionAt(now); seen[0].Add((at, level)); seen[1].Add((at, Left((void*)meter.Any))); seen[2].Add((at, Peak(whole))); seen[3].Add((at, Left(whole))); }
            Thread.SpinWait(20000);
        }
        // Il modello: sale subito, dopo un picco resta fermo un decimo di secondo, poi segue il suono.
        var held = Hold(peaks);
        for (int m = 0; m < names.Length; m++)
        {
            var gaps = new List<double>(); double changed = 0;
            for (int i = 1; i < seen[m].Count; i++) if (seen[m][i].Level != seen[m][i - 1].Level) { if (changed > 0) gaps.Add((seen[m][i].At - changed) * 1000); changed = seen[m][i].At; }
            gaps.Sort();
            (double Best, double Shift) Like(float[] model)
            {
                (double, double) best = (-1, 0);
                for (double d = -.15; d <= .15; d += .005)
                {
                    double a = 0, b = 0, ab = 0, aa = 0, bb = 0; int n = 0;
                    foreach (var (at, level) in seen[m]) { int k = (int)((at - d) * 100); if (k < 0 || k >= model.Length) continue; double p = model[k]; a += p; b += level; ab += p * level; aa += p * p; bb += level * level; n++; }
                    double like = (n * ab - a * b) / Math.Sqrt(Math.Max(1e-12, (n * aa - a * a) * (n * bb - b * b))); if (like > best.Item1) best = (like, d);
                }
                return best;
            }
            var (plain, stuck) = (Like(peaks), Like(held));
            if (m == 0) Console.WriteLine("massimo degli ultimi ms: " + string.Join(", ", new[] { 7, 8, 9, 10, 11, 12 }.Select(w => $"{w * 10} → {Like(Hold(peaks, w)).Best:0.000}")));
            Console.WriteLine($"{names[m],-20} {gaps.Count,4} cambi in 7 s, 95% entro {(gaps.Count == 0 ? 0 : gaps[gaps.Count * 95 / 100]),5:0.0} ms | somiglianza con il picco di 10 ms {plain.Best:0.000} ({plain.Shift * 1000:0} ms), con il modello che resta fermo 100 ms {stuck.Best:0.000} ({stuck.Shift * 1000:0} ms)");
        }
        return 0;
    }

    /// <summary>Il livello del mixer come lo dà Windows, misurato con <see cref="Meter"/>: il massimo dell'ultimo decimo di secondo.</summary>
    internal static float[] Hold(float[] peak, int width = 10)
    {
        var result = new float[peak.Length];
        for (int i = 0; i < peak.Length; i++) for (int k = Math.Max(0, i - width + 1); k <= i; k++) result[i] = Math.Max(result[i], peak[k]);
        return result;
    }

    internal static Verdict Tell(string name, Piece[] pieces, Func<Piece, float[]> make)
    {
        var all = pieces.AsParallel().Select(p => Judge(make(p), p)).ToArray();
        double Middle(Func<Verdict, double> of) { var o = all.Select(of).Order().ToArray(); return o[o.Length / 2]; }
        var v = new Verdict(Middle(x => x.Seen), Middle(x => x.Own), Middle(x => x.Chance), Middle(x => x.Punch), Middle(x => x.Late));
        Console.WriteLine($"{name,-34} colpi visti {v.Seen * 100,3:0}% | salite su un suono vero {v.Own * 100,3:0}% (a caso {v.Chance * 100:0}%) = {Math.Max(0, (v.Own - v.Chance) / (1 - v.Chance)) * 100,3:0}% | forza del colpo {v.Punch * 100,3:0}% | ritardo {v.Late,4:0} ms");
        return v;
    }
}
