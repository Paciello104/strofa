using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Una visione che non stanca: quanto si muovono le scene automatiche, dove si legge, e se i comandi si leggono.</summary>
static class Calm
{
    public static int Run()
    {
        var checks = new Checks();
        Scenes(checks);
        Colors(checks);
        return checks.Result();
    }

    static void Scenes(Checks checks)
    {
        var lyrics = Sheet();
        var track = new Track("calma", "Prova", "Strofa", lyrics.Lines[^1].End + 8);
        const int Seeds = 400;
        foreach (var mode in new[] { GenerationMode.Adaptive, GenerationMode.Random })
        {
            float most = 0; var over = new List<string>(); int steady = 0; var kinds = new HashSet<SceneKind>(); var styles = new HashSet<string>();
            for (int i = 0; i < Seeds; i++)
            {
                var show = new Show(track, lyrics, new Variant { Mode = mode, Seed = (ulong)i * 7919 + 1 });
                foreach (var (id, limit) in StyleLibrary.Quiet) if (show.Base[id] > limit + 1e-4f) over.Add($"{show.StyleName}: {Params.Of(id).Label} {show.Base[id]:0.00}");
                for (int s = 0; s < show.SceneStart.Length; s++) most = Math.Max(most, show.SceneLook(s)[P.Camera]);
                if (show.Base.Pick(P.Steady) == 1) steady++;
                styles.Add(show.StyleName);
                for (int k = 0; k < lyrics.Lines.Length; k++) kinds.Add(show.KindOf(k));
            }
            checks.That(over.Count == 0 && most < .6f && steady == Seeds, $"{mode}: {Seeds} composizioni, tutte con fondo lento, camera sotto {most:0.00} e un solo punto di lettura" + (over.Count > 0 ? ". NO: " + string.Join("; ", over.Take(4)) : ""));
            checks.That(styles.Count >= (mode == GenerationMode.Adaptive ? 7 : 12) && kinds.Count >= 5, $"{mode}: la varietà resta, {styles.Count} stili e {kinds.Count} disposizioni diverse");
        }

        // Dove cade il centro delle frasi: nelle scene automatiche sempre lì, anche se la forma cambia.
        using var text = new TextEngine();
        double Wander(bool automatic)
        {
            double worst = 0;
            for (int i = 0; i < 24; i++)
            {
                var variant = new Variant { Mode = GenerationMode.Random, Seed = (ulong)i * 104729 + 3 };
                var show = new Show(track, lyrics, variant);
                if (!automatic) { variant.Look.Set(P.Steady, 0); show = new Show(track, lyrics, variant); }
                var view = new ViewSpec(1920, 1080, false);
                var centers = Enumerable.Range(0, lyrics.Lines.Length).Select(k => show.Compose(k, view, text).Center).ToArray();
                float x = centers.Average(c => c.X), y = centers.Average(c => c.Y);
                worst = Math.Max(worst, centers.Max(c => Math.Sqrt((c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y))));
            }
            return worst;
        }
        double free = Wander(false), still = Wander(true);
        checks.That(still < 64 && free > still * 3, $"Centro del testo da una frase all'altra: si sposta al massimo di {still:0} punti su 1920×1080 (senza: {free:0})");

        // Chi sceglie uno stile energico lo trova com'era; ciò che si regola a mano vince; ciò che era salvato non cambia.
        var chosen = new Show(track, lyrics, new Variant { Mode = GenerationMode.Hybrid, Style = "Kinetic Typography", Seed = 11 });
        checks.That(chosen.Base[P.Motion] > 1 && chosen.Base[P.Camera] > .6f && chosen.Base.Pick(P.Steady) == 0, $"Kinetic Typography scelto a mano: intensità {chosen.Base[P.Motion]:0.00} e camera {chosen.Base[P.Camera]:0.00}, intere");
        var own = new Variant { Mode = GenerationMode.Random, Seed = 5 }; own.Look.Set(P.Motion, 1.8f); own.Look.Set(P.Camera, 2.5f);
        var mine = new Show(track, lyrics, own);
        checks.That(mine.Base[P.Motion] == 1.8f && mine.Base[P.Camera] == 2.5f, "Intensità e camera regolate a mano per il brano: valgono intere");
        var global = new Patch(); global.Set(P.Motion, 1.6f);
        checks.That(new Show(track, lyrics, new Variant { Mode = GenerationMode.Random, Seed = 5 }, global).Base[P.Motion] == 1.6f, "Regolate per tutti i brani: valgono intere");
        var old = new Variant { Mode = GenerationMode.Random, Seed = 5, Kept = new Patch(), KeptFollows = true }; old.Kept.Set(P.Motion, 1.5f); old.Kept.Set(P.Camera, 1.4f); old.Kept.Set(P.BackSpeed, 1.3f);
        var past = new Show(track, lyrics, old);
        checks.That(past.Base[P.Motion] == 1.5f && past.Base[P.Camera] == 1.4f && past.Base[P.BackSpeed] == 1.3f && past.Base.Pick(P.Steady) == 0, "Un aspetto salvato con la 0.8.0 resta com'era: movimento, camera e composizione");
    }

    static LyricSheet Sheet()
    {
        string[] words = ["Resta", "ancora un minuto", "finché il buio è muto", "conto i passi tra le luci accese", "e non torno indietro", "sotto un cielo di vetro che non sa cadere", "ho una mappa disegnata male", "piano"];
        double at = 6;
        var lines = new List<LyricLine>();
        for (int round = 0; round < 2; round++)
            foreach (var line in words)
            {
                var parts = line.Split(' '); double each = .42; var list = new List<LyricWord>();
                for (int i = 0; i < parts.Length; i++) list.Add(new(parts[i], at + i * each, at + (i + 1) * each, i + 1 < parts.Length));
                lines.Add(new(line, at, at + parts.Length * each + .6, [.. list]));
                at += parts.Length * each + .7;
            }
        return new LyricSheet { Lines = [.. lines] };
    }

    // ------------------------------------------------------------ colori dei comandi

    static double Bright(uint c)
    {
        static double Line(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        return .2126 * Line((c >> 16 & 255) / 255.0) + .7152 * Line((c >> 8 & 255) / 255.0) + .0722 * Line((c & 255) / 255.0);
    }
    static double Ratio(uint a, uint b) { double x = Bright(a), y = Bright(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }

    static void Colors(Checks checks)
    {
        (string Name, uint Ink)[] grounds = [("fondo", Ink.Back), ("pannello", Ink.Panel), ("rialzato", Ink.Raised), ("puntato", Ink.Hover), ("scelto", Ink.Selected)];
        void All(string what, uint ink, double least, params string[] skip)
        {
            var worst = grounds.Where(g => !skip.Contains(g.Name)).Select(g => (g.Name, Ratio: Ratio(ink, g.Ink))).MinBy(g => g.Ratio);
            checks.That(worst.Ratio >= least, $"{what}: contrasto almeno {worst.Ratio:0.00}:1 (su {worst.Name}, minimo {least:0.0})");
        }
        All("Testo", Ink.Text, 4.5);
        All("Testo secondario", Ink.Dim, 4.5);
        All("Etichette della linea del tempo e note", Ink.Faint, 4.5, "scelto");
        All("Avviso", Ink.Warn, 4.5); All("Errore", Ink.Bad, 4.5); All("Conferma", Ink.Good, 4.5);
        All("Accento come testo", Ink.Accent, 4.5);
        All("Contorni di caselle ed elenchi", Ink.Edge, 3, "scelto");
        All("Binari e barre di scorrimento", Ink.Grip, 3, "rialzato", "puntato", "scelto");
        foreach (var (name, ink) in new[] { ("fermo", Ink.Accent), ("puntato", Ink.AccentHot), ("premuto", Ink.AccentDown) })
            checks.That(Ratio(Ink.OnAccent, ink) >= 4.5, $"Pulsante principale {name}: testo {Ratio(Ink.OnAccent, ink):0.0}:1");
        checks.That(Ratio(Ink.Accent, Ink.Panel) >= 3 && Ratio(Ink.Text, Ink.Panel) >= 3, $"Segno di ciò che è scelto {Ratio(Ink.Accent, Ink.Panel):0.0}:1, cerchio della tastiera {Ratio(Ink.Text, Ink.Panel):0.0}:1");
    }
}
