using System.Globalization;
using System.Net;
using System.Text;

namespace Strofa.Lyrics;

/// <summary>Da dove vengono i tempi delle parole di una frase. L'interfaccia deve sempre poterlo dire. Misti: alcuni indicati, altri stimati.</summary>
enum Timing { Exact, Estimated, Mixed }

/// <param name="SpaceAfter">Falso tra caratteri cinesi e giapponesi, che si dispongono senza spazi.</param>
/// <param name="Parts">Tempi delle sillabe, quando il file li contiene: quota della parola già cantata e istante.</param>
/// <param name="Guess">Vero se i tempi di questa parola sono una stima: nessun file e nessuna persona li ha indicati.</param>
readonly record struct LyricWord(string Text, double Start, double End, bool SpaceAfter, (float Share, double Time)[]? Parts = null, bool Guess = false)
{
    /// <summary>Quota della parola già cantata, da 0 a 1.</summary>
    public float SungAt(double time)
    {
        double from = Start, share = 0;
        if (Parts != null)
            foreach (var (nextShare, nextTime) in Parts)
            {
                if (time < nextTime) return (float)(share + (nextShare - share) * Math.Clamp((time - from) / Math.Max(1e-6, nextTime - from), 0, 1));
                (from, share) = (nextTime, nextShare);
            }
        return (float)(share + (1 - share) * Math.Clamp((time - from) / Math.Max(1e-6, End - from), 0, 1));
    }
}

sealed record LyricLine(string Text, double Start, double End, LyricWord[] Words)
{
    public Timing WordTiming => Array.TrueForAll(Words, w => !w.Guess) ? Timing.Exact : Array.TrueForAll(Words, w => w.Guess) ? Timing.Estimated : Timing.Mixed;
}

sealed class LyricSheet
{
    public string? Title, Artist;
    public LyricLine[] Lines = [];
    /// <summary>Seconde voci: si vedono insieme alla frase principale, senza sostituirla.</summary>
    public LyricLine[] Second = [];
    /// <summary>Vero se il file contiene testo ma nessun tempo: non si inventano sincronizzazioni.</summary>
    public bool Unsynced;
    public bool Instrumental;
    /// <summary>Testo senza tempi, una riga per frase.</summary>
    public string Plain = "";
    /// <summary>Frasi che aspettano ancora un tempo, quando le altre lo hanno già.</summary>
    public string[] Pending = [];
    public int IgnoredLines;

    /// <summary>Lo stesso testo con altri tempi.</summary>
    /// <param name="pending">Le frasi ancora senza tempo, se cambiano.</param>
    public LyricSheet With(LyricLine[] lines, string[]? pending = null) => new() { Title = Title, Artist = Artist, Lines = lines, Second = Second, Plain = Plain, Pending = pending ?? Pending };

    /// <summary>Ultima riga iniziata prima di <paramref name="time"/>, oppure -1.</summary>
    public int IndexAt(double time) => IndexAt(Lines, time);

    public static int IndexAt(LyricLine[] lines, double time)
    {
        int low = 0, high = lines.Length - 1, found = -1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            if (lines[mid].Start <= time) { found = mid; low = mid + 1; } else high = mid - 1;
        }
        return found;
    }
}

/// <summary>
/// Legge e scrive LRC ed LRC esteso (tempi per parola tra parentesi angolari). Ciò che LRC non sa dire sta in righe [strofa:…], che gli altri
/// programmi e le versioni precedenti ignorano come ogni etichetta sconosciuta. Dopo una riga con un tempo:
/// [strofa:fine 00:07.000 voce 2 stime 0,2] è la sua fine, la sua voce e quali parole hanno tempi stimati; [strofa:resta testo] è una frase senza tempo.
/// </summary>
static class Lrc
{
    const string Own = "strofa", Rest = "resta ";
    const double SecondsPerSyllable = 0.40;   // ritmo massimo dentro un gruppo di caratteri giapponesi con un tempo solo
    // La stima quando si sa solo l'inizio delle frasi. Regolata su 79 brani annotati da persone e 36 battuti a mano (docs/20): una parola pesa le sue sillabe, un po'
    // le sue lettere e la pausa di una virgola; la fine di una frase si allunga sempre. Il ritmo del brano e la riga dopo non aggiungono niente di misurabile.
    const double Letter = .16, Breath = 1, Tail = 2.5, SecondsPerUnit = .25;
    /// <summary>Quanto tempo può avanzare a una frase rispetto al passo solito prima che la stima non sappia più dove cadono le pause.</summary>
    const double Roomy = 1.25;
    const double LongestHold = 2.5;           // quanto resta una riga se dopo c'è un lungo vuoto
    const double Briefest = 0.001, Shortest = 0.05;   // una parola e una frase hanno sempre una durata, anche se il file non gliene dà una

    public static LyricSheet Parse(string content)
    {
        var sheet = new LyricSheet();
        var stamped = new List<(double Start, string Body, double Shift, string? Note)>();
        var plain = new StringBuilder();
        var pending = new List<string>();
        double offset = 0;
        Span<double> stamps = stackalloc double[32];

        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            int count = 0;
            while (count < stamps.Length && TryStamp(line, '[', ']', out double time, out int length))
            {
                stamps[count++] = time;
                line = line[length..].TrimStart();
            }
            if (count > 0)
            {
                // Una riga ripetuta a più tempi porta le marche di una volta sola, quella più vicina: per le altre si spostano insieme alla riga.
                double origin = double.NaN;
                if (count > 1 && LyricFile.Marked(line, 0, null, 0).Marks is [var first, ..])
                    foreach (double stamp in stamps[..count]) if (!(Math.Abs(stamp - first.Time) >= Math.Abs(origin - first.Time))) origin = stamp;
                for (int i = 0; i < count; i++) stamped.Add((stamps[i], line, double.IsNaN(origin) ? 0 : stamps[i] - origin, null));
            }
            else if (line[0] == '[' && line[^1] == ']' && line.IndexOf(':') is > 0 and var colon)
            {
                var value = line[(colon + 1)..^1].Trim();
                switch (line[1..colon].ToLowerInvariant())
                {
                    case Own when value.StartsWith(Rest): pending.Add(value[Rest.Length..]); break;
                    case Own when stamped.Count > 0: stamped[^1] = stamped[^1] with { Note = value }; break;
                    case "ti": sheet.Title = value; break;
                    case "ar": sheet.Artist = value; break;
                    // Convenzione LRC: un valore positivo anticipa il testo.
                    case "offset" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms): offset = -ms / 1000; break;
                }
            }
            else
            {
                plain.Append(line).Append('\n');
                sheet.IgnoredLines++;
            }
        }
        if (stamped.Count == 0) sheet.Plain = plain.ToString().TrimEnd();
        sheet.Pending = [.. pending];
        return Assemble(sheet, stamped.ConvertAll(s => Noted(LyricFile.Marked(s.Body, Math.Max(0, s.Start + offset), null, offset + s.Shift), s.Note, offset)));
    }

    /// <summary>Aggiunge a una riga ciò che dice la sua etichetta: coppie di nome e valore, quelle sconosciute si saltano.</summary>
    static RawLine Noted(RawLine line, string? note, double offset)
    {
        var parts = note?.Split(' ') ?? [];
        for (int i = 0; i + 1 < parts.Length; i += 2)
            line = parts[i] switch
            {
                "fine" when TryStamp($"[{parts[i + 1]}]", '[', ']', out double end, out _) => line with { End = Math.Max(0, end + offset) },
                "voce" => line with { Second = parts[i + 1] == "2" },
                "stime" => line with { Guesses = [.. parts[i + 1].Split(',').Select(n => int.TryParse(n, out int word) ? word : -1)] },
                _ => line,
            };
        return line;
    }

    /// <summary>Ordina le righe, stabilisce quando finiscono e separa le seconde voci.</summary>
    public static LyricSheet Assemble(LyricSheet sheet, List<RawLine> raws)
    {
        // OrderBy mantiene l'ordine del file tra righe con lo stesso tempo.
        LyricLine[] Voice(bool second)
        {
            var sorted = raws.Where(r => r.Second == second || r.Text.Trim().Length == 0).OrderBy(r => r.Start).ToArray();
            var lines = new List<LyricLine>(sorted.Length);
            for (int i = 0; i < sorted.Length; i++)
                if (Build(sorted[i], i + 1 < sorted.Length ? sorted[i + 1].Start : double.PositiveInfinity) is { } line) lines.Add(line);
            return [.. lines];
        }
        sheet.Second = Voice(true);
        sheet.Lines = Voice(false);
        if (sheet.Lines.Length == 0) (sheet.Lines, sheet.Second) = (sheet.Second, []);
        sheet.Unsynced = sheet.Lines.Length == 0 && sheet.Plain.Length > 0;
        return sheet;
    }

    static LyricLine? Build(RawLine raw, double next)
    {
        var text = raw.Text.Trim() is "♪" or "♫" or "♪♪" ? "" : raw.Text;       // segno di parte strumentale: chiude la riga precedente
        var pieces = Split(text);
        if (pieces.Count == 0) return null;

        double start = raw.Start;
        var weights = Weights(pieces.ConvertAll(p => p.Text));
        double total = weights.Sum() + Tail, sung = total * SecondsPerUnit;
        // Una riga cancellata subito dalla successiva dura comunque un attimo, ma non oltre l'inizio di quella.
        double stop = next > start ? next : start + Shortest;
        double end = Math.Min(stop, raw.End ?? start + sung + LongestHold);
        if (end <= start) end = Math.Min(stop, start + Shortest);
        var words = new LyricWord[pieces.Count];
        var marks = raw.Marks;

        if (marks.Count > 0)
        {
            end = Math.Max(Math.Min(stop, start + Shortest), Math.Min(stop, Math.Max(raw.End ?? 0, marks[^1].Time + (raw.End == null ? LongestHold : 0))));
            var parts = new List<(float, double)>();
            for (int i = 0; i < pieces.Count; i++)
            {
                // Ogni parola parte dall'ultima marca che la precede; le marche al suo interno sono sillabe.
                var (value, at, space) = pieces[i];
                double from = start, to = end;
                parts.Clear();
                foreach (var m in marks)
                {
                    if (m.At <= at) from = m.Time;
                    else if (m.At < at + value.Length) parts.Add(((float)(m.At - at) / value.Length, m.Time));
                    else { to = m.Time; break; }
                }
                words[i] = new(value, from, Math.Max(from + Briefest, to), space, parts.Count > 0 ? [.. parts] : null, raw.Guesses?.Contains(i) == true);
            }
            Spread(words);
            start = Math.Min(start, words[0].Start);
        }
        else
        {
            double unit = Math.Min(end - start, sung) / total, at = start;
            for (int i = 0; i < pieces.Count; i++)
            {
                double share = unit * (weights[i] + (i + 1 == pieces.Count ? 1 : 0));
                words[i] = new(pieces[i].Text, at, at + share, pieces[i].Space, null, true);
                at += share;
            }
        }
        return new LyricLine(Join(words), start, end, words);
    }

    /// <summary>
    /// Il giapponese non ha spazi: chi lo sincronizza segna l'inizio di un gruppo di caratteri. Quell'istante è vero e resta; i caratteri che seguono
    /// si ripartiscono il tempo fino alla marca successiva, e sono dichiarati come stime.
    /// </summary>
    static void Spread(LyricWord[] words)
    {
        for (int i = 0; i < words.Length;)
        {
            int to = i + 1;
            while (to < words.Length && words[to].Start == words[i].Start && words[to].Parts == null && !words[to - 1].SpaceAfter) to++;
            if (to - i > 1 && words[i].Parts == null)
            {
                double syllables = 0;
                for (int k = i; k < to; k++) syllables += Syllables(words[k].Text);
                double at = words[i].Start, step = Math.Min((words[to - 1].End - at) * .96, syllables * SecondsPerSyllable) / syllables;
                for (int k = i; k < to; k++)
                {
                    double end = at + step * Syllables(words[k].Text);
                    words[k] = words[k] with { Start = at, End = Math.Max(at + Briefest, end), Guess = k > i || words[k].Guess };
                    at = end;
                }
            }
            i = to;
        }
    }

    /// <summary>
    /// Vero se di una frase si sa solo quando comincia e le avanza tempo: da qualche parte c'è una pausa o una nota tenuta, e nessuno ha scritto dove. Misurato: lì la stima
    /// sbaglia in media di oltre un terzo di secondo, contro meno di un decimo in una frase cantata di fila. Conviene mostrarla intera, dall'istante che si conosce.
    /// </summary>
    public static bool Vague(LyricLine line) => line.Words.Length > 4 && line.WordTiming == Timing.Estimated && line.End - line.Start > Roomy * SecondsPerUnit * (Weights([.. line.Words.Select(w => w.Text)]).Sum() + Tail);

    public static string Join(LyricWord[] words) => string.Concat(words.Select(w => w.SpaceAfter ? w.Text + " " : w.Text)).TrimEnd();

    /// <summary>Riga con tempi di parola stimati, a partire dal solo testo: la usa l'editor dei tempi.</summary>
    public static LyricLine? Estimate(string text, double start, double next) => Build(new(start, null, text, [], false), next);

    /// <summary>
    /// Scrive LRC esteso; riletto da qui dà gli stessi tempi entro un millisecondo. Le stime che si possono rifare dal testo restano senza marche.
    /// Una riga vuota dove tutto tace dice anche agli altri programmi quando una frase finisce.
    /// </summary>
    public static string Write(LyricSheet sheet)
    {
        var text = new StringBuilder();
        if (sheet.Title != null) text.Append($"[ti:{sheet.Title}]\n");
        if (sheet.Artist != null) text.Append($"[ar:{sheet.Artist}]\n");
        if (sheet.Lines.Length == 0) return text.Append(sheet.Plain).Append('\n').ToString();
        double until = double.MaxValue;
        foreach (var (line, second) in sheet.Lines.Select(l => (l, false)).Concat(sheet.Second.Select(l => (l, true))).OrderBy(p => p.l.Start))
        {
            if (line.Start > until + .05) text.Append(Stamp(until, '[', ']')).Append('\n');
            until = until == double.MaxValue ? line.End : Math.Max(until, line.End);
            text.Append(Stamp(line.Start, '[', ']'));
            bool plain = Guessed(line);
            if (plain) text.Append(TryStamp(line.Text, '[', ']', out _, out _) ? "&#91;" + Escape(line.Text)[1..] : Escape(line.Text));
            else
            {
                foreach (var word in line.Words)
                {
                    text.Append(Stamp(word.Start, '<', '>'));
                    int at = 0;
                    foreach (var (share, time) in word.Parts ?? [])
                    {
                        int to = Math.Clamp((int)MathF.Round(share * word.Text.Length), at, word.Text.Length);
                        text.Append(Escape(word.Text[at..to])).Append(Stamp(time, '<', '>'));
                        at = to;
                    }
                    text.Append(Escape(word.Text[at..])).Append(Stamp(word.End, '<', '>')).Append(word.SpaceAfter ? " " : "");
                }
            }
            text.Append($"\n[{Own}:fine {Stamp(line.End)} voce {(second ? 2 : 1)}");
            if (!plain && line.WordTiming != Timing.Exact) text.Append(" stime ").AppendJoin(',', Enumerable.Range(0, line.Words.Length).Where(i => line.Words[i].Guess));
            text.Append("]\n");
        }
        text.Append(Stamp(until, '[', ']')).Append('\n');
        foreach (var rest in sheet.Pending) text.Append($"[{Own}:{Rest}{rest}]\n");
        return text.ToString();
    }

    /// <summary>Vero se rileggendo il solo testo della frase si ottengono le stesse stime: allora non serve scriverle.</summary>
    static bool Guessed(LyricLine line)
    {
        if (line.WordTiming != Timing.Estimated || Build(new(line.Start, line.End, line.Text, [], false), double.PositiveInfinity)?.Words is not { } words || words.Length != line.Words.Length) return false;
        for (int i = 0; i < words.Length; i++) if (Math.Abs(words[i].Start - line.Words[i].Start) + Math.Abs(words[i].End - line.Words[i].End) > .0005) return false;
        return true;
    }

    static string Stamp(double time)
    {
        long ms = (long)Math.Round(Math.Max(0, time) * 1000);
        return string.Create(CultureInfo.InvariantCulture, $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}");
    }
    static string Stamp(double time, char open, char close) => open + Stamp(time) + close;

    /// <summary>Un testo che riletto sembrerebbe un'entità o un tag si scrive in modo che torni uguale. Gli altri restano come sono.</summary>
    static string Escape(string text) => text.Contains('<') || WebUtility.HtmlDecode(text) != text ? text.Replace("&", "&amp;").Replace("<", "&lt;") : text;

    /// <summary>Parole separate da spazi; cinese e giapponese un carattere alla volta, con la punteggiatura attaccata.</summary>
    static List<(string Text, int At, bool Space)> Split(string text)
    {
        var result = new List<(string, int, bool)>();
        int from = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool space = i == text.Length || char.IsWhiteSpace(text[i]);
            bool breaks = !space && from >= 0 && IsUnspaced(text[i]);
            if (from >= 0 && (space || breaks))
            {
                result.Add((text[from..i], from, space && i < text.Length));
                from = -1;
            }
            if (!space && from < 0) from = i;
        }
        return result;
    }

    internal static bool IsUnspaced(char c) => c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF';

    // Parole che bastano a dire che una riga è inglese o francese: lì molte e finali si scrivono e non si cantano.
    static readonly HashSet<string> Silent = [.. "the you my and is it its it's of to for that we your with this what when don't i'm i'll can't was are not have just like know if they she her his je les des est pas dans pour avec une nous vous sur c'est cette j'ai n'est leur mais comme elle".Split(' ')];

    /// <summary>Quanto pesa ogni parola nel tempo di una frase: sufficiente per ripartire una durata, mai presentato come tempo esatto.</summary>
    static double[] Weights(List<string> words)
    {
        bool mute = words.Any(w => Silent.Contains(w.Trim(Around).Replace('’', '\'').ToLowerInvariant())), kana = words.Any(w => w.Any(c => c is >= '\u3040' and <= '\u30FF'));
        return [.. words.Select(w => Syllables(w, mute, kana) + Letter * Math.Max(1, w.Count(char.IsLetterOrDigit)) + (",;:.!?…—、。，！？".Contains(w[^1]) ? Breath : 0))];
    }
    static readonly char[] Around = [.. ",;:.!?…—\"“”«»()[]'"];

    /// <param name="mute">Vero se la lingua ha la e finale muta.</param>
    /// <param name="kana">Vero in una riga giapponese: lì un ideogramma vale di solito due sillabe, in cinese una lunga.</param>
    static double Syllables(string word, bool mute = false, bool kana = true)
    {
        const string Vowels = "aeiouyàáâãäåæèéêëìíîïòóôõöøœùúûüýÿāēīōūąęıơưаеёиоуыэюяієїαεηιουωάέήίόύώ", Small = "ゃゅょぁぃぅぇぉャュョァィゥェォ";
        double count = 0;
        bool inside = false;
        foreach (char raw in word)
        {
            char c = char.ToLowerInvariant(raw);
            if (IsUnspaced(c)) { count += c <= '\u30FF' ? Small.Contains(c) ? 0 : 1 : kana ? 2 : 1.5; inside = false; continue; }
            if (c is >= '\uAC00' and <= '\uD7A3') { count++; inside = false; continue; }      // in coreano ogni segno è una sillaba
            bool vowel = Vowels.Contains(c) || c > '\u00FF' && "aeiouy".Contains(c.ToString().Normalize(NormalizationForm.FormD)[0]);
            if (vowel && !inside) count++;
            inside = vowel;
        }
        if (mute && count > 1 && word.Trim(Around).ToLowerInvariant() is { Length: > 2 } bare)
        {
            bool Consonant(int back) => !Vowels.Contains(bare[^back]);
            if (bare[^1] == 'e' && Consonant(2) && !(bare[^2] == 'l' && Consonant(3)) || bare[^1] == 'd' && bare[^2] == 'e' && Consonant(3) && bare[^3] is not ('t' or 'd') || bare[^1] == 's' && bare[^2] == 'e' && Consonant(3) && bare[^3] is not ('s' or 'x' or 'z' or 'c')) count--;
        }
        return Math.Max(1, count);
    }

    /// <summary>Riconosce [mm:ss], [mm:ss.xx], [mm:ss.xxx] e [hh:mm:ss.xx] all'inizio del testo.</summary>
    public static bool TryStamp(ReadOnlySpan<char> text, char open, char close, out double time, out int length)
    {
        time = 0; length = 0;
        if (text.Length < 5 || text[0] != open || !char.IsAsciiDigit(text[1])) return false;
        int end = text.IndexOf(close);
        if (end < 0) return false;
        int parts = 0;
        foreach (var range in text[1..end].Split(':'))
        {
            var part = text[1..end][range];
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)) return false;
            time = time * 60 + value;
            parts++;
        }
        length = end + 1;
        return parts is 2 or 3;
    }
}
