using Strofa.Profiles;

namespace Strofa.Lyrics;

/// <summary>
/// Correzioni ai tempi di un testo. Restituiscono un testo nuovo, oppure lo stesso se il gesto non ha spazio o non cambia nulla:
/// i tempi restano sempre finiti, in ordine e dentro la loro frase, e nessuna durata scende a zero.
/// </summary>
static class Retiming
{
    const double LineGap = .1, WordLength = .04;          // quanto si lascia di norma tra due frasi e a una parola
    const double Tightest = .008;                         // sotto questo spazio un bordo non ha dove andare
    const double Same = .0005;

    /// <summary>Quanto lasciare libero in uno spazio: la misura normale, meno se lo spazio è poco, zero se non basta per nessuno.</summary>
    static double Margin(double room, double normal) => room < Tightest ? 0 : Math.Min(normal, room / 4);

    /// <summary>Sposta l'inizio di una frase con tutte le sue parole, senza scavalcare le vicine.</summary>
    public static LyricSheet MoveLine(LyricSheet sheet, int index, double to)
    {
        if (!double.IsFinite(to) || index < 0 || index >= sheet.Lines.Length) return sheet;
        var lines = (LyricLine[])sheet.Lines.Clone();
        var line = lines[index];
        double before = index > 0 ? lines[index - 1].Start : 0, after = index + 1 < lines.Length ? lines[index + 1].Start : double.PositiveInfinity;
        double margin = Margin(after - before, LineGap);
        if (margin == 0) return sheet;
        to = Math.Clamp(to, index > 0 ? before + margin : 0, after - margin);
        if (Math.Abs(to - line.Start) < Same) return sheet;
        double end = Math.Max(to + margin, Math.Min(line.End + (to - line.Start), after));
        // Le parole mantengono le proporzioni nello spazio che resta.
        lines[index] = Stretch(line, to, end, (end - to) / Math.Max(.001, line.End - line.Start));
        if (index > 0 && (lines[index - 1].End > to || Math.Abs(lines[index - 1].End - line.Start) < .02)) lines[index - 1] = Cut(lines[index - 1], to);
        return sheet.With(lines);
    }

    /// <summary>Accorcia o allunga una frase; le parole si stringono solo se non ci stanno più.</summary>
    static LyricLine Cut(LyricLine line, double end) => Stretch(line, line.Start, end, line.Words[^1].End > end ? (end - line.Start) / Math.Max(.001, line.Words[^1].End - line.Start) : 1);

    static LyricLine Stretch(LyricLine line, double start, double end, double scale)
    {
        double Move(double time) => start + (time - line.Start) * scale;
        return line with { Start = start, End = end, Words = scale == 1 && start == line.Start ? line.Words : Array.ConvertAll(line.Words, w => Fit(w, Move(w.Start), Move(w.End))) };
    }

    /// <summary>La stessa parola in un altro spazio: le sue sillabe mantengono le proporzioni.</summary>
    static LyricWord Fit(LyricWord word, double start, double end)
    {
        double scale = (end - start) / Math.Max(.001, word.End - word.Start);
        return word with { Start = start, End = end, Parts = word.Parts is { } parts ? Array.ConvertAll(parts, p => (p.Share, start + (Math.Clamp(p.Time, word.Start, word.End) - word.Start) * scale)) : null };
    }

    /// <summary>Sposta un bordo di una parola. Da quel momento i suoi tempi contano come esatti, li ha indicati l'utente; quelli delle altre restano ciò che erano.</summary>
    /// <param name="end">Vero per il bordo destro.</param>
    public static LyricSheet MoveWord(LyricSheet sheet, int index, int word, double to, bool end)
    {
        if (!double.IsFinite(to) || index < 0 || index >= sheet.Lines.Length || word < 0 || word >= sheet.Lines[index].Words.Length) return sheet;
        var line = sheet.Lines[index];
        var words = (LyricWord[])line.Words.Clone();
        var w = words[word];
        // Il bordo si muove tra l'inizio e la fine di due vicine, o fino al limite della frase: ognuna deve conservare una durata.
        int beside = end ? word + 1 : word - 1;
        bool shared = beside >= 0 && beside < words.Length;
        double low = end ? w.Start : shared ? words[beside].Start : line.Start, high = !end ? w.End : shared ? words[beside].End : line.End;
        double margin = Margin(high - low, WordLength);
        if (margin == 0) return sheet;
        if (end || shared) low += margin;
        if (!end || shared) high -= margin;
        to = Math.Clamp(to, low, high);
        if (Math.Abs(to - (end ? w.End : w.Start)) < Same) return sheet;
        words[word] = (end ? Fit(w, w.Start, to) : Fit(w, to, w.End)) with { Guess = false };
        if (shared)
        {
            var other = words[beside];
            if (end) { if (to > other.Start) words[beside] = Fit(other, to, other.End); }
            else if (other.End > to || Math.Abs(other.End - w.Start) < .01) words[beside] = Fit(other, other.Start, to);
        }
        var lines = (LyricLine[])sheet.Lines.Clone();
        lines[index] = line with { Words = words };
        return sheet.With(lines);
    }

    /// <summary>Aggiunge frasi nuove tra quelle che hanno già un tempo: ognuna finisce al più tardi quando comincia la successiva.</summary>
    public static LyricLine[] Join(IEnumerable<LyricLine> lines, IEnumerable<LyricLine> added)
    {
        LyricLine[] all = [.. lines.Concat(added).OrderBy(l => l.Start)];
        for (int i = 0; i + 1 < all.Length; i++) if (all[i].End > all[i + 1].Start && all[i + 1].Start - all[i].Start >= Tightest) all[i] = Cut(all[i], all[i + 1].Start);
        return all;
    }
}

/// <summary>
/// I tempi battuti ascoltando. Appartengono al brano e al testo su cui si è cominciato, e possono finire solo lì.
/// </summary>
/// <param name="rest">Vero per continuare con le sole frasi che aspettano ancora un tempo.</param>
sealed class Tapping(SongSession song, bool rest = false)
{
    readonly LyricSheet _from = song.Lyrics;

    public SongSession Song => song;
    public string[] Texts { get; } = rest ? song.Lyrics.Pending : All(song.Lyrics);
    public List<double> Times { get; } = [];
    public bool Done => Times.Count == Texts.Length;
    /// <summary>Vero se le frasi da battere non avevano un tempo: quelle fatte valgono anche lasciando a metà, perché non ne sostituiscono altri.</summary>
    public bool Fresh => rest || _from.Unsynced;

    public static string[] All(LyricSheet sheet) => sheet.Unsynced ? [.. sheet.Plain.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)] : [.. sheet.Lines.Select(l => l.Text), .. sheet.Pending];

    public bool Holds(SongSession now) => now == song && song.Lyrics == _from;

    /// <summary>Falso se l'istante viene prima della frase precedente, per esempio perché il brano è ripartito.</summary>
    public bool Add(double time)
    {
        if (Done || !double.IsFinite(time) || Times.Count > 0 && time < Times[^1] + .1) return false;
        Times.Add(Math.Max(0, time));
        return true;
    }

    /// <summary>
    /// Scrive i tempi nel loro brano, con un solo passo da annullare. Le frasi non battute tengono il tempo che avevano, se viene dopo;
    /// le altre restano in attesa: nessuna sparisce.
    /// </summary>
    /// <returns>Quante frasi hanno ricevuto un tempo. Zero se intanto il testo è cambiato.</returns>
    public int Apply()
    {
        if (Times.Count == 0 || song.Lyrics != _from) return 0;
        var made = new List<LyricLine>();
        for (int i = 0; i < Times.Count; i++)
        {
            double at = Times[i], last = song.Track.Duration > at + 1 ? Math.Min(song.Track.Duration, at + 6) : at + 6;
            if (Lrc.Estimate(Texts[i], at, i + 1 < Times.Count ? Times[i + 1] : last) is { } line) made.Add(line);
        }
        var old = rest ? _from.Lines : _from.Lines.Skip(Times.Count).ToArray();
        bool Stays(LyricLine line) => rest || line.Start > Times[^1];
        string[] pending = [.. old.Where(l => !Stays(l)).Select(l => l.Text), .. Texts.Skip(rest ? Times.Count : Math.Max(Times.Count, _from.Lines.Length))];
        song.Begin();
        song.UseLyrics(_from.With(Retiming.Join(old.Where(Stays), made), pending), true);
        return Times.Count;
    }
}

/// <summary>
/// Il trascinamento di un bordo, dall'inizio alla fine: un solo passo da annullare, e solo se qualcosa è cambiato davvero.
/// Resta legato al brano e al testo da cui è partito: se nel frattempo cambiano, il gesto non vale più.
/// </summary>
sealed class TimingDrag(SongSession song)
{
    readonly LyricSheet _from = song.Lyrics;
    LyricSheet _last = song.Lyrics;
    bool _begun;

    public bool Holds(SongSession now) => now == song && song.Lyrics == _last;

    /// <param name="edit">Riceve sempre il testo com'era all'inizio del gesto, così gli spostamenti non si accumulano.</param>
    public void Move(Func<LyricSheet, LyricSheet> edit)
    {
        var made = edit(_from);
        if (made == _last) return;
        if (!_begun) song.Begin();
        _begun = true;
        song.UseLyrics(_last = made, true);
    }
}
