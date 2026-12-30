using System.Numerics;
using Strofa.Lyrics;
using Strofa.Styles;

namespace Strofa.Scenes;

/// <summary>Tutto ciò che serve a comporre una frase.</summary>
/// <param name="Edit">Modifiche fatte a questa sola frase: posizione, scala, rotazione, opacità.</param>
/// <param name="Words">Modifiche alle singole parole.</param>
sealed record Brief(LyricLine Line, SceneKind Kind, int Entrance, Look Look, ulong Seed)
{
    public LyricLine[] Before = [], After = [];
    public Patch? Edit;
    public Func<int, Patch?>? Words;
    /// <summary>Le vicine: quando comincia l'ultima parola della frase prima e quando attacca quella dopo.</summary>
    public Near Near = Near.None;
    /// <summary>Solo per l'elenco: quando si vede, da quando mostra i puntini della pausa, se continua un elenco e se un altro lo continua.</summary>
    public (double From, double To) Span;
    public double? Rest;
    public bool Follows, Goes;
    /// <summary>Ingresso e modifiche della frase precedente, che nell'elenco si vede ancora mentre cede il posto.</summary>
    public (int Entrance, Patch? Edit, Func<int, Patch?> Words) Past;
    /// <summary>Vero se il brano ha una seconda voce, che ha bisogno di posto in basso.</summary>
    public bool Voices;
    /// <summary>Vero se, dove la copertina sta sopra il testo, le frasi non devono mai salirci: quelle troppo alte si rimpiccioliscono.</summary>
    public bool Below;
}

/// <param name="Before">Attacco dell'ultima parola della frase precedente; meno infinito se non c'è.</param>
/// <param name="After">Attacco della frase successiva; infinito se non c'è.</param>
readonly record struct Near(double Before, double After)
{
    public static readonly Near None = new(double.NegativeInfinity, double.PositiveInfinity);
    public static Near Of(LyricLine[] lines, int i) => new(i > 0 ? lines[i - 1].Words[^1].Start : double.NegativeInfinity, i + 1 < lines.Length ? lines[i + 1].Start : double.PositiveInfinity);
}

/// <summary>Quando una frase si vede: da quando, fino a quando è intera, quando è sparita.</summary>
readonly record struct Stay(double From, double Exit, double To)
{
    public double Haste => (To - Exit) / (Composer.ExitTime + Composer.ExitStagger);
}

/// <summary>Trasforma una frase in una composizione. A parità di brano, testo, aspetto e formato il risultato è identico.</summary>
static class Composer
{
    public const double Lead = 0.32;      // quanto prima dell'attacco la scena può iniziare a muoversi
    public const double ExitTime = 0.42, ExitStagger = 0.20;
    /// <summary>Quanto prima dell'attacco può cominciare l'ingresso di una parola, se prima c'è silenzio.</summary>
    public const double Anticipation = 0.42;
    /// <summary>Due attacchi più vicini di così all'occhio sono uno solo: le parole si muovono insieme.</summary>
    const double Same = 0.03;
    /// <summary>Quanto dopo l'attacco della frase nuova la vecchia può essere ancora a metà, e il tempo minimo in cui si legge la sua ultima parola.</summary>
    const double Crossing = 0.06, Glimpse = 0.12;
    const float WordGap = 0.25f, LineHeight = 1.18f;

    /// <summary>La composizione che corrisponde a una voce di <see cref="P.Layout"/>, dopo «Automatica».</summary>
    public static SceneKind Chosen(int choice) => choice switch { 8 => SceneKind.Vertical, 9 => SceneKind.Sequence, _ => (SceneKind)(choice - 1) };
    /// <summary>Vero se un numero scritto in uno stile è una composizione per le frasi.</summary>
    public static bool Known(int kind) => kind is >= 0 and < (int)SceneKind.Card or (int)SceneKind.Vertical or (int)SceneKind.Sequence;

    /// <summary>
    /// Sceglie il layout di ogni frase una volta per tutto il brano. Un ritornello che torna riprende le stesse
    /// composizioni; due frasi vicine non usano mai la stessa, se lo stile ne ammette più di una.
    /// </summary>
    /// <param name="section">Che parte del brano è ogni frase, se la composizione deve tenerne conto: nel ritornello quelle più ampie, nella strofa quelle più raccolte.</param>
    public static SceneKind[] Direct(LyricLine[] lines, ulong seed, int[] kinds, Func<int, Passage>? section = null)
    {
        // Le frasi lunghe si leggono meglio in ordine.
        int[] calm = [.. kinds.Where(k => k is not ((int)SceneKind.Drift or (int)SceneKind.Block or (int)SceneKind.Column))];
        if (calm.Length == 0) calm = [(int)SceneKind.Threshold];
        int[] bold = kinds, quiet = kinds;
        if (section != null && kinds.Distinct().Count() > 2)
        {
            int[] order = [.. kinds.Distinct().OrderBy(Weight)];
            (quiet, bold) = (order[..^1], order[1..]);
        }
        return [.. Alternate(lines, seed, i => Able(lines[i], lines[i].Text.Length > 52 ? calm : section?.Invoke(i) is Passage.Chorus ? bold : section != null ? quiet : kinds)).Select(k => (SceneKind)k)];

        // In verticale stanno solo le scritture nate così; a gruppi si va solo quando si sa davvero quando comincia ogni parola.
        static int[] Able(LyricLine line, int[] all)
        {
            if (!all.Contains((int)SceneKind.Vertical) && !all.Contains((int)SceneKind.Sequence)) return all;
            bool upright = line.Text.Count(SongNames.Eastern) * 2 > line.Text.Count(char.IsLetter), timed = line.Words.Length > 2 && !line.Words.Any(w => w.Guess);
            var able = Array.FindAll(all, k => k != (int)SceneKind.Vertical || upright);
            able = Array.FindAll(able, k => k != (int)SceneKind.Sequence || timed);
            return able.Length > 0 ? able : [(int)SceneKind.Threshold];
        }

        static float Weight(int kind) => (SceneKind)kind switch { SceneKind.Block => 1, SceneKind.Drift => .8f, SceneKind.Sequence => .9f, SceneKind.Editorial => .6f, SceneKind.Vertical => .55f, SceneKind.Column => .5f, SceneKind.Threshold => .3f, _ => 0 };
    }

    /// <summary>Ingresso delle parole, frase per frase, con la stessa regola di alternanza.</summary>
    public static int[] Entrances(LyricLine[] lines, ulong seed, int[] entrances) => Alternate(lines, seed ^ 0x5EED, _ => entrances);

    static int[] Alternate(LyricLine[] lines, ulong seed, Func<int, int[]> choices)
    {
        // Una frase ripetuta subito dopo se stessa conta come diversa: cambia composizione, ma allo stesso modo a ogni ritornello.
        var keys = new string[lines.Length];
        for (int i = 0, run = 0; i < lines.Length; i++)
        {
            var text = lines[i].Text.ToLowerInvariant();
            run = i > 0 && keys[i - 1] == text + run ? run + 1 : 0;
            keys[i] = text + run;
        }
        var result = new int[lines.Length];
        var seen = new Dictionary<string, int>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (!seen.TryGetValue(keys[i], out int choice))
            {
                int before = i > 0 ? result[i - 1] : -1, after = i + 1 < lines.Length && seen.TryGetValue(keys[i + 1], out int next) ? next : -1;
                var all = choices(i);
                var free = Array.FindAll(all, c => c != before && c != after);
                if (free.Length == 0) free = Array.FindAll(all, c => c != before);
                if (free.Length == 0) free = all;
                seen[keys[i]] = choice = free[new Rng(Rng.Hash(keys[i], seed)).Next(free.Length)];
            }
            result[i] = choice;
        }
        return result;
    }

    public static Plan Compose(Brief brief, ViewSpec view, ITextMeasure measure)
    {
        var (line, kind, look) = (brief.Line, brief.Kind, brief.Look);
        ulong seed = Rng.Hash(line.Text, brief.Seed + (ulong)kind);
        var rng = new Rng(seed);
        var plan = new Plan { Kind = kind, View = view, Side = rng.Chance(.5f) ? 1 : -1, Seed = seed, Entrance = brief.Entrance };
        if (brief.Entrance == 0) plan.Entrance = kind switch { SceneKind.Vertical => 13, SceneKind.Sequence => 14, SceneKind.Column => 2, SceneKind.Editorial or SceneKind.Echo => 1, _ => 0 };

        // Si compone in una fascia larga quanto richiesto, poi si porta la composizione dove va.
        var stage = Stage.Of(look, view.Width, view.Height, compact: view.Compact);
        float share = view.Compact ? 1 : stage.Share, size = look[P.Size] * (view.Compact ? look[P.OverSize] : 1) * view.Zoom;
        var room = view with { Width = (view.Width - view.Inset) * share };
        var cased = Cased(Whole(line), look.Pick(P.Case), kind == SceneKind.Block);
        if (kind == SceneKind.List) { List(plan, view, stage, cased, brief, measure); return plan; }
        // Dove le parole vanno in posti diversi i segni di una parola giapponese viaggiano insieme.
        int[] first = [];
        if (kind is SceneKind.Drift or SceneKind.Editorial or SceneKind.Sequence) (cased, first) = Fused(cased, brief.Words);
        switch (kind)
        {
            case SceneKind.Drift: Drift(plan, room, cased, look, measure, ref rng); break;
            case SceneKind.Block: Block(plan, room, cased, look, measure, ref rng); break;
            case SceneKind.Editorial: Editorial(plan, room, cased, look, measure); break;
            case SceneKind.Vertical: Vertical(plan, room, cased, look, measure, size); break;
            case SceneKind.Sequence: Sequence(plan, room, cased, look, measure, ref rng, size); break;
            case SceneKind.Karaoke: Karaoke(plan, room, cased, brief, measure, size); break;
            default: Threshold(plan, room, cased, look, measure, size); break;
        }
        Mirror([.. plan.Items.Where(i => i.Context == 0)], line);
        if (first.Length > 0) foreach (var item in plan.Items) (item.Order, item.Through) = (first[item.Order], item.Order + 1 < first.Length ? first[item.Order + 1] - 1 : line.Words.Length - 1);
        bool sized = kind is SceneKind.Vertical or SceneKind.Sequence or SceneKind.Threshold or SceneKind.Column or SceneKind.Karaoke or SceneKind.Echo;      // qui il corpo cambia anche gli a capo
        // Intorno alle parole ferme resta anche il posto per la camera e per l'ingrandimento lento della frase.
        float margin = view.Compact ? Safe.Edge(view) + Safe.Air(look, view) : .055f * Math.Min(view.Width, stage.Floor);
        plan.Zone = view.Compact ? (view.Inset, view.Width) : stage.Free(look, view.Width);
        Vector2 middle = new(room.Width / 2, view.Height / 2);
        Vector2 target = view.Compact ? new(view.Inset + room.Width * look[P.OverX], stage.Floor * look[P.OverY]) : stage.Text;
        if (kind == SceneKind.Echo) target.Y = stage.Floor * (view.Compact ? .88f : stage.Stacked || look.Pick(P.Layout) == (int)SceneKind.List + 1 ? .93f : target.Y > stage.Floor * .62f ? .14f : .86f);
        Transform(plan, sized ? 1 : size, middle, target);
        if (look.Pick(P.Steady) == 1 && kind is SceneKind.Threshold or SceneKind.Drift or SceneKind.Block or SceneKind.Column or SceneKind.Editorial or SceneKind.Vertical)
        {
            // Cambia la forma della frase, non il punto in cui la si cerca con lo sguardo.
            var (l, r, t, b) = Bounds(plan.Items);
            Transform(plan, 1, new((l + r) / 2, (t + b) / 2), target);
        }
        if (view.Compact && kind != SceneKind.Echo && look.Pick(P.OverAlign) is 1 or 3)
        {
            // Il bordo della frase sta fermo, qualunque sia la sua lunghezza: si sa sempre dove cominciare a leggere.
            var (l, r, _, _) = Bounds(plan.Items);
            float free = (look[P.OverX] - .5f) * room.Width, to = look.Pick(P.OverAlign) == 1 ? view.Inset + margin + free - l : view.Width - margin + free - r;
            foreach (var item in plan.Items) item.Move(to, 0);
        }
        KeepInside(plan, view with { Height = stage.Floor }, margin, brief.Below && stage.Stacked ? stage.Text.Y - stage.Room / 2 + .02f * stage.Floor : 0);

        for (int i = 0; i < plan.Items.Length; i++)
            if (plan.Items[i].Context == 0 && brief.Words?.Invoke(plan.Items[i].Order) is { } patch) { Apply(plan.Items[i], patch, view); plan.Moved |= Shifts(patch); }
        if (brief.Edit is { } edit) { Apply(plan, edit, view); plan.Moved |= Shifts(edit); }
        var (left, right, top, bottom) = Bounds(plan.Items);
        plan.Center = new((left + right) / 2, (top + bottom) / 2);
        plan.Bottom = bottom;

        var stay = Window(line, kind, brief.Near);
        (plan.VisibleFrom, plan.ExitAt, plan.VisibleTo, plan.Lead, plan.Haste) = (stay.From, stay.Exit, stay.To, line.Start - stay.From, stay.Haste);
        Space(plan.Items.Where(i => i.Context == 0), plan.VisibleFrom, brief.Near.After);
        return plan;
    }

    /// <summary>Quanto prima dell'attacco si muove una frase: poco, se l'ultima parola di quella prima è appena stata cantata.</summary>
    internal static double Before(double start, double last) => Math.Clamp((start - last) * .8 + .06, .14, Lead);

    /// <summary>Da quando a quando una frase può essere sullo schermo, animazioni comprese.</summary>
    /// <param name="near">Le frasi vicine: se il canto non lascia respiro, lo scambio dura quello che c'è.</param>
    public static Stay Window(LyricLine line, SceneKind kind = SceneKind.Threshold, Near? near = null)
    {
        var (before, after) = near ?? Near.None;
        var last = line.Words[^1];
        double from = line.Start - Before(line.Start, before);
        // Nel karaoke una frase cede il posto alla successiva solo quando questa inizia, e con lo stesso passo: le due sono una colonna sola che sale.
        if (kind == SceneKind.Karaoke) return Of(line.End - Before(line.End, last.Start), Before(line.End, last.Start) / Lead);
        // Se c'è respiro la frase esce prima che entri la successiva; se il canto è continuo resta fino all'ultimo.
        double exit = Math.Max(last.Start + 0.30, Math.Min(Math.Max(last.End, line.End - 0.60), line.End - 0.25));
        // Se però a quel punto si canta già altro, la frase nuova ha la precedenza: la vecchia lascia leggere la sua ultima parola e se ne va in fretta.
        if (exit + ExitTime / 2 <= after + Crossing) return Of(exit, 1);
        // A metà strada deve essere già quando la nuova si legge: due frasi una sull'altra non ne fanno leggere nessuna.
        exit = Math.Min(exit, Math.Max(last.Start + Glimpse, after - Crossing));
        return Of(exit, Math.Clamp((after + Crossing / 3 - exit) / (ExitTime / 2), .2, 1));

        Stay Of(double exit, double haste) => new(from, exit, exit + (ExitTime + ExitStagger) * haste);
    }

    /// <summary>Quanto tempo ha ogni parola attorno a sé. Quelle che attaccano insieme contano per una.</summary>
    /// <param name="from">Da quando si vede la frase.</param>
    /// <param name="next">Attacco della frase successiva.</param>
    static void Space(IEnumerable<PlanItem> words, double from, double next)
    {
        var items = words.OrderBy(i => i.Start).ToArray();
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            double before = double.NegativeInfinity, after = double.PositiveInfinity;
            for (int k = i - 1; k >= 0; k--) if (item.Start - items[k].Start >= Same) { before = items[k].Start; break; }
            for (int k = i + 1; k < items.Length; k++) if (items[k].Start - item.Start >= Same) { after = items[k].Start; break; }
            if (double.IsInfinity(after)) after = Math.Max(next, item.Start + Same);
            item.Ahead = Math.Min(Anticipation, item.Start - Math.Max(before, Math.Max(from, item.Since - .13)));
            item.Room = Math.Min(2, after - item.Start);
        }
    }

    /// <summary>
    /// Una frase di cui la stima non sa indicare le parole arriva tutta insieme nell'istante in cui comincia, che è vero: una breve cascata e poi resta da leggere.
    /// Meglio di parole accese una per una al momento sbagliato. Le altre frasi restano come sono.
    /// </summary>
    static LyricLine Whole(LyricLine line)
    {
        if (!Lrc.Vague(line)) return line;
        double step = Math.Min(.30, .3 * (line.Words[^1].End - line.Start)) / line.Words.Length;
        return line with { Words = [.. line.Words.Select((w, i) => w with { Start = line.Start + step * i, End = line.Start + step * i + .18, Parts = null })] };
    }

    static LyricLine Cased(LyricLine line, int choice, bool block)
    {
        if (choice == 2 || choice == 0 && block) return line with { Words = Array.ConvertAll(line.Words, w => w with { Text = w.Text.ToUpperInvariant() }) };
        return choice == 3 ? line with { Words = Array.ConvertAll(line.Words, w => w with { Text = w.Text.ToLowerInvariant() }) } : line;
    }

    /// <summary>Il carattere come lo vuole l'aspetto. Senza uno sfondo di Strofa dietro, un tratto sottile scelto dal programma diventa medio.</summary>
    static FontSpec Weigh(FontSpec font, Look look, in ViewSpec view) =>
        font with { Weight = Math.Clamp(Math.Max(font.Weight, font.Supple && view.Clear ? 500 : 0) + (int)look[P.Weight], 100, 950), Tracking = look[P.Tracking], Tongue = look.Tongue };

    /// <summary>Cartello con titolo e artista, usato in apertura e quando il testo non c'è.</summary>
    public static Plan Card(string title, string artist, ViewSpec view, Look look, ITextMeasure measure, double from, double to, bool sung)
    {
        var plan = new Plan { Kind = SceneKind.Card, View = view, VisibleFrom = from, ExitAt = to, VisibleTo = to + ExitTime + ExitStagger };
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => new LyricWord(w, from, to, true)).ToArray();
        var stage = Stage.Of(look, view.Width, view.Height, together: true, compact: view.Compact, sung: sung);
        var room = view with { Width = view.Compact ? view.Width - view.Inset : view.Width * stage.Share };
        var items = Rows(words, room, Weigh(look.TextFont, look, view), measure, (view.Compact ? .34f : .13f) * view.Zoom, artist.Length > 0 ? .30f : .50f, 1, 6, LineHeight, out float size, out _);
        Mirror(items, null, title);
        if (artist.Length > 0 && items.Count > 0)
        {
            var font = Weigh(look.VoiceFont, look, view);
            var box = measure.Measure(artist, font);
            float small = Math.Min(size * .42f, room.Width * .8f / Math.Max(.1f, box.InkWidth));
            float bottom = items.Max(i => i.Bottom);
            items.Add(new PlanItem
            {
                Text = artist, Font = font, Box = box, Size = small, Word = new(artist, from, to, true), Order = items.Count, Row = 1, Voice = true,
                X = room.Width / 2 - (box.InkLeft + box.InkRight) / 2 * small, Y = bottom + size * .42f - box.InkTop * small,
            });
        }
        plan.Items = [.. items];
        Transform(plan, 1, new(room.Width / 2, view.Height / 2), view.Compact ? new(view.Inset + room.Width / 2, stage.Floor / 2) : stage.Text);
        plan.Zone = view.Compact ? (view.Inset, view.Width) : stage.Free(look, view.Width);
        KeepInside(plan, view with { Height = stage.Floor }, view.Compact ? Safe.Edge(view) + Safe.Air(look, view) : .06f * Math.Min(view.Width, stage.Floor));
        plan.Bottom = plan.Items.Max(i => i.Bottom);
        var (left, right, top, under) = Bounds(plan.Items);
        plan.Center = new((left + right) / 2, (top + under) / 2);
        return plan;
    }

    // ------------------------------------------------------------ righe: soglia, colonna, seconda voce

    static void Threshold(Plan plan, ViewSpec view, LyricLine line, Look look, ITextMeasure measure, float size)
    {
        bool column = plan.Kind == SceneKind.Column, echo = plan.Kind == SceneKind.Echo;
        var font = Weigh(column ? look.DisplayFont : echo ? look.VoiceFont : look.TextFont, look, view);
        float fill = look[P.Fill], tall = look[P.Leading];
        float tallest = column ? float.Lerp(.20f, .27f, fill) : echo ? .055f : view.Compact ? .44f : float.Lerp(.125f, .25f, fill), space = column ? .84f : echo ? .16f : view.Compact ? .86f : Math.Min(.86f, float.Lerp(.56f, .80f, fill) * Math.Max(1, size));
        // Colonna: una parola per riga, o poche se la frase è lunga.
        int least = column ? Math.Clamp(line.Words.Length, 1, view.Compact ? 2 : 6) : 1, most = view.Rows == 1 ? 1 : 6;
        plan.Items = [.. Rows(line.Words, view, font, measure, tallest * size, space, look.Pick(P.Align) / 2f, Math.Max(least, most), (column ? 1.0f : LineHeight) * tall, out _, out _, column ? least : 1, echo ? null : Cast(line, font, look, view))];
        foreach (var item in plan.Items) item.Voice = echo;
        if (!echo) Crown(plan.Items, line);
    }

    /// <summary>Distribuisce le parole nel numero di righe che permette il corpo più grande.</summary>
    /// <param name="align">0 a sinistra, .5 al centro, 1 a destra.</param>
    static List<PlanItem> Rows(LyricWord[] words, ViewSpec view, FontSpec font, ITextMeasure measure, float maxSize, float maxHeight, float align, int mostRows, float leading,
        out float size, out int rowCount, int leastRows = 1, Part[]? cast = null)
    {
        var raw = words.Select((w, i) => measure.Measure(w.Text, cast?[i].Font ?? font)).ToArray();
        var boxes = cast == null ? raw : [.. raw.Select((b, i) => { float s = cast[i].Scale; return new TextBox(b.Advance * s + cast[i].Before + cast[i].After, b.Baseline * s, b.InkLeft * s, b.InkTop * s, b.InkRight * s, b.InkBottom * s); })];
        // Alcune scritture sono più alte del latino: le righe si distanziano di conseguenza.
        if (cast == null) leading = Math.Max(leading, boxes.Max(b => b.Baseline - b.InkTop) + boxes.Max(b => b.InkBottom - b.Baseline) + .04f);
        float cap = MathF.Min(view.Height * maxSize, view.Width * .15f * Math.Max(1, maxSize / .125f * (view.Compact ? 0 : 1)));
        // Su una riga sola è quasi sempre la larghezza a decidere il corpo: chi la vuole più piccola deve poterla rimpicciolire lo stesso.
        float width = view.Width * (view.Compact ? .94f * (view.Rows == 1 ? Math.Min(1, maxSize / .44f) : 1) : .82f);
        size = 0; rowCount = 1;
        int[] best = [];
        int units = Units(words);
        if (units == 1 && words.Length > 6) units = words.Length;
        for (int rows = Math.Min(leastRows, units); rows <= Math.Min(mostRows, units); rows++)
        {
            var breaks = Balance(words, boxes, rows, out float widest);
            float fit = Math.Min(cap, Math.Min(width / widest, view.Height * maxHeight / Steps(breaks, rows).Sum()));
            if (fit <= size * 1.15f) continue;     // una riga in più deve valere un corpo decisamente maggiore
            size = fit; best = breaks; rowCount = rows;
        }

        var ends = new float[rowCount];
        float block = 0;
        for (int row = 0; row < rowCount; row++) block = Math.Max(block, ends[row] = RowWidth(words, boxes, From(row), To(row)) * size);
        var items = new List<PlanItem>(words.Length);
        var steps = Steps(best, rowCount);
        float down = cast == null ? 0 : -(steps.Sum() - steps[0]) / 2;
        for (int row = 0; row < rowCount; row++)
        {
            float x = (view.Width - block) / 2 + (block - ends[row]) * align;
            if (cast != null && row > 0) down += steps[row];
            float baseline = view.Height / 2 + (cast == null ? (row - (rowCount - 1) / 2f) * leading : down) * size + size * .24f;
            for (int i = From(row); i < To(row); i++)
            {
                items.Add(Item(words[i], cast?[i].Font ?? font, raw[i], size * (cast?[i].Scale ?? 1), x + (cast?[i].Before ?? 0) * size, baseline - boxes[i].Baseline * size, i, row));
                x += (boxes[i].Advance + (words[i].SpaceAfter ? WordGap : 0)) * size;
            }
        }
        return items;

        // Quanto scende ogni riga rispetto a quella sopra: con parole di misure diverse decide la più grande delle due righe, senza che si tocchino.
        float[] Steps(int[] breaks, int rows)
        {
            var result = new float[rows];
            (float Scale, float Under) above = default;
            for (int row = 0; row < rows; row++)
            {
                if (cast == null) { result[row] = leading; continue; }
                int from = row == 0 ? 0 : breaks[row - 1], to = row < breaks.Length ? breaks[row] : words.Length;
                float scale = cast[from..to].Max(c => c.Scale), over = 0, under = 0;
                for (int i = from; i < to; i++) (over, under) = (Math.Max(over, boxes[i].Baseline - boxes[i].InkTop + cast[i].Over), Math.Max(under, boxes[i].InkBottom - boxes[i].Baseline + cast[i].Under));
                result[row] = row == 0 ? Math.Max(leading * scale, over + under) : Math.Max(leading * (.74f * scale + .26f * above.Scale), over + above.Under + .05f);
                above = (scale, under);
            }
            return result;
        }

        int From(int row) => row == 0 ? 0 : best[row - 1];
        int To(int row) => row < best.Length ? best[row] : words.Length;
    }

    /// <summary>
    /// La parte di ogni parola: quella che comanda è più grande e nel carattere da titolo, articoli e preposizioni si fanno da parte, piccoli e nel carattere leggero.
    /// Il testo resta quello del brano, nell'ordine in cui si canta.
    /// </summary>
    static Part[]? Cast(LyricLine line, FontSpec font, Look look, in ViewSpec view)
    {
        float weigh = look[P.Weighty], leads = Math.Clamp(look[P.KeyScale], .7f, 1.6f);
        int mark = look.Pick(P.Mark);
        if (weigh <= 0 && mark == 0) return null;
        var (from, to) = Leading(line);
        FontSpec big = Weigh(look.DisplayFont, look, view), small = Weigh(look.VoiceFont, look, view);
        return [.. line.Words.Select((word, i) =>
        {
            if (i < from || i > to) return Minor(word.Text) ? new Part(weigh > .3f ? small : font, 1 - .42f * weigh) : new Part(font, 1);
            float scale = 1 + .42f * weigh * leads;
            var (aside, over, under) = MarkRoom(mark);
            return new Part(weigh > .3f ? big : font, scale, i == from ? aside * scale : 0, i == to ? aside * scale : 0, over * scale, under * scale);
        })];
    }

    /// <summary>Come si presenta una parola dentro la sua riga, e il posto in più che serve al segno che le sta attorno. Misure relative al corpo della riga.</summary>
    readonly record struct Part(FontSpec Font, float Scale, float Before = 0, float After = 0, float Over = 0, float Under = 0);

    /// <summary>Quanto sporge il segno sulla parola chiave: ai lati, sopra e sotto.</summary>
    static (float Aside, float Over, float Under) MarkRoom(int mark) => mark switch { 1 => (0, 0, .12f), 2 => (.13f, .09f, .09f), 3 => (.05f, 0, 0), _ => default };

    /// <summary>Segna la parola chiave: in giapponese sono più segni di fila.</summary>
    static void Crown(IReadOnlyList<PlanItem> items, LyricLine line)
    {
        var (from, to) = Leading(line);
        for (int i = from; i <= to; i++) items[i].Key = true;
    }

    static readonly HashSet<string> Small = [.. """
        il lo la i gli le l un uno una di a da in con su per tra fra e ed o od ma se che chi cui non mi ti si ci vi ne del della dei degli delle dello al allo alla ai agli alle dal dalla dai dalle nel nella nei nelle sul sulla
        sui sulle come mio mia tuo tua suo sua sono sei ho hai ha poi
        the a an of to in on at by for and or but if is are am was were be been i im you he she it its we they me my your his her our their this that with from as so do does did not no than then there oh ooh yeah
        el los las unos unas y por para que de del se su tu te es soy en mas pero como
        les des du et ou un une dans sur par pour qui je j il elle nous vous on ne pas sa son mon ma ton ta au aux est ce
        der die das ein eine und oder im am auf mit von zu ist ich er sie es wir ihr nicht den dem
        os as um uma em no na do da dos das com eu
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Articoli, preposizioni, pronomi e particelle: tengono insieme la frase, ma non la portano.</summary>
    internal static bool Minor(string word)
    {
        if (word.Any(SongNames.Eastern)) return word.Count(char.IsLetter) <= 2 && word.All(c => Hiragana(c) || !char.IsLetter(c));
        return Small.Contains(SongNames.Fold(word));
    }

    static float RowWidth(LyricWord[] words, TextBox[] boxes, int from, int to)
    {
        float width = 0;
        for (int i = from; i < to; i++) width += boxes[i].Advance + (i + 1 < to && words[i].SpaceAfter ? WordGap : 0);
        return width;
    }

    /// <summary>Divide le parole in righe rendendo minima la più larga. Restituisce gli indici di inizio dalla seconda riga in poi.</summary>
    internal static int[] Balance(LyricWord[] words, TextBox[] boxes, int rows, out float widest)
    {
        int n = words.Length;
        var cost = new float[rows + 1, n + 1];
        var from = new int[rows + 1, n + 1];
        for (int r = 0; r <= rows; r++) for (int i = 0; i <= n; i++) cost[r, i] = float.MaxValue;
        cost[0, 0] = 0;
        // Se servono più righe di quante parole ci sono si spezza dove capita: meglio così che un testo troppo piccolo.
        var joined = Joined(words);
        if (rows > joined.Count(j => !j)) joined = new bool[n];
        // Riempiendo le righe una dopo l'altra nessuna supera la media più una parola: oltre questa larghezza non serve provare.
        float most = 0;
        for (int i = 0, start = 0; i < n; i++)
        {
            if (!joined[i]) start = i;
            most = Math.Max(most, start == i ? boxes[i].Advance + WordGap : RowWidth(words, boxes, start, i + 1) + WordGap);
        }
        most = (most + RowWidth(words, boxes, 0, n) / rows) * 1.01f;
        for (int r = 1; r <= rows; r++)
            for (int start = r - 1; start < n; start++)
            {
                if (joined[start] || cost[r - 1, start] == float.MaxValue) continue;
                float before = 0;                     // larghezza fino alla parola precedente, spazio compreso
                for (int end = start + 1; end <= n && before <= most; end++)
                {
                    float worst = Math.Max(cost[r - 1, start], before + boxes[end - 1].Advance);
                    if (worst < cost[r, end] && (end == n || !joined[end])) { cost[r, end] = worst; from[r, end] = start; }
                    before += boxes[end - 1].Advance + (words[end - 1].SpaceAfter ? WordGap : 0);
                }
            }
        widest = Math.Max(.01f, cost[rows, n]);
        var breaks = new int[rows - 1];
        for (int r = rows, end = n; r > 1; r--) breaks[r - 2] = end = from[r, end];
        return breaks;
    }

    // ------------------------------------------------------------ karaoke con frasi vicine

    static void Karaoke(Plan plan, ViewSpec view, LyricLine line, Brief brief, ITextMeasure measure, float size)
    {
        var look = brief.Look;
        var font = Weigh(look.TextFont, look, view);
        float align = look.Pick(P.Align) / 2f;
        int around = view.Rows == 2 ? 1 : look.Pick(P.Context);
        plan.ContextScale = .56f;
        var items = Rows(line.Words, view, font, measure, (view.Compact ? .30f : .105f) * size, around > 0 ? .44f : .8f, align, 6, LineHeight, out float main, out _);
        Crown(items, line);
        float top = items.Min(i => i.Top), bottom = items.Max(i => i.Bottom), small = main * plan.ContextScale, gap = main * .62f;
        plan.StepAfter = bottom - view.Height / 2 + gap + small * .5f;
        plan.StepBefore = view.Height / 2 - top + gap + small * .5f;

        float edgeUp = top - gap, edgeDown = bottom + gap;
        for (int k = 0; k < around; k++)
        {
            if (k < brief.Before.Length) edgeUp = Neighbour(brief.Before[k], -1, edgeUp) - gap * .8f;
            if (k < brief.After.Length) edgeDown = Neighbour(brief.After[k], 1, edgeDown) + gap * .8f;
        }
        plan.Items = [.. items];

        float Neighbour(LyricLine near, int side, float edge)
        {
            var words = Cased(near, look.Pick(P.Case), false).Words;
            var room = view with { Height = view.Height };
            var row = Rows(words, room, font, measure, small / view.Height, .3f, align, 2, LineHeight, out _, out _);
            Mirror(row, near);
            float shift = side < 0 ? edge - row.Max(i => i.Bottom) : edge - row.Min(i => i.Top);
            foreach (var item in row) { item.Move(0, shift); item.Context = side; item.Row = 100 * side + item.Row; items.Add(item); }
            return side < 0 ? row.Min(i => i.Top) : row.Max(i => i.Bottom);
        }
    }

    // ------------------------------------------------------------ elenco che scorre

    /// <summary>Pausa del canto da cui compaiono i puntini, e quanto dopo l'ultima parola.</summary>
    public const double LongRest = 4.5, RestAfter = .7;
    const string Dot = "•";
    /// <summary>Posto dei puntini nell'elenco: non sono una frase.</summary>
    public const int Pause = int.MinValue;

    static void List(Plan plan, ViewSpec view, Stage stage, LyricLine line, Brief brief, ITextMeasure measure)
    {
        var look = brief.Look;
        var font = Weigh(look.TextFont, look, view);
        var (left, width, body, top, bottom, anchor, pause) = Lane.Of(view, stage, look, brief.Voices);
        float align = look.Pick(P.Align) / 2f, leading = body * Lane.LineHeight;
        var items = new List<PlanItem>();
        var (height, offset, origin) = (new List<float>(), new List<int>(), new List<float>());
        var roll = plan.Roll = new Roll
        {
            Height = [], Offset = [], Origin = [], Gap = body * .62f, Anchor = anchor, Top = top, Bottom = bottom, Axis = left + width * align,
            StepAt = line.Start - Before(line.Start, brief.Near.Before), Enters = !brief.Follows, Leaves = !brief.Goes,
        };
        for (int k = Math.Min(2, brief.Before.Length); k > 0; k--) Add(Cased(Whole(brief.Before[k - 1]), look.Pick(P.Case), false), -k);
        roll.Before = offset.Count - 1;
        if (brief.Rest is { } rest)
        {
            roll.Dots = offset.Count;
            var box = measure.Measure(Dot, font);
            float big = body * 1.9f, step = body * .62f;
            for (int k = 0; k < 3 && !Waves.Fills(look); k++)      // con le onde la riga resta libera per loro
            {
                double from = double.Lerp(rest, roll.StepAt, k / 3.0), to = double.Lerp(rest, roll.StepAt, (k + 1) / 3.0);
                var dot = Item(new(Dot, from, to, false), font, box, big, 0, 0, k, 0);
                (dot.Slot, dot.Context) = (roll.Dots, 100);
                dot.Move(left + (width - 2.6f * step) * align + step * (k + .3f) - (dot.Left + dot.Right) / 2, anchor + leading / 2 - (dot.Top + dot.Bottom) / 2);
                items.Add(dot);
            }
            height.Add(pause); offset.Add(Pause); origin.Add(anchor);
        }
        roll.Here = offset.Count;
        Add(line, 0);
        for (int k = 0; k < Math.Min(5, brief.After.Length); k++) Add(Cased(brief.After[k], look.Pick(P.Case), false), k + 1);
        (roll.Height, roll.Offset, roll.Origin, plan.Items) = ([.. height], [.. offset], [.. origin], [.. items]);

        (plan.VisibleFrom, plan.VisibleTo) = brief.Span;
        plan.ExitAt = plan.VisibleTo - ExitTime - ExitStagger;
        (plan.Lead, roll.Room) = (line.Start - roll.StepAt, plan.VisibleTo - roll.StepAt);
        Space(items.Where(i => i.Context == 0), roll.StepAt, brief.Near.After);
        if (roll.Before >= 0) Space(items.Where(i => i.Context == -1), double.NegativeInfinity, line.Start);
        // Quando attacca la seconda parola la colonna è già al suo posto: chi legge non insegue una riga che scorre.
        roll.Room = Math.Min(roll.Room, (plan.Lead + items.First(i => i.Context == 0).Room) / Roll.Length * Roll.Usual);
        plan.Center = stage.Text;
        plan.Bottom = bottom;

        Finish(line, 0, brief.Edit, brief.Words);
        if (roll.Before >= 0)
        {
            Finish(brief.Before[0], -1, brief.Past.Edit, brief.Past.Words);
            (roll.PastEntrance, roll.PastSide) = (brief.Past.Entrance, new Rng(Rng.Hash(brief.Before[0].Text, brief.Seed + (ulong)SceneKind.List)).Chance(.5f) ? 1 : -1);
        }

        void Finish(LyricLine text, int place, Patch? edit, Func<int, Patch?>? edits)
        {
            var mine = items.Where(i => i.Context == place).ToArray();
            var from = Array.ConvertAll(mine, i => (Middle(i), i.Size));
            Crown(mine, text);
            foreach (var item in mine) if (edits?.Invoke(item.Order) is { } patch) Apply(item, patch, view);
            if (edit != null) Apply(mine, edit, view);
            for (int i = 0; i < mine.Length; i++) (mine[i].Shift, mine[i].Grow) = (Middle(mine[i]) - from[i].Item1, mine[i].Size / from[i].Size);
        }

        void Add(LyricLine text, int place)
        {
            var words = text.Words;
            var boxes = Array.ConvertAll(words, w => measure.Measure(w.Text, font));
            // Meno righe possibile al corpo dell'elenco; oltre quattro, o con una parola più larga della colonna, si riduce il corpo.
            int rows = 1;
            var breaks = Balance(words, boxes, rows, out float widest);
            while (widest * body > width && rows < Math.Min(4, Units(words))) breaks = Balance(words, boxes, ++rows, out widest);
            float own = Math.Min(body, width / widest);
            // Alcune scritture sono più alte del latino: le righe si distanziano di conseguenza.
            float tallest = boxes.Max(b => b.InkHeight), pitch = Math.Max(leading, tallest * own * 1.06f);
            for (int row = 0; row < rows; row++)
            {
                int from = row == 0 ? 0 : breaks[row - 1], to = row < breaks.Length ? breaks[row] : words.Length;
                float x = left + (width - RowWidth(words, boxes, from, to) * own) * align, baseline = anchor + pitch * (row + .5f) + own * .26f;
                for (int i = from; i < to; i++)
                {
                    var item = Item(words[i], font, boxes[i], own, x, baseline - boxes[i].Baseline * own, i, row);
                    (item.Slot, item.Context) = (offset.Count, place);
                    items.Add(item);
                    x += (boxes[i].Advance + (words[i].SpaceAfter ? WordGap : 0)) * own;
                }
            }
            Mirror(items[^words.Length..], text);
            height.Add(rows * pitch); offset.Add(place); origin.Add(anchor);
        }
    }

    /// <summary>Titolo e artista sotto la copertina. Le misure sono relative al suo centro; <see cref="Plan.Bottom"/> dice dove va la barra.</summary>
    /// <param name="extent">Mezza larghezza e mezza altezza della copertina, in pixel.</param>
    /// <param name="artist">Vuoto se si mostra solo il titolo.</param>
    public static Plan Badge(string title, string artist, Vector2 extent, bool centred, Look look, ITextMeasure measure)
    {
        var plan = new Plan { Kind = SceneKind.Badge, View = new(0, 0, false) };
        var items = new List<PlanItem>();
        float half = extent.X, width = half * 2, y = extent.Y + half * (title.Length > 0 ? .27f : .17f);
        // Impact è fatto per i manifesti: in piccolo si impasta. Se l'ha scelto il programma, la didascalia prende il carattere che lo accompagna.
        var own = look.TextFont is { Supple: true, Family: "Impact" } ? look.VoiceFont : look.TextFont;
        var heavy = own with { Weight = Math.Clamp(own.Weight + 100, 600, 800), Tracking = 0, Tongue = look.Tongue };
        var light = own with { Weight = 400, Tracking = 0, Tongue = look.Tongue };
        foreach (var row in Lines(title, heavy, half * .165f, 2)) Put(row, heavy, half * .165f, false, .21f);
        foreach (var row in Lines(artist, light, half * .125f, 1)) Put(row, light, half * .125f, true, .19f);
        plan.Items = [.. items];
        plan.Bottom = y - half * (title.Length > 0 ? .02f : 0);
        return plan;

        void Put(string text, FontSpec font, float size, bool voice, float step)
        {
            var box = measure.Measure(text, font);
            items.Add(new PlanItem { Text = text, Font = font, Box = box, Size = size, Voice = voice, X = centred ? -box.Advance * size / 2 : -half, Y = y - box.Baseline * size, Order = items.Count, Row = items.Count });
            y += half * step;
        }

        // Un titolo lungo va a capo una volta, poi si taglia con i puntini.
        List<string> Lines(string text, FontSpec font, float size, int most)
        {
            var result = new List<string>();
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int at = 0; at < words.Length && result.Count < most;)
            {
                string row = words[at++];
                while (at < words.Length && Fits(row + " " + words[at])) row += " " + words[at++];
                bool cut = at < words.Length && result.Count == most - 1;
                if (cut || !Fits(row)) { while (row.Length > 1 && !Fits(row + "…")) row = row[..^1]; row = row.TrimEnd() + "…"; }
                result.Add(row);
            }
            return result;
            bool Fits(string row) => measure.Measure(row, font).Advance * size <= width;
        }
    }

    // ------------------------------------------------------------ pagina di rivista

    static void Editorial(Plan plan, ViewSpec view, LyricLine line, Look look, ITextMeasure measure)
    {
        int key = KeyWord(line);
        bool tall = view.Height > view.Width;
        var big = Weigh(look.DisplayFont, look, view);
        var fine = Weigh(look.VoiceFont, look, view);
        var box = measure.Measure(line.Words[key].Text, big);
        float size = Math.Min(view.Width * (tall ? .80f : float.Lerp(.60f, .80f, look[P.Fill])) / box.InkWidth, view.Height * (view.Compact ? .46f : float.Lerp(.27f, .42f, look[P.Fill])) / Math.Max(.3f, box.InkHeight)) * Math.Min(1.25f, look[P.KeyScale]);
        size = Math.Min(size, view.Width * .86f / box.InkWidth);
        float small = Math.Clamp(size * .26f, view.Height * (view.Compact ? .15f : .040f), view.Height * (view.Compact ? .24f : .066f));

        var items = new List<PlanItem>();
        var main = Item(line.Words[key], big, box, size, 0, 0, key, 1);
        main.Key = true;
        main.Move(-main.Left, view.Height * .5f - (main.Top + main.Bottom) / 2);
        items.Add(main);
        float indent = plan.Side > 0 ? 0 : (main.Right - main.Left) * .34f, measureWide = Math.Max(view.Width * .34f, (main.Right - main.Left) * .8f);
        Column(0, key, main.Top - small * .75f, true, 0);
        Column(key + 1, line.Words.Length, main.Bottom + small * .75f, false, indent);
        items.Sort((a, b) => a.Order.CompareTo(b.Order));
        plan.Items = [.. items];
        var (left, right, _, _) = Bounds(plan.Items);
        // Margine a sinistra più stretto del destro: la composizione pende, non sta al centro.
        float free = view.Width - (right - left), pull = free * (look.Pick(P.Align) switch { 0 => .22f, 2 => .78f, _ => plan.Side > 0 ? .34f : .5f }) - left;
        foreach (var item in plan.Items) item.X += pull;

        void Column(int from, int to, float edge, bool above, float x)
        {
            var rows = new List<List<PlanItem>> { new() };
            float at = 0;
            for (int i = from; i < to; i++)
            {
                var b = measure.Measure(line.Words[i].Text, fine);
                if (at > 0 && at + b.Advance * small > measureWide) { rows.Add([]); at = 0; }
                rows[^1].Add(Item(line.Words[i], fine, b, small, x + at, 0, i, above ? 0 : 2));
                at += (b.Advance + (line.Words[i].SpaceAfter ? WordGap : 0)) * small;
            }
            if (from >= to) return;
            float leading = small * 1.22f, first = above ? edge - (rows.Count - 1) * leading : edge + small * .72f;
            for (int r = 0; r < rows.Count; r++)
                foreach (var item in rows[r]) { item.Y = first + r * leading - item.Box.Baseline * small; item.Voice = true; items.Add(item); }
        }
    }

    // ------------------------------------------------------------ parole in profondità

    static void Drift(Plan plan, ViewSpec view, LyricLine line, Look look, ITextMeasure measure, ref Rng rng)
    {
        int key = KeyWord(line);
        FontSpec text = Weigh(look.TextFont, look, view), voice = Weigh(look.VoiceFont, look, view);
        var keyFont = rng.Chance(.35f) ? voice with { Weight = 600 } : Weigh(look.DisplayFont, look, view);
        var keyBox = measure.Measure(line.Words[key].Text, keyFont);
        bool tall = view.Height > view.Width;
        float share = line.Words.Length == 1 ? .60f : rng.Range(tall ? .62f : .38f, tall ? .84f : .58f);
        share = Math.Min(.88f, share + .20f * look[P.Fill]);
        float keySize = Math.Min(view.Width * share / keyBox.InkWidth, view.Height * (view.Compact ? .46f : float.Lerp(.30f, .42f, look[P.Fill])) / Math.Max(.3f, keyBox.InkHeight)) * look[P.KeyScale];
        bool open = rng.Chance(.5f);              // vero: le parti si allontanano verso i bordi; falso: composizione raccolta

        var items = new List<PlanItem>(line.Words.Length);
        var main = Item(line.Words[key], keyFont, keyBox, keySize, 0, 0, key, 0);
        main.Key = true;
        main.Move(view.Width * (.5f + plan.Side * rng.Range(.00f, .07f)) - (main.Left + main.Right) / 2, view.Height * rng.Range(.47f, .55f) - (main.Top + main.Bottom) / 2);
        items.Add(main);

        float small = Math.Clamp(keySize * rng.Range(.28f, .38f), view.Height * (view.Compact ? .16f : .062f), view.Height * (view.Compact ? .26f : .098f));
        var smallFont = keyFont.Italic ? text : rng.Chance(.4f) ? voice : text with { Weight = Math.Min(text.Weight, view.Clear ? 500 : 400) };

        float edge = main.Top;
        int group = 1;
        foreach (var (from, to) in Chunks(line.Words, 0, key).AsEnumerable().Reverse()) edge = Place(from, to, above: true, edge, ref rng).Top;
        edge = main.Bottom;
        foreach (var (from, to) in Chunks(line.Words, key + 1, line.Words.Length)) edge = Place(from, to, above: false, edge, ref rng).Bottom;

        items.Sort((a, b) => a.Order.CompareTo(b.Order));
        plan.Items = [.. items];
        Separate(plan.Items, view.Height * .018f);

        (float Top, float Bottom) Place(int from, int to, bool above, float limit, ref Rng rng)
        {
            var boxes = new TextBox[to - from];
            float width = 0, top = float.MaxValue, bottom = float.MinValue;
            for (int i = from; i < to; i++)
            {
                var b = boxes[i - from] = measure.Measure(line.Words[i].Text, smallFont);
                width += b.Advance + (i + 1 < to && line.Words[i].SpaceAfter ? WordGap : 0);
                top = Math.Min(top, b.InkTop - b.Baseline); bottom = Math.Max(bottom, b.InkBottom - b.Baseline);
            }
            float size = Math.Min(small, view.Width * .7f / width);
            float gap = view.Height * (open ? rng.Range(.05f, .10f) : rng.Range(.022f, .04f)) * (view.Compact ? .8f : 1);
            float baseline = above ? limit - gap - bottom * size : limit + gap - top * size;

            // Sopra si parte dal lato d'ingresso, sotto si chiude dal lato opposto: l'occhio attraversa la composizione.
            float side = above ? -plan.Side : plan.Side;
            if (group > 2) side = -side;
            float pull = open ? view.Width * rng.Range(.05f, .13f) : view.Width * rng.Range(-.01f, .03f);
            float x = side < 0 ? main.Left - pull : main.Right + pull - width * size;
            float depth = open ? rng.Range(.55f, 1.5f) : rng.Range(.8f, 1.2f), angle = open ? rng.Range(-.035f, .035f) : 0;
            float middle = x + width * size / 2;
            for (int i = from; i < to; i++)
            {
                var b = boxes[i - from];
                var item = Item(line.Words[i], smallFont, b, size, x, baseline - b.Baseline * size, i, group);
                item.Depth = depth;
                item.Angle = angle;
                item.Y += (x + b.Advance * size / 2 - middle) * MathF.Tan(angle);
                items.Add(item);
                x += (b.Advance + (line.Words[i].SpaceAfter ? WordGap : 0)) * size;
            }
            group++;
            return (baseline + top * size, baseline + bottom * size);
        }
    }

    /// <summary>Gruppi di poche parole, senza lasciare da sola una parola di una o due lettere.</summary>
    static List<(int From, int To)> Chunks(LyricWord[] words, int from, int to)
    {
        var result = new List<(int, int)>();
        for (int start = from; start < to;)
        {
            int end = start, letters = 0;
            while (end < to && end - start < 4 && (letters < 13 || words[end].Text.Length <= 2)) letters += words[end++].Text.Length;
            if (to - end == 1 && words[end].Text.Length <= 3) end++;
            result.Add((start, end));
            start = end;
        }
        return result;
    }

    // ------------------------------------------------------------ blocco giustificato

    static void Block(Plan plan, ViewSpec view, LyricLine line, Look look, ITextMeasure measure, ref Rng rng)
    {
        var font = Weigh(look.DisplayFont, look, view);
        var words = line.Words;
        var boxes = Array.ConvertAll(words, w => measure.Measure(w.Text, font));
        bool tall = view.Height > view.Width;
        int letters = words.Sum(w => w.Text.Length);
        var (first, last) = Leading(line);
        var (_, over, under) = MarkRoom(look.Pick(P.Mark));
        int rows = Math.Clamp((int)MathF.Round(letters / (view.Compact ? 14f : tall ? 7f : 8.5f)), 1, Math.Min(view.Compact ? 2 : 5, Units(words)));
        var breaks = Balance(words, boxes, rows, out _);

        float fill = view.Compact ? 0 : look[P.Fill];
        float blockWidth = view.Width * (view.Compact ? .92f : tall ? .82f : Math.Min(.92f, rng.Range(.52f, .68f) + .24f * fill));
        float highest = view.Height * (view.Compact ? .62f : float.Lerp(.30f, .42f, fill)), gap = view.Height * (view.Compact ? .06f : .034f) * Math.Clamp(1 + 3 * (look[P.Leading] - 1), .3f, 2.2f);
        var sizes = new float[rows];
        float total = 0;
        for (int row = 0; row < rows; row++)
        {
            var (from, to) = Row(row);
            sizes[row] = Math.Min(blockWidth / InkWidth(from, to), highest / InkHeight(from, to));
            total += sizes[row] * InkHeight(from, to) + (row > 0 ? gap + Extra(row) : 0);
        }
        float shrink = Math.Min(1, view.Height * (view.Compact ? .88f : .80f) / total);
        blockWidth *= shrink;

        float left = view.Compact ? (view.Width - blockWidth) / 2 : view.Width * (.5f + plan.Side * rng.Range(0f, .06f)) - blockWidth / 2;
        float y = (view.Height - total * shrink) / 2;
        plan.RowTop = new float[rows]; plan.RowBottom = new float[rows]; plan.RowStart = new double[rows];
        var items = new List<PlanItem>(words.Length);
        float side = look.Pick(P.Align) switch { 0 => 0, 2 => 1, _ => plan.Side > 0 ? 1 : 0 };
        for (int row = 0; row < rows; row++)
        {
            var (from, to) = Row(row);
            if (row > 0) y += Extra(row) * shrink;
            float size = sizes[row] * shrink, height = InkHeight(from, to) * size;
            float x = left - boxes[from].InkLeft * size;
            x += (blockWidth - InkWidth(from, to) * size) * side;      // righe corte limitate in altezza: si appoggiano a un lato
            if (rows == 1) x = (view.Width - InkWidth(from, to) * size) / 2 - boxes[from].InkLeft * size;
            float top = InkTop(from, to);
            for (int i = from; i < to; i++)
            {
                var item = Item(words[i], font, boxes[i], size, x, y - (top + boxes[i].Baseline) * size, i, row);
                item.Key = i >= first && i <= last;
                items.Add(item);
                x += (boxes[i].Advance + (words[i].SpaceAfter ? WordGap * .85f : 0)) * size;
            }
            plan.RowTop[row] = y; plan.RowBottom[row] = y + height; plan.RowStart[row] = words[from].Start;
            y += height + gap * shrink;
        }
        plan.Items = [.. items];

        // Attorno alla parola segnata resta il posto per la targhetta o per la riga.
        float Extra(int row) => (Marked(row) ? over * sizes[row] : 0) + (Marked(row - 1) ? under * sizes[row - 1] : 0);
        bool Marked(int row) { var (from, to) = Row(row); return first < to && last >= from; }
        (int, int) Row(int row) => (row == 0 ? 0 : breaks[row - 1], row < breaks.Length ? breaks[row] : words.Length);
        float InkWidth(int from, int to)
        {
            float width = -boxes[from].InkLeft + boxes[to - 1].InkRight - boxes[to - 1].Advance;
            for (int i = from; i < to; i++) width += boxes[i].Advance + (i + 1 < to && words[i].SpaceAfter ? WordGap * .85f : 0);
            return width;
        }
        float InkTop(int from, int to) { float v = float.MaxValue; for (int i = from; i < to; i++) v = Math.Min(v, boxes[i].InkTop - boxes[i].Baseline); return v; }
        float InkHeight(int from, int to) { float v = float.MinValue; for (int i = from; i < to; i++) v = Math.Max(v, boxes[i].InkBottom - boxes[i].Baseline); return v - InkTop(from, to); }
    }

    // ------------------------------------------------------------ poche parole alla volta

    static void Sequence(Plan plan, ViewSpec view, LyricLine line, Look look, ITextMeasure measure, ref Rng rng, float size)
    {
        var words = line.Words;
        var font = Weigh(look.DisplayFont, look, view);
        var items = new List<PlanItem>(words.Length);
        int key = KeyWord(line);
        var cast = Cast(line, font, look, view);
        var groups = Groups(line);
        for (int g = 0; g < groups.Count; g++)
        {
            var (from, to) = groups[g];
            // Due gruppi vicini non stanno mai nello stesso identico posto: è il cambio che si vede.
            float align = rng.Range(0, 1), aside = view.Width * rng.Range(-.05f, .05f);
            if (look.Pick(P.Steady) == 1) (align, aside) = (.5f, 0);
            var mine = Rows(words[from..to], view, font, measure, (view.Compact ? .50f : float.Lerp(.26f, .40f, look[P.Fill])) * size, .82f, align, 3, .98f * look[P.Leading], out _, out _, 1, cast?[from..to]);
            foreach (var item in mine)
            {
                (item.Order, item.Row, item.Key) = (item.Order + from, 10 * g + item.Row, item.Order + from == key);
                if (g > 0) item.Since = words[from].Start;
                if (g + 1 < groups.Count) item.Until = words[groups[g + 1].From].Start;
                item.Move(view.Compact ? 0 : aside, 0);
            }
            items.AddRange(mine);
        }
        plan.Items = [.. items];
    }

    /// <summary>Gruppi di una, due o tre parole che restano sullo schermo abbastanza da essere letti.</summary>
    internal static List<(int From, int To)> Groups(LyricLine line)
    {
        var words = line.Words;
        var result = new List<(int From, int To)>();
        for (int from = 0; from < words.Length;)
        {
            int to = from + 1;
            while (to < words.Length)
            {
                bool brief = words[to].Start - words[from].Start < .5, loose = Minor(words[to - 1].Text) && to - from < 3;
                int letters = words[from..(to + 1)].Sum(w => w.Text.Length);
                if (!brief && !loose && (to - from >= 3 || letters > 13 || words[to].Start - words[to - 1].End > .35)) break;
                to++;
            }
            result.Add((from, to));
            from = to;
        }
        // Un'ultima parola appena accennata sta con il gruppo prima.
        if (result.Count > 1 && Minor(words[result[^1].From].Text) && result[^1].To - result[^1].From == 1) { result[^2] = (result[^2].From, words.Length); result.RemoveAt(result.Count - 1); }
        return result;
    }

    // ------------------------------------------------------------ verticale

    const string Lying = "ー〜～…‥―—–-()（）「」『』【】[]［］〈〉《》〔〕:：;；=＝→←", Corner = "、。，．", Little = "ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ";

    static void Vertical(Plan plan, ViewSpec view, LyricLine line, Look look, ITextMeasure measure, float size)
    {
        var font = Weigh(look.TextFont, look, view);
        var (first, last) = Leading(line);
        var joined = Joined(line.Words);
        float weigh = look[P.Weighty], track = 1.02f + Math.Max(0, look[P.Tracking]);
        // Ogni segno è un elemento a sé; una parola in caratteri latini si corica tutta intera.
        var signs = new List<(LyricWord Word, int Order, TextBox Box, float Scale, float Length, bool Lies)>();
        var ends = new List<int>();
        for (int w = 0; w < line.Words.Length; w++)
        {
            var word = line.Words[w];
            if (!word.Text.Any(c => SongNames.Eastern(c) || c > '\u2E80'))
            {
                var box = measure.Measure(word.Text, font);
                float scale = .92f * (w >= first && w <= last ? 1 + .3f * weigh : 1);
                signs.Add((word, w, box, scale, box.Advance * scale + (word.SpaceAfter ? .3f : .08f), true));
            }
            else
            {
                var runes = word.Text.EnumerateRunes().ToArray();
                double step = (word.End - word.Start) / runes.Length;
                for (int k = 0; k < runes.Length; k++)
                {
                    string text = runes[k].ToString();
                    // I segni che portano il significato sono un poco più grandi di quelli che li legano, come nei titoli giapponesi.
                    float scale = 1 - .16f * weigh * (text[0] is >= '\u3040' and <= '\u309F' ? 1 : 0) + (w >= first && w <= last ? .14f * weigh : 0);
                    signs.Add((word with { Text = text, Start = word.Start + k * step, End = word.Start + (k + 1) * step, Parts = null }, w, measure.Measure(text, font), scale, scale * track * (Corner.Contains(text) ? .6f : 1) + (k + 1 == runes.Length && word.SpaceAfter ? .45f : 0), Lying.Contains(text)));
                }
            }
            if (w + 1 == line.Words.Length || !joined[w + 1]) ends.Add(signs.Count);
        }
        float total = signs.Sum(s => s.Length), cap = view.Height * (view.Compact ? .17f : float.Lerp(.115f, .165f, look[P.Fill])) * size, tall = view.Height * (view.Compact ? .86f : .76f), pitch = 1.5f * look[P.Leading];
        int columns = 1;
        float body = 0;
        int[] best = [0];
        for (int n = 1; n <= Math.Min(6, ends.Count); n++)
        {
            // A capo solo tra una parola e l'altra, alla fine più vicina alla lunghezza giusta.
            var starts = new int[n];
            float longest = 0, sum = 0;
            for (int c = 1, e = 0, at = 0; c < n; c++)
            {
                while (e < ends.Count - (n - c) && sum + Length(at, ends[e]) * .5f < total * c / n) { sum += Length(at, ends[e]); at = ends[e++]; }
                starts[c] = Math.Max(at, starts[c - 1]);
            }
            for (int c = 0; c < n; c++) longest = Math.Max(longest, Length(starts[c], c + 1 < n ? starts[c + 1] : signs.Count) + (c % 2) * 1.2f);
            float fit = Math.Min(cap, Math.Min(tall / Math.Max(1, longest), view.Width * .86f / (1 + (n - 1) * pitch)));
            if (fit > body * 1.12f) (body, columns, best) = (fit, n, starts);
        }
        var items = new List<PlanItem>(signs.Count);
        for (int c = 0; c < columns; c++)
        {
            int from = best[c], to = c + 1 < columns ? best[c + 1] : signs.Count;
            // Le colonne pari cominciano più in basso: è la disposizione sparsa dei testi giapponesi.
            float x = view.Width / 2 + ((columns - 1) / 2f - c) * pitch * body, y = view.Height / 2 - tall / 2 + (tall - total / columns * body) * .35f + (c % 2) * 1.2f * body;
            for (int i = from; i < to; i++)
            {
                var (word, order, box, scale, length, lies) = signs[i];
                float own = body * scale;
                var item = Item(word, font, box, own, 0, 0, order, c);
                item.Key = order >= first && order <= last;
                // Da dove sta l'inchiostro rispetto al centro del suo quadrato si ricava dove va: i segni coricati ruotano intorno a quel centro.
                Vector2 off = new((box.InkLeft + box.InkRight - box.Advance) / 2 * own, ((box.InkTop + box.InkBottom) / 2 - box.Baseline + .38f) * own), center = new(x, y + (lies && !Lying.Contains(word.Text) ? box.Advance * own / 2 : own / 2));
                if (lies) { item.Angle = MathF.PI / 2; off = new(-off.Y, off.X); }
                else if (Corner.Contains(word.Text)) off = new(own * .30f, -own * .28f);
                else if (Little.Contains(word.Text)) off += new Vector2(own * .10f, -own * .08f);
                item.Move(center.X + off.X - (item.Left + item.Right) / 2, center.Y + off.Y - (item.Top + item.Bottom) / 2);
                items.Add(item);
                y += length * body;
            }
        }
        plan.Items = [.. items];

        float Length(int from, int to) { float sum = 0; for (int i = from; i < to; i++) sum += signs[i].Length; return sum; }
    }

    // ------------------------------------------------------------ regole comuni

    /// <summary>Arabo ed ebraico: ogni riga si legge da destra, quindi le parole si mettono in fila dall'altra parte. Un nome straniero di più parole, in mezzo alla riga, tiene il suo verso.</summary>
    static void Mirror(IReadOnlyList<PlanItem> items, LyricLine? line, string? text = null)
    {
        if (!SongNames.Leftward(text ?? line!.Text)) return;
        for (int from = 0; from < items.Count;)
        {
            int to = from + 1;
            while (to < items.Count && Same(items[from], items[to])) to++;
            Turn(from, to);
            for (int a = from; a < to; a++)
            {
                int b = a;
                while (b < to && !SongNames.Leftward(items[b].Text) && items[b].Text.Any(char.IsLetter)) b++;
                if (b - a > 1) Turn(a, b);
                a = Math.Max(a, b - 1);
            }
            from = to;
        }
        static float End(PlanItem i) => i.X + i.Box.Advance * i.Size;
        static bool Same(PlanItem a, PlanItem b) => (a.Row, a.Slot, a.Context) == (b.Row, b.Slot, b.Context) && Math.Abs(a.Angle) < .5f && Math.Abs(b.Angle) < .5f && Math.Abs(a.Y + a.Box.Baseline * a.Size - b.Y - b.Box.Baseline * b.Size) < .3f * Math.Min(a.Size, b.Size);
        void Turn(int from, int to)
        {
            if (to - from < 2) return;
            float left = float.MaxValue, right = float.MinValue;
            for (int i = from; i < to; i++) (left, right) = (Math.Min(left, items[i].X), Math.Max(right, End(items[i])));
            for (int i = from; i < to; i++) items[i].X = left + right - End(items[i]);
        }
    }

    static PlanItem Item(LyricWord word, FontSpec font, TextBox box, float size, float x, float y, int order, int row) =>
        new() { Text = word.Text, Font = font, Box = box, Word = word, Size = size, X = x, Y = y, Order = order, Row = row };

    /// <summary>La parola che comanda: lunga, preferibilmente verso la fine, mai un articolo se c'è altro.</summary>
    public static int KeyWord(LyricLine line)
    {
        int best = 0;
        float bestScore = float.MinValue;
        for (int i = 0; i < line.Words.Length; i++)
        {
            var word = line.Words[i];
            float score = Math.Min(9, word.Text.Sum(c => !char.IsLetter(c) ? 0 : Hiragana(c) ? .6f : SongNames.Eastern(c) ? 2 : 1)) + 2.5f * i / line.Words.Length;
            if (!word.Guess) score += (float)Math.Min(2, word.End - word.Start) * 1.5f;   // una nota tenuta conta
            if (score > bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    /// <summary>Da quale a quale parola va la parola chiave. Quasi sempre è una sola; in giapponese sono i segni che la scrivono, senza la particella che segue.</summary>
    public static (int From, int To) Leading(LyricLine line)
    {
        var (whole, first) = Fused(line, null);
        if (first.Length == 0) { int one = KeyWord(line); return (one, one); }
        int key = KeyWord(whole), from = first[key], to = key + 1 < first.Length ? first[key + 1] - 1 : line.Words.Length - 1;
        // Dopo un nome straniero le sillabe non fanno parte della parola.
        if (Katakana(line.Words[from].Text[^1])) for (int i = to; i > from; i--) if (Hiragana(line.Words[i].Text[0])) to = i - 1;
        if (to > from && line.Words[to].Text.TrimEnd([.. Ends]) is [var tail] && "がをにはのもへとでや".Contains(tail) && !Hiragana(line.Words[to - 1].Text[^1])) to--;
        return (from, to);
    }

    static bool Hiragana(char c) => c is >= '\u3041' and <= '\u309F';
    static bool Katakana(char c) => c is >= '\u30A0' and <= '\u30FF';
    const string Ends = "、。，．！？!?…", Closes = "」』】）］〉》〕)]", Opens = "「『【（［〈《〔([";

    /// <summary>
    /// Dove non si può andare a capo: vero per ogni elemento da tenere attaccato a quello prima. Serve a giapponese e cinese, che si leggono un segno alla volta e non hanno spazi:
    /// una parola in katakana non si spezza, le sillabe che seguono un ideogramma restano con lui, una riga non comincia con una virgola o con una sillaba piccola.
    /// </summary>
    internal static bool[] Joined(LyricWord[] words)
    {
        var joined = new bool[words.Length];
        if (!words.Any(w => w.Text.Any(SongNames.Eastern))) return joined;
        bool kana = words.Any(w => w.Text.Any(c => Hiragana(c) || Katakana(c)));
        for (int i = 1; i < words.Length; i++)
        {
            if (words[i - 1].SpaceAfter || words[i - 1].Text.Length == 0 || words[i].Text.Length == 0) continue;
            char a = words[i - 1].Text[^1], b = words[i].Text[0];
            joined[i] = Ends.Contains(b) || Closes.Contains(b) || Little.Contains(b) || b == 'ー' || Opens.Contains(a)
                || !Ends.Contains(a) && !Opens.Contains(b) && (Hiragana(b) && !(Katakana(a) && Run(i) > 2) || Katakana(a) && Katakana(b) || kana && !Hiragana(a) && !Katakana(a) && !Katakana(b) && SongNames.Eastern(a) && SongNames.Eastern(b));
        }
        // Una fila molto lunga di sole sillabe si divide dopo una particella: non si può sapere dove finiscono le parole, ma lì quasi sempre finiscono.
        for (int from = 0; from < words.Length;)
        {
            int to = from + 1;
            while (to < words.Length && joined[to]) to++;
            for (int i = from + 3, last = from; i < to - 2 && to - from > 8; i++)
                if (i - last > 3 && "をてはがにでとも".Contains(words[i - 1].Text[^1]) && !Little.Contains(words[i].Text[0]) && words[i].Text[0] != 'ー') { joined[i] = false; last = i; }
            from = to;
        }
        return joined;

        int Run(int from) { int to = from; while (to < words.Length && Hiragana(words[to].Text[0])) to++; return to - from; }
    }

    /// <summary>In quante parti si può dividere una frase andando a capo.</summary>
    static int Units(LyricWord[] words) => Joined(words).Count(j => !j);

    /// <summary>La stessa frase con i segni di ogni parola uniti, e da quale segno comincia ognuna. Vuoto se non c'era niente da unire. I segni che hanno una modifica propria restano da soli.</summary>
    static (LyricLine Line, int[] First) Fused(LyricLine line, Func<int, Patch?>? edits)
    {
        var joined = Joined(line.Words);
        if (!joined.Contains(true)) return (line, []);
        var words = new List<LyricWord>();
        var first = new List<int>();
        for (int from = 0; from < joined.Length;)
        {
            int to = from + 1;
            while (to < joined.Length && joined[to] && edits?.Invoke(to) == null && edits?.Invoke(to - 1) == null) to++;
            var all = line.Words[from..to];
            float letters = all.Sum(w => w.Text.Length), so = 0;
            var parts = new List<(float, double)>();
            for (int i = 1; i < all.Length; i++) parts.Add(((so += all[i - 1].Text.Length) / letters, all[i].Start));
            first.Add(from);
            words.Add(all.Length == 1 ? all[0] : new(string.Concat(all.Select(w => w.Text)), all[0].Start, all[^1].End, all[^1].SpaceAfter, [.. parts], all.Any(w => w.Guess)));
            from = to;
        }
        return (line with { Words = [.. words] }, [.. first]);
    }

    /// <summary>Allontana i rettangoli che si toccano, muovendo in verticale quello più lontano dal centro.</summary>
    static void Separate(PlanItem[] items, float margin)
    {
        for (int pass = 0; pass < 24; pass++)
        {
            bool moved = false;
            for (int i = 0; i < items.Length; i++)
                for (int j = i + 1; j < items.Length; j++)
                {
                    var (a, b) = (items[i], items[j]);
                    if (a.Row == b.Row) continue;
                    float overlapY = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) + margin;
                    float overlapX = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) + margin;
                    if (overlapX <= 0 || overlapY <= 0) continue;
                    var (still, moving) = a.Key ? (a, b) : (b, a);
                    float shift = moving.Top + moving.Bottom < still.Top + still.Bottom ? -overlapY : overlapY;
                    foreach (var item in items) if (item.Row == moving.Row) item.Move(0, shift);
                    moved = true;
                }
            if (!moved) return;
        }
    }

    static (float Left, float Right, float Top, float Bottom) Bounds(PlanItem[] items) => (items.Min(i => i.Left), items.Max(i => i.Right), items.Min(i => i.Top), items.Max(i => i.Bottom));

    static void Transform(Plan plan, float scale, Vector2 from, Vector2 to)
    {
        foreach (var item in plan.Items)
        {
            item.X = to.X + (item.X - from.X) * scale;
            item.Y = to.Y + (item.Y - from.Y) * scale;
            item.Size *= scale;
        }
        for (int r = 0; r < plan.RowTop.Length; r++)
        {
            plan.RowTop[r] = to.Y + (plan.RowTop[r] - from.Y) * scale;
            plan.RowBottom[r] = to.Y + (plan.RowBottom[r] - from.Y) * scale;
        }
        plan.StepBefore *= scale; plan.StepAfter *= scale;
    }

    /// <summary>Riporta la composizione nei margini sicuri: prima la riduce se è troppo grande, poi la sposta. L'alone cresce con il corpo, quindi conta insieme alle lettere.</summary>
    /// <param name="ceiling">Sopra questa altezza non si sale: c'è la copertina.</param>
    static void KeepInside(Plan plan, ViewSpec view, float inset, float ceiling = 0)
    {
        var (left, right, top, bottom) = Bounds(plan.Items);
        float halo = 2 * Safe.Halo * plan.Items.Max(i => i.Size), wide = right - left + halo, tall = bottom - top + halo;
        var (from, until) = plan.Zone.To > 0 ? plan.Zone : (view.Inset, view.Width);
        // Verso la copertina basta un piccolo respiro, verso il bordo dello schermo il margine intero.
        float before = from > view.Inset ? inset * .35f : inset, after = until < view.Width ? inset * .35f : inset;
        float scale = Math.Min(1, Math.Min((until - from - before - after) / wide, (view.Height - inset - Math.Max(inset, ceiling)) / tall));
        Vector2 center = new((left + right) / 2, (top + bottom) / 2), half = new Vector2(wide, tall) / 2 * scale;
        var to = new Vector2(Math.Clamp(center.X, from + before + half.X, Math.Max(from + before + half.X, until - after - half.X)),
                             Math.Clamp(center.Y, Math.Max(inset, ceiling) + half.Y, Math.Max(Math.Max(inset, ceiling) + half.Y, view.Height - inset - half.Y)));
        Transform(plan, scale, center, to);
    }

    // ------------------------------------------------------------ modifiche dell'utente

    /// <summary>Vero se la modifica sposta, ingrandisce o ruota: un altro colore non cambia lo spazio in cui la frase può stare.</summary>
    static bool Shifts(Patch patch) => Get(patch, P.MoveX) != 0 || Get(patch, P.MoveY) != 0 || Get(patch, P.Scale) > 1 || Get(patch, P.Turn) != 0;
    static float Get(Patch patch, P id) => patch.Values.TryGetValue(Params.Of(id).Key, out float value) ? value : Params.Of(id).Default;

    static void Apply(PlanItem item, Patch patch, ViewSpec view)
    {
        float scale = Get(patch, P.Scale), cx = (item.Left + item.Right) / 2, cy = (item.Top + item.Bottom) / 2;
        item.X = cx + (item.X - cx) * scale + Get(patch, P.MoveX) * view.Width;
        item.Y = cy + (item.Y - cy) * scale + Get(patch, P.MoveY) * view.Height;
        item.Size *= scale;
        item.Angle += Get(patch, P.Turn) * MathF.PI / 180;
        item.Opacity = Get(patch, P.Opacity);
        if (patch.Has(P.Text)) item.Color = Look.ToColor((int)Get(patch, P.Text));
        if (patch.Has(P.Glow)) item.Glow = Get(patch, P.Glow);
        if (patch.Has(P.Entrance) && Get(patch, P.Entrance) > 0) item.Entrance = (int)Get(patch, P.Entrance);
    }

    /// <summary>Modifiche a una sola frase dell'elenco: si muovono le sue parole, non la colonna.</summary>
    static void Apply(PlanItem[] items, Patch patch, ViewSpec view)
    {
        var (left, right, top, bottom) = Bounds(items);
        Vector2 center = new((left + right) / 2, (top + bottom) / 2), to = center + new Vector2(Get(patch, P.MoveX) * view.Width, Get(patch, P.MoveY) * view.Height);
        float scale = Get(patch, P.Scale), turn = Get(patch, P.Turn) * MathF.PI / 180;
        var (sin, cos) = MathF.SinCos(turn);
        foreach (var item in items)
        {
            Vector2 middle = new((item.Left + item.Right) / 2, (item.Top + item.Bottom) / 2), from = (middle - center) * scale;
            item.Size *= scale;
            Vector2 now = new((item.Left + item.Right) / 2, (item.Top + item.Bottom) / 2), wanted = to + new Vector2(from.X * cos - from.Y * sin, from.X * sin + from.Y * cos);
            item.Move(wanted.X - now.X, wanted.Y - now.Y);
            item.Angle += turn;
            item.Opacity *= Get(patch, P.Opacity);
            if (patch.Has(P.Text)) item.Color ??= Look.ToColor((int)Get(patch, P.Text));
            if (item.Key && patch.Has(P.Accent)) item.Color = Look.ToColor((int)Get(patch, P.Accent));
        }
    }

    static Vector2 Middle(PlanItem item) => new((item.Left + item.Right) / 2, (item.Top + item.Bottom) / 2);

    static void Apply(Plan plan, Patch patch, ViewSpec view)
    {
        var (left, right, top, bottom) = Bounds(plan.Items);
        var center = new Vector2((left + right) / 2, (top + bottom) / 2);
        Transform(plan, Get(patch, P.Scale), center, center + new Vector2(Get(patch, P.MoveX) * view.Width, Get(patch, P.MoveY) * view.Height));
        plan.Turn = Get(patch, P.Turn) * MathF.PI / 180;
        plan.Opacity = Get(patch, P.Opacity);
    }
}
