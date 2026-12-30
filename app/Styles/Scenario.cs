using Strofa.Profiles;
using Strofa.Scenes;

namespace Strofa.Styles;

/// <summary>
/// Sceglie dove si svolge un brano: lo sfondo, l'aria che c'è, la grana dell'immagine. Pesca a caso, ma non alla cieca: ogni sfondo pesa quanto si addice a parole,
/// generi, energia, artista, album e colori, e quelli appena visti pesano meno. Poi sceglie effetti che stanno bene con lo sfondo uscito, col brano e tra loro.
/// Si fa una volta per ascolto; quello che l'utente ha scelto a mano o salvato non passa mai di qui.
/// </summary>
static class Scenario
{
    /// <param name="Index">Numero in <see cref="Params.Backdrops"/>.</param>
    /// <param name="Likes">A che carattere si addice; negativo dove stona.</param>
    /// <param name="Images">Le cose che un testo può nominare e che qui si vedono.</param>
    /// <param name="Hue">Tinta che gli è naturale, in radianti, quanto conta, e quanto regge una copertina senza colori.</param>
    /// <param name="Busy">Quanto è già pieno prima di aggiungere effetti.</param>
    /// <param name="Air">Gli effetti che qui hanno un senso, da 1 a 3. Gli altri non compaiono mai.</param>
    sealed record Place(int Index, (Trait, float)[] Likes, (Image, float)[] Images, (float At, float Force, float Grey) Hue, (float, float) Light, (float, float) Scale, (float, float) Speed, float Busy, Dictionary<string, int> Air);

    static Place At(int index, string likes, string images, (float, float, float) hue, (float, float) light, (float, float) scale, (float, float) speed, float busy, string air) =>
        new(index, Traits.Read<Trait>(likes), Traits.Read<Image>(images), hue, light, scale, speed, busy, air.Split(' ').ToDictionary(a => a[..^1], a => a[^1] - '0'));

    static readonly Place[] Places =
    [
        At(0, "dreamy.6 tender.3 electric.3 calm.2 fierce-.3 past-.1", "sky.3 stars.2", (0, 0, .6f), (1.2f, 1.55f), (.8f, 1.3f), (.6f, 1), 0, "dust2 lights2 veil1 ribbons1 leaks2 refractions2 shafts1 fog1 petals1 glass1 bubbles1"),
        At(1, "tender.6 bright.4 dreamy.3 electric.2 calm.3 fierce-.5 dark-.3", "dusk.3 flowers.3", (0, 0, .7f), (1.15f, 1.5f), (.8f, 1.3f), (.6f, 1), 0, "lights3 leaks3 petals2 dust2 glass2 ribbons2 refractions2 bubbles1 window1 snow1 rain1 drizzle1 neon1"),
        At(2, "past.3 dark.3 fierce.3 sad.2 dreamy-.3 cosmos-.4 nature-.3", "", (0, 0, 1.3f), (1.15f, 1.5f), (1, 1), (1, 1), 0, "shafts3 fog3 dust2 rain2 sparks2 leaks2 lights2 neon2 ribbons2 snow1 glass2 window2 drizzle2"),
        At(3, "fierce.5 lively.6 bright.5 electric.3 sad-.6 tender-.5 calm-.7 nature-.3", "fire.2 dusk.2", (0, 0, .8f), (1.2f, 1.55f), (.8f, 1.2f), (.7f, 1), .1f, "dust3 sparks2 lights2 leaks1 neon1 refractions1 fog1"),
        At(4, "electric1 lively.3 town.3 cosmos.2 past.1 nature-.9 tender-.6 sad-.4", "machine1", (0, 0, .5f), (1.2f, 1.55f), (.8f, 1.2f), (.6f, 1), .2f, "neon3 refractions2 sparks2 lights2 leaks1 dust1 fog1 drizzle1 glass1"),
        At(5, "electric.5 bright.4 dreamy.3 lively.2 dark-.2 past-.1", "sea.4 wind.3", (0, 0, .7f), (1.2f, 1.55f), (.8f, 1.3f), (.6f, 1), .1f, "refractions2 lights2 leaks2 neon2 bubbles2 dust1 veil1"),
        At(6, "electric.4 bright.7 lively.5 past.2 sad-.6 dark-.5 dreamy-.3 nature-.4", "machine.3", (0, 0, 1), (1.15f, 1.5f), (.8f, 1.3f), (.6f, 1), .1f, "leaks2 lights2 refractions2 neon2 ribbons1 dust1 sparks1"),
        At(Params.BackCover, "past.1 town.1", "past.1", (0, 0, 1.2f), (0, 0), (0, 0), (0, 0), .3f, "leaks3 lights3 dust2 glass2 window2 fog2 shafts2 refractions2 drizzle1 rain1"),
        At(Params.BackFluid, "dreamy.4 tender.3 electric.4 bright.2 nature-.2", "sea.2", (0, 0, .4f), (1.2f, 1.55f), (.9f, 1.2f), (.6f, 1), 0, "lights2 leaks2 dust2 refractions2 ribbons1 glass1 bubbles1"),
        At(10, "calm.6 dreamy.5 nature.6 tender.4 sad.3 fierce-.5 lively-.4 electric-.5 town-.6", "sea1.2 wind.3 dusk.3 rain.2", (4, .3f, .9f), (1.15f, 1.42f), (.9f, 1.2f), (.5f, .9f), .2f, "fog3 drizzle2 rain2 shooting2 leaks2 storm2 lights1 dust1 wind1 shafts1 glass1 window1"),
        At(Params.BackCity, "town1 sad.4 dark.3 electric.3 tender.2 nature-1", "town1 night.5 rain.5 machine.4", (0, 0, 1.1f), (1.2f, 1.5f), (.9f, 1.2f), (.6f, 1), .3f, "rain3 drizzle3 glass3 window3 lights3 fog2 neon2 snow2 leaks1 storm2 dust1"),
        At(12, "dreamy.5 sad.5 calm.4 nature.3 fierce-.3 electric-.4 town-.4", "sky1 wind.6 rain.5", (0, 0, 1.1f), (1.15f, 1.5f), (.9f, 1.3f), (.5f, .9f), .1f, "shafts3 rain2 drizzle2 storm2 glass2 wind2 leaks2 petals2 snow2 lights1 dust1 shooting1"),
        At(13, "fierce1 lively.4 dark.3 calm-.9 sad-.5 dreamy-.7 tender-.5 cosmos-.3", "fire1.2 rain-.8 snow-.8 sea-.6", (.9f, .92f, .06f), (1.2f, 1.55f), (.9f, 1.2f), (.7f, 1), .35f, "sparks3 dust2 leaks2 fog1 lights1"),
        At(14, "tender.6 bright.4 past.4 nature.5 calm.3 dreamy.3 fierce-.6 dark-.6 electric-.2", "dusk1.1 sea.3 past.3", (.6f, .6f, .25f), (1.05f, 1.25f), (.9f, 1.2f), (.5f, .9f), .15f, "leaks3 petals3 dust2 clouds2 wind2 lights1 shafts1 fireflies1 drizzle1"),
        At(15, "dreamy.6 tender.4 calm.5 cosmos.4 sad.3 nature.2 fierce-.5 lively-.5", "stars1 night.8 sky.3", (0, 0, 1.1f), (1.2f, 1.55f), (.9f, 1.2f), (.5f, .9f), .15f, "shooting3 fog2 veil2 clouds2 fireflies2 snow2 lights1 dust1 petals1 wind1"),
        At(16, "dreamy.6 cosmos.4 nature.4 calm.5 sad.2 fierce-.5 town-.6", "snow.5 stars.4 sky.4 night.3", (3.6f, .6f, .25f), (1.2f, 1.55f), (.9f, 1.2f), (.5f, .9f), .2f, "stars3 snow3 shooting2 fog2 dust1 wind1"),
        At(17, "cosmos1.1 electric.4 dreamy.4 dark.2 fierce-.2 nature-.5 tender-.2 town-.5 past-.1", "space1.2 stars.6", (0, 0, .9f), (1.2f, 1.55f), (.9f, 1.3f), (.5f, .9f), .2f, "shooting3 veil2 lights2 dust2 refractions1 neon1 ribbons1"),
        At(18, "nature1 calm.3 dark.3 dreamy.2 sad.2 electric-.8 town-.9 bright-.1", "wood1.2 flowers.4 wind.3", (2.6f, .3f, .9f), (1.2f, 1.55f), (.9f, 1.2f), (.5f, .9f), .3f, "fog3 shafts3 fireflies3 rain2 drizzle2 dust2 petals2 snow2 leaks1 wind1 glass1"),
        At(19, "nature.8 calm.3 sad.3 dreamy.3 past.2 electric-.7 town-.8", "peaks1.1 snow.7 wind.5", (0, 0, 1.2f), (1.2f, 1.55f), (.9f, 1.2f), (.5f, .9f), .2f, "fog3 snow3 clouds2 wind2 shooting2 storm2 rain1 drizzle1 dust1 leaks1 petals1"),
        At(20, "dreamy.8 past.3 tender.3 bright.2 electric.2 fierce-.6 dark-.4 nature-.1", "sky.4 past.4 flowers.4", (5.8f, .4f, .4f), (1.05f, 1.28f), (.9f, 1.2f), (.5f, .9f), .2f, "petals3 lights3 leaks3 glass2 bubbles2 dust2 fog2 veil1 refractions1"),
    ];

    /// <summary>A quali brani si addice ogni effetto.</summary>
    static readonly Dictionary<string, ((Trait, float)[] Likes, (Image, float)[] Images)> Airs = """
        rain: sad.9 dark.4 town.2 bright-.9 | rain1.2 fire-.6
        drizzle: sad.8 tender.3 calm.3 town.3 bright-.8 | rain1.1 fire-.6
        glass: sad.7 tender.4 town.4 dreamy.2 bright-.5 nature-.2 | rain.9 town.3
        window: sad.7 town.5 tender.4 past.2 bright-.6 nature-.3 | rain1 town.4
        storm: fierce.8 dark.9 sad.3 calm-.8 bright-1 tender-.8 | rain.8 night.3
        snow: calm.4 sad.2 dreamy.2 nature.2 fierce-.6 lively-.4 electric-.2 | snow1.4 dusk-.4 fire-.8
        fog: sad.6 dark.6 calm.4 dreamy.4 nature.2 bright-.8 lively-.2 | wind.1
        clouds: dreamy.4 nature.3 calm.2 sad.2 | sky.7 wind.4
        wind: nature.5 lively.2 | wind1
        bubbles: bright.3 dreamy.3 dark-.6 fierce-.7 sad-.2 | sea.5
        dust: past.5 tender.3 calm.2 sad.2 nature.2 | past.4
        fireflies: nature.6 tender.4 dreamy.4 calm.3 fierce-.7 electric-.4 | night.3 wood.5
        shooting: dreamy.6 cosmos.6 tender.2 fierce-.2 | stars.8 space.5
        stars: cosmos.6 dreamy.4 calm.2 | stars.8
        petals: tender.7 bright.3 dreamy.2 nature.3 fierce-.7 dark-.5 electric-.5 | flowers1.2
        sparks: fierce.9 lively.5 calm-1.2 sad-.8 dreamy-.6 tender-.6 | fire1
        lights: tender.7 dreamy.4 bright.4 town.3 calm.1 fierce-.3 | night.3 town.3
        shafts: nature.4 bright.3 fierce.2 dreamy.2 past.2 | dusk.5 wood.4 sky.2
        refractions: electric.7 dreamy.3 cosmos.2 bright.2 past-.3 nature-.3 | sea.4 machine.3
        neon: electric1.2 town.5 lively.1 nature-1 tender-.4 calm-.4 past-.1 | machine1 town.4
        ribbons: electric.6 bright.4 lively.3 dreamy.2 dark-.2 | wind.3
        veil: dreamy.7 cosmos.4 calm.2 fierce-.3 | stars.2
        leaks: past.8 tender.5 bright.5 dreamy.2 dark-.3 | past.7 dusk.5
        """.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToDictionary(r => r[..r.IndexOf(':')], r => (Traits.Read<Trait>(r[(r.IndexOf(':') + 1)..r.IndexOf('|')]), Traits.Read<Image>(r[(r.IndexOf('|') + 1)..])));

    /// <summary>Effetti che fanno luce: uno stile nato per la stampa, senza bagliori, li prende di rado.</summary>
    static readonly string[] Glowing = ["lights", "neon", "refractions", "ribbons", "veil"];

    /// <summary>I ritocchi dell'immagine che si scelgono insieme agli effetti: dopo che si sono visti non cambiano più.</summary>
    public static readonly P[] Finish = [P.Grain, P.Halation, P.Scanlines, P.Aberration, P.Glitch, P.Liquid, P.Bloom, P.EdgeBlur, P.MotesAmount, P.BackMix, P.BackSpeed];

    /// <summary>Quante volte tocca alla copertina: sta bene con ogni brano, quindi non dipende da lui. È uno sfondo tra gli altri.</summary>
    const float CoverShare = .09f;

    /// <summary>Quanti ascolti si ricordano, per non rivedere sempre gli stessi posti.</summary>
    public const int Remembered = 100;

    static bool Cover(int ground) => ground is Params.BackImage or Params.BackCover;

    // ------------------------------------------------------------ chi decide

    /// <summary>Vero se lo sfondo tocca alla scelta automatica: né il brano né le scelte per tutti ne hanno voluto uno, o una foto, e la parte non è bloccata.</summary>
    public static bool Free(Variant variant, Patch? global) => variant.Kept == null && variant.Score == null && !variant.Frozen.Has(P.Backdrop) && (Asks(variant.Look) ?? Asks(global) ?? true);

    /// <summary>Che cosa dice dello sfondo un insieme di modifiche: vero se lo lascia scegliere a Strofa, falso se ne vuole uno, nullo se non ne parla.</summary>
    public static bool? Asks(Patch? patch) => patch == null ? null : patch.Names.GetValueOrDefault(Templates.Mark) == Templates.Auto ? true
        : patch.Names.ContainsKey("picture") || patch.Has(P.Backdrop) && !Templates.Assumed(patch) ? false : null;

    /// <summary>Vero se davanti a quello sfondo quell'effetto ha un senso.</summary>
    public static bool Admits(int ground, string kind) => Array.Find(Places, p => p.Index == ground)?.Air.ContainsKey(kind) == true;

    // ------------------------------------------------------------ lo sfondo

    /// <summary>Quanto pesa ogni sfondo per questo brano. Zero: non può uscire.</summary>
    /// <param name="look">L'aspetto con i colori che si vedranno.</param>
    /// <param name="keep">Effetti già in scena, a cui lo sfondo deve adattarsi.</param>
    public static float[] Weigh(Traits traits, Look look, World? world, ulong album, IReadOnlyList<Trace> recent, string song, IReadOnlyCollection<string>? keep = null)
    {
        var weights = new float[Params.Backdrops.Length];
        var scores = new float[Places.Length];
        bool paper = Look.Luma(look.Color(P.Base)) >= .5f;
        for (int i = 0; i < Places.Length; i++)
        {
            var place = Places[i];
            int rank = Array.IndexOf(world?.Grounds ?? [], place.Index);
            // L'artista ha i suoi posti: una piccola spinta, sempre la stessa.
            float score = traits.Suits(place.Likes, place.Images) + (rank < 0 ? 0 : rank < 2 ? .45f : .3f);
            scores[i] = Math.Clamp(score, -2, 2.4f);
        }
        // Sulla carta chiara i paesaggi, fatti di luci nel buio, non si leggono.
        bool Shown(Place place) => !paper || place.Index is not (Params.BackFluid or >= 10);
        float best = Places.Select((p, i) => Shown(p) ? scores[i] : -9).Max(), sharp = float.Lerp(.55f, 1.6f, traits.Known);
        for (int i = 0; i < Places.Length; i++)
        {
            var place = Places[i];
            if (!Shown(place)) continue;
            if (keep != null && keep.Any(k => !place.Air.ContainsKey(k))) continue;
            if (traits.Known > .4f && scores[i] < best - 2.1f) continue;
            // Un album torna volentieri in pochi posti, circa uno su cinque, decisi una volta per tutte dal suo nome.
            float loved = album != 0 && Rng.Hash("posto" + place.Index, album) % 5 == 0 ? 2.4f : 1;
            weights[place.Index] = loved * MathF.Exp(sharp * scores[i]) * Tinted(place, look) * Unseen(place.Index, recent, song);
        }
        float others = weights.Where((_, i) => !Cover(i)).Sum();
        if (weights[Params.BackCover] > 0) weights[Params.BackCover] = others * CoverShare / (1 - CoverShare) * Unseen(Params.BackCover, recent, song);
        return weights;
    }

    /// <summary>Un fuoco verde o un tramonto grigio stonano: conta la più adatta delle due luci.</summary>
    static float Tinted(Place place, Look look)
    {
        var (a, b) = (Oklch.Of(look.Pick(P.LightA)), Oklch.Of(look.Pick(P.LightB)));
        float vivid = Math.Clamp((Math.Max(a.C, b.C) - .012f) / .05f, 0, 1);
        float Near(float hue) => .5f + .5f * MathF.Cos(hue - place.Hue.At);
        float near = Math.Max(Near(a.H), .75f * Near(b.H));
        return float.Lerp(place.Hue.Grey, 1 - place.Hue.Force * (1 - near * near), vivid);
    }

    /// <summary>Da 0 a 1: l'ultimo sfondo visto non torna subito, né quello che questo stesso brano aveva l'ultima volta.</summary>
    static float Unseen(int ground, IReadOnlyList<Trace> recent, string song)
    {
        float weight = 1;
        int times = 0;
        for (int i = 0; i < recent.Count; i++)
        {
            bool alike = recent[i].Backdrop == ground || Cover(ground) && Cover(recent[i].Backdrop);
            if (alike && i < 12) weight = Math.Min(weight, Cover(ground) && i < 5 ? 0 : i switch { 0 => 0, 1 => .1f, 2 => .22f, 3 => .4f, < 6 => .6f, _ => .85f });
            if (song.Length == 0 || recent[i].Song != song) continue;
            if (alike) weight *= times switch { 0 => 0, 1 => .2f, 2 => .4f, 3 => .6f, _ => .85f };
            times++;
        }
        return weight;
    }

    /// <summary>Sceglie sfondo, effetti e grana per una composizione che ha già il suo linguaggio.</summary>
    /// <param name="settled">Vero se lo stile l'ha scelto l'utente: se ha uno sfondo suo, e non soltanto la copertina, resta quello.</param>
    /// <param name="keep">Vero se gli effetti già in scena restano, e si cerca solo un altro sfondo.</param>
    public static Take Choose(Take take, Style style, Variant variant, Features features, Traits traits, Patch? global, ulong album, string sign, IReadOnlyList<Trace> recent, string song, bool calm, bool settled, bool keep = false)
    {
        take = take with { Waiting = false, Place = new(), Look = take.Look.Copy() };
        if (style.Custom) return take;
        var rng = new Rng(NewSeed());
        var bare = variant.Copy();
        bare.Take = take;
        var look = StyleLibrary.Generate(bare, features, global).Look;
        int ground = look.Pick(P.Backdrop);
        // Lo sfondo si sceglie anche dove l'utente ne ha voluto un altro: è quello che si vedrà se cambia idea.
        bool open = !settled || ground == Params.BackImage || variant.Look.Names.GetValueOrDefault(Templates.Mark) == Templates.Auto, free = open && Free(variant, global);
        if (free) Dress();
        else if (!keep) Drift(take.Look, look, ref rng);
        if (!keep)
        {
            if (style.Look.Effects is { } own && variant.Mode == GenerationMode.Hybrid) take.Look.Effects = own.ConvertAll(e => e.Copy());
            else take.Look.Effects = Air(look, style, ground, traits, take.Energy, sign, recent, calm, ref rng);
            Polish(take, look, traits, calm, ref rng);
        }
        if (open && !free) Dress();
        // I bagliori di pellicola schiariscono tutta l'immagine: loro e lo sfondo si vengono incontro, o davanti non si leggerebbe.
        if (take.Place.Values.TryGetValue(Params.Of(P.BackLight).Key, out float light) && take.Look.Effects?.Find(e => e.Kind == "leaks") is { } leak)
        {
            take.Place.Set(P.BackLight, MathF.Round(light * .9f, 3));
            leak.Opacity = Math.Min(leak.Opacity, .72f);
        }
        return take;

        void Dress()
        {
            // Con i colori che si vedranno: di quelli conta la tinta.
            take.Place!.Set(P.Backdrop, 2);
            take.Place.Set(P.Duo, 1);
            var shades = StyleLibrary.Generate(bare, features, global).Look;
            take.Place.Values.Clear();
            // Effetti che ci sono già, perché scelti a mano o già in scena, vogliono uno sfondo adatto; se non ce n'è nessuno, si guarda solo il brano.
            var kinds = (free && variant.Look.Effects is { } mine ? mine : keep || !free ? take.Look.Effects : null)?.ConvertAll(e => e.Kind);
            var weights = Weigh(traits, shades, style.World, album, recent, song, kinds);
            if (kinds != null && weights.Sum() <= 0) weights = Weigh(traits, shades, style.World, album, recent, song);
            // Quando i pochi adatti si sono appena visti, meglio rivederne uno che sceglierne uno che stona.
            if (weights.Sum() <= 0) weights = Weigh(traits, shades, style.World, album, [], "");
            int drawn = Draw(weights, ref rng);
            Scenario.Dress(take.Place, drawn, traits, take, calm, ref rng);
            if (free) (look, ground) = (shades, drawn);
        }
    }

    /// <summary>La composizione mentre si aspetta di sapere di che brano si tratta: il fondo è scuro e non c'è ancora nessun effetto.</summary>
    public static Take Wait(Take take, Style style, Variant variant, Patch? global)
    {
        if (style.Custom) return take with { Place = new() };
        var (look, place) = (take.Look.Copy(), new Patch());
        look.Effects = [];
        if (Free(variant, global)) { place.Set(P.Backdrop, 2); place.Set(P.BackLight, 0); }
        return take with { Waiting = true, Look = look, Place = place };
    }

    /// <summary>Porta in una composizione rifatta ciò che di questo ascolto si è già visto: sfondo, effetti e ultima mano.</summary>
    /// <param name="seen">L'aspetto che la composizione aveva: ciò che la composizione non diceva, perché veniva dallo stile, resta comunque com'era.</param>
    public static Take Carry(Take from, Take to, Look seen)
    {
        var look = to.Look.Copy();
        look.Effects = from.Look.Effects;
        foreach (var id in Finish) if (from.Look.Values.TryGetValue(Params.Of(id).Key, out float value)) look.Set(id, value); else if (from.Waiting) look.Clear(id); else look.Set(id, seen[id]);
        return to with { Seed = from.Seed, Look = look, Place = from.Place, Waiting = from.Waiting };
    }

    /// <summary>Su uno sfondo scelto a mano o proprio dello stile cambia soltanto quanto si muove.</summary>
    static void Drift(Patch patch, Look look, ref Rng rng)
    {
        patch.Set(P.BackMix, MathF.Round(rng.Range(-.12f, .12f), 3));
        patch.Set(P.BackSpeed, MathF.Round(look[P.BackSpeed] * rng.Range(.9f, 1.1f), 3));
    }

    /// <summary>Regola lo sfondo uscito: luce, vicinanza, passo. Così lo stesso posto non è mai due volte la stessa cartolina.</summary>
    static void Dress(Patch patch, int ground, Traits traits, Take take, bool calm, ref Rng rng)
    {
        var place = Array.Find(Places, p => p.Index == ground)!;
        patch.Set(P.Backdrop, ground);
        patch.Set(P.BackMix, Range((-.35f, .35f), ref rng));
        // La copertina è una foto: luce, stampa e movimento li decide già il linguaggio dell'artista.
        if (Cover(ground)) return;
        float light = take.Feeling switch { Feeling.Sad => .9f, Feeling.Dark => .84f, Feeling.Bright => 1.08f, _ => 1 };
        patch.Set(P.BackLight, MathF.Round(Range(place.Light, ref rng) * light, 3));
        patch.Set(P.BackScale, Range(place.Scale, ref rng));
        patch.Set(P.BackSpeed, MathF.Round(Range(place.Speed, ref rng) * (.6f + .65f * take.Energy), 3));
        // Due tinte della copertina, dove ce ne sono due: una luce sola renderebbe tutti i posti uguali.
        if (ground != Params.BackFluid) patch.Set(P.Duo, 1);
        if (ground != Params.BackCity) return;
        bool near = rng.Chance(.6f);
        patch.Set(P.Skyline, near ? Range((.55f, 1), ref rng) : 0);
        patch.Set(P.Lamp, near && rng.Chance(.3f + .5f * Math.Max(traits[Trait.Sad], traits[Trait.Tender])) ? Range((.5f, 1), ref rng) : 0);
        patch.Set(P.Rhythm, near && !calm && rng.Chance(.25f + .6f * Math.Max(traits[Trait.Lively], traits[Trait.Electric])) ? Range((.35f, .85f), ref rng) : 0);
        patch.Set(P.Phantom, rng.Chance(.2f) ? Range((.15f, .3f), ref rng) : 0);
    }

    // ------------------------------------------------------------ gli effetti

    /// <summary>Gli effetti per un brano davanti a uno sfondo: prima uno, poi altri che stiano bene con tutti, finché l'immagine non è abbastanza piena.</summary>
    /// <param name="sign">L'effetto che torna spesso nell'album; vuoto se non ce n'è uno.</param>
    public static List<Effect> Air(Look look, Style style, int ground, Traits traits, float energy, string sign, IReadOnlyList<Trace> recent, bool calm, ref Rng rng)
    {
        var place = Array.Find(Places, p => p.Index == (Cover(ground) ? Params.BackCover : ground))!;
        bool paper = Look.Luma(look.Color(P.Base)) >= .5f, bare = look[P.Glow] <= .1f;
        float chance = rng.Range(0, 1);
        int wanted = chance < .28f ? 1 : chance < .78f ? 2 : 3;
        // Un fondo vuoto con un effetto solo sembrerebbe non finito.
        if (place.Index is 1 or 2 or 6) wanted = Math.Max(2, wanted);
        // Uno stile che ha già un'atmosfera sua, come la pioggia sul vetro, la conserva: si aggiunge solo ciò che le sta attorno.
        var kinds = (style.Look.Effects ?? []).Select(e => e.Kind).Where(k => place.Air.ContainsKey(k)).Distinct().ToList();
        while (kinds.Count < wanted && Next(ref rng) is { } next) kinds.Add(next);
        return Atmosphere.Dose(kinds, energy, calm, ref rng);

        string? Next(ref Rng rng)
        {
            var able = new List<(string Kind, float Weight)>();
            foreach (var (kind, fits) in place.Air)
            {
                if (kinds.Contains(kind) || !Atmosphere.Allows(kinds, kind, paper, calm, Atmosphere.Full - place.Busy)) continue;
                var (likes, images) = Airs[kind];
                float score = Math.Clamp(traits.Suits(likes, images), -2, 2);
                if (score < -.4f && traits.Known > .3f) continue;
                float weight = fits * MathF.Exp(1.3f * score) * (1.25f - .8f * Math.Abs(energy - Atmosphere.Pace(kind)));
                foreach (var other in kinds) weight *= Atmosphere.Liking(kind, other) / 2f;
                if (kind == sign) weight *= 2.4f; else if (style.World?.Air.Contains(kind) == true) weight *= 1.4f;
                if (bare && Glowing.Contains(kind)) weight *= .2f;
                for (int i = 0; i < Math.Min(5, recent.Count); i++) if (recent[i].Kinds.Contains(kind)) { weight *= i switch { 0 => .2f, 1 => .45f, _ => .7f }; break; }
                if (weight > 0) able.Add((kind, weight));
            }
            return able.Count == 0 ? null : able[Draw([.. able.Select(a => a.Weight)], ref rng)].Kind;
        }
    }

    /// <summary>L'ultima mano: pellicola, nastro, schermo o luce morbida, quando il brano la chiede. Mai così forte da disturbare la lettura.</summary>
    static void Polish(Take take, Look look, Traits traits, bool calm, ref Rng rng)
    {
        var patch = take.Look;
        float past = traits[Trait.Past], electric = traits[Trait.Electric], lively = traits[Trait.Lively], fierce = traits[Trait.Fierce];
        float[] weights = [1, 1.8f * past * (1 - .6f * electric), calm ? 0 : 1.6f * past * Math.Max(electric, .35f * traits[Trait.Town]) + .5f * traits.Images[Image.Past], calm ? 0 : 1.5f * electric * (.35f + .65f * Math.Max(lively, fierce)), 1.1f * Math.Max(traits[Trait.Dreamy], traits[Trait.Tender])];
        (P Id, float From, float To)[] touch = Draw(weights, ref rng) switch
        {
            1 => [(P.Grain, .5f, .75f), (P.Halation, .35f, .6f), (P.EdgeBlur, .08f, .2f)],
            2 => [(P.Scanlines, .22f, .42f), (P.Aberration, .15f, .3f), (P.Grain, .4f, .6f)],
            3 => [(P.Aberration, .18f, .36f), (P.Bloom, .2f, .4f), (P.Glitch, .04f, .12f)],
            4 => [(P.Bloom, .22f, .42f), (P.Halation, .2f, .45f), (P.EdgeBlur, .1f, .24f)],
            _ => [],
        };
        foreach (var (id, from, to) in touch) if (Range((from, to), ref rng) is var value && value > (patch.Values.TryGetValue(Params.Of(id).Key, out float set) ? set : look[id])) patch.Set(id, value);
        // Le particelle dello stile si fanno da parte quando ce ne sono altre.
        if (patch.Effects!.Exists(e => Effects.Find(e.Kind)!.Pass == EffectPass.Motes)) patch.Set(P.MotesAmount, MathF.Round(look[P.MotesAmount] * rng.Range(.15f, .5f), 3));
    }

    // ------------------------------------------------------------ a parole

    /// <summary>Di che cosa parla il testo, tra ciò che lo sfondo fa vedere. Vuoto se non c'entra.</summary>
    public static string Because(int ground, Traits traits)
    {
        if (Array.Find(Places, p => p.Index == ground) is not { } place) return "";
        var (image, much) = place.Images.Where(i => i.Item2 > .4f).Select(i => (i.Item1, traits.Images[i.Item1] * i.Item2)).DefaultIfEmpty().MaxBy(i => i.Item2);
        return much < .25f ? "" : image switch
        {
            Image.Sea => "il mare", Image.Rain => "la pioggia", Image.Town => "la città", Image.Night => "la notte", Image.Stars => "le stelle", Image.Snow => "la neve", Image.Fire => "il fuoco", Image.Sky => "il cielo",
            Image.Wood => "il bosco", Image.Peaks => "le montagne", Image.Space => "lo spazio", Image.Dusk => "il sole", Image.Flowers => "i fiori", Image.Wind => "il vento", Image.Machine => "luci e macchine", _ => "il passato",
        };
    }

    static ulong NewSeed() => Atmosphere.NewSeed();
    static float Range((float From, float To) range, ref Rng rng) => MathF.Round(rng.Range(range.From, range.To), 3);

    static int Draw(float[] weights, ref Rng rng)
    {
        float at = rng.Range(0, weights.Sum());
        for (int i = 0; i < weights.Length; i++) if (weights[i] > 0 && (at -= weights[i]) < 0) return i;
        return Array.FindLastIndex(weights, w => w > 0);
    }
}
