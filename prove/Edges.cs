using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>
/// Che cosa arriva ai bordi. Disegna testo e barra audio senza sfondo, con il suono al massimo, e guarda la cornice più esterna dell'immagine:
/// se lì c'è qualcosa, vuol dire che è tagliato. Gli effetti d'atmosfera non contano: quelli devono uscire dallo schermo.
/// </summary>
static class Edges
{
    static readonly RenderOptions Clear = new(false, false, true), Overlay = new(false, true, true);
    const string Song = "[00:04.00]<00:04.00>una <00:04.40>finestra <00:05.00>accesa <00:05.60>nella <00:06.00>notte<00:06.80>\n[00:07.50]<00:07.50>conto <00:08.00>le <00:08.20>luci<00:09.00>\n[00:09.60]<00:09.60>e <00:09.80>il <00:10.00>treno <00:10.50>porta <00:11.00>via <00:11.30>il <00:11.50>rumore <00:12.10>della <00:12.50>citta<00:13.20>\n[00:30.00]fine\n";

    /// <summary>Formati veri, ridotti: conta la proporzione. L'ultimo elenco è a misura piena.</summary>
    static readonly (string Name, int W, int H)[] Shapes = [("16:9", 640, 360), ("1366x768", 683, 384), ("16:10", 640, 400), ("21:9", 860, 360), ("verticale", 360, 640), ("finestra", 500, 420)];
    static readonly (string Name, int W, int H)[] Strips = [("overlay", 720, 150), ("overlay alto", 560, 240), ("overlay sottile", 900, 110)];
    public static readonly (int W, int H)[] Real = [(1280, 720), (1366, 768), (1920, 1080), (2560, 1440), (3440, 1440), (3840, 2160), (1920, 1200), (2560, 1600)];

    const int Slices = 3;

    static Show Make(string lrc, Action<Patch> more, string style = "Cinematic", ulong seed = 7)
    {
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = seed };
        more(variant.Look);
        return new Show(new Track("bordi", "Quasi mattina", "Strofa", 60), LyricFile.Parse(lrc), variant);
    }

    /// <summary>Punti della cornice, larga due pixel, dove si vede qualcosa. Restituisce anche il lato peggiore.</summary>
    static (int Count, string Side) Frame(byte[] pixels, int w, int h, int least = 40)
    {
        Span<int> sides = stackalloc int[4];
        bool Seen(int x, int y) => pixels[(y * w + x) * 4 + 3] > least;
        for (int x = 0; x < w; x++) { if (Seen(x, 0) || Seen(x, 1)) sides[0]++; if (Seen(x, h - 1) || Seen(x, h - 2)) sides[1]++; }
        for (int y = 0; y < h; y++) { if (Seen(0, y) || Seen(1, y)) sides[2]++; if (Seen(w - 1, y) || Seen(w - 2, y)) sides[3]++; }
        int worst = 0, total = 0;
        for (int i = 0; i < 4; i++) { total += sides[i]; if (sides[i] > sides[worst]) worst = i; }
        return (total, Names[worst]);
    }

    /// <summary>Le cornici di molti fotogrammi, raccolte sulla scheda video e lette insieme: rileggere ogni fotogramma intero costa molto più che disegnarlo.</summary>
    sealed class Rims(Gpu gpu, int w, int h, int most) : IDisposable
    {
        readonly Texture _across = gpu.CreateTexture(w, most * 4, Format.Bgra8), _down = gpu.CreateTexture(most * 4, h, Format.Bgra8);
        int _count;

        public void Add(Texture frame)
        {
            uint at = (uint)_count++ * 4, wide = (uint)w, tall = (uint)h;
            gpu.Copy(frame, 0, 0, wide, 2, _across, 0, at); gpu.Copy(frame, 0, tall - 2, wide, tall, _across, 0, at + 2);
            gpu.Copy(frame, 0, 0, 2, tall, _down, at, 0); gpu.Copy(frame, wide - 2, 0, wide, tall, _down, at + 2, 0);
        }

        /// <summary>Gli stessi numeri di <see cref="Frame"/>, uno per fotogramma. Poi si ricomincia.</summary>
        public (int Count, string Side)[] Read(int least = 40)
        {
            byte[] across = gpu.Read(_across), down = gpu.Read(_down); int wide = most * 4;
            var result = new (int, string)[_count];
            Span<int> sides = stackalloc int[4];
            for (int i = 0; i < _count; i++)
            {
                sides.Clear();
                for (int k = 0; k < 2; k++)
                {
                    for (int x = 0; x < w; x++) if (Row(across, w, x, i * 4 + k * 2) || Row(across, w, x, i * 4 + k * 2 + 1)) sides[k]++;
                    for (int y = 0; y < h; y++) if (Row(down, wide, i * 4 + k * 2, y) || Row(down, wide, i * 4 + k * 2 + 1, y)) sides[2 + k]++;
                }
                int worst = 0; for (int k = 1; k < 4; k++) if (sides[k] > sides[worst]) worst = k;
                result[i] = (sides[0] + sides[1] + sides[2] + sides[3], Names[worst]);
            }
            _count = 0;
            return result;
            bool Row(byte[] pixels, int width, int x, int y) => pixels[(y * width + x) * 4 + 3] > least;
        }

        public void Dispose() { _across.Dispose(); _down.Dispose(); }
    }
    static readonly string[] Names = ["in alto", "in basso", "a sinistra", "a destra"];

    /// <summary>Quanto manca al bordo più vicino, in centesimi del lato corto, per ciò che si vede bene.</summary>
    static float Gap(byte[] pixels, int w, int h, int least = 90)
    {
        int left = w, right = -1, top = h, bottom = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (pixels[(y * w + x) * 4 + 3] > least) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        return right < 0 ? 100 : Math.Min(Math.Min(left, w - 1 - right), Math.Min(top, h - 1 - bottom)) * 100f / Math.Min(w, h);
    }

    static Media.Sound Loud(float level)
    {
        var sound = new Media.Sound();
        Array.Fill(sound.Recent, new Vector4(level)); Array.Fill(sound.Calm, new Vector4(level));
        return sound;
    }

    /// <param name="part">1 testo a schermo, 2 testo nell'overlay, 3 barra a schermo, 4 barra nell'overlay, 5 misure vere, 6 copertina con titolo.</param>
    /// <param name="slice">Solo un formato di quella parte, da 1; zero: tutti. Serve a dividere il lavoro tra più processi.</param>
    public static int Run(int part, int slice = 0, int of = Slices)
    {
        T[] Some<T>(T[] all) => slice == 0 ? all : [.. all.Where((_, i) => i % of == slice - 1)];
        var checks = new Checks();
        using var gpu = new Gpu();
        using var text = new TextEngine();
        if (part is 0 or 1) Text(checks, gpu, text, Some(Shapes), Clear);
        if (part is 0 or 2) Text(checks, gpu, text, Some(Strips), Overlay);
        if (part is 0 or 3) Bars(checks, gpu, text, Some(Shapes), Clear);
        if (part is 0 or 4) Bars(checks, gpu, text, Some(Strips), Overlay);
        if (part is 0 or 6) Covers(checks, gpu, text, Some(Shapes));
        if (part is 0 or 5) Sizes(checks, gpu, text, Some(Real));
        return checks.Result();
    }

    static unsafe void Text(Checks checks, Gpu gpu, TextEngine text, (string Name, int W, int H)[] shapes, RenderOptions options)
    {
        var quality = new Quality(60, 1, true, 4);
        foreach (var (name, w, h) in shapes)
        {
            using var target = gpu.CreateTexture(w, h, Format.Bgra8);
            using var rims = new Rims(gpu, w, h, 200);
            int cut = 0, tried = 0; var worst = (Count: 0, What: ""); var by = new SortedDictionary<string, int>();
            // La seconda volta con la tipografia al massimo: riempimento, gerarchia, targhetta, contorno, eco e righe serrate.
            foreach (bool rich in new[] { false, true })
            for (int layout = 1; layout < Params.Of(P.Layout).Options!.Length; layout++)
                for (int entrance = 0; entrance < Params.Entrances.Length; entrance++)
                    foreach (float size in new[] { 1, 1.6f })
                    {
                        if (rich && (entrance + layout) % 2 != (size > 1 ? 1 : 0)) continue;
                        var show = Make(Song, p => { if (rich) { p.Set(P.Fill, 1); p.Set(P.Weighty, 1); p.Set(P.Mark, 1 + entrance % 3); p.Set(P.Outline, 1); p.Set(P.Ghost, 1); p.Set(P.Leading, .8f); p.Set(P.Arc, 1); } p.Set(P.Layout, layout); p.Set(P.Entrance, entrance); p.Set(P.Size, size); p.Set(P.WaveWhen, 2); p.Set(P.Prop, 0); p.Set(P.Motion, 1.5f); });
                        using var renderer = new SceneRenderer(gpu, text);
                        tried++;
                        int most = 0; string side = ""; double when = 0;
                        var times = new List<double>();
                        for (double t = 3.7; t < 14; t += t is > 5 and < 6.4 or > 8.4 and < 9.1 ? .16 : .055)
                        {
                            renderer.Render(new FrameInput(show, t, null, null, .3f, quality), target.Target, w, h, options);
                            rims.Add(target); times.Add(t);
                        }
                        var seen = rims.Read();
                        for (int i = 0; i < seen.Length; i++) if (seen[i].Count > most) (most, side, when) = (seen[i].Count, seen[i].Side, times[i]);
                        if (most <= 2) continue;
                        cut++;
                        by[Params.Entrances[entrance]] = by.GetValueOrDefault(Params.Entrances[entrance]) + 1;
                        if (most > worst.Count) worst = (most, $"{Params.Of(P.Layout).Options![layout]}, {Params.Entrances[entrance]}, misura {size}{(rich ? ", tipografia al massimo" : "")}: {most} punti {side} a {when:0.00} s");
                    }
            checks.That(cut == 0, $"Testo, {name}: niente tagliato ai bordi in {tried} combinazioni di composizione, ingresso e misura" + (cut > 0 ? $". {cut} tagliate ({string.Join(", ", by.Select(b => b.Key + " " + b.Value))}); la peggiore {worst.What}" : ""));
        }
    }

    static unsafe void Bars(Checks checks, Gpu gpu, TextEngine text, (string Name, int W, int H)[] shapes, RenderOptions options)
    {
        var quality = new Quality(60, 1, true, 4, Flashes: true);
        foreach (var (name, w, h) in shapes)
        {
            using var target = gpu.CreateTexture(w, h, Format.Bgra8);
            int cut = 0, tried = 0; float least = 100; var worst = (Count: 0, What: ""); var by = new SortedDictionary<string, int>();
            for (int kind = 1; kind <= Waves.Horizon; kind++)
                foreach (var (lrc, when) in new[] { ("", 0), (Song, Waves.Always), (Song, Waves.Rests) })
                    foreach (float size in new[] { .5f, 1, 1.5f, 2 })
                        foreach (int prop in options.Compact ? new[] { 0 } : [0, Params.Sleeve])
                        {
                            // Colline, fasci e orizzonte a schermo intero sono paesaggi: nascono dal bordo per scelta.
                            if (!options.Compact && kind is Waves.Hills or Waves.Beams or Waves.Horizon) continue;
                            var show = Make(lrc, p => { p.Set(P.Wave, kind); p.Set(P.WaveWhen, when); p.Set(P.WaveSize, size); p.Set(P.Prop, prop); p.Set(P.WaveForce, 2); p.Set(P.Opacity, 0); p.Set(P.WaveLight, 1); p.Set(P.PropOpacity, 0); });
                            using var renderer = new SceneRenderer(gpu, text);
                            tried++;
                            int most = 0; string side = "";
                            foreach (double t in new[] { 20.0, 21.7 })
                            {
                                renderer.Render(new FrameInput(show, t, null, null, .3f, quality, Sound: Loud(1)), target.Target, w, h, options);
                                var pixels = gpu.Read(target);
                                var (count, where) = Frame(pixels, w, h, 16);
                                if (count > most) (most, side) = (count, where);
                                if (kind != Waves.Ripples) least = Math.Min(least, Gap(pixels, w, h));
                            }
                            if (most <= 2) continue;
                            cut++;
                            var shape = Params.Of(P.Wave).Options![kind];
                            by[shape] = by.GetValueOrDefault(shape) + 1;
                            if (most > worst.Count) worst = (most, $"{shape}, altezza {size}, {(lrc.Length == 0 ? "senza testo" : when == Waves.Always ? "insieme al testo" : "nelle pause")}, copertina {prop > 0}: {most} punti {side}");
                        }
            checks.That(cut == 0, $"Barra al massimo, {name}: tutta visibile in {tried} combinazioni di forma, altezza e momento, al bordo più vicino mancano {least:0.0} centesimi" + (cut > 0 ? $". {cut} tagliate ({string.Join(", ", by.Select(b => b.Key + " " + b.Value))}); la peggiore {worst.What}" : ""));
        }
    }

    /// <summary>La copertina con titolo, artista e avanzamento: intera e dentro i margini in ogni formato, anche ingrandita o portata verso un angolo.</summary>
    static unsafe void Covers(Checks checks, Gpu gpu, TextEngine text, (string Name, int W, int H)[] shapes)
    {
        var quality = new Quality(60, 1, true, 4);
        foreach (var (name, w, h) in shapes)
        {
            using var target = gpu.CreateTexture(w, h, Format.Bgra8);
            int cut = 0, tried = 0; var worst = (Count: 0, What: "");
            foreach (string lrc in new[] { "", Song })
                foreach (int prop in new[] { 1, 2, 3, 4, 5, 8 })
                    foreach (float size in new[] { .3f, .56f, .8f, 1.2f })
                        foreach (var (x, y) in new[] { (.27f, .5f), (.5f, .5f), (0, 0), (1, 1) })
                            foreach (int rows in new[] { 0, 2 })
                            {
                                var show = Make(lrc, p => { p.Set(P.Prop, prop); p.Set(P.PropSize, size); p.Set(P.PropX, x); p.Set(P.PropY, y); p.Set(P.PropText, rows); p.Set(P.PropBar, 1); p.Set(P.PropShadow, 0); p.Set(P.PropTilt, 0); p.Set(P.Camera, 1); p.Set(P.WaveWhen, 2); p.Set(P.Opacity, 1); });
                                using var renderer = new SceneRenderer(gpu, text);
                                renderer.Render(new FrameInput(show, 20.5, null, null, .3f, quality), target.Target, w, h, Clear);
                                var (count, where) = Frame(gpu.Read(target), w, h, 60);
                                tried++;
                                if (count <= 2) continue;
                                cut++;
                                if (count > worst.Count) worst = (count, $"{Params.Props[prop]}, misura {size}, posto {x} {y}, righe {rows}, testo {lrc.Length > 0}: {count} punti {where}");
                            }
            checks.That(cut == 0, $"Copertina con titolo, {name}: intera in {tried} combinazioni di oggetto, misura e posto" + (cut > 0 ? $". {cut} tagliate, la peggiore {worst.What}" : ""));
        }
    }

    /// <summary>Le misure vere degli schermi, con ogni stile: testo, barra accesa e copertina insieme.</summary>
    static unsafe void Sizes(Checks checks, Gpu gpu, TextEngine text, (int W, int H)[] sizes)
    {
        var quality = new Quality(60, 1, true, 4);
        foreach (var (w, h) in sizes)
        {
            using var target = gpu.CreateTexture(w, h, Format.Bgra8);
            int cut = 0, tried = 0; float least = 100; var worst = (Count: 0, What: "");
            foreach (var style in StyleLibrary.All)
            {
                var show = Make(Song, p => { p.Set(P.WaveWhen, Waves.Always); }, style.Name, 11);
                using var renderer = new SceneRenderer(gpu, text);
                foreach (double t in new[] { 4.1, 6.2, 9.7, 13.3 })
                {
                    renderer.Render(new FrameInput(show, t, null, null, .3f, quality, Sound: Loud(1)), target.Target, w, h, Clear);
                    var pixels = gpu.Read(target);
                    tried++;
                    var (count, where) = Frame(pixels, w, h);
                    if (show.Base.Pick(P.Wave) is Waves.Hills or Waves.Beams or Waves.Horizon) continue;
                    least = Math.Min(least, Gap(pixels, w, h));
                    if (count <= 2) continue;
                    cut++;
                    if (count > worst.Count) worst = (count, $"{style.Name} a {t:0.0} s, {count} punti {where}");
                }
            }
            checks.That(cut == 0, $"{w}x{h}: niente tagliato in {tried} immagini di {StyleLibrary.All.Count()} stili, margine minimo {least:0.0} centesimi" + (cut > 0 ? $". {cut} tagliate, la peggiore {worst.What}" : ""));
        }
    }
}
