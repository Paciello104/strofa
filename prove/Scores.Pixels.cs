using System.Diagnostics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

static partial class Scores
{
    static double Light(byte b, byte g, byte r) => .2126 * Math.Pow(r / 255.0, 2.2) + .7152 * Math.Pow(g / 255.0, 2.2) + .0722 * Math.Pow(b / 255.0, 2.2);

    /// <summary>Ciò che si vede: la stessa immagine tornando nello stesso punto, testo leggibile, nessun lampo, niente tagliato.</summary>
    static unsafe void Seen(Checks checks, string? lyrics)
    {
        var score = Score.Find("neon-memories")!;
        var track = Heard(score); var words = lyrics == null ? Words(score) : LyricFile.Load(lyrics);
        using var gpu = new Gpu(); using var text = new TextEngine();
        const int W = 640, H = 360;
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        using var picture = gpu.CreateImage(Pictures.Picture(512), 512, 512);
        var show = new Show(track, words, score.NewVariant());
        var quality = new Quality(60, 1, true, 4);
        byte[] Draw(SceneRenderer renderer, Show what, double time, Media.Sound? sound, Quality? q = null) { renderer.Render(new FrameInput(what, time, picture, null, (float)(time / track.Duration), q ?? quality, Sound: sound), target.Target, W, H, new(true, false, true)); return gpu.Read(target); }

        double[] places = [2.2, 40.3, 77.1, 112.4, 146.2, 165.5, 206.0, 211.7, 226.8, 243.0];
        using (var steady = new SceneRenderer(gpu, text))
        {
            var first = places.Select(t => Draw(steady, show, t, null)).ToArray();
            int different = 0;
            foreach (int i in new[] { 7, 2, 9, 0, 5, 1, 8, 3, 6, 4 }) if (!Draw(steady, show, places[i], null).AsSpan().SequenceEqual(first[i])) different++;
            using var other = new SceneRenderer(gpu, text);
            for (int i = 0; i < places.Length; i++) if (!Draw(other, show, places[i], null).AsSpan().SequenceEqual(first[i])) different++;
            checks.That(different == 0, "Saltando avanti e indietro, o ricominciando, ogni punto del brano dà la stessa identica immagine");
        }

        // Il fondo dove si legge, senza testo: serve sapere quanto può essere chiaro. Il testo è quasi bianco.
        using (var renderer = new SceneRenderer(gpu, text))
        {
            var hidden = new Patch(); hidden.Set(P.Prop, 0);           // senza testo la copertina va al centro: qui conta solo il fondo
            var bare = show.Twin(hidden, false, false);
            // Parola per parola, sul rettangolo che occupa davvero: metà del fondo e la parte più chiara, quella che ne copre un cinquantesimo.
            double usual = 99, peak = 99; string where = "", there = ""; int seen = 0;
            for (int l = 0; l < words.Lines.Length; l++)
            {
                var items = show.Compose(l, new ViewSpec(W, H, false), text).Items;
                foreach (double part in new[] { .15, .5, .85 })
                {
                    double t = words.Lines[l].Start + (words.Lines[l].End - words.Lines[l].Start) * part;
                    var pixels = Draw(renderer, bare, t, null);
                    foreach (var item in items)
                    {
                        var lights = new List<double>();
                        for (int y = Math.Max(0, (int)item.Top); y < Math.Min(H, item.Bottom); y++) for (int x = Math.Max(0, (int)item.Left); x < Math.Min(W, item.Right); x++) { int i = (y * W + x) * 4; lights.Add(Light(pixels[i], pixels[i + 1], pixels[i + 2])); }
                        if (lights.Count < 20) continue;
                        lights.Sort(); seen++;
                        var ink = Look.ToColor(show.LineLook(l, t).Pick(item.Key ? P.Accent : P.Text));
                        double own = Light((byte)(ink.Z * 255), (byte)(ink.Y * 255), (byte)(ink.X * 255)) + .05, half = own / (lights[lights.Count / 2] + .05), top = own / (lights[lights.Count * 98 / 100] + .05);
                        if (half < usual) (usual, where) = (half, $"{t:0.0} s, x {item.Left / W:0.00}, y {item.Top / H:0.00}");
                        if (top < peak) (peak, there) = (top, $"{t:0.0} s, x {item.Left / W:0.00}, y {item.Top / H:0.00}");
                    }
                }
            }
            // Sono tutte lettere grandi: la norma chiede 3:1. L'ombra che hanno dietro non è contata.
            checks.That(usual >= 4.5 && peak >= 3, $"Contrasto di {seen} parole con il fondo che hanno sotto: almeno {usual:0.0}:1 ({where}); sulle luci più forti {peak:0.0}:1 ({there})");
        }

        // Quanto cambia la luce di tutta l'immagine: la città si accende in fretta, ma non deve essere un lampo.
        using (var renderer = new SceneRenderer(gpu, text))
        {
            var sound = new Media.Sound();
            double before = -1, most = 0, at = 0, step = 1 / 10.0;
            for (double t = 205; t < 216; t += step)
            {
                sound.Pretend(t);
                var pixels = Draw(renderer, show.Twin(new(), false, false), t, sound); double mean = 0;
                for (int i = 0; i < pixels.Length; i += 4) mean += Light(pixels[i], pixels[i + 1], pixels[i + 2]); mean /= pixels.Length / 4;
                if (before >= 0 && Math.Abs(mean - before) > most) (most, at) = (Math.Abs(mean - before), t);
                before = mean;
            }
            checks.That(most < .02, $"Anche quando tutta la città si riaccende la luce media cambia poco alla volta: al massimo {most * 100:0.00}% in un decimo di secondo ({at:0.0} s). Un lampo comincia dal 10%");
        }

        // Il movimento: a 60 al secondo nessun fotogramma deve staccarsi dai vicini. Senza testo, che ha i suoi tempi. Il disturbo fine che nasconde
        // i gradini delle sfumature cambia 24 volte al secondo, sempre uguale: si toglie sfocando un poco, perché qui conta ciò che si sposta.
        using (var renderer = new SceneRenderer(gpu, text))
        {
            var smooth = new Patch(); smooth.Set(P.Grain, 0);          // la grana cambia a scatti di proposito, come quella della pellicola
            var bare = show.Twin(smooth, false, false);
            double worst = 0, at = 0, still = 99;
            foreach (double from in new[] { 1.0, 20, 58, 104, 160.5, 204, 209, 240 })
            {
                double[]? last = null; var steps = new List<double>();
                for (int i = 0; i < 180; i++)
                {
                    var blocks = Blocks(Draw(renderer, bare, from + i / 60.0, null));
                    if (last != null) { double sum = 0; for (int k = 0; k < blocks.Length; k++) sum += Math.Abs(blocks[k] - last[k]); steps.Add(sum / blocks.Length); }
                    last = blocks;
                }
                var sorted = steps.Order().ToArray(); double usual = sorted[sorted.Length / 2];
                still = Math.Min(still, usual);
                if (Environment.GetEnvironmentVariable("PASSI") != null) Console.WriteLine($"{from}: " + string.Join(" ", steps.Select(s => s.ToString("0.00"))));
                // Ogni fotogramma con i trenta che ha attorno: la scena può cambiare più in fretta, ma non all'improvviso.
                for (int i = 0; i < steps.Count; i++)
                {
                    var near = steps.Skip(Math.Max(0, i - 15)).Take(31).Order().ToArray();
                    double jump = steps[i] / Math.Max(.02, near[near.Length / 2]);
                    if (jump > worst) (worst, at) = (jump, from + (i + 1) / 60.0);
                }
            }
            checks.That(worst < 3 && still > 0, $"In 1440 fotogrammi di seguito nessuno strappo: il più diverso cambia {worst:0.0} volte i vicini ({at:0.00} s); anche nei punti più calmi la scena si muove ({still:0.000} livelli per fotogramma)");
        }

        static double[] Blocks(byte[] pixels)
        {
            const int Side = 8; var sums = new double[W / Side * (H / Side)];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = (y * W + x) * 4; sums[y / Side * (W / Side) + x / Side] += (pixels[i] + pixels[i + 1] + pixels[i + 2]) / (3.0 * Side * Side); }
            return sums;
        }

        // Le frasi stanno nello schermo, in ogni formato.
        int cut = 0, count = 0, over = 0;
        foreach (var view in new ViewSpec[] { new(2560, 1440, false), new(1920, 1080, false), new(3440, 1440, false), new(1080, 1920, false) })
            for (int i = 0; i < words.Lines.Length; i++)
            {
                var items = show.Compose(i, view, text).Items; count++;
                float side = .03f * Math.Min(view.Width, view.Height);
                if (items.Min(p => p.Left) < side || items.Max(p => p.Right) > view.Width - side || items.Min(p => p.Top) < side || items.Max(p => p.Bottom) > view.Height - side) cut++;
                var look = show.LineLook(i); var stage = Stage.Of(look, view.Width, view.Height);
                // La copertina con titolo, artista e avanzamento sotto.
                var (half, low) = (stage.Half * Stage.Extent(look.Pick(P.Prop)), stage.Prop.Y + stage.Half * (Stage.Extent(look.Pick(P.Prop)).Y + .8f));
                if (items.Any(p => p.Right > stage.Prop.X - half.X && p.Left < stage.Prop.X + half.X && p.Bottom > stage.Prop.Y - half.Y && p.Top < low)) over++;
            }
        checks.That(cut == 0 && over == 0, $"{count} composizioni in quattro formati, nessuna parola oltre il margine ({cut}) o sulla copertina ({over})");

        // La barra audio con tutto al massimo: la cima si deve vedere intera.
        using (var renderer = new SceneRenderer(gpu, text))
        {
            var loud = new Media.Sound(); loud.Pretend(230); Array.Fill(loud.Recent, System.Numerics.Vector4.One); Array.Fill(loud.Calm, System.Numerics.Vector4.One);
            var bare = show.Twin(new(), false, false);
            var quiet = Draw(renderer, bare, 230, null); var full = Draw(renderer, bare, 230, loud);
            int low = 0, top = H;
            for (int y = H * 3 / 4; y < H; y++) for (int x = W / 4; x < W * 3 / 4; x++) { int i = (y * W + x) * 4; if (Math.Abs(full[i + 1] - quiet[i + 1]) > 40) { low = Math.Max(low, y); top = Math.Min(top, y); } }
            checks.That(low > 0 && low < H * .985, $"Barra audio al massimo: occupa dal {top * 100 / H}% al {low * 100 / H}% dell'altezza, senza toccare il bordo");
        }
    }

    /// <summary>Costo di un fotogramma a 2560x1440 in dieci punti del brano, in qualità alta e massima.</summary>
    static unsafe void Weight(Checks checks)
    {
        var score = Score.Find("neon-memories")!;
        var track = Heard(score); var words = Words(score);
        using var gpu = new Gpu(); using var text = new TextEngine();
        const int W = 2560, H = 1440;
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        using var picture = gpu.CreateImage(Pictures.Picture(1024), 1024, 1024);
        var show = new Show(track, words, score.NewVariant()); var sound = new Media.Sound();
        foreach (int scale in new[] { 4, 2 })
        {
            using var renderer = new SceneRenderer(gpu, text);
            var gpus = new List<double>(); var cpus = new List<double>(); long bytes = 0; int frames = 0; var watch = new Stopwatch();
            foreach (double from in new[] { 12.0, 45, 66, 97, 118, 146, 166, 206, 213, 227 })
                for (int i = 0; i < 40; i++)
                {
                    double time = from + i / 60.0; sound.Pretend(time);
                    var frame = new FrameInput(show, time, picture, null, .3f, new(60, 1, true, scale), Sound: sound);
                    long before = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
                    renderer.Render(frame, target.Target, W, H, new(true, false, true));
                    if (i > 10) { cpus.Add(watch.Elapsed.TotalMilliseconds); bytes += GC.GetAllocatedBytesForCurrentThread() - before; frames++; }
                    double ms = gpu.Measure(() => renderer.Render(frame, target.Target, W, H, new(true, false, true)));
                    if (i > 10 && !double.IsNaN(ms)) gpus.Add(ms);
                }
            gpus.Sort(); cpus.Sort();
            double half = gpus[gpus.Count / 2], high = gpus[gpus.Count * 99 / 100];
            checks.That(high < 8, $"2560x1440, qualità {(scale == 4 ? "alta" : "massima")}: GPU {half:0.00} ms, 99% {high:0.00}; CPU {cpus[cpus.Count / 2]:0.00} ms, 99% {cpus[cpus.Count * 99 / 100]:0.00}; {bytes / frames / 1024.0:0.0} KB per fotogramma. A 60 al secondo ce ne sono 16,7");
        }
    }
}
