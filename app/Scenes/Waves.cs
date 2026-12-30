using System.Numerics;
using Strofa.Styles;

namespace Strofa.Scenes;

/// <summary>
/// Dove e quanto si vede la barra audio in un istante. Accesa per scelta resta sempre: il testo le lascia una striscia in basso.
/// Altrimenti in primo piano compare dove non c'è voce, e lascia il posto al testo prima che riprenda; nello sfondo sta dietro a tutto il resto.
/// </summary>
/// <param name="Center">Centro del riquadro, in pixel.</param>
/// <param name="Half">Mezza misura del riquadro, in pixel.</param>
/// <param name="Edge">Quota centrale della misura occupata: le onde nascono dai suoi bordi. Positiva se davanti c'è la copertina, negativa se c'è il titolo, che va lasciato libero. In una figura rotonda, negativa vuol dire arco: solo la metà di sopra, con tutto il suono dentro.</param>
/// <param name="Square">Quanto il cerchio segue i lati della copertina: 1 attorno a un oggetto con i lati dritti, 0 quando ne è lontano.</param>
readonly record struct Waves(Vector2 Center, Vector2 Half, float Edge, float Opacity, float Square = 0)
{
    /// <summary>Una parte senza voce più breve di così resta vuota: le onde farebbero appena in tempo ad arrivare.</summary>
    public const double Shortest = 2.5;
    const double Enters = .9, Leaves = .5;

    // Forme, nell'ordine di P.Wave. Fino a Relief stanno in fila; le altre sono figure con un posto loro.
    public const int Blocks = 5, Relief = 6, Wheel = 7, Halo = 8, Hills = 9, Beams = 10, Ripples = 11, Horizon = 12;
    /// <summary>Una figura rotonda, che se può gira attorno alla copertina.</summary>
    public static bool Round(int kind) => kind is Wheel or Halo or Ripples;

    /// <summary>Fin dove arrivano forma e alone con il suono al massimo, in mezze altezze del riquadro. Lo stesso numero sta negli shader.</summary>
    public const float Reach = 1.04f;
    /// <summary>Aria tra il testo e la barra che gli sta sotto, in altezze di schermo.</summary>
    const float Gap = .010f;
    /// <summary>Altezza della striscia che serve alla barra, margine compreso, in altezze di schermo.</summary>
    static float Band(Look look, bool compact) => compact ? Safe.Soft(.055f + .25f * look[P.WaveSize], .42f) : Safe.Soft(.045f + .205f * look[P.WaveSize], .34f);

    public static bool Behind(Look look) => look.Pick(P.WavePlace) == 1;
    /// <summary>Accesa per scelta, oppure da sola: nei brani senza testo e, se fa parte dello sfondo, in tutti.</summary>
    /// <param name="sung">Vero se il brano ha un testo a tempo.</param>
    public static bool On(Look look, bool sung) => look.Pick(P.WaveWhen) is var when && (when is Always or Rests || when == 0 && (!sung || Behind(look)));
    /// <summary>L'overlay non ha uno sfondo: lì la barra è quella in primo piano. Può seguire il brano oppure esserci sempre, qualunque cosa faccia il visualizzatore.</summary>
    public static bool In(Look look, bool compact, bool sung) => compact ? look.Pick(P.OverWave) == OwnBar || look.Pick(P.OverWave) > 0 && look.Pick(P.WaveWhen) is var when && (when is Always or Rests || when == 0 && !sung) : On(look, sung);
    /// <summary>Scelta di P.OverWave: accesa nell'overlay anche quando nel brano è spenta.</summary>
    public const int OwnBar = 2;
    /// <summary>Scelte di P.WaveWhen: sempre, anche mentre si canta, oppure soltanto dove la voce tace.</summary>
    public const int Always = 1, Rests = 3;
    /// <summary>Vero se la barra in primo piano resta sullo schermo insieme al testo.</summary>
    public static bool Steady(Look look, bool compact, bool sung) => sung && (compact ? look.Pick(P.OverWave) == OwnBar || look.Pick(P.OverWave) > 0 && look.Pick(P.WaveWhen) == Always : look.Pick(P.WaveWhen) == Always && !Behind(look));

    /// <summary>Vero se una figura rotonda gira attorno alla copertina: altrimenti, insieme al testo, è un arco appoggiato in basso.</summary>
    static bool Around(Look look) => look.Pick(P.Prop) > 0 && look.Pick(P.PropWhen) < 2;

    /// <summary>
    /// Quanta parte dell'altezza, in basso, il testo lascia alla barra quando stanno insieme. Zero se gira attorno alla copertina, o se è stata spostata più in alto:
    /// lì passa dietro alle parole, e dietro di loro si abbassa.
    /// </summary>
    public static float Strip(Look look, bool compact)
    {
        if (!Steady(look, compact, true) || !compact && Round(look.Pick(P.Wave)) && Around(look) || !compact && look[P.WaveY] < -.04f) return 0;
        return Band(look, compact);
    }
    /// <summary>Vero se in un elenco la barra prende la riga della frase che manca. Se è stata spostata altrove quella riga torna ai tre puntini.</summary>
    public static bool Fills(Look look) => look.Pick(P.WaveWhen) == Rests && !Behind(look) && look.Pick(P.Wave) <= Relief && Math.Abs(look[P.WaveY]) < .02f && Math.Abs(look[P.WaveX]) < .02f;

    /// <param name="titled">Vero se titolo e artista stanno sotto la copertina: altrimenti all'inizio c'è un cartello, e le onde gli stanno sotto.</param>
    /// <param name="foot">Dal centro della copertina alla fine delle righe che le stanno sotto, in mezzi lati di copertina. Zero se non ce ne sono.</param>
    /// <param name="name">Mezza larghezza del cartello con il titolo, in pixel. Zero se non si vede.</param>
    /// <param name="drawn">Dove è disegnata la copertina, che si muove un poco con la camera. Nullo se adesso non si vede.</param>
    public static Waves At(Show show, Look look, in ViewSpec view, in Stage stage, bool titled, float foot, float name, double time, (Vector2 Center, Vector2 Half)? drawn = null)
    {
        bool alone = show.Lyrics.Lines.Length == 0, behind = Behind(look) && !view.Compact, steady = Steady(look, view.Compact, !alone);
        if (!In(look, view.Compact, !alone)) return default;
        var (from, to) = steady || behind && look.Pick(P.WaveWhen) != Rests ? (0, double.MaxValue) : show.Silence(time, view.Rows);
        if (time <= from || time >= to) return default;
        float opacity = Smooth((time - from) / Enters) * Smooth((to - time) / Leaves);

        var card = show.Window(Show.CardScene, 0, view.Compact);
        bool named = !steady && !titled && from <= card.From && card.To > card.From;
        int kind = look.Pick(P.Wave), prop = look.Pick(P.Prop);
        float width = view.Width, height = view.Height, size = look[P.WaveSize], wide = look[P.WaveWide], edge = 0;
        // Tutto ciò che si calcola qui sotto resta dentro questo margine, anche con il suono al massimo.
        float rim = Safe.Edge(view), band = Math.Max(rim, height * (Band(look, view.Compact) - Gap) - rim), most = (height / 2 - rim) / Reach;
        Vector2 center = new(width / 2, stage.Text.Y), half = new(width / 2 * wide, height * .16f * size);
        if (view.Compact)
        {
            center = new((view.Inset + width) / 2, height / 2);
            float across = (width - view.Inset) / 2 - rim;
            half = new(across * wide, Safe.Soft(height * .40f * size, most));
            if (Round(kind) && steady) { half = new(Math.Min(band / Reach, across)); (center.Y, edge) = (height - rim, kind == Ripples ? -.001f : -.42f); }
            else if (Round(kind)) { half = new(Math.Min(Safe.Soft(height * .46f * size, most), across)); edge = kind == Ripples ? 0 : .42f; }
            else if (steady) (half.Y, center.Y) = (band / 2 / Reach, height - rim - band / 2);
            else if (kind > Relief) half.Y = Math.Min(half.Y * 1.2f, height * .49f);
            if (named && name > 0)
            {
                // Qui sotto al titolo non c'è posto: le onde partono dai suoi lati, e si chiudono quando se ne va. Se è troppo lungo gli passano dietro, appena accennate.
                float share = name * 1.08f / half.X, gone = Smooth((time - card.To + Composer.ExitTime + Composer.ExitStagger) / (Composer.ExitTime + Composer.ExitStagger));
                if (share < .74f && kind <= Relief) edge = -share * (1 - gone); else opacity *= float.Lerp(.35f, 1, gone);
            }
            return new(center, half, edge, opacity);
        }

        // Copertina e righe sotto sono centrate insieme: la copertina da sola sta un po' più in alto.
        var cover = stage.Half * Stage.Extent(prop);
        float middle = stage.Prop.Y - Math.Max(0, foot * stage.Half - cover.Y) / 2;
        if (kind > Relief)
        {
            float square = 0, reach = 1;
            if (Round(kind))
            {
                bool around = Around(look);
                if (steady && Strip(look, false) > 0)
                {
                    // Sotto al testo non c'è posto per un cerchio intero, e tagliarlo a metà con il bordo dello schermo sarebbe un difetto: diventa un arco.
                    half = new(Math.Min(band / Reach, width / 2 - rim));
                    return new(new(Toward(width / 2, rim + half.X, width - rim - half.X, look[P.WaveX]), height - rim), half, kind == Ripples ? -.001f : -.43f, opacity);
                }
                float inner = 0, room = height * (kind == Ripples ? .34f : .15f) * size;
                if (around)
                {
                    var (at, extent) = drawn ?? (new(stage.Prop.X, middle), cover);
                    (center, inner, reach) = (at, Math.Max(extent.X, extent.Y) * (kind == Ripples ? .9f : 1.05f), Math.Max(extent.X, extent.Y));
                    if (kind != Ripples && prop is 3 or 4 or 5 or 8) square = 1;
                }
                else if (kind != Ripples) inner = room * .75f;
                // Il cerchio arriva al massimo fino al margine più vicino. Attorno alla copertina è l'anello a stringersi, da solo si rimpicciolisce tutto.
                float free = (Math.Min(Math.Min(center.X, width - center.X), Math.Min(center.Y, height - center.Y)) - rim) / Reach;
                if (around) room = Safe.Soft(room, Math.Max(height * .04f, free - inner));
                else { float whole = Safe.Soft(inner + room, free) / (inner + room); (inner, room) = (inner * whole, room * whole); }
                half = new(inner + room);
                edge = inner / half.Y;
                // Spostata verso un lato si rimpicciolisce quanto serve per restare intera.
                float far = Math.Min(half.Y * Reach, height * .2f) + rim, spare = Math.Max(0, half.Y - free);
                Vector2 put = new(Toward(center.X, Math.Min(center.X, far), Math.Max(center.X, width - far), look[P.WaveX]), Toward(center.Y, Math.Min(center.Y, far), Math.Max(center.Y, height - far), look[P.WaveY]));
                half = new(Math.Min(half.Y, (Math.Min(Math.Min(put.X, width - put.X), Math.Min(put.Y, height - put.Y)) - rim) / Reach + spare));
                return new(put, half, edge, opacity, square * (1 - Smooth(Vector2.Distance(put, center) / reach)));
            }
            else
            {
                half.Y = kind == Beams ? height * .5f * (.3f + .5f * size) : height * .25f * size;
                // Nascono dal fondo dello schermo; l'orizzonte, in primo piano, sta dove stava il testo.
                center.Y = kind == Horizon && !behind && !steady ? stage.Text.Y : height - half.Y;
                if (named && !behind && kind == Horizon) center.Y = Math.Max(center.Y, height - half.Y);
            }
            return new(new(Toward(center.X, 0, width, look[P.WaveX]), Toward(center.Y, Math.Min(half.Y, center.Y), height, look[P.WaveY])), half, edge, opacity);
        }

        bool covered = alone && titled;
        if (behind)
        {
            (center, half.Y) = (new(width / 2, height / 2), Safe.Soft(height * .30f * size, most));
            if (kind is Blocks or Relief) center.Y = height - half.Y * (kind == Relief ? .72f : 1);
        }
        else if (steady)
        {
            // Sotto al testo, da un lato all'altro dello schermo e sempre nello stesso posto.
            (half.Y, center) = (band / 2 / Reach, new(width / 2, height - rim - band / 2));
        }
        else if (show.Lists && !named && !alone)
        {
            // Nell'elenco le onde prendono la riga della frase che manca: le successive aspettano sotto.
            var lane = Lane.Of(view, stage, look, show.Lyrics.Second.Length > 0);
            float rest = lane.Body * Lane.Pause * size;
            center = new(lane.Left + lane.Width / 2, lane.Anchor + rest / 2);
            half = new(lane.Width / 2 * wide, rest * .62f);
        }
        else
        {
            bool shared = prop > 0 && look.Pick(P.PropWhen) == 0 && !named && stage.Share < .9f;
            if (covered) (center, half.Y) = (new(stage.Prop.X, middle), height * .20f * size);
            else if (shared) (center.X, half.X) = (stage.Text.X, width * stage.Share * .49f * wide);
            if (named)
            {
                (center.Y, half.Y) = (Math.Min(height * .84f, stage.Text.Y + height * .27f), Math.Min(half.Y, height * .20f));
                // Sotto la copertina, stringendosi se serve.
                float line = stage.Prop.Y + cover.Y, free = (height * .98f - line) / 1.8f;
                if (look[P.WaveY] == 0 && prop > 0 && center.Y > stage.Prop.Y && center.Y - half.Y * .7f < line && free > height * .04f)
                    (half.Y, center.Y) = (Math.Min(half.Y, free * size), line + Math.Min(half.Y, free * size) * .8f);
            }
        }
        float home = center.X, least = Math.Min(half.X, width * .2f) + rim;
        half.Y = Math.Min(half.Y, most);
        // Spostata di lato si stringe invece di uscire dallo schermo. Nello sfondo tacche e rilievo poggiano sul bordo in basso, e da lì possono solo salire.
        float down = Math.Min(half.Y * Reach, height * .2f) + rim, below = Math.Max(0, half.Y - (height - center.Y - rim) / Reach);
        center = new(Toward(center.X, Math.Min(center.X, least), Math.Max(center.X, width - least), look[P.WaveX]),
            behind ? Toward(center.Y, Math.Min(center.Y, down), Math.Max(center.Y, height - down), look[P.WaveY]) : Place(center.Y / height, look[P.WaveY], (half.Y * Reach + rim) / height) * height);
        if (covered && !behind && foot > 0)
        {
            // Titolo e avanzamento non si coprono: se sotto c'è posto, la barra ci passa in fretta e si ferma più in basso, dove si vede tutta.
            float tall = half.Y * Reach, low = middle + cover.Y - tall, high = middle + (foot + .10f) * stage.Half + tall, last = height - rim - tall;
            if (last > high && low > middle && center.Y > middle)
            {
                float past = float.Lerp(middle, last, .6f), before = past - Math.Min((high - low) / 1.5f, (past - middle) * .8f);
                center.Y = center.Y < before ? float.Lerp(middle, low, (center.Y - middle) / (before - middle))
                    : center.Y < past ? float.Lerp(low, high, (center.Y - before) / (past - before)) : float.Lerp(high, last, (center.Y - past) / (last - past));
            }
        }
        if (behind && kind is Blocks or Relief && look[P.WaveY] > 0)
        {
            // Appoggiata al bordo in basso non può scendere oltre: si abbassa la cima, e la base resta dov'è.
            float foothold = kind == Relief ? .72f : 1;
            half.Y *= float.Lerp(1, .3f, 2 * look[P.WaveY]);
            center.Y = height - half.Y * foothold;
        }
        else if (behind) half.Y = Math.Min(half.Y, Math.Min((center.Y - rim) / Reach, (height - center.Y - rim) / Reach + below));
        half.X = Math.Min(half.X, Math.Min(center.X, width - center.X) - rim);
        // Se parte da dietro la copertina, il suono nasce dai suoi lati: allontanandola torna a nascere dal centro, poco alla volta.
        if (covered && !behind) edge = Math.Min(.9f, cover.X / half.X) * (1 - Smooth((Math.Abs(center.Y - middle) - cover.Y) / half.Y)) * Math.Clamp(1 - Math.Abs(center.X - home) / Math.Max(1, cover.X), 0, 1);
        return new(center, half, edge, opacity);
    }

    /// <summary>Da un capo all'altro del cursore: a metà corsa il posto suo, agli estremi i due limiti. Nessun tratto resta senza effetto.</summary>
    static float Toward(float home, float low, float high, float shift) => shift < 0 ? float.Lerp(home, low, -2 * shift) : float.Lerp(home, high, 2 * shift);

    /// <summary>
    /// Ordinata del centro della barra, in altezze di schermo. A zero sta dove la scena la mette, più lontano conta solo la posizione scelta:
    /// in mezzo si passa dall'una all'altra senza salti. Verso i bordi rallenta, così non esce dallo schermo e l'ultimo tratto del cursore serve ancora.
    /// </summary>
    /// <param name="room">Quanto deve restare tra il centro e il bordo.</param>
    static float Place(float home, float shift, float room)
    {
        float most = Math.Max(0, .5f - room), off = Math.Clamp(home - .5f, -most, most);
        if (Math.Abs(off) > .1f) return Toward(.5f + off, .5f - most, .5f + most, shift);
        float at = shift + off * (1 - Smooth(Math.Abs(shift) / .2f)), free = Math.Max(2 * most - .5f, 0), over = Math.Abs(at) - free;
        if (over <= 0 || most - free < 1e-4f) return .5f + Math.Clamp(at, -most, most);
        return .5f + MathF.CopySign(free + (most - free) * (1 - MathF.Pow(1 - Math.Min(1, over / (.5f - free)), (.5f - free) / (most - free))), at);
    }

    static float Smooth(double x) { float t = (float)Math.Clamp(x, 0, 1); return t * t * (3 - 2 * t); }
}

/// <summary>Colonna dell'elenco, in pixel. La condividono la composizione delle frasi e le onde che ne prendono il posto.</summary>
/// <param name="Body">Corpo del testo.</param>
/// <param name="Anchor">Ordinata della frase corrente.</param>
/// <param name="Rest">Altezza della riga che occupa una pausa: tre puntini, oppure le onde.</param>
readonly record struct Lane(float Left, float Width, float Body, float Top, float Bottom, float Anchor, float Rest)
{
    /// <summary>Altezze in corpi di testo: di una riga e della barra audio che ne prende il posto.</summary>
    public const float LineHeight = 1.14f, Pause = 2.6f;

    /// <param name="voices">Vero se il brano ha una seconda voce, che ha bisogno di posto in basso.</param>
    public static Lane Of(in ViewSpec view, in Stage stage, Look look, bool voices)
    {
        float width = view.Width * stage.Share * .94f, body = Math.Min(view.Height * .068f, width * .088f) * look[P.Size] * view.Zoom;
        float left = Math.Clamp(stage.Text.X - width / 2, view.Width * .03f, Math.Max(view.Width * .03f, view.Width * .97f - width));
        float top = stage.Text.Y - stage.Room / 2, bottom = voices ? Math.Min(view.Height * .86f, stage.Text.Y + stage.Room / 2) : stage.Text.Y + stage.Room / 2;
        return new(left, width, body, top, bottom, top + (bottom - top) * .27f, body * (Waves.Fills(look) ? Pause * look[P.WaveSize] : LineHeight));
    }
}
