using System.Numerics;
using Strofa.Styles;

namespace Strofa.Scenes;

/// <summary>Come sta la copertina in un istante rispetto al suo posto: opacità, scala, spostamento in frazioni dello schermo, giro attorno all'asse verticale.</summary>
readonly record struct Pose(float Opacity, float Zoom, Vector2 Shift, float Yaw)
{
    public static readonly Pose Still = new(1, 1, default, 0), Away = new(0, 1, default, 0);

    /// <summary>A metà strada verso la posa ferma: finito il brano la copertina resta in scena, comunque ne uscisse.</summary>
    public Pose Settled(float rest) => new(float.Lerp(Opacity, 1, rest), float.Lerp(Zoom, 1, rest), Shift * (1 - rest), Yaw * (1 - rest));

    static Pose After(int arrival, float progress)
    {
        if (arrival == 0 || progress >= 1) return Still;
        float left = MathF.Pow(1 - progress, 3), seen = Math.Min(1, progress * 1.5f);
        seen = seen * seen * (3 - 2 * seen);
        return arrival switch
        {
            2 => new(seen, 1 - .4f * left, default, 0),
            3 => new(seen, 1, new(-.35f * left, 0), 0),
            4 => new(seen, 1, new(0, .35f * left), 0),
            5 => new(seen, 1, default, 1.45f * left),
            _ => new(seen, 1, default, 0),
        };
    }

    /// <summary>La copertina entra ed esce secondo le scelte dell'aspetto. Dipende solo dal tempo del brano, come tutto il resto.</summary>
    public static Pose At(Look look, Show? show, double time)
    {
        const double Enters = 1.2, Leaves = .8;
        if (show == null) return Still;
        var (from, to) = Span(look.Pick(P.PropWhen), show, time);
        if (time < from || time > to) return Away;
        var a = After(look.Pick(P.PropEnter), (float)Math.Min(1, (time - from) / Enters));
        var b = After(look.Pick(P.PropLeave), (float)Math.Min(1, (to - time) / Leaves));
        return new(a.Opacity * b.Opacity, a.Zoom * b.Zoom, a.Shift + b.Shift, a.Yaw - b.Yaw);
    }

    /// <summary>Intervallo in cui la copertina è in scena attorno a un istante. Vuoto se in quel momento non si vede.</summary>
    static (double From, double To) Span(int when, Show show, double time)
    {
        const double Clear = .7, Shortest = 3.5;
        var lines = show.Lyrics.Lines;
        double end = show.Track.Duration > 0 ? show.Track.Duration : double.MaxValue;
        if (when == 0 || lines.Length == 0) return (0, end);
        int line = when == 2 ? -1 : show.Lyrics.IndexAt(time + Clear);
        double from = line < 0 ? 0 : lines[line].Words[^1].End + Clear, to = line + 1 < lines.Length ? lines[line + 1].Start - Clear : end;
        return to - from >= Shortest ? (from, to) : (1, 0);
    }
}