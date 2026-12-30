using Strofa.Lyrics;

namespace Strofa.Styles;

/// <summary>
/// Conta nel testo di un brano le parole di un vocabolario. Le voci sono radici: una parola conta se comincia così; con «=» davanti deve essere proprio quella.
/// Quelle in giapponese, cinese e coreano si cercano ovunque nella riga. Tutto avviene qui sul computer.
/// </summary>
sealed class Lexicon
{
    readonly int _tags;
    readonly (string Root, bool Whole, int Tag)[] _latin;
    readonly (string Text, int Tag)[] _signs;

    /// <param name="tags">Quanti argomenti distingue.</param>
    public Lexicon(int tags, IEnumerable<(int Tag, string Words)> rows)
    {
        _tags = tags;
        var (latin, signs) = (new List<(string, bool, int)>(), new List<(string, int)>());
        foreach (var (tag, words) in rows)
            foreach (var word in words.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Distinct())
                if (word[^1] > '\u2E7F') signs.Add((word, tag));
                else foreach (var root in Spell(word.TrimStart('='))) latin.Add((root, word[0] == '=', tag));
        (_latin, _signs) = ([.. latin.Distinct()], [.. signs.Distinct()]);

        // «rot[oa]»: rotto e rotta, ma non rotta come strada.
        static IEnumerable<string> Spell(string word)
        {
            int open = word.IndexOf('['), close = word.IndexOf(']');
            if (open < 0) return [word];
            return word[(open + 1)..close].Select(c => word[..open] + c + word[(close + 1)..]);
        }
    }

    /// <param name="title">Titolo del brano: conta quanto tre frasi, perché chi lo ha scritto l'ha scelto per dire di che cosa parla.</param>
    /// <returns>Quanto pesa ogni argomento, con quante radici diverse, e quante parole si sono lette.</returns>
    public (double[] Score, int[] Roots, double Words) Count(LyricSheet lyrics, string title)
    {
        var score = new double[_tags];
        var roots = new HashSet<(string, int)>();
        double words = 0;
        // Un ritornello ripetuto otto volte non vale otto frasi diverse.
        var lines = lyrics.Lines.Length > 0 ? lyrics.Lines.Select(l => l.Text) : lyrics.Plain.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var group in lines.GroupBy(SongNames.Fold)) Read(group.First(), 1 + .5 * Math.Log2(group.Count()));
        Read(title, 3);
        var found = new int[_tags];
        foreach (var (_, tag) in roots) found[tag]++;
        return (score, found, words);

        void Read(string text, double weight)
        {
            // Le parole latine finiscono dove c'è un segno; nelle scritture senza spazi una parola vale in media due caratteri e mezzo.
            var parts = string.Concat(text.Select(c => char.IsLetterOrDigit(c) && !SongNames.Eastern(c) ? c : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(SongNames.Fold).Where(p => p.Length > 0).ToArray();
            int signs = text.Count(SongNames.Eastern);
            words += weight * (signs / 2.5 + parts.Length);
            foreach (var part in parts)
                foreach (var (root, whole, tag) in _latin)
                    if (whole ? part == root : part.StartsWith(root, StringComparison.Ordinal)) { score[tag] += weight; roots.Add((root, tag)); }
            if (signs == 0) return;
            foreach (var (sign, tag) in _signs)
                for (int at = text.IndexOf(sign, StringComparison.Ordinal); at >= 0; at = text.IndexOf(sign, at + sign.Length, StringComparison.Ordinal)) { score[tag] += weight; roots.Add((sign, tag)); }
        }
    }
}
