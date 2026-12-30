using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Scenes;

namespace Strofa.Styles;

/// <summary>
/// Uno stile è una descrizione, non codice: valori fissi, intervalli entro cui la generazione può muoversi, palette e font tra cui scegliere.
/// Gli stili inclusi e quelli creati dall'utente hanno lo stesso formato.
/// </summary>
sealed class Style
{
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>0 calmo, 1 energico: serve alla modalità adattiva e a scegliere stili compatibili da combinare.</summary>
    public float Energy { get; set; } = .5f;
    /// <summary>Cinque colori per palette: fondo, luce principale, luce secondaria, testo, accento.</summary>
    public string[][] Palettes { get; set; } = [];
    /// <summary>Tre font per abbinamento: testo, titolo, voce.</summary>
    public string[][] Fonts { get; set; } = [];
    public int[] Layouts { get; set; } = [];
    public int[] Entrances { get; set; } = [];
    public Patch Look { get; set; } = new();
    /// <summary>Intervalli [da, a] per i cursori, elenco dei valori ammessi per le scelte.</summary>
    public Dictionary<string, float[]> Vary { get; set; } = [];
    /// <summary>Vero per gli stili creati o importati dall'utente.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Custom { get; set; }
    /// <summary>Vero per gli stili che si scelgono solo a mano: la generazione non li propone.</summary>
    public bool Apart { get; set; }
    /// <summary>Presente se è uno dei linguaggi visivi tra cui nasce l'identità di un artista.</summary>
    public World? World { get; set; }
}

/// <summary>A chi si addice un linguaggio visivo, e come cambia da un album all'altro e da un brano all'altro senza smettere di essere riconoscibile.</summary>
sealed class World
{
    /// <summary>Pezzi di nomi di genere, come li scrive l'archivio aperto: «soul», «house».</summary>
    public string[] Genres { get; set; } = [];
    /// <summary>Quanto gli si addice uno stato d'animo, da 0 a 1, nell'ordine di <see cref="Feeling"/> senza il primo.</summary>
    public float[] Moods { get; set; } = [];
    /// <summary>La copertina che gli somiglia: quanto è chiara, quanto è colorata, quanto è contrastata. Da 0 a 1; negativo se non importa.</summary>
    public float[] Cover { get; set; } = [];
    /// <summary>Anni a cui appartiene, se ne ha.</summary>
    public int[] Years { get; set; } = [];
    /// <summary>Vero se nasce per scritture in ideogrammi.</summary>
    public bool Eastern { get; set; }
    /// <summary>Gli effetti della famiglia, dal più tipico. Il primo adatto diventa la firma dell'album.</summary>
    public string[] Air { get; set; } = [];
    /// <summary>Come può essere stampata la foto: numeri di <see cref="Params.Prints"/>.</summary>
    public int[] Prints { get; set; } = [];
    /// <summary>Gli sfondi che gli appartengono, dal più tipico: numeri di <see cref="Params.Backdrops"/>. Escono più spesso, non sempre.</summary>
    public int[] Grounds { get; set; } = [];
    /// <summary>Ingressi e composizioni al posto di quelli dello stile quando il brano è molto calmo o molto energico.</summary>
    public int[] CalmEntrances { get; set; } = [];
    public int[] LivelyEntrances { get; set; } = [];
    public int[] CalmLayouts { get; set; } = [];
    public int[] LivelyLayouts { get; set; } = [];
}

/// <summary>Come decidere ciò che l'utente non ha scelto.</summary>
enum GenerationMode
{
    /// <summary>Solo seed: stile ed elementi anche da famiglie diverse, ma compatibili.</summary>
    Random,
    /// <summary>Ritmo del testo, parole ricorrenti e, per i file locali, energia dell'audio guidano lo stile.</summary>
    Adaptive,
    /// <summary>Stile scelto dall'utente, dettagli generati.</summary>
    Hybrid,
}

/// <summary>Che cosa si sa davvero del brano. L'energia dell'audio è nulla quando l'audio non è disponibile.</summary>
/// <param name="Cover">Le tinte della copertina, se c'è.</param>
/// <param name="Mood">Lo stato d'animo stimato dal testo e dal titolo.</param>
/// <param name="Eastern">Vero se il testo, o il titolo se manca, è scritto in giapponese, cinese o coreano.</param>
/// <param name="Images">Luoghi e cose che il testo nomina.</param>
readonly record struct Features(float Pace, float? Loudness, string Theme, CoverColors? Cover = null, Mood? Mood = null, bool Eastern = false, Imagery? Images = null)
{
    /// <summary>Temi riconosciuti da parole semplici, in italiano e inglese. È una regola, non comprensione del testo.</summary>
    static readonly (string Theme, string[] Words)[] Themes =
    [
        ("fuoco", ["fuoco", "brucia", "fiamma", "sole", "rosso", "fire", "burn", "flame", "sun", "red"]),
        ("acqua", ["mare", "acqua", "onda", "onde", "pioggia", "blu", "sea", "ocean", "water", "wave", "rain", "blue"]),
        ("notte", ["notte", "luna", "stelle", "buio", "sogno", "night", "moon", "stars", "dark", "dream"]),
        ("amore", ["amore", "cuore", "bacio", "amo", "love", "heart", "kiss", "baby"]),
        ("terra", ["terra", "bosco", "verde", "fiore", "vento", "earth", "forest", "green", "flower", "wind"]),
    ];

    /// <param name="title">Titolo del brano, se il testo non lo dice.</param>
    public static Features Of(LyricSheet lyrics, float? loudness, string title = "")
    {
        if (title.Length == 0) title = lyrics.Title ?? "";
        double sung = 0; int words = 0;
        var count = new int[Themes.Length];
        foreach (var line in lyrics.Lines)
        {
            sung += Math.Max(.5, line.WordTiming == Timing.Estimated ? Math.Min((line.End - line.Start) * .88, Vowels(line.Text) * .40) : line.Words[^1].End - line.Start);
            words += line.Words.Length;
            foreach (var word in line.Words)
            {
                var clean = Media.Track.Normalize(word.Text);
                for (int t = 0; t < Themes.Length; t++) if (Array.IndexOf(Themes[t].Words, clean) >= 0) count[t]++;
            }
        }
        int best = Array.IndexOf(count, count.Max());
        return new(words == 0 ? .5f : (float)Math.Clamp((words / sung - 1.2) / 3.0, 0, 1), loudness, count[best] >= 2 ? Themes[best].Theme : "", null, Mood.Of(lyrics, title), Eastern(lyrics, title), Imagery.Of(lyrics, title));

        // Senza i tempi delle parole il ritmo del brano è solo un'idea, e su questa sono tarati gli stili: non deve cambiare quando migliora la stima dei tempi.
        static int Vowels(string text)
        {
            int count = 0;
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int here = 0; bool inside = false;
                foreach (char c in word)
                {
                    bool sign = Lrc.IsUnspaced(c), vowel = sign || "aeiouyàáâãäåèéêëìíîïòóôõöùúûü".Contains(char.ToLowerInvariant(c));
                    if (vowel && (!inside || sign)) here++;
                    inside = vowel;
                }
                count += Math.Max(1, here);
            }
            return count;
        }

        static bool Eastern(LyricSheet lyrics, string title)
        {
            int signs = lyrics.Lines.Sum(l => l.Text.Count(SongNames.Eastern)), letters = lyrics.Lines.Sum(l => l.Text.Count(char.IsLetter));
            return letters > 0 ? signs * 3 > letters : title.Any(SongNames.Eastern);
        }
    }

    /// <summary>Energia stimata: solo dal ritmo delle parole, oppure anche dall'audio se c'è.</summary>
    public float Energy => Loudness is { } level ? Pace * .4f + level * .6f : Pace;
}

static class StyleLibrary
{
    static readonly Lazy<Style[]> BuiltIn = new(() =>
    {
        using var stream = typeof(StyleLibrary).Assembly.GetManifestResourceStream("Styles.json")!;
        return JsonSerializer.Deserialize(stream, Profiles.StoreJson.Default.StyleArray)!;
    });

    static List<Style> _custom = [];

    /// <summary>Quanto la generazione può allontanarsi dai valori di uno stile, quando lo stile non dà un intervallo suo.</summary>
    static readonly (P Id, float Spread)[] Spread =
    [
        (P.Speed, .1f), (P.Motion, .2f), (P.Camera, .35f), (P.Pulse, .25f), (P.Glow, .2f), (P.BackLight, .1f), (P.BackMix, .45f), (P.BackSpeed, .35f), (P.BackScale, .3f),
        (P.MotesAmount, .4f), (P.MotesSize, .3f), (P.MotesSpeed, .35f), (P.Grain, .3f), (P.Aberration, .3f), (P.Scanlines, .25f), (P.Glitch, .3f), (P.Liquid, .3f), (P.EdgeBlur, .3f), (P.PropSpin, .25f), (P.PropShine, .2f),
    ];

    /// <summary>
    /// Quanto può muoversi una scena che nessuno ha scelto: fondo lento, e camera, battito e parole che non si sommano fino a stancare.
    /// Chi sceglie uno stile energico, o regola questi valori, li trova interi.
    /// </summary>
    public static readonly (P Id, float Most)[] Quiet = [(P.Motion, .9f), (P.Pulse, .8f), (P.Camera, .5f), (P.Beat, .35f), (P.BackSpeed, .8f), (P.MotesSpeed, 1), (P.PhotoForce, 1)];

    public static IEnumerable<Style> All => BuiltIn.Value.Concat(_custom);
    public static void SetCustom(IEnumerable<Style> styles) { _custom = [.. styles]; foreach (var s in _custom) s.Custom = true; }
    public static Style? Find(string? name) => All.FirstOrDefault(s => s.Name == name);

    /// <summary>Risolve stile, seed e preferenze in un aspetto completo. Stessi dati in ingresso, stesso risultato.</summary>
    /// <returns>L'aspetto, lo stile da cui nasce, e lo stesso aspetto senza ciò che è stato scelto a mano.</returns>
    public static (Look Look, Style Style, Look Plain) Generate(Profiles.Variant variant, Features features, Patch? global)
    {
        // Un preset scritto per il brano è quello del programma, non la copia nel profilo: quella serve alle versioni che non lo conoscono.
        if ((Score.Find(variant.Score)?.Under(global) ?? variant.Kept) is { } kept) { var (saved, plain) = Saved(variant, kept, features.Cover); return (saved, Find(variant.Style) ?? Choose(variant, features), plain); }
        // Ciò che si scopre a brano iniziato non cambia una composizione già sullo schermo: vale quello che si sapeva quando è nata.
        var take = variant.Take;
        if (take != null) features = features with { Pace = take.Energy, Loudness = null, Theme = take.Theme };
        var style = (variant.Mode == GenerationMode.Hybrid ? Find(variant.Style) : null) ?? Find(take?.Style) ?? Choose(variant, features);
        var look = Look.Default.With(style.Look, style.Layouts, style.Entrances);
        var made = new Patch();
        foreach (var group in Params.Generated)
        {
            var rng = new Rng(Rng.Hash(group, variant.SeedOf(group)));
            var source = style;
            // In modalità casuale fondo, particelle, movimento e oggetti possono venire da uno stile con energia simile. Colori e font restano coerenti.
            if (variant.Mode == GenerationMode.Random && group is Params.Backdrop or Params.Motes or Params.Motion && rng.Chance(.35f))
            {
                var near = BuiltIn.Value.Where(s => (!s.Apart || s.Name == "Gaming Overlay") && Math.Abs(s.Energy - style.Energy) < .3f && Dark(s) == Dark(style)).ToArray();
                source = near[rng.Next(near.Length)];
                foreach (var p in Params.In(group)) if (source.Look.Values.TryGetValue(p.Key, out float value)) made.Set(p.Id, value); else made.Set(p.Id, p.Default);
            }
            if (group == Params.Colors && style.Palettes.Length > 0)
            {
                var palette = style.Palettes[PaletteFor(style, features, variant.Mode, ref rng)];
                Params.Paint(made, Array.ConvertAll(palette, c => Convert.ToInt32(c, 16)));
                // Uno stile personale può avere riflessi e sfumatura suoi: la tavolozza ha solo cinque colori.
                foreach (var id in new[] { P.Spark, P.Fade }) if (style.Look.Has(id)) made.Set(id, look[id]);
            }
            if (group == Params.Type && style.Fonts.Length > 0)
            {
                var fonts = style.Fonts[rng.Next(style.Fonts.Length)];
                (made.Names["text"], made.Names["display"], made.Names["voice"]) = (fonts[0], fonts[1], fonts[2]);
                if (style.Look.Names.TryGetValue("supple", out var supple)) made.Names["supple"] = supple;
            }
            // Piccole differenze attorno ai valori dello stile: due brani con lo stesso stile non sono mai uguali.
            // Uno stile salvato dall'utente si applica invece com'è, finché non chiede di rigenerarlo.
            foreach (var (id, spread) in !style.Custom || variant.Reseeded.ContainsKey(group) ? Spread : [])
                if (Params.Of(id) is { } q && q.Group == group && !source.Vary.ContainsKey(q.Key))
                    made.Set(id, id == P.BackMix ? rng.Range(-spread, spread) : (made.Values.TryGetValue(q.Key, out float now) ? now : look[id]) * rng.Range(1 - spread, 1 + spread));
            foreach (var (key, range) in source.Vary)
                if (Params.Find(key) is { } p && p.Group == group)
                    made.Values[key] = p.Kind == ParamKind.Choice ? range[rng.Next(range.Length)] : rng.Range(range[0], range[^1]);
        }
        if (variant.Mode == GenerationMode.Adaptive)
        {
            // Brani lenti: ingressi più lunghi e movimento contenuto. Brani densi: il contrario.
            float energy = features.Energy;
            Adjust(P.Speed, .75f + .55f * energy); Adjust(P.Motion, .65f + .7f * energy); Adjust(P.Pulse, .6f + .8f * energy); Adjust(P.MotesSpeed, .6f + .9f * energy);
        }
        look = look.With(made).With(take?.Look);
        // Lo sfondo di questo ascolto vale finché l'utente non ne sceglie uno; quello con cui nasce una disposizione gli cede il posto.
        var own = variant.Look;
        bool placed = take?.Place?.Has(P.Backdrop) == true && Scenario.Free(variant, global);
        if (placed) { look = look.With(take!.Place); (global, own) = (Templates.Loose(global, take.Place!), Templates.Loose(own, take.Place!)!); }
        if (!style.Custom) look = look.Supple();                // in uno stile creato dall'utente i caratteri li ha scelti l'utente
        if (variant.Mode != GenerationMode.Hybrid)
        {
            var quiet = new Patch();
            foreach (var (id, most) in Quiet) if (look[id] > most) quiet.Set(id, most);
            quiet.Set(P.Steady, 1);
            look = look.With(quiet);
        }
        // Con una composizione nuova a ogni ascolto gli effetti sono i suoi: quelli per tutti i brani valgono quando la casualità è spenta.
        var layers = take?.Look.Effects is { } chosen ? new Patch { Effects = chosen } : null;
        var result = Resolve(null);
        var colors = result.Pick(P.Palette) == 1 && features.Cover is { } cover ? Colored(cover, Templates.Of(result) > 0 ? null : look.Colors, variant, result) : null;
        return (colors == null ? result : Resolve(colors), style, look.With(colors).With(variant.Frozen));

        // Chi chiede i colori della copertina per un brano li vuole anche se per tutti ne ha fissati altri. Se invece nessuno li ha chiesti,
        // o la richiesta vale per tutti, i colori fissati per tutti vincono: li ha scelti l'utente.
        Look Resolve(Patch? colors) => (variant.Look.Has(P.Palette) ? look.With(global).With(colors) : look.With(colors).With(global)).With(layers).With(variant.Frozen).With(own);

        void Adjust(P id, float factor) => made.Set(id, (made.Values.TryGetValue(Params.Of(id).Key, out float set) ? set : look[id]) * factor);
    }

    /// <summary>Configurazione salvata: né stile, né seed, né scelte per tutti i brani. Restano solo le modifiche fatte su questo brano.</summary>
    static (Look Look, Look Plain) Saved(Profiles.Variant variant, Patch kept, CoverColors? cover)
    {
        var look = Look.Default.With(kept);
        var plain = look.With(variant.Frozen);
        var result = plain.With(variant.Look);
        if (result.Pick(P.Palette) != 1) return (result, plain);
        var painted = cover?.Paint(Templates.Of(result) > 0 ? null : look.Colors, TurnOf(variant), result.Pick(P.Duo) == 1);
        // I colori di quando si è salvato servono solo finché la copertina non arriva. Chi ha salvato prima della 0.8.0 li trova invece fermi, come allora.
        if ((variant.KeptFollows ? painted ?? variant.KeptColors : variant.KeptColors ?? painted) is not { Length: 5 } colors) return (result, plain);
        var shades = new Patch();
        if (colors == painted) shades = Colored(cover!, Templates.Of(result) > 0 ? null : look.Colors, variant, result); else Params.Paint(shades, colors);
        plain = look.With(shades).With(variant.Look.Has(P.Palette) ? null : variant.KeptFixed).With(variant.Frozen);
        return (plain.With(variant.Look), plain);
    }

    /// <summary>I colori che la copertina dà a un aspetto. Davanti a uno sfondo scelto da Strofa anche i riflessi prendono una tinta loro; le scritte restano come con ogni altro sfondo.</summary>
    static Patch Colored(CoverColors cover, int[]? style, Profiles.Variant variant, Look look)
    {
        bool duo = look.Pick(P.Duo) == 1;
        var colors = cover.Paint(style, TurnOf(variant), duo);
        var patch = new Patch();
        Params.Paint(patch, colors);
        if (!duo) return patch;
        patch.Set(P.Spark, cover.Glint(colors, look.Pick(P.Backdrop) == 14));
        patch.Set(P.Fade, Params.Blend(colors[0], cover.Paint(style, TurnOf(variant))[1], colors[4]));
        return patch;
    }

    /// <summary>Quale accostamento delle tinte della copertina usare: il primo, finché l'utente non rigenera i colori.</summary>
    static int TurnOf(Profiles.Variant variant) => variant.SeedOf(Params.Colors) is var seed && seed != variant.BaseOf(Params.Colors) ? 1 + (int)(seed % 5) : 0;

    static bool Dark(Style style) => style.Palettes.Length == 0 || Look.ToColor(Convert.ToInt32(style.Palettes[0][0], 16)).Y < .5f;

    static Style Choose(Profiles.Variant variant, Features features)
    {
        var rng = new Rng(Rng.Hash("Stile", variant.Root));
        var pool = BuiltIn.Value.Where(s => !s.Apart).ToArray();
        if (variant.Mode == GenerationMode.Adaptive)
        {
            pool = [.. pool.OrderBy(s => Math.Abs(s.Energy - features.Energy)).Take(7)];
        }
        return pool[rng.Next(pool.Length)];
    }

    /// <summary>In modalità adattiva preferisce la palette con la tinta del tema riconosciuto nel testo.</summary>
    static int PaletteFor(Style style, Features features, GenerationMode mode, ref Rng rng)
    {
        int random = rng.Next(style.Palettes.Length);
        float? wanted = mode != GenerationMode.Adaptive ? null : features.Theme switch { "fuoco" => .04f, "acqua" => .53f, "notte" => .68f, "amore" => .92f, "terra" => .33f, _ => null };
        if (wanted is not { } hue) return random;
        int best = random; float bestGap = .16f;
        for (int i = 0; i < style.Palettes.Length; i++)
        {
            float gap = Math.Abs(Hue(style.Palettes[i][1]) - hue);
            gap = Math.Min(gap, 1 - gap);
            if (gap < bestGap) { bestGap = gap; best = i; }
        }
        return best;
    }

    static float Hue(string hex)
    {
        var c = Look.ToColor(Convert.ToInt32(hex, 16));
        float max = Math.Max(c.X, Math.Max(c.Y, c.Z)), min = Math.Min(c.X, Math.Min(c.Y, c.Z)), d = Math.Max(1e-5f, max - min);
        float h = max == c.X ? (c.Y - c.Z) / d : max == c.Y ? 2 + (c.Z - c.X) / d : 4 + (c.X - c.Y) / d;
        return (h / 6 + 1) % 1;
    }
}
