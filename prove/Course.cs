using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>L'andamento dentro un brano: le parti stimate dal testo, la luce che le segue, e ciò che il suono dice davvero.</summary>
static class Course
{
    const int W = 480, H = 270;

    public static int Run()
    {
        var checks = new Checks();
        Parts(checks);
        Odd(checks);
        Sounds(checks);
        Images(checks);
        return checks.Result();
    }

    /// <summary>Brani veri: dove si sentono gli ingressi e quanto si muove l'andamento. Solo numeri, da confrontare a orecchio.</summary>
    public static int Listen(string folder)
    {
        var lines = Directory.GetFiles(folder).Order().Take(24).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(file =>
        {
            Envelope audio; try { audio = Envelope.Analyze(file); } catch (Exception e) { return "non si legge: " + e.GetType().Name; }
            var sound = new Media.Sound(); var times = new List<double>(); float before = 0, low = 1, high = -1; double change = 0; float last = 0; double length = audio.Duration;
            for (double t = 0; t < length; t += 1 / 60.0)
            {
                sound.Follow(audio, t);
                if (sound.Surge > .5f && before <= .5f) times.Add(t);
                (before, low, high) = (sound.Surge, Math.Min(low, sound.Flow), Math.Max(high, sound.Flow));
                change = Math.Max(change, Math.Abs(sound.Flow - last)); last = sound.Flow;
            }
            return $"{length,4:0} s, andamento {low:0.00}..{high:0.00}, passo massimo {change:0.000}, ingressi {times.Count}: {string.Join(" ", times.Select(t => $"{(int)t / 60}:{(int)t % 60:00}"))}";
        });
        foreach (var line in lines) Console.WriteLine(line);
        return 0;
    }

    /// <summary>Righe da quattro secondi l'una; una riga vuota è una pausa di dodici.</summary>
    static LyricSheet Sheet(double first, params string[] rows)
    {
        var text = new System.Text.StringBuilder();
        double at = first;
        foreach (var row in rows)
        {
            if (row.Length == 0) { text.Append($"[{Stamp(at)}]\n"); at += 12; continue; }
            text.Append($"[{Stamp(at)}]{row}\n");
            at += 4;
        }
        text.Append($"[{Stamp(at)}]\n");
        return Lrc.Parse(text.ToString());
        static string Stamp(double t) => $"{(int)t / 60:00}:{t % 60:00.00}".Replace(',', '.');
    }

    static readonly string[] Refrain = ["resta ancora qui", "resta ancora un poco", "resta finché vuoi", "resta con le luci"];
    static LyricSheet Whole => Sheet(16, ["una strada vuota", "passi sopra il ghiaccio", "conto le finestre", "nessuno mi risponde", .. Refrain, "un treno che riparte", "le mani nelle tasche", "il freddo sulla pelle", "la voce che si spezza", .. Refrain,
        "poi tutto si allontana", "poi tutto si confonde", "poi niente ha più rumore", "poi niente ha più peso", .. Refrain]);

    static Show Make(LyricSheet lyrics, double length, Action<Patch>? more = null)
    {
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 7 };
        variant.Look.Set(P.Arc, 1); more?.Invoke(variant.Look);
        return new Show(new Track("andamento", "Titolo", "Artista", length), lyrics, variant);
    }

    static void Parts(Checks checks)
    {
        var show = Make(Whole, 140);
        var arc = show.Arc;
        checks.That(arc.PassageAt(4) == Passage.Intro && arc.PassageAt(20) == Passage.Verse && arc.PassageAt(30) == Passage.Rise && arc.PassageAt(36) == Passage.Chorus && arc.PassageAt(52) is Passage.Verse && arc.PassageAt(70) == Passage.Chorus
            && arc.PassageAt(82) is Passage.Bridge or Passage.Rise && arc.PassageAt(102) == Passage.Chorus && arc.PassageAt(130) == Passage.Outro,
            "Introduzione, strofa, salita, ritornello, ponte e finale stanno dove si cantano: " + string.Join(" ", new[] { 4.0, 20, 30, 36, 52, 70, 82, 102, 130 }.Select(t => Arc.Name(arc.PassageAt(t)))));
        float Light(double t) => arc.At(t).Light;
        checks.That(Light(0) < .5f && Light(20) > .85f && Light(38) > Light(20) * 1.15f && Light(82) < Light(20) && Light(104) >= Light(38) && Light(139) < .55f, $"La luce segue le parti: inizio {Light(0):0.00}, strofa {Light(20):0.00}, ritornello {Light(38):0.00}, ponte {Light(82):0.00}, ultimo ritornello {Light(104):0.00}, fine {Light(139):0.00}");
        float jump = 0; double where = 0;
        for (double t = 0; t < 140; t += 1 / 60.0)
        {
            var (a, b) = (arc.At(t), arc.At(t + 1 / 60.0));
            float now = Math.Max(Math.Abs(a.Light - b.Light), Math.Max(Math.Abs(a.Open - b.Open) * .3f, Math.Max(Math.Abs(a.Tension - b.Tension) * .3f, Math.Abs(a.Haze - b.Haze) * .3f)));
            if (now > jump) (jump, where) = (now, t);
        }
        checks.That(jump < .03f, $"Nessun salto tra un fotogramma e l'altro: al massimo {jump * 100:0.0} centesimi, a {where:0.0} s");
        checks.That(arc.At(33.3) == show.Arc.At(33.3) && Make(Whole, 140).Arc.At(71.2) == arc.At(71.2), "Lo stesso istante dà sempre la stessa scena");
        // Il ritornello che torna è composto allo stesso modo, e le composizioni ampie stanno lì.
        var auto = new Show(new Track("andamento", "Titolo", "Artista", 140), Whole, With(p => { p.Set(P.Arc, 1); p.Names["layouts"] = "0,1,2"; }));
        int wide = 0, high = 0;
        for (int i = 0; i < auto.Lyrics.Lines.Length; i++) { bool chorus = arc.Scenes[auto.SceneOf[i]] == Passage.Chorus; if (auto.KindOf(i) == SceneKind.Block) { if (chorus) wide++; else high++; } }
        checks.That(wide > 0 && high == 0 && Enumerable.Range(0, 4).All(i => auto.KindOf(4 + i) == auto.KindOf(12 + i)), $"Le composizioni ampie sono per il ritornello ({wide} contro {high}), che torna uguale a se stesso");
        static Variant With(Action<Patch> more) { var v = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 7 }; more(v.Look); return v; }
    }

    static void Odd(Checks checks)
    {
        var cases = new (string Name, LyricSheet Lyrics, double Length)[]
        {
            ("senza testo", Lrc.Parse(""), 200), ("senza testo e senza durata", Lrc.Parse(""), 0), ("una riga sola", Sheet(3, "ciao"), 10), ("sempre la stessa frase", Sheet(2, [.. Enumerable.Repeat("ancora", 30)]), 130),
            ("nessuna ripetizione", Sheet(5, [.. Enumerable.Range(0, 40).Select(i => "riga " + i)]), 170), ("durata sconosciuta", Whole, 0), ("durata più corta del testo", Whole, 30), ("pausa lunga", Sheet(4, "uno", "due", "tre", "", "quattro", "cinque"), 60),
            ("comincia subito", Sheet(0, "uno", "due"), 9), ("righe sovrapposte", Lrc.Parse("[00:01.00]a\n[00:01.05]b\n[00:01.06]c\n[00:01.06]d\n[00:01.07]a\n[00:01.08]b"), 3),
        };
        var bad = new List<string>();
        foreach (var (name, lyrics, length) in cases)
        {
            var arc = Make(lyrics, length).Arc;
            for (double t = -5; t < Math.Max(length, 20) + 20; t += .037)
            {
                var m = arc.At(t);
                if (m.Light is >= .3f and <= 1.25f && m.Open is >= 0 and <= 1 && m.Tension is >= 0 and <= 1 && m.Haze is >= 0 and <= 1) continue;
                bad.Add($"{name} a {t:0.0}: {m}"); break;
            }
        }
        checks.That(bad.Count == 0, $"{cases.Length} brani strani: valori sempre sensati" + (bad.Count > 0 ? ". " + string.Join("; ", bad) : ""));
        var same = Make(Sheet(2, [.. Enumerable.Repeat("ancora", 30)]), 130).Arc;
        checks.That(!same.Scenes.Contains(Passage.Chorus), "Se si ripete tutto non si inventa un ritornello");
        checks.That(Make(Sheet(4, "uno", "due", "tre", "", "quattro", "cinque"), 60).Arc.PassageAt(22) == Passage.Pause, "Una pausa lunga è una parte a sé");
        var mute = Make(Lrc.Parse(""), 200).Arc;
        checks.That(mute.At(100) == Moment.Still && mute.At(0).Light < .7f && mute.At(199.9).Light < .6f, "Senza testo la scena apre, resta com'è e si chiude: il resto lo dice il suono");
    }

    static void Sounds(Checks checks)
    {
        // Un brano sintetico: venti secondi piano, venti forte, venti piano. I bassi battono sempre.
        static Vector4 Bands(double t) { if (t < 0) return default; float beat = MathF.Exp(-(float)(t * 2 % 1) * 5), loud = t is > 20 and < 40 ? .8f : .16f; return new(loud * (.4f + .6f * beat), loud * .7f, loud * .5f, 0); }
        var source = new Func<double, Vector4>(Bands);
        var sound = new Media.Sound();
        var flow = new Dictionary<int, float>(); int starts = 0; double when = 0; float before = 0;
        for (double t = 0; t < 60; t += 1 / 60.0)
        {
            sound.Follow(source, t);
            flow[(int)t] = sound.Flow;
            if (sound.Surge > .5f && before <= .5f) { starts++; when = t; }
            before = sound.Surge;
        }
        checks.That(flow[18] is > -.25f and < .25f && flow[25] > .35f && flow[45] < -.35f, $"Più piano e più forte del solito si riconoscono: {flow[18]:0.00} a regime, {flow[25]:0.00} nel tratto forte, {flow[45]:0.00} tornando piano");
        checks.That(starts == 1 && when is > 19.9 and < 20.5, $"L'ingresso improvviso si sente una volta, quando arriva: {when:0.00} s, {starts} in tutto");
        var jumped = new Media.Sound(); jumped.Follow(source, 25.5);
        var played = new Media.Sound(); for (double t = 0; t <= 25.5; t += 1 / 60.0) played.Follow(source, t); played.Follow(source, 25.5);
        checks.That(Math.Abs(jumped.Flow - played.Flow) < .12f, $"Saltando a metà si arriva allo stesso punto: {jumped.Flow:0.00} contro {played.Flow:0.00}");

        // Un ritmo regolare non è un ingresso, e nemmeno una serie di ingressi può arrivare più di una volta ogni sei secondi.
        var steady = new Func<double, Vector4>(t => t < 0 ? default : new(MathF.Exp(-(float)(t * 2 % 1) * 6), .4f, .3f, 0));
        var still = new Media.Sound(); int false_ = 0; for (double t = 0; t < 60; t += 1 / 60.0) { still.Follow(steady, t); if (still.Surge > .1f) false_++; }
        checks.That(false_ == 0, "Un ritmo regolare non viene preso per un ingresso");
        var sparse = new Func<double, Vector4>(t => t < 0 ? default : new(MathF.Exp(-(float)(t * 1.2 % 1) * 9), .02f, .01f, 0));
        var kick = new Media.Sound(); int struck = 0; for (double t = 0; t < 60; t += 1 / 60.0) { kick.Follow(sparse, t); if (kick.Surge > .1f) struck++; }
        checks.That(struck == 0, "Nemmeno una cassa da sola, con il vuoto tra un colpo e l'altro");
        var broken = new Func<double, Vector4>(t => t < 0 ? default : new Vector4(t % 5 < 3 ? .05f : .9f)); var fits = new Media.Sound(); var times = new List<double>(); before = 0;
        for (double t = 0; t < 90; t += 1 / 60.0) { fits.Follow(broken, t); if (fits.Surge > .5f && before <= .5f) times.Add(t); before = fits.Surge; }
        checks.That(times.Zip(times.Skip(1), (a, b) => b - a).All(gap => gap > 6), $"Mai due ingressi in meno di sei secondi ({times.Count} in un minuto e mezzo di strappi)");

        // Dal solo livello del mixer.
        var mixer = new Media.Sound(); int hits = 0; before = 0; var heard = new Dictionary<int, float>();
        for (int i = 0; i < 60 * 60; i++) { double t = i / 60.0; var b = Bands(t); mixer.Hear(b.X * .5f + b.Y * .5f, t); heard[(int)t] = mixer.Flow; if (mixer.Surge > .5f && before <= .5f) hits++; before = mixer.Surge; }
        checks.That(heard[25] > .3f && heard[45] < -.3f && hits == 1, $"Anche dal solo volume di Windows: {heard[25]:0.00} nel tratto forte, {heard[45]:0.00} tornando piano, {hits} ingresso");
        var silent = new Media.Sound(); for (int i = 0; i < 600; i++) silent.Hear(0, i / 60.0);
        checks.That(silent.Flow == 0 && silent.Surge == 0, "In silenzio non succede niente");
    }

    static unsafe void Images(Checks checks)
    {
        using var gpu = new Gpu(); using var text = new TextEngine(); using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var quality = new Quality(60, 1, true, 4);
        RenderOptions all = new(true, false, true), ground = new(true, false, false);
        byte[] Draw(SceneRenderer renderer, Show show, double t, RenderOptions options, Quality q, Ambient? own = null) { renderer.Render(new FrameInput(show, t, null, null, .3f, q, Own: own), target.Target, W, H, options); return gpu.Read(target); }
        static double Mean(byte[] p) { double sum = 0; for (int i = 0; i < p.Length; i += 4) sum += p[i] * .11 + p[i + 1] * .59 + p[i + 2] * .3; return sum / (p.Length / 4); }

        void Dress(Patch p) { p.Set(P.Fill, .8f); p.Set(P.Weighty, .7f); p.Set(P.Ghost, .6f); p.Set(P.Halation, .5f); p.Set(P.Bloom, .3f); p.Set(P.Motes, 0); }
        var show = Make(Whole, 140, Dress);
        using var one = new SceneRenderer(gpu, text); using var two = new SceneRenderer(gpu, text);
        double[] times = [2, 17.3, 31, 34.5, 60.2, 83, 105, 131];
        for (double t = 0; t < 40; t += .5) Draw(one, show, t, all, quality);
        bool same = times.All(t => Draw(one, show, t, all, quality).AsSpan().SequenceEqual(Draw(two, show, t, all, quality)));
        checks.That(same, "Dopo una pausa o uno spostamento si vede esattamente la stessa immagine");

        // Il fondo ha un movimento suo: si guarda di quanto cambia rispetto allo stesso istante senza andamento.
        var flat = Make(Whole, 140, p => { Dress(p); p.Set(P.Arc, 0); p.Set(P.BackLight, 1); });
        var lit = Make(Whole, 140, p => { Dress(p); p.Set(P.BackLight, 1); });
        double[] seen = [.. new[] { 1.0, 20, 38, 83, 138 }.Select(t => Mean(Draw(one, lit, t, ground, quality)) / Mean(Draw(two, flat, t, ground, quality)))];
        checks.That(seen[0] < seen[1] && seen[2] > seen[1] * 1.04 && seen[3] < seen[1] && seen[4] < seen[1] * .8, "Nell'immagine: inizio buio, strofa, ritornello più acceso, ponte più lontano, finale che si spegne (" + string.Join(", ", seen.Select(s => s.ToString("0.00"))) + ")");

        // Il brano finito nello sfondo del desktop: lì comanda la scena a riposo, e il finale non la deve lasciare al buio.
        Ambient rest = new(50, 0, 1, 1, 1, 1, new(0, 0, 1, 1)), half = rest with { Rest = .5f };
        double end = Mean(Draw(one, show, 139, all, quality, rest)), plain = Mean(Draw(two, show, 106, all, quality, rest)), middle = Mean(Draw(one, show, 139, all, quality, half)), playing = Mean(Draw(one, show, 139, all, quality, half with { Rest = 0 }));
        checks.That(Math.Abs(end - plain) < .2 && middle > playing && middle < end, $"A brano finito lo sfondo torna alla sua luce: {playing:0.0} mentre finisce, {middle:0.0} a metà passaggio, {end:0.0} a riposo (nel ritornello a riposo {plain:0.0})");

        // Movimento ridotto: la luce può respirare, ma il fondo non si avvicina e non si allontana.
        var calm = quality with { Pace = .4f };
        checks.That(Draw(one, show, 33.4, ground, calm).AsSpan().SequenceEqual(Draw(two, show, 33.4, ground, calm)) && Mean(Draw(one, show, 38, ground, calm)) > Mean(Draw(one, show, 1, ground, calm)), "Con il movimento ridotto resta solo la luce, lenta");
    }
}
