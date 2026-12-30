using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Ciò che non deve tornare com'era: parole in tempo anche nei passaggi fitti, tempi veri mai toccati, stime mostrate a frasi quando non bastano.</summary>
static unsafe partial class Pacing
{
    public static int Hold()
    {
        var checks = new Checks();
        using var measure = new TextEngine();
        // Due frasi principali cantate insieme per mezzo secondo: il karaoke ne mostra una riga sola, e le ultime parole della prima non trovano posto.
        foreach (var (name, sheet) in Material())
        {
            var words = new List<Reading>(); var over = new List<double>();
            foreach (var (layout, entrance) in new[] { (1, 0), (4, 1), (4, 5), (5, 8), (4, 12), (9, 13), (6, 0), (7, 0) })
            {
                var show = Dress(sheet, layout, entrance);
                for (int scene = 0; scene < sheet.Lines.Length; scene += 2) Follow(show, scene, layout == 9 ? Small : Wide, measure, words, over);
            }
            var s = Sum(words, over);
            checks.That(s.Inside > .92 && s.Late < .15 && s.Lost <= words.Count / (name == "voci sovrapposte" ? 30 : 200), $"{name}: {s.Inside * 100:0}% delle parole in tempo, 95% entro {s.Worst * 1000:+0;-0;0} ms, {s.Late * 100:0}% ancora in moto alla successiva, {s.Lost} su {words.Count} mai leggibili");
        }

        // Parole a pochi millesimi l'una dall'altra, e perfino allo stesso istante.
        var tight = Lrc.Parse("[00:02.000]<00:02.000>una <00:02.004>due <00:02.010>tre <00:02.010>quattro <00:02.030>cinque <00:02.055>sei<00:02.300>\n[00:02.400]<00:02.400>poi <00:02.900>basta<00:03.400>\n[00:08.000]fine");
        foreach (int entrance in new[] { 1, 5, 6, 7, 8, 12 })
        {
            var words = new List<Reading>(); Follow(Dress(tight, 4, entrance), 0, Wide, measure, words, []);
            checks.That(words.Count == 6 && words.TrueForAll(w => w.Seen is >= -Early and <= Late), $"Sei parole in 55 millesimi, {Params.Entrances[entrance]}: tutte leggibili in tempo ({string.Join(" ", words.Select(w => (w.Seen * 1000).ToString("+0;-0;0")))} ms)");
        }

        // Nello stesso brano una frase lenta e una fitta non si comportano allo stesso modo.
        var mixed = Dress(Lrc.Parse("[00:02.000]<00:02.000>piano <00:03.500>piano <00:05.000>piano<00:06.500>\n[00:09.000]<00:09.000>corri <00:09.120>corri <00:09.240>corri <00:09.360>corri<00:09.480>\n[00:09.500]<00:09.500>ancora <00:09.620>ancora <00:09.740>ancora<00:09.900>\n[00:14.000]fine"), 4, 1);
        var (slow, quick) = (mixed.Compose(0, Wide, measure), mixed.Compose(1, Wide, measure));
        checks.That(slow.Items[0].Room > 1 && quick.Items[0].Room < .13 && slow.Haste > .99 && quick.Haste < 1, $"Ogni frase ha il suo passo: spazio {slow.Items[0].Room:0.00} s e {quick.Items[0].Room:0.00} s, uscita al {slow.Haste * 100:0}% e al {quick.Haste * 100:0}% del tempo solito");
        checks.That(quick.ExitAt <= mixed.Lyrics.Lines[2].Start + .07, "La frase fitta comincia a uscire quando attacca la successiva");

        // I tempi veri non si toccano mai, qualunque sia la velocità; le stime che non bastano si mostrano intere.
        checks.That(Material().All(m => { var show = Dress(m.Sheet, 4, 1); return m.Sheet.Lines.Select((line, i) => (line, plan: show.Compose(i, Wide, measure))).All(p => p.line.Words.All(w => p.plan.Items.Any(item => item.Context == 0 && item.Start == w.Start))); }), "Con i tempi delle parole ogni parola resta al suo istante esatto");
        var loose = Dress(Lrc.Parse("[00:10.00]parole che si perdono dentro una pausa lunga\n[00:22.00]e queste invece vanno di seguito senza lasciare spazio\n[00:24.20]fine"), 4, 1);
        var (vague, sure) = (loose.Lyrics.Lines[0], loose.Lyrics.Lines[1]);
        var whole = loose.Compose(0, Wide, measure).Items.Where(i => i.Context == 0).Select(i => i.Start).ToArray();
        checks.That(Lrc.Vague(vague) && !Lrc.Vague(sure), "Stima inaffidabile dove alla frase avanza molto tempo, affidabile dove è cantata di fila");
        checks.That(whole.Min() == 10 && whole.Max() <= 10.31, $"Allora la frase arriva tutta insieme al suo attacco, che è vero ({(whole.Max() - 10) * 1000:0} ms dalla prima all'ultima parola)");
        checks.That(loose.Lyrics.Lines[0].Words[^1].Start > 10.5 && loose.Lyrics.Lines[0].WordTiming == Timing.Estimated, "Nel testo la stima resta, dichiarata come tale: cambia solo ciò che si vede");

        // La stima: sillabe, lettere, virgole, fine frase.
        double[] Lengths(string text, double room) => [.. Lrc.Estimate(text, 0, room)!.Words.Select(w => w.End - w.Start)];
        var plain = Lengths("sole precipitevolissimevolmente sole", 60);
        checks.That(plain[1] > plain[0] * 3 && plain[2] > plain[0] * 1.3, "Una parola lunga dura di più, e l'ultima si allunga");
        checks.That(Lengths("sole, sole sole", 60)[0] > Lengths("sole sole sole", 60)[0] * 1.3, "Dopo una virgola si respira");
        checks.That(Lengths("the phone rang", 60)[1] < Lengths("la phone rang", 60)[1], "In inglese la e finale non si canta");
        checks.That(Lengths("사랑해요 나", 60)[0] > Lengths("사 나", 60)[0] * 2 && Lengths("Привет я", 60)[0] > Lengths("я я", 60)[0] * 1.4, "Coreano e cirillico contano le loro sillabe");
        checks.That(new[] { .05, .4, 1.5, 3, 60 }.All(room => Lrc.Estimate("tante parole in poco spazio, una dopo l'altra", 0, room) is { } line && line.Words.Zip(line.Words.Skip(1)).All(p => p.Second.Start >= p.First.Start && p.First.End <= p.Second.Start + 1e-6) && line.Words[^1].End <= room + 1e-6), "La stima resta in ordine e dentro la sua frase, anche se dura un ventesimo di secondo");

        Jumps(checks);
        return checks.Result();
    }

    /// <summary>Dopo un salto si vede subito ciò che si vedrebbe arrivandoci ascoltando, anche tra frasi di un decimo di secondo.</summary>
    static void Jumps(Checks checks)
    {
        const int W = 640, H = 360;
        using var gpu = new Gpu(); using var text = new TextEngine(); using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var sheet = Lrc.Parse(string.Join("\n", Enumerable.Range(0, 40).Select(i => $"[{Stamp(2 + i * .12)}]<{Stamp(2 + i * .12)}>frase{i}<{Stamp(2.1 + i * .12)}>")) + "\n[00:12.000]fine");
        var show = Dress(sheet, 4, 1);
        byte[] At(SceneRenderer renderer, double time) { renderer.Render(new FrameInput(show, time, null, null, 0, Quality.Of(new Settings()), 0), target.Target, W, H, new RenderOptions(false, false, true)); return gpu.Read(target); }
        using var steady = new SceneRenderer(gpu, text);
        int same = 0, all = 0, blank = 0;
        for (double time = 1.9; time < 6; time += 1 / 60.0)
        {
            var seen = At(steady, time);
            if ((int)Math.Round((time - 1.9) * 60) % 20 != 10) continue;
            using var fresh = new SceneRenderer(gpu, text); var jumped = At(fresh, time); all++;
            if (seen.AsSpan().SequenceEqual(jumped)) same++; if (!jumped.Any(b => b > 100)) blank++;
        }
        checks.That(same == all && blank == 0, $"Dopo un salto tra frasi di 0,12 s l'immagine è subito quella giusta: {same} su {all}, vuote {blank}");
    }
}
