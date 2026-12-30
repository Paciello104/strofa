using Strofa.Profiles;
using Strofa.Scenes;

namespace Strofa.Styles;

/// <summary>
/// La composizione di un ascolto: ciò che la generazione ha deciso quando il brano è partito. Resta la stessa finché il brano non ricomincia,
/// anche se copertina, testo o energia dell'audio si scoprono dopo. Una volta composta non si modifica: se ne fa un'altra.
/// </summary>
sealed record Take
{
    public ulong Seed { get; set; }
    /// <summary>Lo stile scelto quando l'ascolto è cominciato.</summary>
    public string Style { get; set; } = "";
    /// <summary>Energia e tema che si conoscevano allora: scoprire altro dopo non cambia l'aspetto.</summary>
    public float Energy { get; set; } = .5f;
    public string Theme { get; set; } = "";
    /// <summary>Seed dei gruppi rigenerati da soli durante l'ascolto.</summary>
    public SortedDictionary<string, ulong> Seeds { get; set; } = [];
    /// <summary>I seed di partenza di ogni gruppo quando non vengono dall'ascolto ma dall'identità di artista, album e brano. Vuoto: valgono tutti <see cref="Seed"/>.</summary>
    public SortedDictionary<string, ulong> Roots { get; set; } = [];
    /// <summary>Lo stato d'animo letto nel testo quando è nata.</summary>
    public Feeling Feeling { get; set; }
    /// <summary>Livelli di atmosfera e ritocchi di luce, fondo e particelle che li accompagnano.</summary>
    public Patch Look { get; set; } = new();
    /// <summary>
    /// Lo sfondo scelto per questo ascolto, con la sua luce. Sta a parte perché vale solo finché nessuno ne sceglie un altro a mano.
    /// Vuoto: resta quello dello stile. Nullo: non se n'è ancora parlato.
    /// </summary>
    public Patch? Place { get; set; }
    /// <summary>Vero finché del brano si aspetta di sapere qualcosa: sfondo ed effetti si scelgono dopo, una volta sola.</summary>
    public bool Waiting { get; set; }

    /// <summary>La stessa composizione con un solo gruppo rigenerato.</summary>
    public Take Reseed(string group, ulong seed)
    {
        var look = Look.Copy();
        foreach (var p in Params.In(group)) look.Clear(p.Id);
        foreach (var name in group switch { Params.Type => new[] { "text", "display", "voice", "supple" }, Params.Layout => ["layouts"], Params.Motion => ["entrances"], _ => [] }) look.Names.Remove(name);
        return this with { Seeds = new(Seeds) { [group] = seed }, Look = look };
    }
}

/// <summary>Quel che basta per riconoscere una composizione e non ripeterla subito dopo.</summary>
/// <param name="Song">Di quale brano era, come sigla: dal file delle impostazioni non si risale al titolo.</param>
readonly record struct Trace(string Style, int Backdrop, string[] Kinds, string Song = "")
{
    public static Trace Of(string style, Look look, string song = "") => new(style, look.Pick(P.Backdrop), [.. look.Effects.Select(e => e.Kind).Distinct().Order(StringComparer.Ordinal)], song);
    public static string Sign(string key) => (Scenes.Rng.Hash("ascolto|" + key) & 0xFFFFFFFF).ToString("x8");

    public static Trace Parse(string text)
    {
        var parts = text.Split('|');
        return new(parts[0], parts.Length > 1 && int.TryParse(parts[1], out int back) ? back : -1, parts.Length > 2 ? parts[2].Split('+', StringSplitOptions.RemoveEmptyEntries) : [], parts.Length > 3 ? parts[3] : "");
    }

    public string Format() => $"{Style}|{Backdrop}|{string.Join('+', Kinds)}" + (Song.Length > 0 ? "|" + Song : "");

    /// <summary>Quanto due composizioni si somigliano, da 0 a 1. Contano soprattutto gli effetti, che sono ciò che si nota.</summary>
    public float Likeness(Trace other) => .65f * Shared(other) + (Style == other.Style ? .2f : 0) + (Backdrop == other.Backdrop ? .15f : 0);
    public float Shared(Trace other) => Kinds.Length + other.Kinds.Length == 0 ? 1 : (float)Kinds.Intersect(other.Kinds).Count() / Kinds.Union(other.Kinds).Count();
}

/// <summary>
/// Gli effetti: com'è fatto ognuno, quali stanno bene insieme e quanto se ne può mettere. Quali usare lo decide <see cref="Scenario"/>.
/// Un vento solo muove tutto ciò che cade.
/// </summary>
static class Atmosphere
{
    /// <param name="Energy">0 calmo, 1 energico.</param>
    /// <param name="Weight">Quanto riempie l'immagine.</param>
    /// <param name="Far">Posto naturale tra lontano (0) e vicino (1).</param>
    /// <param name="Front">Probabilità di passare davanti al testo.</param>
    /// <param name="Lean">Direzione: gradi al massimo, da una parte o dall'altra.</param>
    /// <param name="Falls">Segue il vento comune.</param>
    /// <param name="Dark">Si vede solo su un fondo scuro.</param>
    sealed record Nature(float Energy, float Weight, float Far, (float, float) Amount, (float, float) Density, (float, float) Speed, (float, float) Size, (float, float) Opacity, float Front = 0, float Lean = 0, bool Falls = false, bool Dark = false);

    static readonly Dictionary<string, Nature> Natures = new()
    {
        ["rain"] = new(.50f, .60f, .75f, (.7f, 1.3f), (.25f, .80f), (.7f, 1.4f), (.7f, 1.3f), (.50f, .95f), .35f, Falls: true),
        ["glass"] = new(.30f, .60f, 1f, (.35f, .85f), (.40f, .90f), (.6f, 1.3f), (.7f, 1.4f), (.70f, 1f)),
        ["storm"] = new(.80f, .90f, .05f, (.7f, 1.1f), (.35f, .70f), (.6f, 1.2f), (.8f, 1.4f), (.65f, .95f), Dark: true),
        ["snow"] = new(.20f, .60f, .75f, (.7f, 1.2f), (.30f, .85f), (.6f, 1.5f), (.6f, 1.4f), (.55f, .95f), .35f, Falls: true, Dark: true),
        ["fog"] = new(.15f, .50f, .45f, (.45f, .95f), (.30f, .70f), (.5f, 1.4f), (.8f, 1.8f), (.45f, .85f), .12f, Falls: true),
        ["clouds"] = new(.35f, .70f, .10f, (.6f, 1f), (.30f, .65f), (.5f, 1.5f), (.8f, 1.7f), (.50f, .85f), Falls: true),
        ["wind"] = new(.60f, .30f, .70f, (.7f, 1.3f), (.30f, .80f), (.7f, 1.6f), (.7f, 1.4f), (.50f, .90f), .25f, Falls: true),
        ["bubbles"] = new(.40f, .45f, .65f, (.6f, 1.1f), (.25f, .70f), (.6f, 1.5f), (.5f, 1.3f), (.45f, .85f), .20f, 12),
        ["dust"] = new(.30f, .30f, .60f, (.7f, 1.3f), (.30f, .85f), (.6f, 1.8f), (.7f, 1.6f), (.55f, 1f), .30f, 60),
        ["fireflies"] = new(.15f, .30f, .70f, (.8f, 1.4f), (.35f, .90f), (.6f, 1.5f), (.7f, 1.4f), (.70f, 1f), .25f, Dark: true),
        ["shooting"] = new(.50f, .25f, .03f, (.8f, 1.3f), (.25f, .80f), (.7f, 1.4f), (.8f, 1.5f), (.70f, 1f), 0, 20, Dark: true),
        ["stars"] = new(.20f, .30f, 0f, (.7f, 1.2f), (.35f, .90f), (.6f, 1.4f), (.7f, 1.4f), (.60f, 1f), Dark: true),
        ["petals"] = new(.30f, .40f, .80f, (.7f, 1.1f), (.20f, .65f), (.6f, 1.5f), (.6f, 1.3f), (.60f, .95f), .30f, Falls: true),
        ["sparks"] = new(.90f, .50f, .75f, (.7f, 1.3f), (.25f, .70f), (.6f, 1.3f), (.7f, 1.5f), (.60f, 1f), .20f, 15, Dark: true),
        ["lights"] = new(.40f, .40f, .30f, (.7f, 1.3f), (.30f, .80f), (.6f, 1.5f), (.6f, 1.5f), (.60f, 1f), Dark: true),
        ["shafts"] = new(.35f, .50f, .25f, (.5f, 1.1f), (.30f, .75f), (.5f, 1.6f), (.7f, 1.6f), (.50f, .90f), 0, 40),
        ["refractions"] = new(.50f, .60f, .20f, (.4f, .9f), (.30f, .75f), (.5f, 1.2f), (.7f, 1.6f), (.45f, .80f), 0, 90, Dark: true),
        ["neon"] = new(.85f, .70f, .20f, (.4f, .85f), (.25f, .75f), (.5f, 1.3f), (.6f, 1.3f), (.50f, .85f), 0, 40, Dark: true),
        ["ribbons"] = new(.60f, .60f, .22f, (.5f, 1f), (.30f, .85f), (.6f, 1.6f), (.7f, 1.5f), (.50f, .90f), 0, 30),
        ["veil"] = new(.30f, .60f, .08f, (.5f, 1.1f), (.30f, .80f), (.5f, 1.5f), (.8f, 1.6f), (.50f, .90f), 0, 14),
        ["leaks"] = new(.45f, .40f, .35f, (.5f, .95f), (.30f, .80f), (.6f, 1.6f), (.8f, 1.5f), (.50f, .90f), .12f, 50),
        ["window"] = new(.25f, .65f, 1f, (.5f, .9f), (.40f, .80f), (.6f, 1.2f), (.8f, 1.3f), (.70f, 1f)),
        ["drizzle"] = new(.30f, .45f, .72f, (.7f, 1.2f), (.30f, .75f), (.7f, 1.3f), (.7f, 1.2f), (.50f, .90f), .25f, Falls: true),
    };

    /// <summary>Quanto due effetti stanno bene insieme, da 1 a 3. Chi non compare non si accosta mai: neve e scintille, bolle e temporale.</summary>
    static readonly Dictionary<(string, string), int> Pairs = Read(
        "rain: glass3 storm3 fog2 clouds2 wind2 lights2 refractions1 leaks1 neon1",
        "glass: fog3 lights3 neon2 leaks2 storm2 refractions1 clouds1 snow1 shafts1 veil1",
        "storm: clouds3 wind3 fog2",
        "snow: fog2 wind2 lights2 clouds2 veil2 stars1 shafts1 leaks1",
        "fog: shafts3 dust3 fireflies2 lights2 clouds1 petals1 wind1 leaks1 stars1 veil1 sparks1",
        "clouds: wind3 shafts2 stars1 shooting1 petals1 leaks1 lights1",
        "wind: petals3 dust2 sparks1 leaks1 fireflies1 shafts1",
        "bubbles: refractions3 shafts2 ribbons2 lights2 leaks1 veil1",
        "dust: shafts3 leaks3 lights2 ribbons1 neon1 veil1 refractions1 stars1 fireflies1 petals1 sparks1",
        "fireflies: stars2 shafts1 petals1 shooting1 veil1 lights1",
        "shooting: stars3 veil2",
        "stars: veil3 neon1 ribbons1 lights1",
        "petals: leaks3 shafts2 lights2",
        "sparks: leaks2 neon2 shafts1 lights1",
        "lights: neon2 ribbons2 leaks2 veil1 shafts1 refractions1",
        "shafts: refractions1 leaks1",
        "refractions: ribbons2 veil1 leaks1",
        "neon: ribbons2",
        "ribbons: veil1 leaks1",
        "window: rain3 drizzle3 lights3 fog2 neon2 storm2 leaks2 snow1",
        "drizzle: glass3 fog3 lights2 clouds2 neon2 storm1 wind1 leaks1 shafts1 petals1");

    /// <summary>Effetti che su quel fondo sarebbero un doppione, o non avrebbero senso.</summary>
    static readonly (int Backdrop, string Kind)[] Clash = [(12, "clouds"), (12, "storm"), (16, "veil"), (17, "stars"), (17, "rain"), (17, "snow"), (17, "clouds"), (15, "stars"), (3, "shafts"), (5, "ribbons"), (13, "rain"), (13, "snow"), (13, "glass"), (13, "bubbles"), (18, "bubbles"), (19, "bubbles"), (14, "bubbles")];

    /// <summary>Quanto può essere piena l'immagine: oltre, il testo si perderebbe.</summary>
    public const float Full = 1.9f;
    const int Tries = 24;

    /// <summary>Quanti ascolti si ricordano, per non riproporre qualcosa che si è appena visto.</summary>
    public const int Remembered = 8;

    static Dictionary<(string, string), int> Read(params string[] rows)
    {
        var pairs = new Dictionary<(string, string), int>();
        foreach (var row in rows)
        {
            var (kind, others) = row.Split(": ") is [var k, var o] ? (k, o.Split(' ')) : throw new FormatException(row);
            foreach (var other in others) pairs[(kind, other[..^1])] = pairs[(other[..^1], kind)] = other[^1] - '0';
        }
        return pairs;
    }

    public static bool Clashes(int backdrop, string kind) => Clash.Contains((backdrop, kind));
    /// <summary>Quanto è energico un effetto, e quanto sta bene accanto a un altro, da 1 a 3; zero se non si accostano.</summary>
    public static float Pace(string kind) => Natures[kind].Energy;
    public static int Liking(string a, string b) => Pairs.GetValueOrDefault((a, b));

    /// <summary>Vero se un effetto si può aggiungere a quelli già scelti senza stonare e senza riempire troppo.</summary>
    /// <param name="paper">Fondo chiaro: ciò che è fatto di luce non si vedrebbe.</param>
    /// <param name="calm">Movimento ridotto: niente effetti che corrono.</param>
    /// <param name="full">Quanto può essere piena l'immagine.</param>
    public static bool Allows(IReadOnlyCollection<string> kinds, string kind, bool paper, bool calm, float full)
    {
        var n = Natures[kind];
        if (paper && n.Dark || calm && kind is "storm" or "shooting" or "wind" or "sparks" or "rain" or "drizzle") return false;
        if (kinds.Count > 0 && kinds.Sum(k => Natures[k].Weight) + n.Weight > full) return false;
        var pass = Effects.Find(kind)!.Pass;
        // Non più di due vapori né di due nugoli di particelle; di vetri bagnati ce n'è uno solo.
        return kinds.Count(k => Effects.Find(k)!.Pass == pass) < (pass == EffectPass.Glass ? 1 : 2) && kinds.All(k => Match(k, kind));
    }

    /// <summary>Vero se i due effetti si possono vedere insieme.</summary>
    public static bool Match(string a, string b) => Pairs.ContainsKey((a, b));

    /// <summary>Una composizione nuova per questa versione del brano, con uno stile diverso da quelli appena visti.</summary>
    /// <param name="recent">Le ultime composizioni, dalla più recente.</param>
    /// <param name="calm">Movimento ridotto: niente effetti che corrono.</param>
    /// <param name="settled">Vero se lo stile è stato appena scelto dall'utente: con lui resta il suo sfondo.</param>
    /// <param name="traits">Il carattere del brano; nullo, lo si ricava da ciò che si sa.</param>
    /// <param name="song">La sigla del brano, per non dargli lo stesso sfondo dell'ultima volta.</param>
    public static Take Compose(Variant variant, Features features, Patch? global, IReadOnlyList<Trace> recent, bool calm, bool settled = false, Traits? traits = null, string song = "")
    {
        var bare = variant.Copy();
        bare.Kept = null;
        traits ??= Traits.Of(features, [], 0, features.Energy);
        var plain = features with { Cover = null };            // per lo stile i colori non c'entrano: arrivano dalla copertina, quando c'è
        Take? best = null;
        float least = float.MaxValue;
        for (int attempt = 0; attempt < Tries && least >= .3f; attempt++)
        {
            var take = new Take { Seed = NewSeed(), Energy = features.Energy, Theme = features.Theme, Feeling = features.Mood?.Main ?? Feeling.Plain };
            bare.Take = take;
            var (look, style, _) = StyleLibrary.Generate(bare, plain, global);
            take.Style = style.Name;
            var rng = new Rng(Rng.Hash("atmosfera", take.Seed));
            if (!style.Custom) Accompany(take.Look, look, calm, ref rng);
            take = Scenario.Choose(take, style, bare, features, traits, global, 0, "", recent, song, calm, settled || style.Apart);
            bare.Take = take;
            var trace = Trace.Of(style.Name, StyleLibrary.Generate(bare, plain, global).Look);
            float near = 0;
            for (int i = 0; i < Math.Min(Remembered, recent.Count); i++)
            {
                // Con l'ultima non devono avere quasi nulla in comune; con le altre basta che non siano gli stessi effetti.
                float shared = trace.Shared(recent[i]);
                near = Math.Max(near, shared >= 1 ? 2 - .1f * i : i == 0 ? trace.Likeness(recent[i]) : .5f * trace.Likeness(recent[i]));
            }
            if (near < least) (best, least) = (take, near);
        }
        return best!;
    }

    public static ulong NewSeed() => (ulong)Random.Shared.NextInt64(1, 1L << 53);        // esatto anche per chi legge il JSON con numeri in virgola mobile

    /// <summary>Un'altra combinazione di effetti per l'aspetto che si vede adesso.</summary>
    public static List<Effect> Another(Look look, Style style, Traits traits, float energy, IReadOnlyList<Trace> recent, bool calm)
    {
        var rng = new Rng(NewSeed());
        List<Effect> made = [];
        // Chi lo chiede si aspetta di vedere altro: se escono gli stessi si riprova.
        for (int attempt = 0; attempt < Tries; attempt++)
        {
            made = Scenario.Air(look, style, look.Pick(P.Backdrop), traits, energy, "", recent, calm, ref rng);
            if (!made.Select(e => e.Kind).ToHashSet().SetEquals(look.Effects.Select(e => e.Kind))) break;
        }
        return made;
    }

    /// <summary>Regola gli effetti scelti e li mette in ordine, dal più lontano.</summary>
    public static List<Effect> Dose(List<string> kinds, float energy, bool calm, ref Rng rng)
    {
        float side = rng.Chance(.5f) ? 1 : -1, wind = rng.Chance(.3f) ? rng.Range(0, 4) : rng.Range(6, 26);
        string? front = null;
        foreach (var kind in kinds) if (!calm && front == null && rng.Chance(Natures[kind].Front)) front = kind;
        // Più effetti ci sono, più ognuno si fa leggero.
        float share = kinds.Count switch { <= 1 => 1, 2 => .93f, 3 => .84f, _ => .76f };
        var layers = new List<(float Place, Effect Layer)>();
        foreach (var kind in kinds)
        {
            var n = Natures[kind];
            var known = Effects.Find(kind)!;
            var layer = Effects.New(kind);
            layer.Amount = Between(n.Amount, ref rng); layer.Density = Between(n.Density, ref rng); layer.Size = Between(n.Size, ref rng);
            layer.Speed = MathF.Round(Between(n.Speed, ref rng) * (.7f + .6f * energy), 3);
            layer.Opacity = MathF.Round(Between(n.Opacity, ref rng) * share, 3);
            layer.Depth = Between((.15f, .9f), ref rng);
            // Ciò che cade e ciò che scorre vanno dalla stessa parte: è lo stesso vento.
            float angle = kind is "clouds" or "wind" or "fog" or "storm" ? side > 0 ? .3f * wind : 180 - .3f * wind : n.Falls ? -side * wind : rng.Range(-n.Lean, n.Lean);
            layer.Angle = known.Turns ? MathF.Round(angle) : 0;
            if (kind == front)
            {
                // Davanti alle parole passa un livello solo, rado e trasparente.
                layer.Front = true;
                (layer.Opacity, layer.Density, layer.Amount) = (MathF.Round(Math.Min(.5f, layer.Opacity * .6f), 3), MathF.Round(layer.Density * .55f, 3), Math.Min(1, layer.Amount));
            }
            layers.Add((n.Far + rng.Range(0, .22f), layer));
        }
        return [.. layers.OrderBy(l => l.Place).Select(l => l.Layer)];
    }

    /// <summary>Luce appena diversa da un ascolto all'altro. Le scelte dell'utente restano sopra a queste.</summary>
    static void Accompany(Patch patch, Look look, bool calm, ref Rng rng)
    {
        bool paper = Look.Luma(look.Color(P.Base)) >= .5f;
        patch.Set(P.Arc, .75f);
        patch.Set(P.Glow, look[P.Glow] * rng.Range(.8f, 1.25f));
        patch.Set(P.Vignette, look[P.Vignette] * rng.Range(.8f, 1.2f));
        if (!calm && rng.Chance(.35f)) patch.Set(P.PhotoLight, rng.Range(.2f, .65f));
        if (!paper && rng.Chance(.3f)) patch.Set(P.Bloom, rng.Range(.1f, .35f));
        if (!paper && !calm && rng.Chance(.18f)) patch.Set(P.Flare, rng.Range(.1f, .35f));
    }

    static float Between((float From, float To) range, ref Rng rng) => MathF.Round(rng.Range(range.From, range.To), 3);
}
