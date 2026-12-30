using Strofa.Lyrics;
using Strofa.Media;

namespace Strofa.Remote;

/// <summary>Che cosa succede in un punto della simulazione.</summary>
enum Cue { Pause, Resume, Seek, SceneA, SceneB, Lose, Recover }

/// <summary>
/// Una sorgente finta con eventi programmati, per provare gli schermi senza musica. Quello che succede in ogni istante è deciso in partenza:
/// la posizione si calcola dal tempo trascorso, quindi le prove possono confrontarla con ciò che uno schermo ha disegnato.
/// </summary>
sealed class Simulation
{
    /// <param name="Value">Secondi di spostamento, negativi all'indietro; per una scena, il punto da cui parte.</param>
    public readonly record struct Step(double At, Cue Cue, double Value = 0);
    /// <summary>Un tratto senza eventi.</summary>
    public readonly record struct Part(double From, Piece Piece, object Listen, double Position, SceneState State, string What);

    /// <summary>Sei minuti e mezzo: più dei cinque per cui il telefono deve poter mancare.</summary>
    static readonly Step[] Usual =
    [
        new(20, Cue.Pause), new(24, Cue.Resume), new(40, Cue.Seek, 30), new(58, Cue.Seek, -25), new(75, Cue.SceneB), new(100, Cue.Pause), new(104, Cue.Resume), new(120, Cue.Seek, 20),
        new(140, Cue.SceneA), new(165, Cue.Lose), new(171, Cue.Recover), new(190, Cue.Seek, -20), new(205, Cue.Pause), new(215, Cue.Resume), new(235, Cue.SceneB, 30), new(255, Cue.Seek, 40),
        new(270, Cue.Pause), new(273, Cue.Resume), new(290, Cue.SceneA, 60), new(310, Cue.Seek, -45), new(325, Cue.Lose), new(330, Cue.Recover), new(345, Cue.Pause), new(350, Cue.Resume), new(370, Cue.Seek, 15),
    ];
    const double UsualLength = 390;

    readonly double _started;

    public Part[] Parts { get; }
    public double Length { get; }

    public Simulation(double started, bool calm = false) : this(started, Usual, UsualLength, calm) { }

    public Simulation(double started, Step[] script, double length, bool calm = false)
    {
        (_started, Length) = (started, length);
        Piece a = Scene('A', true, calm), b = Scene('B', false, calm);
        var parts = new List<Part> { new(0, a, new(), 0, SceneState.Playing, "scena A dall'inizio") };
        foreach (var (at, cue, value) in script)
        {
            var last = parts[^1];
            double position = Position(last, at);
            parts.Add(cue switch
            {
                Cue.Pause => last with { From = at, Position = position, State = SceneState.Paused, What = "pausa" },
                Cue.Resume => last with { From = at, Position = position, State = SceneState.Playing, What = "ripresa" },
                Cue.Seek => last with { From = at, Position = Math.Max(0, position + value), What = value > 0 ? "salto avanti" : "salto indietro" },
                Cue.Lose => last with { From = at, Position = position, State = SceneState.Lost, What = "sorgente persa" },
                Cue.Recover => last with { From = at, Position = position, State = SceneState.Playing, What = "sorgente ritrovata" },
                _ => new(at, cue == Cue.SceneA ? a : b, new(), value, SceneState.Playing, cue == Cue.SceneA ? "scena A" : "scena B"),
            });
        }
        Parts = [.. parts];
    }

    static double Position(in Part part, double elapsed) => part.State == SceneState.Playing ? part.Position + elapsed - part.From : part.Position;

    Part? PartAt(double elapsed) => elapsed < 0 || elapsed >= Length ? null : Parts.Last(p => p.From <= elapsed);

    public Moment At(double now) => PartAt(now - _started) is { } part ? new(part.Piece, part.Listen, Position(part, now - _started), part.State, now) : new(null, null, 0, SceneState.None, now);

    public bool Over(double now) => now - _started >= Length;

    /// <summary>Secondi al prossimo evento, o alla fine.</summary>
    public double Next(double now)
    {
        double elapsed = now - _started;
        foreach (var part in Parts) if (part.From > elapsed) return part.From - elapsed;
        return Math.Max(0, Length - elapsed);
    }

    /// <summary>Per il pannello: dov'è e che cosa sta per succedere.</summary>
    public string Describe(double now)
    {
        double elapsed = now - _started;
        if (PartAt(elapsed) is not { } part) return "Simulazione finita";
        var next = Parts.FirstOrDefault(p => p.From > elapsed);
        string at = TimeSpan.FromSeconds(Math.Max(0, Position(part, elapsed))).ToString(@"mm\:ss");
        string state = part.State switch { SceneState.Paused => "in pausa", SceneState.Lost => "sorgente persa", _ => "in corso" };
        return $"{part.Piece.Title}, {state} a {at}.\nPoi: {(next.What is { } what ? $"{what} fra {next.From - elapsed:0} s" : $"fine fra {Length - elapsed:0} s")}.";
    }

    /// <summary>Quattro minuti di frasi che dicono da sole a che punto si è. Nella scena A ogni parola ha un tempo, nella B solo le frasi.</summary>
    static Piece Scene(char name, bool words, bool calm)
    {
        const double Each = 4, Beat = .5;
        string[] count = ["uno", "due", "tre", "quattro"];
        var lines = new LyricLine[60];
        for (int i = 0; i < lines.Length; i++)
        {
            double start = 2 + i * Each;
            string[] text = ["Scena", name.ToString(), .. $"frase {i + 1}".Split(' '), .. count[..3]];
            var timed = text.Select((w, n) => new LyricWord(w, start + n * Beat, start + (n + 1) * Beat, n + 1 < text.Length, Guess: !words)).ToArray();
            lines[i] = new(string.Join(' ', text), start, start + text.Length * Beat, timed);
        }
        return new($"Scena {name}", "Prova di Strofa", "Simulazione", lines, calm);
    }
}

/// <summary>Che cosa può uscire dal PC in questa fase: la simulazione e il brano di prova del progetto. Tutto il resto no, da qualunque parte arrivi.</summary>
static class Allowed
{
    // Suono e parole del brano di prova, scritto per Strofa. I tempi si possono ritoccare, le parole no.
    const string Song = "file-492b088bcff943b8393e190e", Words = "9ef4bbdba1c2731de223e339";

    /// <summary>La scena di un brano, oppure nullo se non può uscire. Titolo e autore sono quelli del brano di prova, non quelli scritti nel file.</summary>
    public static Piece? Scene(Track track, LyricSheet lyrics, bool calm) =>
        track.Path != null && Is(track.Key, Print(lyrics)) ? new("Quasi mattina", "Brano di prova di Strofa", null, lyrics.Lines, calm) : null;

    internal static bool Is(string sound, string words) => sound == Song && words == Words;
    internal static string Print(LyricSheet lyrics) => Track.Hash(System.Text.Encoding.UTF8.GetBytes(Track.Normalize(string.Join(' ', lyrics.Lines.Select(l => l.Text)))));
}