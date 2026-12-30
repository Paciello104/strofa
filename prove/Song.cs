using System.Globalization;
using System.Text;

namespace Strofa.Prove;

/// <summary>
/// Brano di prova originale, scritto e suonato da questo codice: testo, melodia e accordi non vengono da nessuna canzone.
/// Ogni parola nasce insieme alla sua nota, quindi i tempi nel file LRC esteso sono esatti per costruzione.
/// </summary>
static class Song
{
    const int Rate = 48000;
    const double Beat = 60.0 / 84;
    const string Title = "Quasi mattina", Artist = "Strofa (brano di prova)";

    // Battuta d'inizio e testo. Ogni sillaba dura mezza battuta, l'ultima parola si allunga.
    static readonly (double At, string Text)[] Lines =
    [
        (16, "La città respira piano"), (24, "sotto un cielo di vetro"), (32, "conto i passi tra le luci"), (40, "e non torno più indietro"),
        (52, "Resta"), (56, "ancora un minuto"), (60, "resta"), (64, "finché il buio è muto"),
        (76, "Ho una mappa disegnata male"), (84, "con il mare al posto del cuore"), (92, "ogni strada che non so chiamare"), (100, "ha il tuo stesso colore"),
        (112, "Resta"), (116, "ancora un minuto"), (120, "resta"), (124, "e mi sveglio nel tuo saluto"),
    ];

    static readonly int[][] Chords = [[45, 60, 64, 67], [41, 60, 65, 69], [48, 60, 64, 67], [43, 59, 62, 67]];   // la minore, fa, do, sol
    static readonly int[] Scale = [69, 72, 74, 76, 79, 81];

    public static void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        double length = 140 * Beat;
        var left = new float[(int)(length * Rate)];
        var right = new float[left.Length];
        var plain = new StringBuilder($"[ti:{Title}]\n[ar:{Artist}]\n");
        var words = new StringBuilder(plain.ToString());

        for (int bar = 0; bar < 34; bar++)
        {
            var chord = Chords[bar % 4];
            double at = bar * 4 * Beat;
            bool full = bar is >= 13 and < 18 or >= 19 and < 33;
            for (int v = 1; v < chord.Length; v++) Pad(left, right, at, 4.4 * Beat, Hz(chord[v]), .040f, v * .3f - .6f);
            Tone(left, right, at, 3.6 * Beat, Hz(chord[0]), .13f, .02, .8, 0);
            if (bar >= 4) for (int q = 0; q < 8; q++) Pluck(left, right, at + q * Beat / 2, Hz(chord[1 + q * 2 % 3] + 12), .028f, q % 2 == 0 ? -.5f : .5f);
            if (full) for (int q = 0; q < 4; q++) { if (q % 2 == 0) Kick(left, right, at + q * Beat); Hat(left, right, at + (q + .5) * Beat); }
        }

        int note = 2;
        foreach (var (at, text) in Lines)
        {
            double time = at * Beat;
            plain.Append($"[{Stamp(time)}]{text}\n");
            words.Append($"[{Stamp(time)}]");
            var parts = text.Split(' ');
            for (int i = 0; i < parts.Length; i++)
            {
                words.Append($"<{Stamp(time)}>{parts[i]}{(i + 1 < parts.Length ? " " : "")}");
                int syllables = Syllables(parts[i]);
                for (int k = 0; k < syllables; k++)
                {
                    bool last = i == parts.Length - 1 && k == syllables - 1;
                    double hold = Beat * (last ? 1.5 : .5);
                    note = Math.Clamp(note + (i * 7 + k * 5 + (int)at) % 3 - 1, 0, Scale.Length - 1);
                    Voice(left, right, time, hold * .96, Hz(Scale[note]), .17f);
                    time += hold;
                }
            }
            words.Append($"<{Stamp(time)}>\n");
        }
        plain.Append($"[{Stamp(134 * Beat)}]\n");
        words.Append($"[{Stamp(134 * Beat)}]\n");

        Echo(left, .37, .34f); Echo(right, .41, .34f);
        WriteWav(Path.Combine(folder, $"{Artist} - {Title}.wav"), left, right);
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(folder, $"{Artist} - {Title}.lrc"), words.ToString(), utf8);
        Directory.CreateDirectory(Path.Combine(folder, "solo righe"));
        File.WriteAllText(Path.Combine(folder, "solo righe", $"{Artist} - {Title}.lrc"), plain.ToString(), utf8);
    }

    static string Stamp(double t) => string.Create(CultureInfo.InvariantCulture, $"{(int)(t / 60):00}:{t % 60:00.000}");
    static double Hz(int note) => 440 * Math.Pow(2, (note - 69) / 12.0);

    static int Syllables(string word)
    {
        int count = 0; bool inside = false;
        foreach (char c in word) { bool v = "aeiouàèéìòù".Contains(char.ToLowerInvariant(c)); if (v && !inside) count++; inside = v; }
        return Math.Max(1, count);
    }

    // ------------------------------------------------------------ strumenti

    static void Mix(float[] left, float[] right, double at, double length, float pan, Func<double, double> sample)
    {
        int from = (int)(at * Rate), count = Math.Min((int)(length * Rate), left.Length - from);
        float l = MathF.Sqrt((1 - pan) / 2), r = MathF.Sqrt((1 + pan) / 2);
        for (int i = 0; i < count; i++) { float s = (float)sample((double)i / Rate); left[from + i] += s * l; right[from + i] += s * r; }
    }

    static double Envelope(double t, double length, double attack, double release) => Math.Min(1, t / attack) * Math.Clamp((length - t) / release, 0, 1);

    static void Pad(float[] l, float[] r, double at, double length, double hz, float level, float pan) => Mix(l, r, at, length, pan, t =>
    {
        double sum = 0;
        for (int h = 1; h <= 5; h++) sum += Math.Sin(2 * Math.PI * hz * h * t * (1 + .0012 * Math.Sin(t * 1.3 + h))) / (h * h);
        return sum * level * Envelope(t, length, 1.1, 1.2);
    });

    static void Tone(float[] l, float[] r, double at, double length, double hz, float level, double attack, double release, float pan) =>
        Mix(l, r, at, length, pan, t => (Math.Sin(2 * Math.PI * hz * t) + .25 * Math.Sin(4 * Math.PI * hz * t)) * level * Envelope(t, length, attack, release));

    static void Pluck(float[] l, float[] r, double at, double hz, float level, float pan) =>
        Mix(l, r, at, 1.1, pan, t => (Math.Sin(2 * Math.PI * hz * t) + .4 * Math.Sin(2 * Math.PI * hz * 2.01 * t) * Math.Exp(-t * 9)) * Math.Exp(-t * 4.5) * level * Math.Min(1, t / .004));

    static void Voice(float[] l, float[] r, double at, double length, double hz, float level) => Mix(l, r, at, length, 0, t =>
    {
        double phase = 2 * Math.PI * hz * t + .30 * Math.Min(1, t * 3) * Math.Sin(2 * Math.PI * 5.2 * t);
        return (Math.Sin(phase) + .42 * Math.Sin(2 * phase) + .20 * Math.Sin(3 * phase) + .07 * Math.Sin(5 * phase)) * level * .6 * Envelope(t, length, .012, .09);
    });

    static void Kick(float[] l, float[] r, double at) => Mix(l, r, at, .4, 0, t => Math.Sin(2 * Math.PI * (46 * t + 5.5 * (1 - Math.Exp(-t * 26)))) * Math.Exp(-t * 9) * .34);

    static void Hat(float[] l, float[] r, double at)
    {
        uint state = 12345; double previous = 0;
        Mix(l, r, at, .08, .25f, t => { state = state * 1664525 + 1013904223; double n = state / (double)uint.MaxValue * 2 - 1, high = n - previous; previous = n; return high * Math.Exp(-t * 60) * .035; });
    }

    static void Echo(float[] data, double seconds, float feedback)
    {
        int delay = (int)(seconds * Rate);
        for (int i = delay; i < data.Length; i++) data[i] += data[i - delay] * feedback;
    }

    // ------------------------------------------------------------ file

    static void WriteWav(string path, float[] left, float[] right)
    {
        float peak = Math.Max(left.Max(MathF.Abs), right.Max(MathF.Abs)), gain = .82f / peak;
        using var file = new BinaryWriter(File.Create(path));
        Header(file, 2, Rate, left.Length);
        for (int i = 0; i < left.Length; i++) { file.Write((short)(left[i] * gain * 32767)); file.Write((short)(right[i] * gain * 32767)); }
    }

    static void Header(BinaryWriter file, int channels, int rate, long frames)
    {
        uint bytes = (uint)(frames * channels * 2);
        file.Write("RIFF"u8); file.Write(36 + bytes); file.Write("WAVEfmt "u8); file.Write(16); file.Write((short)1); file.Write((short)channels);
        file.Write(rate); file.Write(rate * channels * 2); file.Write((short)(channels * 2)); file.Write((short)16); file.Write("data"u8); file.Write(bytes);
    }

    public const double SignalLength = .05;

    /// <summary>Segnale per la prova di deriva: sale da 3 a 7 kHz in 50 ms, a -50 dB. Si riconosce anche sotto altri suoni.</summary>
    public static double Signal(double t) =>
        t < 0 || t >= SignalLength ? 0 : Math.Sin(2 * Math.PI * (3000 + 4000 * t / (2 * SignalLength)) * t) * Math.Pow(Math.Sin(Math.PI * t / SignalLength), 2);

    public static void WriteSignals(string path, int seconds, int rate)
    {
        using var file = new BinaryWriter(new BufferedStream(File.Create(path), 1 << 20));
        Header(file, 1, rate, (long)seconds * rate);
        for (int s = 0; s < seconds; s++)
            for (int i = 0; i < rate; i++) file.Write((short)Math.Round(104 * Signal((double)i / rate)));
    }
}
