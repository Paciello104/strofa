using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>
/// Che cosa tocca davvero ogni regolazione. La stessa scena si disegna tre volte: soltanto il testo, soltanto lo sfondo, soltanto la copertina.
/// Una regolazione del testo che muove lo sfondo, o una che non muove niente, è un difetto.
/// </summary>
static unsafe class Reach
{
    const int W = 480, H = 270;
    [Flags] public enum Part { None, Text = 1, Ground = 2, Cover = 4 }

    static readonly (string Name, Part Part, string[] Hidden, RenderOptions Options)[] Views =
    [
        ("testo", Part.Text, [], new(false, false, false)),
        ("sfondo", Part.Ground, ["Testo"], new(true, false, false)),
        ("copertina", Part.Cover, ["Testo"], new(false, false, true)),
    ];

    /// <summary>Che cosa deve esserci nella scena perché una regolazione abbia qualcosa da cambiare.</summary>
    static (P, float)[] Needs(Param p) => p.Id switch
    {
        P.Fade => [(P.Gradient, .8f)],
        P.BackBlur or P.PhotoMove => [(P.Backdrop, Params.BackCover)], P.PhotoForce or P.PhotoLight => [(P.Backdrop, Params.BackCover), (P.PhotoMove, 1)],
        P.Context => [(P.Layout, 6)], P.PropSpin => [(P.Prop, 2)], P.PropGap => [(P.PropBeside, 1)], P.PropTilt or P.PropShine => [(P.Prop, 1)],
        P.PropEnter or P.PropLeave => [(P.PropWhen, 1)],
        P.OverWave => [(P.WaveWhen, 1)], _ when p.Group == Params.Waves && p.Id != P.WaveWhen => [(P.WaveWhen, 1)],
        P.OverX or P.OverY => [(P.OverSize, .5f)], P.TiltX or P.TiltY => [],
        _ => [],
    };

    static LyricSheet Words()
    {
        double at = 9; var lines = new List<LyricLine>();
        foreach (var text in new[] { "resta ancora un minuto", "conto i passi tra le luci", "e non torno indietro", "sotto un cielo di vetro", "ho una mappa disegnata male" })
        {
            var parts = text.Split(' '); var words = new List<LyricWord>();
            for (int i = 0; i < parts.Length; i++) words.Add(new(parts[i], at + i * .5, at + (i + 1) * .5, i + 1 < parts.Length));
            lines.Add(new(text, at, at + parts.Length * .5 + .4, [.. words]));
            at += lines.Count == 3 ? 14 : 3.4;
        }
        return new() { Lines = [.. lines] };
    }

    public static readonly PixelImage Art = Hues.Paint((x, y) => x + y < .9f ? 0x1E4FD0 : y > .7f ? 0xE8A020 : 0x2E9A48);

    sealed class Stand : IDisposable
    {
        public readonly Gpu Gpu = new();
        public readonly TextEngine Text = new();
        public readonly Texture Target, Cover;
        public readonly LyricSheet Lyrics = Words();
        public readonly Track Track;
        readonly Envelope? _audio;
        public Stand(string? audio)
        {
            Target = Gpu.CreateTexture(W, H, Format.Bgra8);
            Cover = Gpu.CreateImage(Art.Bgra, Art.Width, Art.Height);
            Track = new Track("tocco", "Prova", "Strofa", Lyrics.Lines[^1].End + 12);
            _audio = audio == null ? null : Envelope.Analyze(audio);
        }
        public Show Make(Variant variant, Features? features = null) => new(Track, Lyrics, variant, null, null, features ?? Features.Of(Lyrics, null));

        /// <summary>Istanti scelti perché si vedano passaggio tra due frasi, ingresso, canto, uscita, cartello e pausa.</summary>
        public static readonly double[] Times = [.5, 1.4, 8.92, 9.12, 9.7, 10.4, 11.05, 11.6, 13.0, 22.0, 27.5, 34.2];
        public byte[][] Draw(Show show, in RenderOptions options, double[]? times = null)
        {
            times ??= Times;
            using var renderer = new SceneRenderer(Gpu, Text);
            var images = new byte[times.Length][];
            for (int i = 0; i < times.Length; i++)
            {
                var sound = new Media.Sound(); if (_audio != null) sound.Follow(_audio, times[i]);
                renderer.Render(new FrameInput(show, times[i], Cover, _audio, (float)(times[i] / Track.Duration), new(60, 1, true, 4, Flashes: true), 0, null, sound), Target.Target, W, H, options);
                images[i] = Gpu.Read(Target);
            }
            return images;
        }
        public void Dispose() { Cover.Dispose(); Target.Dispose(); Text.Dispose(); Gpu.Dispose(); }
    }

    /// <summary>Di quanto cambia un'immagine: la quota di punti che si spostano di oltre 6 su 255, nell'istante in cui cambia di più.</summary>
    static float Moved(byte[][] a, byte[][] b)
    {
        float most = 0;
        for (int k = 0; k < a.Length; k++)
        {
            int count = 0;
            for (int i = 0; i < a[k].Length; i += 4) if (Math.Max(Math.Max(Math.Abs(a[k][i] - b[k][i]), Math.Abs(a[k][i + 1] - b[k][i + 1])), Math.Max(Math.Abs(a[k][i + 2] - b[k][i + 2]), Math.Abs(a[k][i + 3] - b[k][i + 3]))) > 5) count++;
            most = Math.Max(most, count * 4f / a[k].Length);
        }
        return most;
    }

    static float Other(Param p, float now) => p.Kind switch
    {
        ParamKind.Color => (int)now == 0x30E060 ? 0xE03060 : 0x30E060,
        ParamKind.Choice => (int)MathF.Round(now) >= (int)p.Max ? (int)p.Min : (int)MathF.Round(now) + 1,
        _ => now > (p.Min + p.Max) / 2 ? float.Lerp(p.Min, p.Max, .12f) : float.Lerp(p.Min, p.Max, .9f),
    };

    static Variant Scene(Param p)
    {
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 21 };
        foreach (var (id, value) in new[] { (P.Prop, (float)Params.Sleeve), (P.PropX, .25f), (P.PosX, .7f), (P.Width, .5f), (P.PropText, 2), (P.PropBar, 1), (P.Motes, 1), (P.MotesAmount, .7f), (P.Glow, 1), (P.WaveWhen, 2) }) variant.Look.Set(id, value);
        foreach (var (id, value) in Needs(p)) variant.Look.Set(id, value);
        return variant;
    }

    public static Part Of(Param p, Dictionary<string, float>? shares = null, string? audio = null)
    {
        using var stand = new Stand(audio);
        return Of(stand, p, shares);
    }

    static Part Of(Stand stand, Param p, Dictionary<string, float>? shares)
    {
        var found = Part.None;
        foreach (var (name, part, hidden, options) in p.Group == Params.Overlay ? [("overlay", Part.Text, Array.Empty<string>(), new RenderOptions(false, true, true))] : Views)
        {
            var before = Scene(p); before.Hidden.AddRange(hidden);
            var show = stand.Make(before);
            var after = Scene(p); after.Hidden.AddRange(hidden);
            after.Look.Set(p.Id, Other(p, show.Base[p.Id]));
            float moved = Moved(stand.Draw(show, options), stand.Draw(stand.Make(after), options));
            if (shares != null) shares[name] = moved;
            if (moved > .0015f) found |= part;
        }
        return found;
    }

    /// <summary>Tutta la tabella, e i controlli: i colori delle scritte cambiano solo le scritte, quelli della scena solo la scena.</summary>
    public static int Table(string? audio)
    {
        var checks = new Checks();
        using var stand = new Stand(audio);
        var table = new Dictionary<P, Dictionary<string, float>>();
        foreach (var p in Params.All)
        {
            var shares = table[p.Id] = [];
            var found = Of(stand, p, shares);
            Console.WriteLine($"{Params.Title(p.Group),-24} {p.Label,-32} {string.Join("  ", shares.Select(s => $"{s.Key} {s.Value * 100,6:0.00}%"))}   {found}");
        }
        float At(P id, string view) => table[id].GetValueOrDefault(view);
        string Say(IEnumerable<P> ids, string view) => string.Join(", ", ids.Select(id => $"{Params.Of(id).Label.ToLowerInvariant()} {At(id, view) * 100:0.00}%"));
        checks.That(Params.Words.All(id => At(id, "sfondo") == 0), "I colori delle scritte non toccano lo sfondo: " + Say(Params.Words, "sfondo"));
        checks.That(new[] { P.Accent, P.Fade }.All(id => At(id, "copertina") == 0), "Accento e sfumatura non toccano la copertina");
        checks.That(Params.Words.Append(P.Gradient).All(id => At(id, "testo") > .01f), "E le scritte cambiano: " + Say(Params.Words, "testo"));
        checks.That(Params.Ground.All(id => At(id, "testo") == 0 && At(id, "sfondo") > .002f), "I colori della scena non toccano le scritte: " + Say(Params.Ground, "sfondo"));
        P[] words = [.. new[] { Params.Type, Params.Layout, Params.Motion, Params.Element }.SelectMany(Params.In).Select(p => p.Id).Except([P.Arc, P.Camera, P.Beat]), P.Glow, P.Depth, P.Reflection, P.Shadow];
        checks.That(words.Where(id => At(id, "sfondo") > 0) is var astray && !astray.Any(), "Carattere, composizione e movimento delle parole lasciano fermo lo sfondo" + (astray.Any() ? ": " + Say(astray, "sfondo") : ""));
        P[] scene = [.. new[] { Params.Backdrop, Params.Motes }.SelectMany(Params.In).Select(p => p.Id), P.Vignette, P.Flare];
        checks.That(scene.Where(id => At(id, "testo") > 0) is var strayed && !strayed.Any(), "Sfondo, particelle, bordi scuri e lente lasciano ferme le scritte" + (strayed.Any() ? ": " + Say(strayed, "testo") : ""));
        return checks.Result();
    }

    // ------------------------------------------------------------ comandi senza effetto

    /// <summary>I valori con cui si prova una regolazione: i due estremi, o tutte le scelte vicine.</summary>
    static IEnumerable<float> Others(Param p, float now)
    {
        if (p.Kind == ParamKind.Slider) { yield return float.Lerp(p.Min, p.Max, .97f); yield return float.Lerp(p.Min, p.Max, .03f); }
        else if (p.Kind == ParamKind.Choice) { for (int k = (int)p.Min; k <= Math.Min(p.Max, 4); k++) if (k != (int)now) yield return k; }
        else yield return Other(p, now);
    }

    /// <summary>
    /// Per ogni sfondo, copertina, composizione e livello prova tutte le regolazioni. Quelle che non cambiano neanche un punto devono essere le stesse
    /// che il pannello nasconde o spiega: né un comando muto, né un avviso sbagliato.
    /// </summary>
    public static int Dead(string? audio, int part)
    {
        var checks = new Checks();
        using var stand = new Stand(audio);
        RenderOptions all = new(true, false, true), words = new(false, false, false), ground = new(true, false, false), cover = new(false, false, true);
        int tried = 0;
        void Row(string where, IEnumerable<P> ids, Func<Variant> make, Action<Variant, P, float> put, int level, RenderOptions options, double[]? times = null)
        {
            var (dumb, wrong) = (new List<string>(), new List<string>());
            var show = stand.Make(make());
            var before = stand.Draw(show, options, times);
            var look = level == 0 ? show.Base : level == 1 ? show.SceneLook(0) : show.LineLook(0);
            SceneKind[] kinds = [.. Enumerable.Range(0, show.Lyrics.Lines.Length).Select(i => show.KindOf(i)).Distinct()];
            foreach (var id in ids)
            {
                tried++;
                var param = Params.Of(id);
                float moved = 0;
                foreach (float value in Others(param, look[id]))
                {
                    var after = make();
                    put(after, id, value);
                    moved = Math.Max(moved, Moved(before, stand.Draw(stand.Make(after), options, times)));
                    if (moved > .0004f) break;
                }
                string? idle = level == 3 ? id == P.Entrance ? Inert.Why(id, look, kinds, true) : null : Inert.Why(id, look, kinds, true, level > 0, level == 2);
                if (moved <= .0004f && idle == null) dumb.Add($"{param.Label} [{id}] {moved * 100:0.000}%");
                if (moved > .0004f && idle != null) wrong.Add($"{param.Label} [{id}] {moved * 100:0.000}% «{idle}»");
            }
            checks.That(dumb.Count + wrong.Count == 0, where + (dumb.Count + wrong.Count == 0 ? ": ogni comando agisce, o il pannello dice perché no" : (dumb.Count > 0 ? ": MUTI " + string.Join(", ", dumb) : "") + (wrong.Count > 0 ? ": AGISCONO LO STESSO " + string.Join(", ", wrong) : "")));
        }
        Variant Plain(params (P, float)[] with) { var v = Scene(Params.Of(P.Base)); foreach (var (id, value) in with) v.Look.Set(id, value); return v; }
        void Song(Variant v, P id, float value) => v.Look.Set(id, value);
        P[] Of(string group, params P[] not) => [.. Params.In(group).Select(p => p.Id).Except(not)];

        if (part is 0 or 6)
        {
            // L'overlay ha fondi, colori e composizioni suoi. «Quando metti in pausa» si vede solo in pausa: lo prova la finestra vera.
            var options = new RenderOptions(false, true, true);
            foreach (var (name, with) in new (string, (P, float)[])[]
            {
                ("overlay com'è di solito", []), ("velo", [(P.OverPlate, 1)]), ("pannello", [(P.OverPlate, 2)]), ("fascia", [(P.OverPlate, 3)]),
                ("pannello chiaro", [(P.OverPlate, 2), (P.OverPlateTint, 2), (P.OverPlateAlpha, .9f)]), ("pannello scelto", [(P.OverPlate, 2), (P.OverPlateTint, 3)]), ("velo chiaro e pieno", [(P.OverPlate, 1), (P.OverPlateTint, 2), (P.OverPlateAlpha, .9f)]),
                ("bianco senza ombra", [(P.OverColor, 1), (P.OverShadow, 0)]), ("nero", [(P.OverColor, 2)]), ("colori propri", [(P.OverColor, 3)]), ("colori propri su pannello chiaro", [(P.OverColor, 3), (P.OverPlate, 2), (P.OverPlateTint, 2), (P.OverPlateAlpha, .9f)]),
                ("una riga", [(P.OverLayout, 1)]), ("una riga su fascia", [(P.OverLayout, 1), (P.OverPlate, 3)]), ("più frasi", [(P.OverLayout, 2)]), ("più frasi su pannello", [(P.OverLayout, 2), (P.OverPlate, 2)]),
                ("elenco", [(P.Layout, 7)]), ("brano senza bagliore", [(P.Glow, 0)]), ("con la barra", [(P.WaveWhen, 1)]), ("contorno", [(P.OverEdge, .6f)]),
            })
                Row(name, Of(Params.Overlay, P.OverRest), () => Plain([(P.OverSize, .6f), .. with]), Song, 0, options);
        }
        if (part is 0 or 1)
        {
            for (int k = 0; k < Params.Backdrops.Length; k++)
                Row("Sfondo " + Params.Backdrops[k], Params.Ground.Concat(Of(Params.Backdrop, P.Backdrop)), () => Plain((P.Backdrop, k), (P.Motes, 0), (P.Prop, 0), (P.PhotoMove, 1)), Song, 0, ground);
            Row("Foto ferma", Of(Params.Backdrop, P.Backdrop), () => Plain((P.Backdrop, Params.BackCover), (P.Motes, 0), (P.PhotoMove, 0)), Song, 0, ground);
            for (int k = 1; k < 6; k++) Row("Foto: " + Params.Of(P.PhotoMove).Options![k], Of(Params.Backdrop, P.Backdrop), () => Plain((P.Backdrop, Params.BackCover), (P.Motes, 0), (P.PhotoMove, k)), Song, 0, ground);
        }
        if (part is 0 or 2)
        {
            for (int k = 0; k < Params.Props.Length; k++)
                Row("Copertina: " + Params.Props[k], Of(Params.Prop, P.Prop, P.PropGap, P.PropEnter, P.PropLeave), () => Plain((P.Prop, k), (P.PropGlow, .5f)), Song, 0, cover);
            double[] every = [.. Enumerable.Range(0, 60).Select(i => i * .2)];
            foreach (int when in new[] { 0, 1, 2 }) Row("Copertina che si vede: " + Params.Of(P.PropWhen).Options![when], [P.PropEnter, P.PropLeave], () => Plain((P.PropWhen, when)), Song, 0, cover, every);
            Row("Copertina accanto al testo", [P.PropGap, P.PropX, P.PropSize], () => Plain((P.PropBeside, 1)), Song, 0, words);
            Row("Copertina libera", [P.PropGap], () => Plain((P.PropBeside, 0)), Song, 0, words);
            for (int k = 0; k < 10; k++) Row("Particelle: " + Params.Of(P.Motes).Options![k], Of(Params.Motes, P.Motes), () => Plain((P.Backdrop, 2), (P.Motes, k)), Song, 0, ground);
            Row("Effetti sull'immagine", Of(Params.Effects).Concat([P.Arc, P.Vignette, P.Flare, P.Camera, P.Beat]), () => Plain(), Song, 0, all);
        }
        if (part is 0 or 5)
        {
            var bar = Of(Params.Waves, P.Wave).Concat([P.LightA, P.LightB, P.Spark]).ToArray();
            foreach (int place in new[] { 0, 1 })
                for (int k = 1; k <= (int)Params.Of(P.Wave).Max; k++)
                    Row($"Barra audio, {Params.Of(P.WavePlace).Options![place].ToLowerInvariant()}: {Params.Of(P.Wave).Options![k]}", bar, () => Plain((P.Wave, k), (P.WaveWhen, 1), (P.WavePlace, place), (P.Backdrop, 2), (P.Motes, 0)), Song, 0, ground);
            Row("Barra audio spenta", bar.Except([P.LightA, P.LightB, P.Spark]), () => Plain((P.Backdrop, 2), (P.Motes, 0)), Song, 0, ground);
            Row("Barra audio: forma", [P.Wave], () => Plain((P.WaveWhen, 1)), Song, 0, ground);
            Row("Barra audio in un elenco", bar, () => Plain((P.WaveWhen, 1), (P.Layout, 7), (P.Backdrop, 2), (P.Motes, 0)), Song, 0, ground);
        }
        P[] type = [P.Text, P.Accent, P.Fade, P.Gradient, .. Of(Params.Type), .. Of(Params.Layout, P.Layout), .. Of(Params.Motion, P.Arc), P.Glow, P.Shadow, P.Depth, P.Reflection, .. Of(Params.Element)];
        // Il cartello con il titolo, all'inizio, segue le stesse regole di una frase qualunque: qui si guardano solo le frasi.
        double[] sung = Stand.Times[2..];
        if (part is 0 or 3)
            for (int k = 1; k < Params.Of(P.Layout).Options!.Length; k++)
                Row("Testo, composizione " + Params.Of(P.Layout).Options![k], type, () => Plain((P.Layout, k), (P.Motes, 0), (P.Steady, 0), (P.Gradient, .5f)), Song, 0, words, sung);
        void At(IDictionary<int, Patch> where, int count, P id, float value) { for (int i = 0; i < count; i++) { if (!where.TryGetValue(i, out var patch)) where[i] = patch = new(); patch.Set(id, value); } }
        if (part is 0 or 4)
            for (int k = 1; k < Params.Of(P.Layout).Options!.Length; k++)
            {
                Variant Laid() => Plain((P.Layout, k), (P.Steady, 0), (P.Gradient, .5f));
                string name = Params.Of(P.Layout).Options![k];
                Row("Scena, composizione " + name, type.Except(Of(Params.Element)), Laid, (v, id, value) => At(v.Scenes, 6, id, value), 1, words, sung);
                Row("Frase, composizione " + name, type.Except([P.Camera, P.Beat, P.Shadow]), Laid, (v, id, value) => At(v.Lines, 5, id, value), 2, words, sung);
                Row("Parola, composizione " + name, new[] { P.Text, P.Entrance, P.Glow }.Concat(Of(Params.Element)), Laid,
                    (v, id, value) => { for (int i = 0; i < 5; i++) for (int w = 0; w < 3; w++) { if (!v.Words.TryGetValue($"{i}:{w}", out var patch)) v.Words[$"{i}:{w}"] = patch = new(); patch.Set(id, value); } }, 3, words, sung);
            }
        Console.WriteLine($"{tried} prove di una regolazione");
        return checks.Result();
    }

    // ------------------------------------------------------------ prima e dopo una modifica al motore

    /// <summary>
    /// Disegna tutti gli stili, e le versioni dei profili di una cartella, e tiene le immagini. Rifacendolo con un altro motore si vede che cosa è cambiato.
    /// I testi non si aprono: le frasi sono quelle sintetiche di questa prova.
    /// </summary>
    public static int Imprint(string folder, string profiles)
    {
        Directory.CreateDirectory(folder);
        using var stand = new Stand(null);
        var cover = CoverColors.From(Art);
        var features = Features.Of(stand.Lyrics, null) with { Cover = cover };
        double[] times = [1.4, 9.7, 10.9, 17.5, 27.5];
        int made = 0; var differ = new List<string>();
        void One(string name, Variant variant, Patch? global, Features known)
        {
            var show = new Show(stand.Track, stand.Lyrics, variant, global, null, known);
            using var renderer = new SceneRenderer(stand.Gpu, stand.Text);
            float most = 0; int peak = 0;
            for (int i = 0; i < times.Length; i++)
            {
                renderer.Render(new FrameInput(show, times[i], stand.Cover, null, .4f, new(60, 1, true, 4), 0, null, null), stand.Target.Target, W, H, new(true, false, true));
                var now = stand.Gpu.Read(stand.Target);
                string file = Path.Combine(folder, $"{name}-{i}.bin");
                if (!File.Exists(file)) { File.WriteAllBytes(file, now); made++; continue; }
                var old = File.ReadAllBytes(file); int count = 0;
                for (int k = 0; k < now.Length; k++) { int d = Math.Abs(now[k] - old[k]); if (d > 3) count++; peak = Math.Max(peak, d); }
                most = Math.Max(most, count * 100f / now.Length);
            }
            if (most > .1f) differ.Add($"{name}: {most:0.00}% dei valori, al massimo {peak} su 255");
        }
        foreach (var style in StyleLibrary.All)
            foreach (var (tag, known) in new[] { ("copertina", features), ("senza", features with { Cover = null }) })
                One($"{style.Name} {tag}", new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 21 }, null, known);
        if (Directory.Exists(profiles))
        {
            var store = new Store(profiles); var settings = store.LoadSettings(); int n = 0;
            foreach (var path in Directory.EnumerateFiles(Path.Combine(profiles, "brani"), "*.json").Order(StringComparer.Ordinal))
            {
                if (Store.ReadSong(path) is not { } profile) continue;
                n++;
                for (int v = 0; v < profile.Variants.Count; v++)
                {
                    var variant = profile.Variants[v];
                    One($"profilo {n} versione {v + 1} {(variant.Kept != null ? "fissata" : "bozza")}{(variant.Look.Has(P.Accent) ? " con accento a mano" : "")}", variant, settings.Global, features);
                }
            }
        }
        Console.WriteLine(made > 0 ? $"{made} immagini nuove" : "confronto con le immagini di prima");
        foreach (var line in differ) Console.WriteLine("cambia  " + line);
        Console.WriteLine($"{differ.Count} aspetti cambiati");
        return 0;
    }
}
