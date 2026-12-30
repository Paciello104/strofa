using System.Diagnostics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Costo di un fotogramma, senza finestre: millisecondi di GPU e CPU e memoria allocata.</summary>
static class Cost
{
    /// <summary>I linguaggi della direzione automatica in QHD, come si vedono: copertina grande, testo, stampa, aloni. In Alta e in Ultra, per tutta una frase.</summary>
    public static unsafe int Worlds(string lyrics, float limit = 1f)
    {
        var checks = new Checks();
        using var gpu = new Gpu(); using var text = new TextEngine();
        const int W = 2560, H = 1440;
        using var picture = Refiner.Prepare(gpu, Pictures.Picture(1400) is var pixels ? new(pixels, 1400, 1400) : default!);
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var sound = new Media.Sound(); sound.Pretend(1);
        foreach (var style in StyleLibrary.All.Where(s => s.World != null))
        {
            var said = new List<string>(); double most = 0; int allocating = 0;
            foreach (int scale in new[] { 4, 2 })
            {
                using var renderer = new SceneRenderer(gpu, text);
                var show = new Show(new Track("costo", "Titolo", "Artista", 200), LyricFile.Load(lyrics), new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 3 });
                var line = show.Lyrics.Lines[10]; double window = line.End - line.Start - .3;
                var times = new List<double>(130); var cpu = new List<double>(130); var watch = new Stopwatch();
                for (int i = 0; i < 130; i++)
                {
                    var frame = new FrameInput(show, line.Start + window * i / 130, picture, null, .3f, new(60, 1, true, scale), Sound: sound);
                    long before = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
                    renderer.Render(frame, target.Target, W, H, new(true, false, true));
                    if (i > 30) { cpu.Add(watch.Elapsed.TotalMilliseconds); if (GC.GetAllocatedBytesForCurrentThread() != before) allocating++; }
                    double ms = gpu.Measure(() => renderer.Render(frame, target.Target, W, H, new(true, false, true)));
                    if (i > 30 && !double.IsNaN(ms)) times.Add(ms);
                }
                times.Sort(); cpu.Sort(); most = Math.Max(most, times[times.Count / 2]);
                said.Add($"{(scale == 4 ? "alta" : "ultra")} GPU {times[times.Count / 2]:0.000} ms, 99% {times[times.Count * 99 / 100]:0.000}, CPU {cpu[cpu.Count / 2]:0.000}");
            }
            checks.That(most < limit && allocating <= 2, $"{style.Name}: {string.Join(" | ", said)} | fotogrammi che allocano {allocating}");
        }
        return checks.Result();
    }

    public static unsafe int Run(string lyrics)
    {
        var checks = new Checks();
        using var gpu = new Gpu();
        using var text = new TextEngine();
        (string Name, int W, int H, RenderOptions Options)[] outputs =
        [
            ("visualizzatore 2560x1440", 2560, 1440, new(true, false, true)),
            ("uscita OBS 1920x1080", 1920, 1080, new(false, false, true)),
            ("overlay 1178x230", 1178, 230, new(false, true, true)),
        ];
        // Stile, composizione e se sono attivi gli effetti sull'intera immagine: dal più leggero al più pesante.
        (string Style, SceneKind Kind)[] looks = [("Cinematic", SceneKind.Threshold), ("Cinematic", SceneKind.Drift), ("Kinetic Typography", SceneKind.Block), ("Modern Karaoke", SceneKind.Karaoke), ("VHS e Retro", SceneKind.Threshold), ("Chromatic", SceneKind.Threshold)];
        // Scene con foto, elenco e fondi animati: contano a schermo intero, dove lo sfondo si vede.
        (string Style, SceneKind Kind, Action<Patch> More)[] scenes =
        [
            ("Cinematic", SceneKind.List, p => Templates.Put(p, Templates.List)),
            ("Cinematic", SceneKind.Threshold, p => { Templates.Put(p, Templates.Photo); p.Set(P.Layout, 1); p.Set(P.PhotoMove, 3); }),
            ("Cinematic", SceneKind.Threshold, p => { Templates.Put(p, Templates.Photo); p.Set(P.Layout, 1); p.Set(P.PhotoMove, 4); p.Effects = [Effects.New("glass")]; }),
            ("Mare aperto", SceneKind.Threshold, p => p.Effects = [Effects.New("glass")]),
            ("Pioggia sul vetro", SceneKind.Threshold, _ => { }),
            ("Brace", SceneKind.Threshold, _ => { }),
            ("Cinematic", SceneKind.Threshold, p => { Templates.Put(p, Templates.Photo); p.Set(P.Layout, 1); p.Effects = [Effects.New("fog"), Effects.New("rain"), Effects.New("shafts"), Effects.New("dust")]; }),
            ("Cinematic", SceneKind.Threshold, p => { Templates.Put(p, Templates.Photo); p.Set(P.Layout, 1); p.Set(P.PropGlow, 1); p.Set(P.PropMirror, 1); p.Set(P.Bloom, .6f); }),
            ("Cinematic", SceneKind.Threshold, p => { p.Set(P.Prop, Params.Case3D); p.Set(P.PropBeside, 1); }),
            .. Enumerable.Range(14, Params.Backdrops.Length - 14).Select(b => ("Cinematic", SceneKind.Threshold, (Action<Patch>)(p => p.Set(P.Backdrop, b)))),
            .. Effects.All.Where(e => e.Pass == EffectPass.Soft).Select(e => ("Cinematic", SceneKind.Threshold, (Action<Patch>)(p => p.Effects = [Effects.New(e.Key)]))),
            ("Cinematic", SceneKind.Threshold, p => { p.Set(P.Backdrop, 12); p.Effects = [Effects.New("shafts")]; }),
        ];
        using var picture = gpu.CreateImage(Pictures.Picture(1024), 1024, 1024);
        var sound = new Media.Sound();
        sound.Pretend(1);
        foreach (var (name, w, h, options) in outputs)
            foreach (var (style, kind, more) in looks.Select(l => (l.Style, l.Kind, (Action<Patch>)(_ => { }))).Concat(options.Background ? scenes : []))
            {
                using var renderer = new SceneRenderer(gpu, text);
                using var target = gpu.CreateTexture(w, h, Format.Bgra8);
                var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = 3 };
                variant.Look.Set(P.Layout, (int)kind + 1);
                more(variant.Look);
                var show = new Show(new Track("costo", "Titolo", "Artista", 200), LyricFile.Load(lyrics), variant);
                FrameInput Frame(double time) => new(show, time, picture, null, .3f, new(60, 1, true, 4), Photo: picture, Sound: sound);
                var line = show.Lyrics.Lines[10];                       // una frase di sei parole
                var watch = Stopwatch.StartNew();
                renderer.Render(Frame(line.Start), target.Target, w, h, options);
                double build = watch.Elapsed.TotalMilliseconds;

                int allocating = 0;                                     // atteso al massimo 1: la preparazione della frase successiva
                const int Frames = 150, Settle = 40;
                var gpuTimes = new List<double>(Frames); var cpuTimes = new List<double>(Frames);
                double window = line.End - line.Start - .3;
                for (int i = 0; i < Frames; i++)
                {
                    double time = line.Start + window * i / Frames;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    watch.Restart();
                    renderer.Render(Frame(time), target.Target, w, h, options);
                    if (i > Settle) { cpuTimes.Add(watch.Elapsed.TotalMilliseconds); if (GC.GetAllocatedBytesForCurrentThread() != before) allocating++; }
                    double ms = gpu.Measure(() => renderer.Render(Frame(time), target.Target, w, h, options));
                    if (i > Settle && !double.IsNaN(ms)) gpuTimes.Add(ms);
                }
                gpuTimes.Sort(); cpuTimes.Sort();
                checks.That(gpuTimes[gpuTimes.Count / 2] < .5 && allocating <= 1,
                    $"{name}, {style}, {kind}, fondo {Params.Backdrops[show.Base.Pick(P.Backdrop)]}{(show.Base.Effects.Length > 0 ? " con " + string.Join(", ", show.Base.Effects.Select(e => Effects.Find(e.Kind)!.Name)) : "")}: GPU mediana {gpuTimes[gpuTimes.Count / 2]:0.000} ms, 99% {gpuTimes[gpuTimes.Count * 99 / 100]:0.000} ms | CPU mediana {cpuTimes[cpuTimes.Count / 2]:0.000} ms | prima composizione {build:0.0} ms | fotogrammi che allocano memoria {allocating} su {cpuTimes.Count}");
            }
        // Le onde: brano senza testo, quindi sempre visibili.
        foreach (var (name, w, h, options) in outputs)
            foreach (int wave in Enumerable.Range(1, (int)Params.Of(P.Wave).Max))
            foreach (int place in options.Background && !options.Compact ? new[] { 0, 1 } : [0])
            {
                using var renderer = new SceneRenderer(gpu, text);
                using var target = gpu.CreateTexture(w, h, Format.Bgra8);
                var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 3 };
                variant.Look.Set(P.Wave, wave); variant.Look.Set(P.WavePlace, place); variant.Look.Set(P.WaveSize, place == 1 ? 2 : 1);
                var show = new Show(new Track("costo", "Titolo", "Artista", 200), new LyricSheet(), variant);
                var gpuTimes = new List<double>(150); var cpuTimes = new List<double>(150);
                int allocating = 0;
                var watch = new Stopwatch();
                for (int i = 0; i < 150; i++)
                {
                    var frame = new FrameInput(show, 60 + i / 60.0, picture, null, .3f, new(60, 1, true, 4), Sound: sound);
                    watch.Restart();
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    sound.Hear(.5f + .4f * MathF.Sin(i * .3f), 10 + i / 60.0);
                    renderer.Render(frame, target.Target, w, h, options);
                    if (i > 40) { cpuTimes.Add(watch.Elapsed.TotalMilliseconds); if (GC.GetAllocatedBytesForCurrentThread() != before) allocating++; }
                    double ms = gpu.Measure(() => renderer.Render(frame, target.Target, w, h, options));
                    if (i > 40 && !double.IsNaN(ms)) gpuTimes.Add(ms);
                }
                gpuTimes.Sort(); cpuTimes.Sort();
                // Mezzo millisecondo è il tre per cento di un fotogramma a 60. A tutto schermo e al doppio dell'altezza la barra ne può usare un decimo in più.
                checks.That(gpuTimes[gpuTimes.Count / 2] < (place == 1 ? .6 : .5) && allocating <= 1, $"{name}, barra {Params.Of(P.Wave).Options![wave].ToLowerInvariant()}{(place == 1 ? " nello sfondo, al massimo" : "")}: GPU mediana {gpuTimes[gpuTimes.Count / 2]:0.000} ms, 99% {gpuTimes[gpuTimes.Count * 99 / 100]:0.000} ms | CPU mediana {cpuTimes[cpuTimes.Count / 2]:0.000} ms | fotogrammi che allocano memoria {allocating} su {cpuTimes.Count}");
            }
        return checks.Result();
    }
}
