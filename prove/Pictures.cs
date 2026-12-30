using System.Globalization;
using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Disegna il brano fuori schermo, con lo stesso motore del programma, e salva i fotogrammi come PNG.</summary>
static class Pictures
{
    static readonly Quality Full = new(60, 1, true, 4);

    /// <summary>
    /// Provini: ogni cella è "istante;opzione=valore;…". Opzioni: stile, seed, modo (casuale, adattivo), ascolto=1 (composizione nuova, come a ogni ascolto), uscita (overlay, obs),
    /// immagine=1 (figura sintetica) o immagine=file, foto=file, modello=1 (foto e brano) o 2 (elenco), audio=file.wav, suono=1 (ritmo di esempio per le onde) o pieno (tutto al massimo), muto=1 (brano senza testo) e qualsiasi parametro del programma con il suo nome.
    /// </summary>
    public static unsafe void Sheet(string lyrics, string output, int width, int height, int columns, int shrink, string common, string[] cells)
    {
        using var gpu = new Gpu();
        using var text = new TextEngine();
        using var target = gpu.CreateTexture(width, height, Format.Bgra8);
        using var picture = gpu.CreateImage(Picture(512), 512, 512);
        var sheet = LyricFile.Load(lyrics);
        Envelope? audio = null;

        int w = width / shrink, h = height / shrink, rows = (cells.Length + columns - 1) / columns;
        const int Gap = 4;
        int sheetWidth = columns * (w + Gap) - Gap, sheetHeight = rows * (h + Gap) - Gap;
        var pixels = new byte[sheetWidth * sheetHeight * 4];
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var names = new List<string>();
        var loaded = new Dictionary<string, (Texture Image, CoverColors Colors)>();
        for (int n = 0; n < cells.Length; n++)
        {
            var parts = (cells[n] + ";" + common).Split(';', StringSplitOptions.RemoveEmptyEntries);
            var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 7 };
            var options = new RenderOptions(true, false, true);
            Texture? art = null, photo = null;
            Media.Sound? sound = null;
            bool listening = false, peak = false, calm = false;
            Score? score = null;
            var words = sheet;
            var (artist, album, title, world, facts) = ("Strofa", "", "Quasi mattina", "", new CatalogNote());
            CoverColors? cover = null;
            int wanted = -1;
            var quality = Full;
            Texture Open(string path) { var image = Artwork.Load(path, Artwork.PhotoSide).Result ?? throw new ArgumentException("Immagine non leggibile: " + path); if (!loaded.TryGetValue(path, out var known)) loaded[path] = known = (Refiner.Prepare(gpu, image), CoverColors.From(image)); cover = known.Colors; return known.Image; }
            foreach (var part in parts[1..].Reverse())                 // le opzioni della cella vincono su quelle comuni
            {
                var (name, value) = (part[..part.IndexOf('=')], part[(part.IndexOf('=') + 1)..]);
                switch (name)
                {
                    case "stile": (variant.Mode, variant.Style) = (GenerationMode.Hybrid, value); break;
                    case "modo": variant.Mode = value == "casuale" ? GenerationMode.Random : GenerationMode.Adaptive; break;
                    case "seed": variant.Seed = ulong.Parse(value); break;
                    case "uscita": options = value == "overlay" ? new(false, true, true) : new(false, false, true); break;
                    case "immagine": if (value != "0") (art, _) = value == "1" ? (picture, cover = CoverColors.From(new(Picture(512), 512, 512))) : (Open(value), cover); break;
                    case "foto": { var before = cover; photo = Open(value); cover = before; break; }
                    case "modello": Templates.Put(variant.Look, int.Parse(value)); break;
                    case "lampi": quality = Full with { Flashes = value == "1" }; break;
                    case "audio": audio ??= Envelope.Analyze(value); break;
                    case "ascolto": listening = true; break;
                    case "partitura": score = Score.Find(value) ?? throw new ArgumentException("Partitura sconosciuta: " + value); (artist, title) = (score.Song.Artists[0], score.Song.Titles[0]); break;
                    case "calma": calm = value == "1"; break;
                    case "artista": artist = value; break;
                    case "album": album = value; break;
                    case "titolo": title = value; break;
                    case "mondo": world = value; break;
                    case "sfondo": wanted = int.Parse(value); break;
                    case "generi": facts.Genres = [.. value.Split(',')]; break;
                    case "anno": facts.Year = int.Parse(value); break;
                    case "suono": sound = new Media.Sound(); peak = value == "pieno"; break;
                    case "muto": words = new LyricSheet(); break;
                    case "text" or "display" or "voice" or "over": variant.Look.Names[name] = value; break;
                    case "effetto": (variant.Look.Effects ??= []).Insert(0, Layer(value)); break;
                    default: variant.Look.Values[Params.Find(name)?.Key ?? throw new ArgumentException("Parametro sconosciuto: " + name)] = float.Parse(value, CultureInfo.InvariantCulture); break;
                }
            }
            double time = double.Parse(parts[0], CultureInfo.InvariantCulture);
            var track = new Track("prova", title, artist, score?.Song.Duration ?? 100, Album: album);
            if (score != null) { var own = variant.Look; variant = score.NewVariant(); variant.Look = own; }
            var limits = calm ? SongSession.Limits(new Settings { ReducedMotion = true }) : null;
            var show = new Show(track, words, variant, null, limits, Features.Of(words, null) with { Cover = cover });
            if (listening)
            {
                var known = Features.Of(words, null) with { Cover = cover };
                // Le identità restano in una cartella provvisoria: quelle vere non c'entrano.
                var gallery = new Gallery(Path.Combine(Path.GetTempPath(), "strofa-provini-" + Guid.NewGuid().ToString("N") + ".json"));
                if (world.Length > 0) Direction.Choose(gallery, artist, world);
                variant.Take = Staged(gallery, track, facts, variant, known, wanted);
                show = new Show(show.Track, words, variant, features: known);
                Console.WriteLine($"{n + 1}: {show.StyleName}, {Params.Backdrops[show.Base.Pick(P.Backdrop)]}: {string.Join(", ", show.Base.Effects.Select(e => e.Kind + (e.Front ? " davanti" : "")))}  [{string.Join(" ", show.Base.Colors.Select(c => c.ToString("X6")))}]");
            }
            using var renderer = new SceneRenderer(gpu, text);
            if (audio != null) (sound ??= new Media.Sound()).Follow(audio, time); else sound?.Pretend(time);
            if (peak) { Array.Fill(sound!.Recent, Vector4.One); Array.Fill(sound.Calm, Vector4.One); }
            renderer.Render(new FrameInput(show, time, art, audio, (float)(time / track.Duration), quality, Photo: photo, Sound: sound), target.Target, width, height, options);
            var frame = gpu.Read(target);
            if (!options.Background) OverPattern(frame, width);
            Shrink(frame, width, shrink, pixels, sheetWidth, n % columns * (w + Gap), n / columns * (h + Gap), w, h);
            names.Add($"{n % columns + 1},{n / columns + 1} {show.StyleName}");
        }
        foreach (var (image, _) in loaded.Values) image.Dispose();
        Png.Write(output, pixels, sheetWidth, sheetHeight);
        Console.WriteLine($"{output}: {string.Join(" | ", names.Distinct())}");
    }

    /// <summary>Una composizione come la farebbe un ascolto vero. Con uno sfondo preciso si ripete la scelta finché non esce quello.</summary>
    static Take Staged(Gallery gallery, Track track, CatalogNote facts, Variant variant, Features features, int wanted)
    {
        Direction.Learn(gallery, track, facts);
        var (take, sign) = Direction.Compose(track, facts, true, variant, features, gallery);
        // Per vedere uno sfondo che al brano non si addice si finge di non sapere nulla: allora può uscire qualunque cosa.
        var traits = wanted < 0 ? Traits.Of(features, facts.Genres, facts.Year, take.Energy) : Traits.Of(default, [], 0, .5f);
        for (int attempt = 0; ; attempt++)
        {
            var made = Scenario.Choose(take, StyleLibrary.Find(take.Style)!, variant, features, traits, null, take.Roots[Params.Backdrop], sign, [], "", false, variant.Mode == GenerationMode.Hybrid);
            if (wanted < 0 || made.Place!.Values.GetValueOrDefault("backdrop") == wanted) return made;
            if (attempt == 2000) throw new InvalidOperationException($"Per questo brano «{Params.Backdrops[wanted]}» non esce mai");
        }
    }

    /// <summary>Livello di atmosfera scritto come "nome,intensità,densità,direzione,dimensione,davanti"; ciò che manca resta com'è di solito.</summary>
    static Effect Layer(string text)
    {
        var parts = text.Split(',');
        var layer = Effects.New(parts[0]);
        float At(int i, float usual) => parts.Length > i && parts[i].Length > 0 ? float.Parse(parts[i], CultureInfo.InvariantCulture) : usual;
        (layer.Amount, layer.Density, layer.Angle, layer.Size, layer.Front) = (At(1, layer.Amount), At(2, layer.Density), At(3, 0), At(4, 1), At(5, 0) > 0);
        return layer;
    }

    /// <summary>Figura originale con forti contrasti, al posto di una copertina vera.</summary>
    public static byte[] Picture(int size)
    {
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size, ring = MathF.Sin(MathF.Sqrt((u - .62f) * (u - .62f) + (v - .4f) * (v - .4f)) * 46) > .2f ? 1 : .55f;
                int i = (y * size + x) * 4;
                pixels[i] = (byte)(255 * (.25f + .6f * v) * ring); pixels[i + 1] = (byte)(255 * (.85f - .7f * v) * ring); pixels[i + 2] = (byte)(255 * (1 - .4f * u) * ring); pixels[i + 3] = 255;
            }
        return pixels;
    }

    /// <summary>
    /// Contrasto tra testo e fondo secondo la formula WCAG, nel punto peggiore, per ogni palette di ogni stile con ogni fondo che lo stile può usare.
    /// Il testo deve arrivare a 4,5:1; l'accento, usato solo per parole grandi, a 3:1 come prevede la norma per il testo grande.
    /// </summary>
    /// <param name="part">1 gli stili, 2 modelli e fondi nuovi, 3 gli stili con i colori della copertina, 0 tutto: le parti si possono provare insieme.</param>
    /// <param name="slice">Solo uno stile, o un fondo, ogni <paramref name="of"/>: divide il lavoro tra più processi.</param>
    public static unsafe int Contrast(int part, int slice = 1, int of = 1)
    {
        var styles = StyleLibrary.All.Where((_, i) => i % of == slice - 1).ToArray();
        var checks = new Checks();
        using var gpu = new Gpu();
        using var text = new TextEngine();
        using var renderer = new SceneRenderer(gpu, text);
        const int W = 480, H = 270;
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        using var picture = gpu.CreateImage(Picture(512), 512, 512);
        // Una sola riga all'inizio: poi si vede solo il fondo.
        var lyrics = new LyricSheet { Lines = [.. Lrc.Parse("[00:00.10]a").Lines] };
        // Overlay e OBS trasparente: ogni tavolozza deve dare lettere chiare, perché sotto c'è quasi sempre un'immagine scura.
        float darkest = 1; string from = "";
        foreach (var style in StyleLibrary.All)
            foreach (var palette in style.Palettes)
            {
                var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 5 };
                Params.Paint(variant.Look, Array.ConvertAll(palette, c => Convert.ToInt32(c, 16)));
                float luma = Look.Luma(new Show(new Track("contrasto", "", "", 200), lyrics, variant).Base.Ink(true).Text);
                if (luma < darkest) (darkest, from) = (luma, style.Name);
            }
        checks.That(darkest > .6f, $"Senza fondo il testo resta chiaro con tutte le tavolozze: minimo {darkest:0.00} ({from})");
        foreach (var style in part >= 2 ? [] : styles)
        {
            float main = 99, accent = 99;
            string where = "";
            var grounds = style.Vary.TryGetValue("backdrop", out var allowed) ? allowed.Distinct().ToArray() : [style.Look.Values.GetValueOrDefault("backdrop")];
            foreach (float ground in grounds.Append(Params.BackImage))
                for (int p = 0; p < style.Palettes.Length; p++)
                {
                    var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 5 };
                    Params.Paint(variant.Look, Array.ConvertAll(style.Palettes[p], c => Convert.ToInt32(c, 16)));
                    variant.Look.Set(P.Backdrop, ground);
                    variant.Look.Set(P.Motes, 0); variant.Look.Set(P.Prop, 0); variant.Look.Set(P.Grain, 0);
                    // Il caso più luminoso che la generazione può produrre: scarto massimo e scena del ritornello.
                    // L'andamento, che qui abbasserebbe la luce delle strofe, resta spento.
                    variant.Look.Set(P.BackLight, (style.Look.Values.TryGetValue("backLight", out float own) ? own : 1) * 1.1f * 1.2f); variant.Look.Set(P.Arc, 0);
                    var show = new Show(new Track("contrasto", "", "", 200), lyrics, variant);
                    foreach (double time in new[] { 20.0, 61, 97, 133 })
                    {
                        renderer.Render(new FrameInput(show, time, picture, null, 0, Full), target.Target, W, H, new RenderOptions(true, false, false));
                        var pixels = gpu.Read(target);
                        var light = new float[W * H];
                        for (int i = 0; i < light.Length; i++) light[i] = Luminance(new Vector3(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]) / 255f);
                        Array.Sort(light);
                        float dark = light[(int)(light.Length * .005)], bright = light[(int)(light.Length * .995)];
                        float t = Math.Min(Ratio(show.Base.Color(P.Text), dark), Ratio(show.Base.Color(P.Text), bright)), a = Math.Min(Ratio(show.Base.Color(P.Accent), dark), Ratio(show.Base.Color(P.Accent), bright));
                        if (Math.Min(t, a) < Math.Min(main, accent)) where = $"palette {p + 1}, fondo {Params.Backdrops[(int)ground]}";
                        (main, accent) = (Math.Min(main, t), Math.Min(accent, a));
                    }
                }
            checks.That(main >= 4.5 && accent >= 3, $"{style.Name}: testo {main:0.0}:1, accento {accent:0.0}:1 nel caso peggiore ({where})");
        }

        if (part == 1) return checks.Result();
        if (part != 2)
        {
            // Ogni stile con i colori di copertine difficili, e quella copertina davvero dietro al testo dove lo stile la usa.
            (string Name, PixelImage Image)[] hard = [("bianca", Flat(255, 255, 255)), ("gialla", Flat(255, 230, 0)), ("rossa", Flat(230, 0, 20)), ("blu", Flat(10, 20, 250)), ("verde", Flat(20, 200, 60)), ("viola", Flat(150, 20, 200)), ("a righe", new(Picture(512), 512, 512))];
            foreach (var style in styles)
            {
                float main = 99, accent = 99; string where = "";
                foreach (var (name, image) in hard)
                {
                    using var art = gpu.CreateImage(image.Bgra, image.Width, image.Height);
                    foreach (var palette in style.Palettes)
                    {
                        // I colori dello stile stanno sotto a quelli della copertina: è la sua tavolozza a decidere quanto è chiaro ogni ruolo.
                        var painted = CoverColors.From(image).Paint([.. palette.Select(c => Convert.ToInt32(c, 16))]);
                        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 5 };
                        Params.Paint(variant.Look, painted);
                        variant.Look.Set(P.BackLight, (style.Look.Values.TryGetValue("backLight", out float own) ? own : 1) * 1.1f * 1.2f);
                        Worst(variant, art, null, "copertina " + name, ref main, ref accent, ref where);
                    }
                }
                checks.That(main >= 4.5 && accent >= 3, $"{style.Name} con i colori della copertina: testo {main:0.0}:1, accento {accent:0.0}:1 nel caso peggiore ({where})");
            }
        }
        if (part == 3) return checks.Result();
        // Modelli con la foto e fondi nuovi. Le copertine sono scelte per mettere in difficoltà: bianca, gialla, rossa, blu e a righe.
        (string Name, PixelImage Image)[] covers = [("bianca", Flat(255, 255, 255)), ("gialla", Flat(255, 230, 0)), ("rossa", Flat(230, 0, 20)), ("blu", Flat(10, 20, 250)), ("a righe", new(Picture(512), 512, 512))];
        foreach (int template in new[] { Templates.Photo, Templates.List })
        {
            float main = 99, accent = 99; string where = "";
            foreach (var (name, image) in covers)
            {
                using var art = gpu.CreateImage(image.Bgra, image.Width, image.Height);
                var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 5 };
                Templates.Put(variant.Look, template);
                Worst(variant, art, CoverColors.From(image), "copertina " + name, ref main, ref accent, ref where);
            }
            checks.That(main >= 4.5 && accent >= 3, $"{Templates.Names[template]} con i colori della copertina: testo {main:0.0}:1, accento {accent:0.0}:1 nel caso peggiore ({where})");
        }
        for (int ground = Params.BackFluid; ground < Params.Backdrops.Length; ground++)
        {
            if (ground % of != slice - 1) continue;
            float main = 99, accent = 99; string where = "";
            foreach (var style in new[] { "Cinematic", "Ambient", "Neon", "Cyberpunk", "Dreamcore", "Mare aperto", "Brace", "Pioggia sul vetro" })
                foreach (var air in (string[])["", .. Effects.All.Where(e => e.Pass != EffectPass.Motes).Select(e => e.Key)])
                {
                    var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = 5 };
                    variant.Look.Set(P.Backdrop, ground); variant.Look.Set(P.BackLight, 1.2f); if (air != "") { var layer = Effects.New(air); (layer.Amount, layer.Density) = (1.5f, 1); variant.Look.Effects = [layer]; }
                    Worst(variant, picture, null, $"{style}{(air == "" ? "" : " con " + Effects.Find(air)!.Name)}", ref main, ref accent, ref where);
                }
            checks.That(main >= 4.5 && accent >= 3, $"Fondo {Params.Backdrops[ground]}: testo {main:0.0}:1, accento {accent:0.0}:1 nel caso peggiore ({where})");
        }
        return checks.Result();

        static PixelImage Flat(byte r, byte g, byte b) { var pixels = new byte[64 * 64 * 4]; for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, 255); return new(pixels, 64, 64); }

        void Worst(Variant variant, Texture art, CoverColors? cover, string name, ref float main, ref float accent, ref string where)
        {
            variant.Look.Set(P.Motes, 0); variant.Look.Set(P.Prop, 0); variant.Look.Set(P.Grain, 0);
            var show = new Show(new Track("contrasto", "", "", 200), lyrics, variant, features: Features.Of(lyrics, null) with { Cover = cover });
            foreach (double time in new[] { 20.0, 97 })
            {
                renderer.Render(new FrameInput(show, time, art, null, 0, Full), target.Target, W, H, new RenderOptions(true, false, false));
                var pixels = gpu.Read(target);
                var light = new float[W * H];
                for (int i = 0; i < light.Length; i++) light[i] = Luminance(new Vector3(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]) / 255f);
                Array.Sort(light);
                float dark = light[(int)(light.Length * .005)], bright = light[(int)(light.Length * .995)];
                float t = Math.Min(Ratio(show.Base.Color(P.Text), dark), Ratio(show.Base.Color(P.Text), bright)), a = Math.Min(Ratio(show.Base.Color(P.Accent), dark), Ratio(show.Base.Color(P.Accent), bright));
                if (Math.Min(t / 4.5f, a / 3) < Math.Min(main / 4.5f, accent / 3)) where = name;
                (main, accent) = (Math.Min(main, t), Math.Min(accent, a));
            }
        }
    }

    /// <summary>La barra audio dietro alle parole, mentre si canta: ogni forma, su ogni tavolozza di ogni stile, con il suono al massimo e tutte le sue regolazioni in alto.</summary>
    public static unsafe int Behind(int slice = 1, int of = 1)
    {
        var checks = new Checks();
        using var gpu = new Gpu();
        using var text = new TextEngine();
        using var renderer = new SceneRenderer(gpu, text);
        const int W = 320, H = 180;
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var lyrics = new LyricSheet { Lines = [.. Lrc.Parse("[00:20.00]una riga che dura\n[00:26.00]e un'altra subito dopo\n[00:32.00]fine").Lines] };
        var loud = new Media.Sound(); Array.Fill(loud.Recent, new Vector4(.95f)); Array.Fill(loud.Calm, new Vector4(.95f));
        string[] names = Params.Of(P.Wave).Options!;
        foreach (var style in StyleLibrary.All.Where((_, i) => i % of == slice - 1))
        {
            float main = 99, accent = 99; string where = "";
            for (int p = 0; p < style.Palettes.Length; p++)
                for (int kind = 1; kind < names.Length; kind++)
                foreach (var (place, y) in new[] { (1, 0f), (0, 0), (0, -.35f) })            // nello sfondo, accesa sotto al testo, trascinata sul testo
                {
                    var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 5 };
                    Params.Paint(variant.Look, Array.ConvertAll(style.Palettes[p], c => Convert.ToInt32(c, 16)));
                    foreach (var (id, value) in new[] { (P.Motes, 0), (P.Prop, 0), (P.Grain, 0), (P.WaveWhen, 1), (P.WavePlace, place), (P.WaveY, y), (P.Wave, kind), (P.WaveForce, 2), (P.WaveLight, 1.5f), (P.WaveSize, 1.6f) }) variant.Look.Set(id, value);
                    variant.Hidden.Add("Testo");
                    var show = new Show(new Track("contrasto", "", "", 60), lyrics, variant);
                    renderer.Render(new FrameInput(show, 24, null, null, 0, Full, Sound: loud), target.Target, W, H, new RenderOptions(true, false, false));
                    var pixels = gpu.Read(target);
                    // In primo piano conta dove possono stare le parole: la striscia della barra è solo sua.
                    var stage = Stage.Of(show.Base, W, H); float edge = place == 1 ? 0 : H * .055f, side = place == 1 ? W : W * stage.Share / 2 - edge;
                    int top = (int)edge, bottom = place == 1 ? H : (int)(stage.Floor - edge), first = Math.Max(0, (int)(stage.Text.X - side)), last = Math.Min(W, (int)(stage.Text.X + side));
                    var light = new float[(bottom - top) * (last - first)]; int n = 0;
                    for (int row = top; row < bottom; row++) for (int x = first; x < last; x++) { int i = (row * W + x) * 4; light[n++] = Luminance(new Vector3(pixels[i + 2], pixels[i + 1], pixels[i]) / 255f); }
                    Array.Sort(light);
                    float dark = light[(int)(light.Length * .005)], bright = light[(int)(light.Length * .995)];
                    float t = Math.Min(Ratio(show.Base.Color(P.Text), dark), Ratio(show.Base.Color(P.Text), bright)), a = Math.Min(Ratio(show.Base.Color(P.Accent), dark), Ratio(show.Base.Color(P.Accent), bright));
                    if (Math.Min(t / 4.5f, a / 3) < Math.Min(main / 4.5f, accent / 3)) where = $"tavolozza {p + 1}, {names[kind]}, {(place == 1 ? "nello sfondo" : y == 0 ? "sotto al testo" : "sul testo")}";
                    (main, accent) = (Math.Min(main, t), Math.Min(accent, a));
                }
            checks.That(main >= 4.5 && accent >= 3, $"{style.Name} con la barra dietro o insieme: testo {main:0.0}:1, accento {accent:0.0}:1 nel caso peggiore ({where})");
        }
        return checks.Result();
    }

    public static float Ratio(Vector3 color, float ground) { float own = Luminance(color); return (Math.Max(own, ground) + .05f) / (Math.Min(own, ground) + .05f); }
    public static float Luminance(Vector3 c) => .2126f * Linear(c.X) + .7152f * Linear(c.Y) + .0722f * Linear(c.Z);
    static float Linear(float c) => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);

    /// <summary>Sfondo chiaro e scuro alternato, per giudicare la trasparenza e la leggibilità sopra un gioco.</summary>
    static void OverPattern(byte[] pixels, int width)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int x = i / 4 % width, y = i / 4 / width;
            var (b, g, r) = ((x / 160 + y / 160) % 3) switch { 0 => (150, 190, 120), 1 => (70, 60, 58), _ => (205, 214, 220) };
            int rest = 255 - pixels[i + 3];
            pixels[i] = (byte)Math.Min(255, pixels[i] + b * rest / 255);
            pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + g * rest / 255);
            pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + r * rest / 255);
            pixels[i + 3] = 255;
        }
    }

    static void Shrink(byte[] source, int width, int factor, byte[] target, int targetWidth, int left, int top, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 3; c++)
                {
                    int sum = 0;
                    for (int j = 0; j < factor; j++) for (int i = 0; i < factor; i++) sum += source[((y * factor + j) * width + x * factor + i) * 4 + c];
                    target[((top + y) * targetWidth + left + x) * 4 + c] = (byte)(sum / (factor * factor));
                }
    }
}
