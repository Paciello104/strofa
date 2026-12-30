using System.Numerics;
using System.Text;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>
/// Quando si legge davvero ogni parola, rispetto all'istante scritto nel testo. Misura il motore grafico: la precisione di quell'istante rispetto alla voce è un'altra cosa.
/// Le parole di prova sono scritte apposta; dai testi veri escono soltanto numeri.
/// </summary>
static unsafe partial class Pacing
{
    /// <summary>
    /// Entro quanto una parola che arriva sembra insieme al suono: ITU-R BT.1359 dà come soglia percepibile 45 ms di ritardo dell'immagine e 125 di anticipo.
    /// </summary>
    const double Late = .045, Early = .125;

    static readonly ViewSpec Wide = new(1920, 1080, false), Small = new(900, 180, true);

    // ------------------------------------------------------------ brani di prova

    /// <param name="Beat">Secondi tra una parola e l'altra; se sono più d'uno si ripetono.</param>
    sealed record Tune(string Name, string[] Lines, double[] Beat, double Rest);

    static readonly Tune[] Tunes =
    [
        new("rap velocissimo", ["conto le luci nel vetro del bus mentre piove di lato e non chiudo la porta", "prendo la curva col piede sul gas e la notte si piega ma non mi riporta", "salto le scale tre passi alla volta la chiave la tasca la strada la svolta"], [.085, .095, .11, .09, .12], .14),
        new("hip-hop", ["ho lasciato il telefono spento sul tavolo", "la città mi conosce per nome ma non mi saluta", "metto un passo sull'altro e il quartiere risponde"], [.18, .2, .24, .16], .35),
        new("trap", ["luci blu nella stanza", "giro giro non mi fermo", "cento cento sopra il conto", "non rispondo non ci sono"], [.12, .12, .12, .42], .3),
        new("j-rock", ["走れ夜の向こうまで", "声が枯れても歌うから", "まだ終わらない夏の音"], [.11, .1, .13, .09], .25),
        new("funk brasiliano", ["desce desce no compasso da rua", "sobe sobe que a noite é nossa", "bate bate no peito e balança"], [.115, .23, .115, .115], .12),
        new("parole di seguito", ["uno due tre quattro cinque sei sette otto nove dieci undici dodici", "ancora ancora ancora ancora ancora ancora ancora ancora"], [.13], .13),
        new("lento", ["resta ancora un momento", "la neve cade piano sul mare", "non serve dire niente"], [.62, .8, .7], 1.2),
    ];

    /// <summary>I brani con un cambio di passo e con due voci insieme.</summary>
    static LyricSheet Shifting()
    {
        var file = new StringBuilder(); double at = 2;
        foreach (var (line, beat, rest) in new[] { ("resta qui dove il mare respira", .75, 1.0), ("e poi corro corro corro senza più fiato tra le macchine ferme", .1, .1), ("salto il muro salto il fosso salto tutto quello che posso", .095, .1), ("ora canta con me", .3, .35), ("ora canta con me", .28, 1.4), ("e la luce si spegne", .9, 1) })
            at = Write(file, line, [beat], at) + rest;
        return Lrc.Parse(file.Append($"[{Stamp(at + 2)}]").ToString());
    }

    static LyricSheet Overlapped()
    {
        var file = new StringBuilder(); double at = 2;
        for (int k = 0; k < 4; k++)
        {
            double end = Write(file, "non ti sento più quando chiudi la porta di casa", [.22], at);
            Write(file, "(resta con me)", [.3], at + 1.2);
            at = Write(file, "io però rispondo", [.2], end - .5) + .5;      // la seconda frase comincia mentre la prima finisce
        }
        return Lrc.Parse(file.Append($"[{Stamp(at + 2)}]").ToString());
    }

    static string Stamp(double t) => FormattableString.Invariant($"{(int)(t / 60):00}:{t % 60:00.000}");

    static double Write(StringBuilder file, string text, double[] beat, double at)
    {
        file.Append($"[{Stamp(at)}]");
        int k = 0;
        var parts = text.Any(SongNames.Eastern) ? text.Select(c => c.ToString()).ToArray() : text.Split(' ');
        for (int i = 0; i < parts.Length; i++) { file.Append($"<{Stamp(at)}>{parts[i]}"); at += beat[k++ % beat.Length]; file.Append($"<{Stamp(at)}>").Append(text.Contains(' ') ? " " : ""); }
        file.Append('\n');
        return at;
    }

    static LyricSheet Sheet(Tune tune, bool timed = true)
    {
        var file = new StringBuilder(); double at = 2;
        for (int k = 0; k < 9; k++) at = Write(file, tune.Lines[k % tune.Lines.Length], tune.Beat, at) + tune.Rest;
        var text = file.Append($"[{Stamp(at + 2)}]").ToString();
        return Lrc.Parse(timed ? text : System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", ""));
    }

    static IEnumerable<(string Name, LyricSheet Sheet)> Material() => Tunes.Select(t => (t.Name, Sheet(t))).Append(("cambi di passo", Shifting())).Append(("voci sovrapposte", Overlapped()));

    // ------------------------------------------------------------ misura

    /// <param name="Seen">Quando la parola si legge, rispetto al suo istante. NaN se non ci riesce prima di uscire.</param>
    /// <param name="Done">Quando ha finito di muoversi, rispetto al suo istante.</param>
    /// <param name="Room">Quanto manca alla parola successiva che si distingue da lei.</param>
    /// <param name="Sweep">Vero se la parola era già sullo schermo e a tempo si accende soltanto.</param>
    readonly record struct Reading(double Seen, double Done, double Room, bool Sweep, double At = 0);

    static Show Dress(LyricSheet sheet, int layout, int entrance, string style = "Cinematic", (P, float)[]? more = null)
    {
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = 11 };
        foreach (var (id, value) in new[] { (P.Layout, (float)layout), (P.Entrance, entrance), (P.Trail, 0), (P.Depth, 0), (P.Ghost, 0), (P.Camera, 0), (P.Mark, 0), (P.Outline, 0), (P.Beat, 0) }) variant.Look.Set(id, value);
        foreach (var (id, value) in more ?? []) variant.Look.Set(id, value);
        return new Show(new Track("prova", "Prova", "Strofa", 240), sheet, variant);
    }

    static Cell[] Cells(Plan plan)
    {
        var cells = new Cell[plan.Items.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            var item = plan.Items[i]; float ink = Math.Max(1, item.Right - item.Left), pad = item.Size * .3f, wide = ink + 2 * pad; int n = item.Text.Length;
            cells[i] = new Cell { Center = new((item.Left + item.Right) / 2, (item.Top + item.Bottom) / 2), Half = new(wide / 2, (item.Bottom - item.Top) / 2 + pad), Uv = new(i, 0, i + 1, 1), AtFrom = -pad / ink, AtTo = 1 + pad / ink,
                Cuts = [0, .. Enumerable.Range(1, n - 1).Select(k => (pad + ink * k / n) / wide), 1] };
        }
        return cells;
    }

    /// <param name="Fill">Quanta parte della parola è ancora da accendere: solo dove le parole si vedono già prima di essere cantate.</param>
    struct Glance { public float Light, Lit, Fill, Zoom; public Vector2 At; }

    /// <summary>Che cosa si vede di ogni parola in un istante: quanta luce, dove, quanto grande.</summary>
    static void Look(Show show, int scene, Plan plan, Cell[] cells, double time, GpuItem[] output, Glance[] into)
    {
        Array.Clear(into);
        int count = new Motion(plan, cells, show.LineLook(scene, time), show.Seed, time, 0, output).Write();
        for (int k = 0; k < count; k++)
        {
            ref var o = ref output[k];
            if (o.More.W > 0) continue;
            float middle = (o.Uv.X + o.Uv.Z) / 2; int i = (int)middle;
            float share = o.Uv.Z - o.Uv.X, fill = Math.Clamp(o.Fx.X, 0, 1), blur = Math.Clamp(o.Fx.Z, 0, 1), sharp = 1 - blur * blur * (3 - 2 * blur), light = share * float.Lerp(o.Unlit.W, o.Lit.W, fill) * sharp;
            into[i].Light += light; into[i].Lit += share * o.Lit.W * fill * sharp; into[i].Fill += share * (1 - fill) * o.Unlit.W; into[i].At += share * new Vector2(o.Box.X, o.Box.Y); into[i].Zoom += share * new Vector2(o.Turn.X, o.Turn.Z).Length();
        }
    }

    /// <summary>Segue una frase dall'inizio alla fine, un campione ogni due millesimi.</summary>
    static void Follow(Show show, int scene, ViewSpec view, ITextMeasure measure, List<Reading> into, List<double> over)
    {
        const double Step = .002;
        var plan = show.Compose(scene, view, measure); var cells = Cells(plan); var output = new GpuItem[8192];
        var lines = show.Lyrics.Lines; var (from, to) = show.Window(scene, view.Rows, view.Compact);
        from = Math.Max(from, lines[scene].Start - 1.2);
        int count = (int)((to - from) / Step) + 1, n = plan.Items.Length;
        var film = new Glance[count][];
        for (int f = 0; f < count; f++) Look(show, scene, plan, cells, from + f * Step, output, film[f] = new Glance[n]);
        // In un elenco la frase resta anche nella composizione dopo: qui conta tutto il tempo in cui è quella corrente.
        double leaves = plan.Roll == null ? plan.ExitAt : plan.VisibleTo;
        for (int i = 0; i < n; i++)
        {
            var item = plan.Items[i];
            if (item.Context != 0) continue;
            double start = item.Start;
            // In un elenco l'ultima parola può accendersi quando la composizione è già quella dopo, che mostra la stessa cosa: qui non si può misurare.
            if (plan.Roll != null && start > leaves - .1) continue;
            int Frame(double t) => Math.Clamp((int)Math.Round((t - from) / Step), 0, count - 1);
            int ends = Frame(Math.Min(Math.Max(leaves, start + .02), item.Until - .13)), first = Frame(start - .6); float most = 0;
            for (int f = first; f <= ends; f++) most = Math.Max(most, film[f][i].Light);
            // La prossima parola che un occhio distingue da questa.
            double next = double.PositiveInfinity;
            foreach (var other in plan.Items) if (other.Context == 0 && other.Start - start >= .03 && other.Start < next) next = other.Start;
            if (double.IsInfinity(next)) next = scene + 1 < lines.Length ? Math.Max(start + .03, lines[scene + 1].Start) : start + 2;
            if (most < .05f) { into.Add(new(double.NaN, double.NaN, next - start, false, start)); continue; }
            // Le parole già sullo schermo si accendono e basta, e la macchina da scrivere le scrive mentre si cantano: conta quando cominciano.
            var at = film[Frame(start - .01)][i]; bool sweep = at.Fill > .04f && at.Fill > at.Lit || plan.Entrance == 6;
            // Ferma: da qui in poi si muove soltanto con la lenta deriva della scena.
            int still = first;
            for (int f = first; f < ends; f++)
            {
                ref var g = ref film[f][i]; ref var h = ref film[f + 1][i];
                if (g.Light <= .002f && h.Light <= .002f) { still = f + 1; continue; }
                float size = item.Size * Math.Max(.05f, h.Zoom);
                if (Vector2.Distance(g.At, h.At) / size > .7f * Step || Math.Abs(h.Zoom - g.Zoom) > .45f * Step || !sweep && Math.Abs(h.Light - g.Light) > .9f * Step) still = f + 1;
            }
            var rest = film[still][i]; double seen = double.NaN, done = from + still * Step - start;
            if (sweep) done = Math.Min(done, 0);
            for (int f = first; f <= Math.Max(still, ends) && double.IsNaN(seen); f++)
            {
                ref var g = ref film[f][i]; float size = item.Size * Math.Max(.05f, rest.Zoom);
                if (sweep ? (plan.Entrance == 6 ? g.Light : g.Lit) >= .06f * most : g.Light >= .5f * most && Vector2.Distance(g.At, rest.At) < .25f * size && g.Zoom / Math.Max(.01f, rest.Zoom) is > .7f and < 1.35f) seen = from + f * Step - start;
            }
            into.Add(new(seen, done, next - start, sweep, start));
        }
        if (scene + 1 < lines.Length)
        {
            // Quanto a lungo la frase vecchia resta leggibile dopo che la nuova è cominciata.
            double left = 0, start = lines[scene + 1].Start;
            for (int f = 0; f < count; f++) if (from + f * Step >= start && film[f].Where((_, i) => plan.Items[i].Context == 0).Select(g => g.Light).DefaultIfEmpty(0).Max() > .3f) left = from + f * Step - start;
            over.Add(left);
        }
    }

    static double At(List<double> sorted, double share) => sorted.Count == 0 ? double.NaN : sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * share))];

    static (double Middle, double Worst, double Inside, double Late, double Left, int Words, int Lost) Sum(List<Reading> all, List<double> over)
    {
        var seen = all.Where(r => !double.IsNaN(r.Seen)).Select(r => r.Seen).Order().ToList();
        double inside = all.Count(r => r.Seen >= -Early && r.Seen <= Late) / (double)Math.Max(1, all.Count), late = all.Count(r => double.IsNaN(r.Done) || r.Done > r.Room + .002) / (double)Math.Max(1, all.Count);
        over.Sort();
        return (At(seen, .5), At(seen, .95), inside, late, At(over, .5), all.Count, all.Count(r => double.IsNaN(r.Seen)));
    }

    static void Row(string name, List<Reading> all, List<double> over)
    {
        var s = Sum(all, over);
        Console.WriteLine($"  {name,-26}{s.Words,6} parole  leggibile a {s.Middle * 1000,5:+0;-0;0} ms, 95% entro {s.Worst * 1000,4:+0;-0;0}  in tempo {s.Inside * 100,3:0}%  finisce dopo la successiva {s.Late * 100,3:0}%  mai leggibili {s.Lost,3}  frase vecchia ancora li' {s.Left * 1000,4:0} ms");
    }

    static readonly int[] Layouts = [1, 2, 3, 4, 5, 6, 7, 9];

    /// <summary>Quanto impiega ogni ingresso, a velocità normale e con tutto il tempo che vuole, perché la parola si legga e perché sia ferma. Dall'attacco della parola.</summary>
    public static int Gait()
    {
        using var measure = new TextEngine();
        foreach (string word in new[] { "mare", "finestra", "precipitevole" })
            foreach (int entrance in Enumerable.Range(0, Params.Entrances.Length))
                foreach (int layout in entrance == 0 ? new[] { 1, 2, 3 } : new[] { 4 })
                {
                    var file = new StringBuilder(); Write(file, $"resta {word} resta", [2.5], 2);
                    var words = new List<Reading>();
                    Follow(Dress(Lrc.Parse(file.Append("[00:12.000]").ToString()), layout, entrance, more: [(P.Speed, 1), (P.Motion, 1), (P.Glow, 0)]), 0, Wide, measure, words, []);
                    Console.WriteLine($"  {word.Length,2} lettere  {Params.Entrances[entrance],-22}{(entrance == 0 ? Composer.Chosen(layout).ToString() : ""),-10} si legge a {words[1].Seen * 1000,5:0} ms, ferma a {words[1].Done * 1000,5:0}");
                }
        return 0;
    }

    /// <summary>
    /// Quando una parola arriva davvero sullo schermo, alle varie frequenze e perdendo fotogrammi. Il movimento è quello vero, il ritardo di consegna quello misurato
    /// con «tempi schermo»: qui si calcola quale fotogramma mostra per primo la parola leggibile.
    /// </summary>
    public static int Rates()
    {
        // Prima della 0.16.0 ogni fotogramma si disegnava per l'istante in cui veniva calcolato.
        var ahead = typeof(App).GetMethod("Unseen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.CreateDelegate<Func<double, double>>() ?? (_ => 0);
        foreach (var (name, view) in new[] { ("Visualizzatore e Wallpaper", Wide), ("Overlay", Small) })
        {
            var jobs = (from m in Material() from layout in new[] { 1, 4, 5, 6, 7 } from entrance in layout is 6 or 7 ? [0] : new[] { 0, 1, 2, 5, 7, 8, 12, 13 } select (m.Sheet, layout, entrance)).ToArray();
            var results = new List<Reading>[jobs.Length];
            Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, () => new TextEngine(), (j, _, measure) =>
            {
                var show = Dress(jobs[j].Sheet, jobs[j].layout, jobs[j].entrance); results[j] = [];
                for (int scene = 0; scene < jobs[j].Sheet.Lines.Length; scene++) Follow(show, scene, view, measure, results[j], []);
                return measure;
            }, measure => measure.Dispose());
            var words = results.SelectMany(r => r).Where(r => !double.IsNaN(r.Seen)).ToList();
            Console.WriteLine($"{name}: {words.Count} parole");
            foreach (var (label, rate, lost) in new[] { ("30 FPS", 30.0, 0), ("60 FPS", 60, 0), ("120 FPS", 120, 0), ("144 FPS", 144, 0), ("60 FPS, uno su cinque perso", 60, 1), ("60 FPS, blocchi di 0,3 s", 60, 2) })
            {
                var off = new List<double>(); var chance = new Rng(5); int stuck = 0, after = 0; double worst = 0;
                bool Lost(long k) => lost == 1 ? new Rng((ulong)k * 7919 + 3).Range(0, 1) < .2f : lost == 2 && k % 300 < 18;       // un blocco ogni cinque secondi
                foreach (var word in words)
                {
                    double phase = chance.Range(0, 1), ready = word.At + word.Seen - ahead(rate); long k = (long)Math.Ceiling(ready * rate - phase);
                    bool blocked = Lost(k); while (Lost(k)) k++;
                    double error = (k + phase) / rate + Delivered - word.At; off.Add(error);
                    // Appena finito un blocco si è già in pari: le parole del secondo dopo non devono portarsi dietro niente.
                    if (lost == 2) { if (blocked) stuck++; else if (k % 300 < 78) { after++; worst += error; } }
                }
                double middle = 0; off.Sort(); middle = At(off, .5);
                Console.WriteLine($"  {label,-30} sullo schermo a {middle * 1000,5:+0;-0;0} ms (5% {At(off, .05) * 1000,5:+0;-0;0}, 95% {At(off, .95) * 1000,5:+0;-0;0})  in tempo {off.Count(o => o is >= -Early and <= Late) * 100.0 / off.Count,3:0}%"
                    + (lost == 2 ? $"  bloccate {stuck}; nel secondo dopo il blocco {worst / Math.Max(1, after) * 1000:+0;-0;0} ms in media" : ""));
            }
        }
        return 0;
    }

    /// <summary>Quanto sbaglia la stima: si tolgono i tempi delle parole a testi che li hanno, si rifanno e si confrontano.</summary>
    public static int Guessing(string folder)
    {
        var vague = typeof(Lrc).GetMethod("Vague")?.CreateDelegate<Func<LyricLine, bool>>();
        var (all, sure, loose) = (new List<double>(), new List<double>(), new List<double>()); int lines = 0, whole = 0; double right = 0, wrong = 0;
        foreach (var file in Directory.GetFiles(folder).Where(f => f.EndsWith(".yaml") || f.EndsWith(".lrc")))
        {
            var sheet = LyricFile.Load(file);
            for (int i = 0; i < sheet.Lines.Length; i++)
            {
                var line = sheet.Lines[i];
                if (line.Words.Length < 2 || line.WordTiming != Timing.Exact || line.Words[^1].Start > line.End) continue;
                var guess = Lrc.Estimate(line.Text, line.Start, i + 1 < sheet.Lines.Length ? sheet.Lines[i + 1].Start : double.PositiveInfinity);
                if (guess == null || guess.Words.Length != line.Words.Length) continue;
                bool blind = vague?.Invoke(guess) == true; lines++; if (blind) whole++;
                for (int k = 1; k < line.Words.Length; k++) { double off = Math.Abs(guess.Words[k].Start - line.Words[k].Start); all.Add(off); (blind ? loose : sure).Add(off); }
                for (double t = line.Start; t < line.Words[^1].Start + .2; t += .02) { if (Array.FindLastIndex(line.Words, w => w.Start <= t) == Array.FindLastIndex(guess.Words, w => w.Start <= t)) right++; else wrong++; }
            }
        }
        void Say(string name, List<double> off) { off.Sort(); if (off.Count > 0) Console.WriteLine($"  {name,-34}{off.Count,6} parole  mediana {At(off, .5) * 1000,4:0} ms  entro 100 {off.Count(o => o < .1) * 100.0 / off.Count,3:0}%  200 {off.Count(o => o < .2) * 100.0 / off.Count,3:0}%  300 {off.Count(o => o < .3) * 100.0 / off.Count,3:0}%  oltre 1 s {off.Count(o => o > 1) * 100.0 / off.Count:0.0}%"); }
        Console.WriteLine($"{lines} frasi; accesa la parola giusta per il {right * 100 / (right + wrong):0}% del tempo; frasi da mostrare intere {whole * 100.0 / lines:0}%");
        Say("tutte", all); if (vague != null) { Say("parola per parola", sure); Say("mostrate intere (stima scartata)", loose); }
        return 0;
    }

    /// <summary>Quante frasi cominciano mentre la precedente ha ancora parole da cantare.</summary>
    public static int Crossing(string folder)
    {
        int lines = 0, crossed = 0, much = 0, close = 0, songs = 0; double worst = 0;
        foreach (var file in Directory.GetFiles(folder).Where(f => f.EndsWith(".yaml") || f.EndsWith(".lrc")))
        {
            var sheet = LyricFile.Load(file); int here = 0;
            for (int i = 0; i + 1 < sheet.Lines.Length; i++)
            {
                double over = sheet.Lines[i].Words[^1].Start - sheet.Lines[i + 1].Start; lines++;
                if (over > 0) { crossed++; here++; worst = Math.Max(worst, over); }
                if (over > .3) much++;
                if (over is <= 0 and > -.3) close++;
            }
            if (here > 0) { songs++; Console.WriteLine($"  {here} su {sheet.Lines.Length}"); }
        }
        Console.WriteLine($"{lines} passaggi; accavallati {crossed} in {songs} brani (oltre 0,3 s {much}, al massimo {worst:0.00} s); ultima parola a meno di 0,3 s dalla frase dopo {close}");
        return 0;
    }

    /// <summary>La tabella di partenza: per genere, per ingresso e per composizione.</summary>
    /// <param name="folder">Cartella con testi veri da misurare; vuoto: solo i brani di prova.</param>
    public static int Table(string folder)
    {
        var material = folder.Length == 0 ? Material().ToArray() : [.. Directory.GetFiles(folder, "*.yaml").Select(f => LyricFile.Load(f)).Where(s => s.Lines.Length > 5 && s.Lines.All(l => l.WordTiming == Timing.Exact)).Select((s, i) => ("brano " + (i + 1), s))];
        var byTune = new Dictionary<string, (List<Reading>, List<double>)>(); var byEntrance = new Dictionary<int, (List<Reading>, List<double>)>(); var byLayout = new Dictionary<int, (List<Reading>, List<double>)>();
        (List<Reading>, List<double>) Of<T>(Dictionary<T, (List<Reading>, List<double>)> d, T key) where T : notnull => d.TryGetValue(key, out var v) ? v : d[key] = ([], []);
        var all = (new List<Reading>(), new List<double>());
        int[] entrances = [.. Enumerable.Range(0, Params.Entrances.Length)];
        // Sei per volta: ogni composizione ha il suo misuratore di testo, e il resto del computer resta libero.
        var jobs = (from m in material from layout in Layouts from entrance in layout is 6 or 7 ? [0] : folder.Length == 0 ? entrances : new[] { 0, 1, 2, 7, 12, 13 } select (m.Item1, m.Item2, layout, entrance)).ToArray();
        var results = new (List<Reading>, List<double>)[jobs.Length];
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, () => new TextEngine(), (j, _, measure) =>
        {
            var (_, sheet, layout, entrance) = jobs[j]; var show = Dress(sheet, layout, entrance); var words = new List<Reading>(); var over = new List<double>();
            int step = folder.Length == 0 ? 1 : 13;
            for (int scene = (entrance + layout) % step; scene < sheet.Lines.Length; scene += step) Follow(show, scene, Wide, measure, words, over);
            results[j] = (words, over);
            return measure;
        }, measure => measure.Dispose());
        for (int j = 0; j < jobs.Length; j++)
            foreach (var into in new[] { Of(byTune, jobs[j].Item1), Of(byEntrance, jobs[j].entrance), Of(byLayout, jobs[j].layout), all }) { into.Item1.AddRange(results[j].Item1); into.Item2.AddRange(results[j].Item2); }
        if (folder.Length == 0) { Console.WriteLine("per genere"); foreach (var (k, v) in byTune) Row(k, v.Item1, v.Item2); }
        Console.WriteLine("per ingresso"); foreach (var (k, v) in byEntrance.OrderBy(p => p.Key)) Row(Params.Entrances[k], v.Item1, v.Item2);
        Console.WriteLine("per composizione"); foreach (var (k, v) in byLayout.OrderBy(p => p.Key)) Row(Composer.Chosen(k).ToString(), v.Item1, v.Item2);
        Console.WriteLine("per spazio tra una parola e la successiva");
        foreach (var (low, high) in new[] { (0.0, .1), (.1, .15), (.15, .25), (.25, .4), (.4, .8), (.8, 99) }) Row($"{low * 1000:0}–{(high > 9 ? "oltre" : (high * 1000).ToString("0"))} ms", [.. all.Item1.Where(r => r.Room >= low && r.Room < high)], []);
        Console.WriteLine("in tutto"); Row(material.Length + " brani", all.Item1, all.Item2);
        return 0;
    }
}
