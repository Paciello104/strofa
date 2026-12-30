using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>I preset con una linea del tempo: a quale brano appartengono, che cosa resta dell'utente, che cosa si vede tornando indietro.</summary>
static partial class Scores
{
    /// <summary>Come si dispongono le frasi vere di un brano con la sua partitura. Solo numeri: il testo non si stampa mai.</summary>
    public static void Measure(string key, string lyrics)
    {
        var score = Score.Find(key) ?? throw new ArgumentException("Partitura sconosciuta: " + key);
        using var measure = new TextEngine();
        var words = LyricFile.Load(lyrics);
        var show = new Show(new Track("prova", score.Song.Titles[0], score.Song.Artists[0], score.Song.Duration), words, score.NewVariant());
        var view = new ViewSpec(2560, 1440, false);
        for (int i = 0; i < words.Lines.Length; i++)
        {
            var plan = show.Compose(i, view, measure);
            var items = plan.Items.Where(p => p.Context == 0).ToArray();
            int rows = 0; float low = float.MinValue;
            foreach (var item in items.OrderBy(p => p.Y + p.Box.Baseline * p.Size)) if (item.Y + item.Box.Baseline * item.Size > low + item.Size * .6f) { rows++; low = item.Y + item.Box.Baseline * item.Size; }
            var line = words.Lines[i];
            Console.WriteLine($"{i,2} {line.Start,7:0.00}  {plan.Kind,-10} ingresso {plan.Entrance,2}  righe {rows}  corpo {items.Min(p => p.Size),4:0}-{items.Max(p => p.Size),-4:0}  x {items.Min(p => p.Left) / 2560:0.00}-{items.Max(p => p.Right) / 2560:0.00}  y {items.Min(p => p.Top) / 1440:0.00}-{items.Max(p => p.Bottom) / 1440:0.00}  chiave {string.Join(',', items.Where(p => p.Key).Select(p => p.Order + 1))} di {line.Words.Length}  in vista {plan.VisibleTo - plan.VisibleFrom:0.0} s, prima della prossima {(i + 1 < words.Lines.Length ? words.Lines[i + 1].Start - line.Words[^1].Start : 0):0.0} s");
        }
    }
}
