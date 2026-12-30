using System.Numerics;
using Strofa.Styles;

namespace Strofa.Scenes;

/// <summary>
/// Il margine che testo, barra audio e titolo non superano mai, nemmeno a metà di un movimento o con il suono al massimo.
/// Sfondi, particelle e paesaggi non lo guardano: quelli devono arrivare oltre i bordi.
/// </summary>
static class Safe
{
    /// <summary>Quanto sporge l'alone dalle lettere, rispetto al corpo: abbastanza perché il bordo dell'immagine non lo tagli in modo visibile.</summary>
    public const float Halo = .10f;

    public static float Edge(float width, float height, bool compact) => Math.Max(6, (compact ? .035f : .028f) * Math.Min(width, height));
    public static float Edge(in ViewSpec view) => Edge(view.Width, view.Height, view.Compact);

    /// <summary>Quanto spazio lascia attorno al testo il fondo dell'overlay, se c'è. Il velo ne vuole di più: si perde a poco a poco.</summary>
    public static float Air(Look look, in ViewSpec view) => !view.Compact || look.Pick(P.OverPlate) == 0 ? 0 : ((look.Pick(P.OverPlate) == 1 ? .09f : .03f) + .10f * look[P.OverPlateAir]) * Math.Min(view.Width, view.Height);

    /// <summary>Una misura che non supera mai un limite: rallenta nell'ultimo quinto, così il cursore che la regola cambia sempre qualcosa.</summary>
    public static float Soft(float want, float most)
    {
        float free = most * .8f, rest = most - free;
        return want <= free || rest <= 0 ? Math.Min(want, most) : most - rest * MathF.Exp((free - want) / rest);
    }
}

/// <summary>
/// Dove vanno oggetto e testo in un certo formato, in pixel. In orizzontale valgono le posizioni scelte, oppure il testo prende
/// lo spazio libero accanto all'oggetto; in verticale e nel quadrato ciò che starebbe di fianco passa sopra, e il testo prende tutta la larghezza.
/// </summary>
/// <param name="Half">Mezzo lato dell'oggetto.</param>
/// <param name="Text">Centro della zona del testo.</param>
/// <param name="Share">Quota della larghezza data al testo.</param>
/// <param name="Room">Altezza della zona del testo.</param>
/// <param name="Stacked">Vero se l'oggetto è sopra il testo.</param>
/// <param name="Floor">Fin dove arriva la scena: il fondo dello schermo, oppure la striscia che la barra audio tiene per sé mentre si canta.</param>
readonly record struct Stage(Vector2 Prop, float Half, Vector2 Text, float Share, float Room, bool Stacked, float Floor)
{
    /// <summary>Sotto questa distanza oggetto e testo sono voluti uno sull'altro.</summary>
    public const float Apart = .2f;

    /// <summary>Mezza larghezza e mezza altezza di ogni oggetto, rispetto al suo mezzo lato. L'ordine è quello di <see cref="Params.Props"/>.</summary>
    /// <summary>Da dove a dove, in orizzontale, il testo può andare senza finire sulla copertina. Se la si è voluta sotto al testo, o non resta posto, è tutto lo schermo.</summary>
    public (float From, float To) Free(Look look, float width)
    {
        int prop = look.Pick(P.Prop);
        if (prop == 0 || Stacked || look.Pick(P.PropWhen) != 0) return (0, width);
        float reach = Half * Extent(prop).X * 1.05f + (.0154f * 1.4f * look[P.Camera] + .004f) * width;
        var free = Text.X > Prop.X + reach ? (From: Prop.X + reach, To: width) : Text.X < Prop.X - reach ? (0, Prop.X - reach) : (0, width);
        return free.To - free.From < width * .25f ? (0, width) : free;
    }

    static readonly Vector2[] Extents = [default, new(1, 1), new(1, 1), new(1.15f, .78f), new(1.02f, .65f), new(.9f, .9f), new(1, 1), new(1, 1), new(.9f, .86f)];
    public static Vector2 Extent(int prop) => Extents[prop];

    /// <param name="alone">Vero se non c'è testo da mostrare: la copertina con il titolo prende il centro.</param>
    /// <param name="together">Vero per ciò che si vede insieme alla copertina anche quando lei compare solo a tratti: il cartello iniziale.</param>
    /// <param name="sung">Vero se il brano ha un testo: è per lui che la barra audio si tiene in basso.</param>
    public static Stage Of(Look look, float width, float height, bool alone = false, bool together = false, bool compact = false, bool sung = true)
    {
        float floor = alone || !sung ? height : height * (1 - Waves.Strip(look, compact));
        int prop = look.Pick(P.Prop);
        bool shares = prop > 0 && (together || look.Pick(P.PropWhen) == 0);
        float half = look[P.PropSize] * Math.Min(width, height) / 2, share = look[P.Width], tall = floor * .88f;
        if (floor < height) half = Math.Min(half, floor * .46f / Math.Max(.1f, Extent(prop).Y));
        float rim = Safe.Edge(width, height, compact);
        // Con titolo e avanzamento sotto, la copertina non è più solo un'immagine: l'insieme deve starci tutto.
        bool written = prop > 0 && !compact && (look.Pick(P.PropText) > 0 || look.Pick(P.PropBar) == 1);
        float block = Extent(prop).Y + .5f * (look.Pick(P.PropText) switch { 0 => .22f, 1 => .62f, _ => .80f });
        if (written) half = Safe.Soft(half, Math.Min((floor / 2 - rim) / block, (width / 2 - rim) / Extent(prop).X));
        bool beside = shares && look.Pick(P.PropBeside) == 1;
        Vector2 at = new(look[P.PropX] * width, look[P.PropY] * floor), text = new(look[P.PosX] * width, look[P.PosY] * floor);
        // La camera la sposta un poco da ogni lato, e una custodia che si gira diventa un po' più larga.
        Vector2 sway = new Vector2(.0154f * width, .011f * height) * (1.4f * look[P.Camera]);
        if (written) at = new(Within(at.X, half * Extent(prop).X * 1.05f + sway.X, width), Within(at.Y, half * block + sway.Y, floor));
        if (prop > 0 && alone && look.Pick(P.PropText) > 0) return new(new(width / 2, at.Y), half, text, share, tall, false, floor);
        if (shares && height >= width * .9f && (beside || Math.Abs(look[P.PropX] - look[P.PosX]) >= Apart))
            return new(new(width / 2, floor * .24f), Math.Min(half, Math.Min(floor * .15f, width * .34f)), new(width / 2, floor * .70f), Math.Max(share, .96f), floor * .50f, true, floor);
        if (!beside) return new(at, half, text, share, tall, false, floor);

        // Il testo sta dalla parte più larga, alla distanza scelta; se la copertina è enorme gli resta comunque un terzo dello schermo.
        const float Margin = .035f, Least = .33f;
        float edge = half * Extent(prop).X + look[P.PropGap] * width, side = at.X <= width / 2 ? 1 : -1;
        float from = side > 0 ? Math.Min(at.X + edge, width * (1 - Margin - Least)) : Math.Max(at.X - edge, width * (Margin + Least));
        float room = (side > 0 ? width * (1 - Margin) - from : from - width * Margin) * share;
        return new(at, half, new(from + side * room / 2, text.Y), room / width, tall, false, floor);

        float Within(float place, float size, float whole) => Math.Clamp(place, Math.Min(whole / 2, rim + size), Math.Max(whole / 2, whole - rim - size));
    }
}