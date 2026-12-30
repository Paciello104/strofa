using System.Numerics;
using Strofa.Media;

namespace Strofa.Styles;

static class Hsv
{
    public static (float H, float S, float V) To(uint c)
    {
        float r = (c >> 16 & 255) / 255f, g = (c >> 8 & 255) / 255f, b = (c & 255) / 255f, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        float h = d < 1e-5f ? 0 : max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
        return ((h / 6 + 1) % 1, max <= 0 ? 0 : d / max, max);
    }

    public static uint From(float h, float s, float v)
    {
        float Channel(float n) { float k = (n + h * 6) % 6; return v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))); }
        return 0xFF000000 | (uint)MathF.Round(Channel(5) * 255) << 16 | (uint)MathF.Round(Channel(3) * 255) << 8 | (uint)MathF.Round(Channel(1) * 255);
    }
}

/// <summary>
/// Chiarezza, vivacità e tinta come le vede l'occhio (spazio OKLab, in forma polare). A pari chiarezza un giallo e un blu si leggono
/// allo stesso modo: in HSV non è così, e una regola che funziona per l'arancione rende illeggibile il blu.
/// </summary>
static class Oklch
{
    static readonly float[] Linear = [.. Enumerable.Range(0, 256).Select(i => i / 255f).Select(c => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f))];

    /// <summary>Chiarezza e le due coordinate del colore: la loro lunghezza è la vivacità, il loro angolo la tinta.</summary>
    public static Vector3 Lab(int red, int green, int blue)
    {
        float r = Linear[red], g = Linear[green], b = Linear[blue];
        float l = MathF.Cbrt(.41222147f * r + .53633254f * g + .05144599f * b), m = MathF.Cbrt(.2119035f * r + .68069955f * g + .10739696f * b), s = MathF.Cbrt(.08830246f * r + .28171884f * g + .6299787f * b);
        return new(.21045426f * l + .79361779f * m - .00407205f * s, 1.9779985f * l - 2.4285922f * m + .45059371f * s, .02590404f * l + .78277177f * m - .80867577f * s);
    }

    public static (float L, float C, float H) Of(int hex)
    {
        var lab = Lab(hex >> 16 & 255, hex >> 8 & 255, hex & 255);
        return (lab.X, MathF.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z), MathF.Atan2(lab.Z, lab.Y));
    }

    /// <summary>Il colore richiesto, attenuato quanto basta perché uno schermo lo possa mostrare. La chiarezza non cambia mai.</summary>
    public static int From(float l, float c, float h)
    {
        for (; ; c -= .004f)
        {
            var rgb = Rgb(l, Math.Max(0, c), h);
            const float Edge = .002f;
            if (c <= 0 || Math.Min(rgb.X, Math.Min(rgb.Y, rgb.Z)) >= -Edge && Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z)) <= 1 + Edge) return Look.ToHex(new(Curve(rgb.X), Curve(rgb.Y), Curve(rgb.Z)));
        }
        static float Curve(float c) => c <= .0031308f ? Math.Max(0, c) * 12.92f : 1.055f * MathF.Pow(Math.Min(1, c), 1 / 2.4f) - .055f;
    }

    static Vector3 Rgb(float light, float c, float h)
    {
        float a = c * MathF.Cos(h), b = c * MathF.Sin(h);
        float l = light + .39633778f * a + .21580376f * b, m = light - .10556135f * a - .06385417f * b, s = light - .08948418f * a - 1.2914855f * b;
        (l, m, s) = (l * l * l, m * m * m, s * s * s);
        return new(4.0767417f * l - 3.3077116f * m + .23096993f * s, -1.268438f * l + 2.6097574f * m - .3413194f * s, -.00419609f * l - .70341861f * m + 1.7076147f * s);
    }
}

/// <summary>
/// I colori di una copertina che contano di più. Lo stile decide quanto è chiaro ogni ruolo, la copertina decide di che colore è:
/// uno stile con lettere scure su carta chiara resta tale, e il testo si legge con qualunque immagine.
/// </summary>
/// <param name="Hue">Tinta principale, in radianti.</param>
/// <param name="Chroma">Quanto è viva. Zero: immagine in bianco e nero.</param>
/// <param name="Other">La seconda tinta, quella che risalta. È la prima, se nella copertina non ce n'è un'altra.</param>
/// <param name="Presence">Da 0 a 1, quanto l'immagine è colorata nell'insieme. Una scritta rossa su una foto in bianco e nero colora l'accento, non tutto il testo.</param>
/// <param name="Third">La terza tinta. È la seconda, se non ce n'è un'altra.</param>
/// <param name="DeepHue">Tinta delle zone scure, che diventa quella del fondo.</param>
/// <param name="Level">Da 0 a 1, quanto l'immagine è chiara nell'insieme.</param>
/// <param name="OtherShare">Quanto spazio occupa la seconda tinta rispetto alla prima. Un sole giallo su un bosco accende l'accento, ma lo sfondo resta verde.</param>
/// <param name="ThirdShare">Lo stesso per la terza.</param>
/// <param name="Swatches">I colori com'erano nell'immagine, da mostrare: dominante, secondario, terzo, tono chiaro e tono scuro.</param>
sealed record CoverColors(float Hue, float Chroma, float Other, float OtherChroma, float Presence, float Third = 0, float ThirdChroma = 0, float DeepHue = 0, float DeepChroma = 0, float Level = .5f, float OtherShare = 1, float ThirdShare = 1,
    (int Main, int Second, int Third, int Pale, int Deep) Swatches = default)
{
    const int Bins = 36, Steps = 64;

    /// <summary>Tavolozza di partenza dei modelli costruiti attorno alla copertina: fondo scuro e luci piene, qualunque sia lo stile.</summary>
    static readonly int[] Stage = [0x0B0A12, 0x5B3FC4, 0x2C66B8, 0xF4F2FF, 0x9FB4FF];

    /// <summary>
    /// Altri accostamenti delle stesse tinte, per chi rigenera i colori: se scambiarle, se usarne una sola, se far risaltare la terza, quanto tingere il testo,
    /// quanto alzare le luci. Nessuno aggiunge un colore che nella copertina non c'è.
    /// </summary>
    static readonly (bool Swap, bool Single, bool Third, float Tint, float Lift)[] Turns =
        [(false, false, false, 1, 1), (true, false, false, 1, 1.05f), (false, true, false, .35f, .9f), (false, false, true, 1.15f, .97f), (true, false, true, 1.15f, .92f), (true, true, false, .35f, 1.03f)];

    /// <summary>Da 0 a 1, quanto distano le zone chiare da quelle scure.</summary>
    public float Contrast => Math.Clamp((Oklch.Of(Swatches.Pale).L - Oklch.Of(Swatches.Deep).L) / .85f, 0, 1);

    /// <summary>Quanti colori diversi si distinguono: 0 per un'immagine in bianco e nero.</summary>
    public int Count => Chroma == 0 ? 0 : 1 + (Apart(Other, Hue) ? 1 : 0) + (ThirdChroma > 0 && Apart(Third, Hue) && Apart(Third, Other) ? 1 : 0);
    static bool Apart(float a, float b) => MathF.Cos(a - b) < .95f;

    public static CoverColors From(PixelImage image)
    {
        var sum = new Vector3[Bins];                      // direzione della tinta e, in Z, quanta superficie colorata occupa
        var vivid = new float[Bins];                      // lo stesso, ma contano di più i colori accesi
        var shade = new float[Bins];                      // chiarezza, con lo stesso peso della superficie
        var tones = new Vector4[Steps];                   // quanti punti ci sono per ogni chiarezza, e il loro colore
        var depth = new float[Steps];                     // quanto sono vivi, uno per uno
        int count = image.Width * image.Height, step = Math.Max(1, count / 20000), sampled = 0;
        // Un passo che divide la larghezza leggerebbe sempre le stesse colonne: di una copertina a righe vedrebbe un colore solo.
        while (BigInteger.GreatestCommonDivisor(step, image.Width) > 1) step++;
        float total = 0;
        for (int i = 0; i < count; i += step, sampled++)
        {
            var lab = Oklch.Lab(image.Bgra[i * 4 + 2], image.Bgra[i * 4 + 1], image.Bgra[i * 4]);
            // Un colore conta quanto è vivo: grigi e quasi neri non hanno una tinta affidabile.
            float power = lab.Y * lab.Y + lab.Z * lab.Z, chroma = MathF.Sqrt(power);
            int tone = Math.Clamp((int)(lab.X * Steps), 0, Steps - 1);
            tones[tone] += new Vector4(lab, 1); depth[tone] += chroma;
            total += power;
            if (chroma < .01f) continue;
            float weight = chroma * Math.Min(1, lab.X / .35f);
            int bin = (int)((MathF.Atan2(lab.Z, lab.Y) / MathF.Tau + 1) * Bins) % Bins;
            sum[bin] += new Vector3(lab.Y / chroma, lab.Z / chroma, 1) * weight;
            vivid[bin] += weight * chroma;
            shade[bin] += weight * lab.X;
        }
        float mean = MathF.Sqrt(total / Math.Max(1, sampled)), level = tones.Sum(t => t.X) / Math.Max(1, sampled);
        // I toni chiari e quelli scuri sono il settimo più chiaro e quello più scuro dell'immagine.
        var (deep, pale) = (Part(false), Part(true));
        if (mean < .009f)
        {
            int gray = Oklch.From(level, 0, 0);
            return new(4.6f, 0, 4.6f, 0, 0, Level: level, Swatches: (gray, gray, gray, Oklch.From(pale.X, 0, 0), Oklch.From(deep.X, 0, 0)));
        }

        Vector3 Around(int b) => sum[b] + sum[(b + 1) % Bins] + sum[(b + Bins - 1) % Bins];
        float Vivid(int b) => vivid[b] + vivid[(b + 1) % Bins] + vivid[(b + Bins - 1) % Bins];
        static float Far(int a, int b) => 1 - MathF.Cos((a - b) * MathF.Tau / Bins);
        static int Gap(int a, int b) { int d = Math.Abs(a - b); return Math.Min(d, Bins - d); }
        // La prima è quella che occupa più spazio: a pari merito, quella al centro del suo gruppo. La seconda è la più accesa tra quelle abbastanza lontane
        // da non esserne una sfumatura, e più è lontana più conta. La terza è la più accesa tra quelle lontane da entrambe.
        int main = Enumerable.Range(0, Bins).MaxBy(b => Around(b).Z + .001f * sum[b].Z);
        int second = Enumerable.Range(0, Bins).Where(b => Gap(b, main) >= 4).MaxBy(b => Vivid(b) * Far(b, main));
        int third = Enumerable.Range(0, Bins).Where(b => Gap(b, main) >= 4 && Gap(b, second) >= 4).MaxBy(b => Vivid(b) * Far(b, main) * Far(b, second));
        var (hue, strength) = Tone(main);
        // Una luna gialla su un bosco si nota anche se è piccola, purché sia più accesa del resto. Se invece un'altra tinta è appena accennata,
        // o non c'è, resta la prima: un colore che nella copertina non si vede non c'entra nulla.
        bool Counts(int b) => Tone(b).Item2 is var c && c > .04f && Around(b).Z >= (c > 1.2f * strength ? .015f : .06f) * Around(main).Z;
        if (!Counts(second)) second = main;
        if (second == main || !Counts(third)) third = second;
        var ((other, otherStrength), (last, lastStrength)) = (Tone(second), Tone(third));
        float deepChroma = MathF.Sqrt(deep.Y * deep.Y + deep.Z * deep.Z);
        return new(hue, strength, other, otherStrength, Math.Clamp((mean - .008f) / .045f, 0, 1), last, lastStrength, MathF.Atan2(deep.Z, deep.Y), deepChroma, level, Around(second).Z / Around(main).Z, Around(third).Z / Around(main).Z,
            (Swatch(main), Swatch(second), Swatch(third), Hex(pale), Hex(deep)));

        (float, float) Tone(int b)
        {
            var around = Around(b);
            return (MathF.Atan2(around.Y, around.X), Vivid(b) / Math.Max(1e-9f, around.Z));
        }
        int Swatch(int b) => Tone(b) is var (h, c) ? Oklch.From((shade[b] + shade[(b + 1) % Bins] + shade[(b + Bins - 1) % Bins]) / Math.Max(1e-9f, Around(b).Z), c, h) : 0;
        static int Hex(Vector3 lab) => Oklch.From(lab.X, MathF.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z), MathF.Atan2(lab.Z, lab.Y));
        Vector3 Part(bool light)
        {
            Vector4 all = default; float alive = 0;
            for (int i = 0; i < Steps && all.W < sampled / 7f; i++) { int at = light ? Steps - 1 - i : i; all += tones[at]; alive += depth[at]; }
            // Rosso scuro e blu scuro insieme farebbero un viola che nell'immagine non c'è: se le tinte non vanno d'accordo, quella zona non ne ha una.
            if (MathF.Sqrt(all.Y * all.Y + all.Z * all.Z) < .92f * alive) all.Y = all.Z = 0;
            return new Vector3(all.X, all.Y, all.Z) / Math.Max(1, all.W);
        }
    }

    /// <summary>La tinta di sole, stelle, particelle e riflessi davanti a uno sfondo disegnato: tra quelle della copertina, la più lontana dalle luci di quello sfondo.</summary>
    /// <param name="colors">I colori già scelti: se la copertina ha una tinta sola vale l'accento.</param>
    /// <param name="sun">Vero se la luce è un sole che tramonta: allora vale la tinta più calda, e se non ce ne sono un bianco dorato.</param>
    public int Glint(int[] colors, bool sun = false)
    {
        const float Gold = 1.25f;
        float from = Oklch.Of(colors[1]).H, best = sun ? -.5f : .25f;
        int spark = sun ? 0xFF8A4A : colors[4];
        if (Chroma == 0) return colors[4];
        static float Turn(float h) => MathF.IEEERemainder(h, MathF.Tau);
        foreach (var (hue, chroma, share) in new[] { (Hue, Chroma, 1f), (Other, OtherChroma, OtherShare), (Third, ThirdChroma, ThirdShare) })
        {
            float fits = sun ? MathF.Cos(hue - Gold) - 1 : 1 - MathF.Cos(hue - from);
            if (chroma < .03f || share < .01f || fits < best) continue;
            // Un sole giallo, poco luminoso perché davanti ci si deve leggere, sembrerebbe verde: vira all'arancio.
            (best, spark) = (fits, Oklch.From(sun ? .74f : .85f, sun ? .165f : Math.Clamp(chroma * 1.1f, .06f, .13f), sun ? Math.Clamp(Turn(hue), .50f, .84f) : hue));
        }
        return spark;
    }

    /// <summary>I cinque colori di uno stile nelle tinte della copertina: fondo, luce principale, luce secondaria, testo e accento.</summary>
    /// <param name="style">I colori dello stile. Nullo: quelli dei modelli costruiti attorno alla copertina.</param>
    /// <param name="turn">Quale accostamento: 0 quello di partenza, gli altri li propone "Rigenera".</param>
    /// <param name="duo">Vero se la seconda tinta, quando nella copertina ha abbastanza spazio, entra anche nella scena: uno sfondo disegnato con una sola sembrerebbe spento.</param>
    public int[] Paint(int[]? style, int turn = 0, bool duo = false)
    {
        style ??= Stage;
        var (swap, single, pop, tint, lift) = Turns[turn % Turns.Length];
        var (main, second, third) = ((Hue, Chroma, 1f), (Other, OtherChroma, OtherShare), ThirdChroma > 0 ? (Third, ThirdChroma, ThirdShare) : (Other, OtherChroma, OtherShare));
        if (swap) (main, second) = (second, main);
        if (single) second = third = main;
        // Le luci riempiono lo sfondo: prendono solo tinte che anche nella copertina occupano spazio, altrimenti la principale.
        (float, float, float) Wide((float, float, float Share) tone) => tone.Share >= .15f ? tone : (Hue, Chroma, 1);
        // Il testo prende la prima tinta, l'accento la seconda, la luce secondaria la terza.
        var ((hue, chroma, _), (accent, accentChroma, _), (beside, besideChroma, _)) = (main, pop ? third : second, Wide(pop ? second : third));
        if (duo && !single && !swap && OtherShare >= .1f && (ThirdShare < .15f || OtherShare > ThirdShare)) (beside, besideChroma) = (Other, OtherChroma);
        var (glow, glowChroma, _) = Wide(main);

        bool paper = Look.Luma(Look.ToColor(style[0])) >= .5f, gray = chroma == 0;
        // Con una tinta sola il fondo prende profondità da una sfumatura vicinissima. Quella del giallo è l'arancione: dall'altra parte c'è un verde acido.
        if (MathF.Cos(beside - glow) > .98f) beside = glow + (MathF.Cos(glow - 1.75f) > .85f ? -.1f : .2f);
        // Il fondo ha la tinta delle zone scure, se ne hanno una: un tramonto su un mare blu notte ha il fondo blu.
        var (ground, groundChroma) = !single && !paper && DeepChroma > .025f ? (DeepHue, Math.Max(glowChroma, DeepChroma)) : (glow, glowChroma);
        // Una copertina scura dà luci più raccolte, una chiara luci più piene. Il contrasto con il testo resta garantito da chi disegna il fondo.
        float level = paper ? 1 : (.90f + .20f * Level) * lift;
        // Rossi, blu e viola sono vivi solo se un po' meno chiari; gialli e verdi il contrario.
        static float Bright(float h) => MathF.Cos(h - 2.4f);
        // Uno sfondo disegnato vive solo di queste due luci: la copertina, che accanto ha tutti i suoi colori, lo farebbe sembrare spento.
        float rich = duo && !paper ? 1.3f : 1, there = duo && !paper ? MathF.Sqrt(Presence) : Presence;
        int Light(int i, float h, float c) { var own = Oklch.Of(style[i]); return Oklch.From(own.L * level, Math.Min(c * (paper ? .5f : 1.1f * rich), Math.Max(own.C, .15f * rich * own.L)) * there, paper ? h : Amber(h)); }
        return
        [
            Oklch.From(Oklch.Of(style[0]).L, Math.Min(paper ? .018f : .03f, .22f * groundChroma) * Presence, paper ? ground : Amber(ground)), Light(1, glow, glowChroma), Light(2, beside, besideChroma),
            Oklch.From(paper ? .25f : gray ? .91f : .892f + .018f * Bright(hue), (paper ? .06f : .09f) * Presence * tint, hue),
            gray ? paper ? 0x484848 : 0xFFFFFF : Oklch.From(paper ? .40f : .80f + .042f * Bright(accent), Math.Clamp(accentChroma * 1.25f, .05f, .18f), accent),
        ];

        // Un giallo scuro sembra fango verde: nelle luci basse chi guarda riconosce il giallo nell'ambra.
        static float Amber(float h)
        {
            const float From = 1.05f, To = 2.45f;
            float turn = (h % MathF.Tau + MathF.Tau) % MathF.Tau;
            return turn is > From and < To && MathF.Sin(MathF.PI * (turn - From) / (To - From)) is var near ? h - .42f * near * near : h;
        }
    }
}
