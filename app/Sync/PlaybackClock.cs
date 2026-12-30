using System.Diagnostics;

namespace Strofa.Sync;

/// <summary>Unica base temporale del programma: secondi letti dal contatore ad alta risoluzione di Windows.</summary>
static class Qpc
{
    static readonly double Scale = 1.0 / Stopwatch.Frequency;
    public static double Now => Stopwatch.GetTimestamp() * Scale;
}

/// <summary>
/// Stima la posizione di un lettore esterno tra un aggiornamento e l'altro.
/// La posizione si ricalcola sempre dall'ultimo riferimento ricevuto, quindi non può accumulare deriva.
/// </summary>
sealed class PlaybackClock
{
    /// <summary>Oltre questa differenza l'aggiornamento è uno spostamento, non un'imprecisione.</summary>
    public const double SeekThreshold = 0.30;
    /// <summary>
    /// In quanto tempo si riassorbe un errore, qualunque sia. Quelli di tutti i giorni, sotto i quattro centesimi, spostano il passo di un decimo e non si notano.
    /// Un errore di due decimi tenuto in piedi per due secondi, in una strofa rappata, vuol dire invece dieci parole accese al momento sbagliato.
    /// Più lungo di <see cref="SeekThreshold"/>, così la posizione non torna mai indietro.
    /// </summary>
    const double Settling = 0.40;

    double _anchorPosition, _anchorTime, _error;

    public bool Playing { get; private set; }
    public double LastError { get; private set; }
    public int Seeks { get; private set; }

    public double PositionAt(double now)
    {
        if (!Playing) return _anchorPosition;
        double elapsed = now - _anchorTime;
        return _anchorPosition + elapsed + _error * Math.Clamp(1 - elapsed / Settling, 0, 1);
    }

    /// <param name="position">Posizione dichiarata dal lettore, in secondi.</param>
    /// <param name="at">Istante (<see cref="Qpc"/>) a cui la posizione si riferisce.</param>
    /// <param name="now">Istante attuale: serve per confrontare con ciò che è sullo schermo adesso.</param>
    /// <param name="settle">Vero per il primo dato attendibile di un brano: si adotta subito, anche se la differenza è piccola.</param>
    public void Report(double position, double at, bool playing, double now, bool settle = false)
    {
        double shown = PositionAt(now);
        double actual = playing ? position + (now - at) : position;
        bool continuing = playing && Playing && !settle;
        LastError = continuing ? actual - shown : 0;

        // Trovare un brano già a metà non è uno spostamento: lo è solo rispetto a una posizione che si stava seguendo.
        bool seek = Math.Abs(actual - shown) > SeekThreshold;
        if (seek && !settle) Seeks++;

        // Solo durante la riproduzione continua un errore piccolo si assorbe con gradualità.
        _error = continuing && !seek ? shown - actual : 0;
        _anchorPosition = actual;
        _anchorTime = now;
        Playing = playing;
    }

    /// <summary>Pausa o ripresa comunicata senza una nuova posizione: si riparte da quella mostrata, non dall'ultima dichiarata.</summary>
    public void SetPlaying(bool playing, double now)
    {
        if (playing == Playing) return;
        _anchorPosition = PositionAt(now);
        _anchorTime = now;
        _error = 0;
        Playing = playing;
    }

    public void Reset()
    {
        _anchorPosition = _error = LastError = 0;
        Seeks = 0;
        Playing = false;
    }
}
