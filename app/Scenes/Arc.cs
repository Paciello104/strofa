using Strofa.Lyrics;

namespace Strofa.Scenes;

/// <summary>Le parti di un brano, come si possono stimare dal testo: ciò che si ripete è il ritornello, ciò che lo precede è la salita.</summary>
enum Passage { Intro, Verse, Rise, Chorus, Bridge, Pause, Outro }

/// <summary>Come sta la scena in un istante rispetto a com'è di solito.</summary>
/// <param name="Light">Luce del fondo: 1 è quella dell'aspetto scelto.</param>
/// <param name="Open">Quanto la scena si apre, da 0 a 1: è il ritornello.</param>
/// <param name="Tension">Quanto si stringe prima di aprirsi.</param>
/// <param name="Haze">Quanto è lontana e morbida.</param>
readonly record struct Moment(float Light, float Open = 0, float Tension = 0, float Haze = 0)
{
    public static readonly Moment Still = new(1);
    public Moment Mix(Moment other, float t) => new(float.Lerp(Light, other.Light, t), float.Lerp(Open, other.Open, t), float.Lerp(Tension, other.Tension, t), float.Lerp(Haze, other.Haze, t));
}

/// <summary>
/// L'andamento di un brano: come cresce, si apre e si spegne. Lo si ricava dal testo e dai suoi tempi, quindi le parti sono stimate; quanto suona forte
/// in ogni momento lo dice invece <see cref="Media.Sound"/>, che lo misura. Dipende solo dal tempo del brano: pausa e spostamenti ridanno la stessa scena.
/// </summary>
sealed class Arc
{
    /// <summary>Una pausa del canto più lunga di così è una parte a sé.</summary>
    const double LongPause = 7;

    readonly List<(double At, Moment Moment, Passage Passage)> _path = [];
    /// <summary>Che parte è ogni scena.</summary>
    public Passage[] Scenes { get; }

    public Arc(LyricLine[] lines, int[] starts, bool[] repeated, double duration)
    {
        Scenes = Name(lines, starts, repeated);
        if (lines.Length == 0)
        {
            // Senza testo non si sa dove sono le parti: si apre e si chiude con garbo, il resto lo fa il suono.
            Put(0, new(.55f, Haze: .4f), Passage.Intro); Put(6, Moment.Still, Passage.Pause);
            if (duration > 40) { Put(duration - 14, Moment.Still, Passage.Outro); Put(duration, new(.5f, Haze: .5f), Passage.Outro); }
            return;
        }
        double first = lines[0].Start, last = Math.Max(lines[^1].End, lines[^1].Words[^1].End);
        int chorus = Array.LastIndexOf(Scenes, Passage.Chorus);
        Moment calm = new(.94f);
        if (first > 2.5)
        {
            Put(0, new(.42f, Haze: .5f), Passage.Intro);
            if (first > 12) Put(8, new(.80f, Haze: .25f), Passage.Intro);
            Put(first - .5, calm, Passage.Intro);
        }
        else Put(0, calm with { Light = .8f }, Passage.Intro);

        for (int s = 0; s < Scenes.Length; s++)
        {
            double from = lines[starts[s]].Start, to = s + 1 < Scenes.Length ? lines[starts[s + 1]].Start : last;
            var words = lines[s + 1 < Scenes.Length ? starts[s + 1] - 1 : ^1];
            double sung = Math.Min(to, words.Words[^1].End);
            var (level, enters) = Scenes[s] switch
            {
                Passage.Chorus => (new Moment(s == chorus ? 1.20f : 1.14f, 1), .55),
                Passage.Bridge => (new Moment(.80f, .15f, 0, .7f), 1.6),
                _ => (calm, 1.4),
            };
            Put(from - .15, null, Scenes[s]);
            Put(Math.Min(from - .15 + enters, Math.Max(from, sung - .5)), level, Scenes[s]);
            bool pause = to - sung > LongPause && s + 1 < Scenes.Length, climbs = !pause && s + 1 < Scenes.Length && Scenes[s + 1] == Passage.Chorus && Scenes[s] != Passage.Chorus;
            if (climbs)
            {
                // La salita prende l'ultima parte della strofa, senza mai superare nove secondi.
                double rise = Math.Max(from + enters, to - Math.Min(9, (to - from) * .5));
                Put(rise, level, Passage.Rise);
                Put(to - .2, new(1.02f, 0, 1), Passage.Rise);
            }
            else if (pause)
            {
                Put(sung + .3, level, Passage.Pause);
                Put(sung + 2.8, new(1.02f, .6f), Passage.Pause);
                Put(to - 1.8, new(1.02f, .6f), Passage.Pause);
            }
            else Put(to - .3, level, Scenes[s]);
        }
        double end = duration > last + 3 ? Math.Min(duration, last + 30) : last + 12;
        Put(last + .3, null, Passage.Outro);
        Put(end, new(.46f, Haze: .55f), Passage.Outro);
    }

    /// <summary>L'andamento di un brano che ha una partitura: le parti sono scritte lì, e lì sta anche come cambia la luce.</summary>
    public Arc((double At, Passage Passage)[] parts)
    {
        Scenes = [];
        foreach (var (at, passage) in parts) Put(at, Moment.Still, passage);
        if (parts.Length == 0) Put(0, Moment.Still, Passage.Pause);
    }

    /// <param name="moment">Nullo: com'era un momento prima, senza cambiare.</param>
    void Put(double at, Moment? moment, Passage section)
    {
        // I tempi vanno sempre avanti, anche in un testo con scene di mezzo secondo.
        if (_path.Count > 0) at = Math.Max(at, _path[^1].At + .02);
        _path.Add((at, moment ?? (_path.Count > 0 ? _path[^1].Moment : Moment.Still), section));
    }

    static Passage[] Name(LyricLine[] lines, int[] starts, bool[] repeated)
    {
        var names = new Passage[starts.Length];
        int Size(int s) => (s + 1 < starts.Length ? starts[s + 1] : lines.Length) - starts[s];
        int total = lines.Length, often = Enumerable.Range(0, starts.Length).Where(s => repeated[s]).Sum(Size), heard = 0;
        // Se si ripete quasi tutto, ripetersi non distingue più il ritornello dal resto.
        bool known = often > 0 && often < total * .8;
        int last = Array.FindLastIndex(repeated, r => r);
        for (int s = 0; s < names.Length; s++)
        {
            if (known && repeated[s]) { names[s] = Passage.Chorus; if (s == 0 || !repeated[s - 1]) heard++; }
            // Dopo due ritornelli e prima dell'ultimo, una parte mai sentita è di solito il ponte.
            else names[s] = known && heard >= 2 && s < last && !names.Contains(Passage.Bridge) ? Passage.Bridge : Passage.Verse;
        }
        return names;
    }

    /// <summary>Come sta la scena in un istante del brano.</summary>
    public Moment At(double time)
    {
        int next = Next(time);
        if (next == 0) return _path[0].Moment;
        if (next == _path.Count) return _path[^1].Moment;
        var (a, b) = (_path[next - 1], _path[next]);
        float t = (float)Math.Clamp((time - a.At) / (b.At - a.At), 0, 1);
        return a.Moment.Mix(b.Moment, t * t * (3 - 2 * t));
    }

    /// <summary>La parte del brano in cui cade un istante, stimata.</summary>
    public Passage PassageAt(double time) => _path[Math.Max(0, Next(time) - 1)].Passage;

    int Next(double time)
    {
        int low = 0, high = _path.Count;
        while (low < high) { int middle = (low + high) / 2; if (_path[middle].At > time) high = middle; else low = middle + 1; }
        return low;
    }

    public static string Name(Passage section) => section switch { Passage.Intro => "introduzione", Passage.Verse => "strofa", Passage.Rise => "salita", Passage.Chorus => "ritornello", Passage.Bridge => "ponte", Passage.Pause => "parte strumentale", _ => "finale" };
}
