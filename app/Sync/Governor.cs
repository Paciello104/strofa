namespace Strofa.Sync;

/// <summary>
/// Qualità adattiva: se troppi fotogrammi arrivano in ritardo toglie effetti, uno scalino alla volta.
/// Li rimette dopo un periodo tranquillo; se il ritardo torna subito, la prova successiva aspetta il doppio.
/// </summary>
sealed class Governor
{
    const int Highest = 2;
    const double Period = 2;

    int _frames, _late;
    double _since, _calmSince, _patience = 15, _raisedAt = double.MinValue;

    public int Level { get; private set; }

    /// <summary>Registra l'intervallo di un fotogramma. Vero se il livello è cambiato.</summary>
    public bool Add(double now, double interval, double wanted)
    {
        if (_since == 0) _since = _calmSince = now;
        _frames++;
        if (interval > wanted * 1.6) _late++;
        if (now - _since < Period) return false;
        double share = (double)_late / _frames;
        (_frames, _late, _since) = (0, 0, now);
        if (share > .15)
        {
            _calmSince = now;
            if (now - _raisedAt < 10) _patience = Math.Min(240, _patience * 2);
            if (Level == Highest) return false;
            Level++;
            return true;
        }
        if (share > .02) { _calmSince = now; return false; }
        if (Level == 0 || now - _calmSince < _patience) return false;
        Level--;
        _raisedAt = _calmSince = now;
        return true;
    }

    public void Reset() { Level = _frames = _late = 0; _since = 0; _patience = 15; }
}
