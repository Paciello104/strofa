using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Copertine a piena risoluzione: raccolta di un campione dall'archivio aperto e misure su quel campione.</summary>
static class Artworks
{
    /// <summary>Chiede all'archivio le copertine di un elenco "gruppo, titolo, artista, album, durata" e le conserva in una cartella di prova.</summary>
    public static int Gather(string list, string folder)
    {
        var catalog = new OpenCatalog(Path.Combine(folder, "archivio"), () => true);
        var covers = new Covers(Path.Combine(folder, "copertine"), catalog, () => true) { Pause = 0 };
        int found = 0, asked = 0;
        foreach (var parts in File.ReadLines(list).Select(l => l.Split('\t')).Where(p => p.Length >= 5).DistinctBy(p => p[2] + p[3]))
        {
            var track = new Track("prova-" + asked++, parts[1], parts[2], double.Parse(parts[4]), Album: parts[3]);
            var watch = Stopwatch.StartNew();
            try
            {
                var steps = new List<string>();
                Task.Run(async () => { await foreach (var step in covers.Improve(track, null, true, default)) steps.Add($"{step.Image.Width}x{step.Image.Height} a {watch.Elapsed.TotalSeconds:0.0} s ({new FileInfo(step.File).Length / 1024} kB)"); }).Wait();
                if (steps.Count > 0) found++;
                Console.WriteLine($"{parts[2]} · {parts[3]}: {(steps.Count > 0 ? string.Join(", ", steps) : $"niente, {watch.Elapsed.TotalSeconds:0.0} s")}");
            }
            catch (AggregateException error) { Console.WriteLine($"{parts[2]} · {parts[3]}: {error.InnerException!.Message}"); }
        }
        Console.WriteLine($"trovate {found} su {asked}");
        return 0;
    }

    /// <summary>La copertina dentro un file audio, com'è letta dal programma.</summary>
    public static int Inside(string file)
    {
        Console.WriteLine(Artwork.Cover(file).Result is { } image ? $"{image.Width}x{image.Height}" : "nessuna");
        return 0;
    }

    /// <summary>Su un campione di copertine vere: quanto si somigliano due immagini diverse, e quanto una e la sua miniatura.</summary>
    public static int Alikes(string folder)
    {
        var files = Directory.GetFiles(folder, "*.immagine");
        var images = files.AsParallel().Select(f => Artwork.Load(f, 600).Result).Where(i => i != null).Select(i => i!).ToArray();
        var thumbs = images.AsParallel().AsOrdered().Select(i => Artwork.Kept(i)).ToArray();
        var pairs = (from i in Enumerable.Range(0, images.Length) from j in Enumerable.Range(0, images.Length) where i < j select (i, j)).AsParallel()
            .Select(p => (p.i, p.j, Value: Covers.Resemblance(images[p.i], thumbs[p.j]))).OrderByDescending(p => p.Value).ToArray();
        Console.WriteLine($"{images.Length} copertine, {pairs.Length} coppie diverse: le più simili {string.Join(", ", pairs.Take(8).Select(p => $"{p.Value:0.00}"))}; sopra {Covers.Alike}: {pairs.Count(p => p.Value >= Covers.Alike)}");
        foreach (var (i, j, value) in pairs.Take(3)) Console.WriteLine($"  {value:0.00} {Path.GetFileName(files[i])[..8]} {Path.GetFileName(files[j])[..8]}");
        return 0;
    }

    // ------------------------------------------------------------ prove

    /// <summary>Una copertina inventata: forme e colori diversi per ogni numero, uguali a ogni misura.</summary>
    public static PixelImage Draw(int number, int side, int noise = 0, float bright = 1, float trim = 0)
    {
        var random = new Random(number); var shapes = new (float X, float Y, float R, int Kind, float Red, float Green, float Blue)[9];
        for (int i = 0; i < shapes.Length; i++) shapes[i] = (random.NextSingle(), random.NextSingle(), .08f + .25f * random.NextSingle(), random.Next(3), random.NextSingle(), random.NextSingle(), random.NextSingle());
        var grain = new Random(1); var pixels = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float u = trim + (x + .5f) / side * (1 - 2 * trim), v = trim + (y + .5f) / side * (1 - 2 * trim); var (r, g, b) = (shapes[0].Red * .5f, shapes[0].Green * .5f, shapes[0].Blue * .5f);
                foreach (var s in shapes)
                {
                    float dx = MathF.Abs(u - s.X), dy = MathF.Abs(v - s.Y);
                    if (s.Kind == 0 ? dx * dx + dy * dy < s.R * s.R : s.Kind == 1 ? dx < s.R && dy < s.R * .4f : dx + dy < s.R) (r, g, b) = (s.Red, s.Green, s.Blue);
                }
                byte Of(float c) => (byte)Math.Clamp(c * bright * 255 + (noise > 0 ? grain.Next(-noise, noise + 1) : 0), 0, 255);
                int at = (y * side + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (Of(b), Of(g), Of(r), 255);
            }
        return new(pixels, side, side);
    }

    /// <summary>La miniatura che ne farebbe un lettore: un quarto della misura, con il disturbo di una compressione.</summary>
    static PixelImage Thumb(PixelImage image, int noise)
    {
        var grain = new Random(2); int side = image.Width / 4; var pixels = new byte[side * side * 4];
        for (int y = 0; y < side; y++) for (int x = 0; x < side; x++) for (int c = 0; c < 4; c++)
        {
            int sum = 0; for (int j = 0; j < 16; j++) sum += image.Bgra[((y * 4 + j / 4) * image.Width + x * 4 + j % 4) * 4 + c];
            pixels[(y * side + x) * 4 + c] = c == 3 ? (byte)255 : (byte)Math.Clamp(sum / 16 + grain.Next(-noise, noise + 1), 0, 255);
        }
        return new(pixels, side, side);
    }

    static byte[] File_(PixelImage image) { var path = Path.GetTempFileName(); Png.Write(path, image.Bgra, image.Width, image.Height); var body = File.ReadAllBytes(path); File.Delete(path); return body; }
    static List<FoundCover> All(Covers covers, Track track, PixelImage? given, bool whole = true, CancellationToken stop = default) =>
        Task.Run(async () => { var all = new List<FoundCover>(); await foreach (var found in covers.Improve(track, given, whole, stop)) all.Add(found); return all; }).GetAwaiter().GetResult();

    static byte[] Groups(params (string Id, string Title)[] groups) => Encoding.UTF8.GetBytes("{\"release-groups\":[" + string.Join(",", groups.Select(g =>
        $"{{\"id\":\"{g.Id}\",\"title\":\"{g.Title}\",\"primary-type\":\"Album\",\"first-release-date\":\"2001-01-01\",\"artist-credit\":[{{\"name\":\"Artista\",\"artist\":{{\"id\":\"p\",\"name\":\"Artista\"}}}}]}}")) + "]}");

    public static int Run(int part)
    {
        var checks = new Checks();
        string root = Path.Combine(Path.GetTempPath(), $"strofa-prove-c{Environment.ProcessId}-{part}");
        try { if (part is 0 or 1) Finding(checks, root); if (part is 0 or 2) Showing(checks); if (part is 0 or 3) Whole(checks); }
        finally { OpenCatalog.Pretend = null; try { Directory.Delete(root, true); } catch (IOException) { } }
        return checks.Result();
    }

    /// <summary>La ricerca: che cosa si chiede, che cosa si accetta, che cosa si ricorda.</summary>
    static void Finding(Checks checks, string root)
    {
        double same = 1, other = 0;
        for (int i = 1; i <= 40; i++)
        {
            var small = Draw(i, 300, 6);
            same = Math.Min(same, Math.Min(Covers.Resemblance(Draw(i, 700, 0, .9f, .02f), small), Covers.Resemblance(Draw(i, 640), small)));
            for (int j = 1; j < i; j++) other = Math.Max(other, Covers.Resemblance(Draw(j, 100), small));
        }
        checks.That(same > Covers.Alike + .04 && other < Covers.Alike - .1, $"40 copertine inventate: la stessa in un'altra scansione somiglia almeno {same:0.00}, due diverse al massimo {other:0.00}");

        int folder = 0;
        var given = Draw(3, 300, 6);
        (Covers Covers, List<string> Asked, string Folder) Make(Func<string, string, (int, byte[], int)> answer, Func<bool>? allowed = null)
        {
            var asked = new List<string>(); string at = Path.Combine(root, "c" + folder++);
            var catalog = new OpenCatalog(Path.Combine(at, "archivio"), allowed ?? (() => true), (host, path) => { lock (asked) asked.Add(path); return answer(host, path); }) { Gap = 0, Busy = 0, Patience = 1 };
            return (new Covers(Path.Combine(at, "copertine"), catalog, allowed ?? (() => true)) { Pause = 0 }, asked, at);
        }
        var album = new Track("uno", "Titolo", "Artista", 200, Album: "Disco (Deluxe Edition)");
        (int, byte[], int) Usual(string host, string path) => path.Contains("/release-group?") ? (200, Groups(("a", "Disco"), ("b", "Disco")), 0) : path.EndsWith("a/front-1200") ? (200, File_(Draw(9, 1200)), 0)
            : path.EndsWith("b/front-1200") ? (200, File_(Draw(3, 1200)), 0) : path.EndsWith("b/front") ? (200, File_(Draw(3, 2400)), 0) : (404, [], 0);

        var (covers, asked, _) = Make(Usual);
        var found = All(covers, album, given);
        checks.That(found.Select(f => f.Image.Width).SequenceEqual([1200, 2048]) && asked.Count == 4, $"Due album con lo stesso nome: scarta quello con un'altra copertina, prende l'altro, prima a {found.FirstOrDefault()?.Image.Width} punti e poi all'originale, limitato a {found.LastOrDefault()?.Image.Width}");
        asked.Clear();
        found = All(covers, album with { Key = "due", Title = "Un altro brano" }, given);
        checks.That(found is [{ Image.Width: 2048 }] && asked.Count == 0, "Un altro brano dello stesso album: subito la versione migliore, senza nessuna richiesta");
        found = All(covers, album with { Key = "tre" }, Draw(9, 300));
        checks.That(!found.Exists(f => Covers.Resemblance(f.Image, given) > .9), "Stesso album ma un'altra copertina dal lettore: quella conservata non si usa");

        (covers, asked, _) = Make(Usual);
        found = All(covers, album, given, whole: false);
        int first = asked.Count;
        found.AddRange(All(covers, album, given, whole: true));
        checks.That(found.Select(f => f.Image.Width).SequenceEqual([1200, 1200, 2048]) && asked.Count == first + 1, "Con la qualità bassa si ferma a 1200 punti; se poi si alza, chiede solo l'originale");

        (covers, asked, _) = Make((host, path) => path.Contains("/release-group?") ? (200, Groups(("a", "Disco")), 0) : path.EndsWith("front-1200") ? (200, File_(Draw(9, 1200)), 0) : (404, [], 0));
        found = All(covers, album, given); first = asked.Count; found.AddRange(All(covers, album, given));
        checks.That(found.Count == 0 && first > 0 && asked.Count == first, $"Se l'archivio ha solo un'altra copertina resta quella del lettore, e non si richiede ({asked.Count} richieste in due ascolti)");

        bool down = true;
        (covers, asked, _) = Make((host, path) => down ? throw new Native.NativeException("Rete non raggiungibile", 12007) : Usual(host, path));
        bool failed = false; try { All(covers, album, given); } catch (Native.NativeException) { failed = true; }
        down = false;
        checks.That(failed && All(covers, album, given).Count == 2, "Senza rete non si conclude nulla: all'ascolto dopo si riprova, e si trova");

        bool allowed = false;
        (covers, asked, _) = Make(Usual, () => allowed);
        found = All(covers, album, given);
        checks.That(found.Count == 0 && asked.Count == 0, "Con la ricerca spenta non parte nessuna richiesta");

        (covers, asked, _) = Make(Usual); covers.Pause = 5;
        using (var stop = new CancellationTokenSource(80)) { bool left = false; try { All(covers, album, given, true, stop.Token); } catch (OperationCanceledException) { left = true; } checks.That(left && asked.Count == 0, "Un brano saltato subito non fa partire richieste"); }

        (covers, asked, var here) = Make((host, path) => path.Contains("/release-group?") ? (200, Groups(("a", "Disco")), 0) : path.StartsWith("/ws/") ? (404, [], 0) : (200, Encoding.UTF8.GetBytes("<html>non è un'immagine</html>"), 0));
        found = All(covers, album, given);
        checks.That(found.Count == 0 && Directory.GetFiles(Path.Combine(here, "copertine"), "*.immagine").Length == 0, "Una risposta che non è un'immagine si ignora e non si conserva");
        checks.That(All(Make(Usual).Covers, album, Draw(3, 1100)).Count == 0, "Una copertina già grande, per esempio di un file audio, basta com'è");
        (covers, asked, _) = Make(Usual);
        found = All(covers, new("x", "Titolo", "Artista", 200, Album: "Altro disco"), null);
        checks.That(found.Count == 0, "Senza un'immagine con cui confrontarla, un album con un altro nome non si accetta");
        checks.That(new Settings { OnlineLyrics = false }.OnlineCatalog is null && JsonSerializer.Deserialize("{\"version\":2,\"onlineLyrics\":false}", StoreJson.Default.Settings)!.OnlineCatalog is null, "Chi aveva già spento la ricerca dei testi non si ritrova una ricerca nuova accesa");
    }

    /// <summary>L'immagine sullo schermo: nitida quanto può, senza gradini e senza stacchi.</summary>
    static unsafe void Showing(Checks checks)
    {
        using var gpu = new Gpu();
        const int Side = 1200;
        using var target = gpu.CreateTexture(Side, Side, Format.Bgra8);
        byte[] Of(Texture texture)
        {
            gpu.SetConstants(new FrameConstants { Size = new(Side, Side) });
            gpu.SetTarget(target.Target, Side, Side); gpu.Clear(target.Target); gpu.SetTexture(5, texture); gpu.Draw(Pass.Copy); gpu.SetTexture(5, null);
            return gpu.Read(target);
        }
        static double Error(byte[] a, byte[] b) { double sum = 0; for (int i = 0; i < a.Length; i++) if (i % 4 != 3) sum += (a[i] - b[i]) * (double)(a[i] - b[i]); return Math.Sqrt(sum / (a.Length / 4 * 3)); }
        double plain = 0, fine = 0; int worse = 0;
        for (int i = 1; i <= 8; i++)
        {
            var truth = Draw(i, Side).Bgra; var small = Thumb(Draw(i, Side), 5);
            using var raw = gpu.CreateImage(small.Bgra, 300, 300); using var ready = Refiner.Prepare(gpu, small);
            double a = Error(Of(raw), truth), b = Error(Of(ready), truth);
            plain += a / 8; fine += b / 8; if (b > a) worse++;
            if (i == 1) checks.That(ready is { Width: 1200, Height: 1200, Format: Format.Deep, Mips: true }, "Una miniatura da 300 punti si prepara a 1200, con 1024 livelli per colore");
        }
        checks.That(fine < plain * .9 && worse == 0, $"Ingrandita, è più vicina all'originale di un ingrandimento comune: scarto medio {fine:0.0} livelli invece di {plain:0.0}, in 8 copertine su {8 - worse}");
        using (var big = Refiner.Prepare(gpu, Draw(2, 1200))) checks.That(Error(Of(big), Draw(2, 1200).Bgra) < .8, "Un'immagine già grande non viene toccata");
        foreach (var (w, h) in new[] { (1, 1), (40, 30), (300, 180), (1800, 700) }) using (var odd = Refiner.Prepare(gpu, new(new byte[w * h * 4], w, h))) checks.That(Math.Abs((double)odd.Width / odd.Height - (double)w / h) < .02 * w / h, $"Immagine da {w}×{h}: pronta a {odd.Width}×{odd.Height}");

        // Una sfumatura lunga e scura, sfocata: senza rimedi diventa una fila di gradini.
        var ramp = new byte[1200 * 1200 * 4]; var grainy = new Random(4);
        for (int y = 0; y < 1200; y++) for (int x = 0; x < 1200; x++) { int i = (y * 1200 + x) * 4; ramp[i] = ramp[i + 1] = ramp[i + 2] = (byte)(30 + 40 * x / 1200.0 + grainy.NextDouble()); ramp[i + 3] = 255; }
        using (var text = new TextEngine()) using (var renderer = new SceneRenderer(gpu, text)) using (var screen = gpu.CreateTexture(2560, 1440, Format.Bgra8)) using (var art = Refiner.Prepare(gpu, new(ramp, 1200, 1200)))
        {
            var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 3 };
            foreach (var (id, value) in new[] { (P.Backdrop, (float)Params.BackCover), (P.BackBlur, .4f), (P.Grain, 0), (P.Vignette, 0), (P.Motes, 0), (P.Prop, 0), (P.PhotoMove, 0), (P.PhotoLight, 0), (P.Bloom, 0), (P.Camera, 0), (P.EdgeBlur, 0), (P.Aberration, 0) }) variant.Look.Set(id, value);
            var words = new LyricSheet { Lines = [.. Lrc.Parse("[00:00.10]a").Lines] };
            var show = new Show(new Track("prova", "Titolo", "Artista", 100), words, variant, features: Features.Of(words, null));
            renderer.Render(new FrameInput(show, 60, art, null, .5f, new(60, 1, true, 4)), screen.Target, 2560, 1440, new RenderOptions(true, false, true));
            var frame = gpu.Read(screen);
            var column = new double[2560];
            for (int x = 0; x < 2560; x++) { for (int y = 200; y < 1240; y++) column[x] += frame[(y * 2560 + x) * 4 + 1]; column[x] /= 1040; }
            // La media di una colonna segue la sfumatura vera se i livelli sono mescolati; con i gradini resta ferma e poi salta.
            double jump = 0; for (int x = 300; x < 2200; x++) { double slope = (column[x + 60] - column[x - 60]) / 120, here = (column[x + 4] - column[x - 4]) / 8; jump = Math.Max(jump, Math.Abs(here - slope) * 8); }
            checks.That(column[2200] - column[300] > 8 && jump < .45, $"Sfumatura scura da {column[300]:0.0} a {column[2200]:0.0} livelli su tutto lo schermo: nessun gradino più alto di {jump:0.00} livelli");
        }

        // Il passaggio tra due immagini: dalla prima alla seconda senza stacchi.
        using var from = Refiner.Prepare(gpu, Draw(5, 300, 5)); using var to = Refiner.Prepare(gpu, Draw(5, 1600)); using var into = gpu.CreateTexture(1600, 1600, Format.Deep, mips: true);
        byte[]? before = null; double most = 0, start = 0, end = 0;
        for (int step = 0; step <= 20; step++) { Refiner.Mix(gpu, from, to, into, step / 20f); var now = Of(into); if (before != null) most = Math.Max(most, Walls.Differs(before, now)); if (step == 0) start = Error(now, Of(from)); if (step == 20) end = Error(now, Of(to)); before = now; }
        checks.That(start < 1.6 && end < .8 && most < 1, $"Dalla miniatura alla versione grande: comincia uguale alla prima, finisce uguale alla seconda e in ogni passo cambia al massimo {most:0.00} livelli in media");
    }

    /// <summary>Il programma intero, con lo sfondo del desktop su schermi finti.</summary>
    static void Whole(Checks checks)
    {
        int asked = 0, images = 0;
        // La domanda su chi è l'artista si fa comunque, una volta per brano: qui interessa che nessuno chieda immagini.
        OpenCatalog.Pretend = (url, _) => { Interlocked.Increment(ref asked); if (url.Contains("coverartarchive")) Interlocked.Increment(ref images); return (404, [], 0); };
        using var rig = new Walls.Rig("copertine", more: s => s.OnlineCatalog = true);
        string first = Walls.Track(rig.Folder, "Prove - rosso", (230, 40, 30), 40), second = Walls.Track(rig.Folder, "Prove - blu", (30, 60, 235), 41);
        // La versione grande dei due brani è già conservata, come dopo il primo ascolto.
        void Store(string path, int side)
        {
            var image = Artwork.Load(Path.Combine(Path.GetDirectoryName(path)!, "cover.png")).Result!; var pixels = new byte[side * side * 4];
            for (int y = 0; y < side; y++) for (int x = 0; x < side; x++) image.Bgra.AsSpan((y * image.Height / side * image.Width + x * image.Width / side) * 4, 4).CopyTo(pixels.AsSpan((y * side + x) * 4));
            rig.App.OpenAudio(path); rig.Until(() => rig.App.Song != null);
            string name = Path.Combine(rig.Store.CoverCache, Covers.Name(rig.App.Song!.Track));
            Directory.CreateDirectory(rig.Store.CoverCache);
            Png.Write(name + ".immagine", pixels, side, side);
            File.WriteAllText(name + ".scheda", "{\"at\":\"2026-12-01T00:00:00Z\",\"group\":\"g\",\"whole\":true}");
        }
        Store(second, 1100); Store(first, 1300);
        rig.On();
        bool sharp = rig.Until(() => rig.App.Art.Cover is { Width: 1300 } && !rig.App.Art.Turning, 5);
        var colors = rig.App.Song!.Features.Cover;
        checks.That(sharp && rig.App.Art.Image is { Width: 256 } && rig.App.Art.File != null, "Brano aperto: prima la miniatura, poi da sola la versione grande; quella piccola resta in memoria per i colori");
        checks.That(colors == CoverColors.From(rig.App.Art.Image!), "I colori del brano sono quelli della miniatura, prima e dopo");
        rig.Turn(.5);
        checks.That(rig.Wall.Now.Art is { Width: 1300 }, "Anche lo sfondo del desktop ha la versione grande");
        bool wrong = false;
        for (int i = 0; i < 6; i++)
        {
            rig.App.OpenAudio(i % 2 == 0 ? second : first);
            rig.Turn(.12, () => { if (rig.App.Art.File is { } file && !file.Contains(Covers.Name(rig.App.Song!.Track))) wrong = true; });
        }
        bool settled = rig.Until(() => rig.App.Art.Cover is { Width: 1300 } && !rig.App.Art.Turning, 5);
        checks.That(settled && !wrong, "Sei cambi di brano in meno di un secondo: resta la copertina dell'ultimo, mai quella di un altro");
        checks.That(images == 0 && asked <= 2 * 3, $"Con le copertine già conservate non si chiedono immagini ({asked} domande sugli artisti)");
        rig.Turn(4);                                      // il tempo di ricordare la scena
        rig.Restart(); rig.App.Start(false, false, true);
        rig.Until(() => rig.Wall.State == WallState.On);
        checks.That(rig.Until(() => rig.Wall.Now.Art is { Width: 1300 }, 4) && rig.App.Song == null, "Al riavvio, senza musica, lo sfondo ritrova la copertina a piena risoluzione");
        rig.App.OpenAudio(first); rig.Until(() => rig.App.Art.Cover is { Width: 1300 }, 5);
        rig.App.RecoverDevice();
        checks.That(rig.App.Art.Cover != null && rig.Until(() => rig.App.Art.Cover is { Width: 1300 }, 5), "La scheda video si riavvia: subito la miniatura, poi di nuovo quella grande");
        rig.App.SetCatalog(false); rig.Turn(1.5); int before = asked;
        rig.App.OpenAudio(Walls.Track(rig.Folder, "Prove - verde", (30, 200, 60), 42)); rig.Turn(2.5);
        checks.That(asked == before && rig.App.Art.Cover != null, "Con la ricerca spenta un brano mai sentito non chiede nulla alla rete");
        rig.App.SetCatalog(true);
        checks.That(rig.Until(() => asked > before, 4), "Riaccesa mentre suona, cerca subito");
    }
}
