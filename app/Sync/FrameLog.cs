using System.Diagnostics;

namespace Strofa.Sync;

/// <summary>
/// Registra il lavoro del ciclo principale per un tempo stabilito e lo riassume in un file. Si attiva con --misura.
/// Conta i cicli che hanno disegnato qualcosa: un ciclo può presentare più finestre, contate a parte.
/// Che cosa sia arrivato davvero sullo schermo lo sa solo Windows, e qui non si misura.
/// </summary>
sealed class FrameLog(double seconds, string path)
{
    const double Warmup = 5;

    readonly float[] _gaps = new float[(int)(seconds * 250)];
    readonly double _launched = Qpc.Now;
    readonly Process _process = Process.GetCurrentProcess();
    double _from, _last, _firstFrame;
    TimeSpan _cpu;
    int _wakes, _drawn, _presented, _count, _collections;
    readonly List<(double At, float Gap)> _late = [];

    readonly List<int> _wall = [];                        // fotogrammi dello sfondo del desktop, secondo per secondo
    int _wallFrom = -1;

    public bool Finished { get; private set; }

    /// <summary>Solo per le prove: gli istanti in cui lo sfondo ha consegnato un fotogramma.</summary>
    internal List<double>? Walls { get; set; }

    /// <summary>Quanti fotogrammi ha disegnato finora lo sfondo del desktop.</summary>
    public void Wall(double now, int frames)
    {
        if (_from == 0) return;
        if (_wallFrom < 0) _wallFrom = frames;
        while (_wall.Count <= (int)(now - _from)) _wall.Add(0);
        _wall[^1] += frames - _wallFrom;
        if (frames != _wallFrom) Walls?.Add(Qpc.Now);
        _wallFrom = frames;
    }

    /// <summary>Secondi al prossimo giro che serve alla misura: solo il suo inizio e la sua fine, così il riposo resta tale.</summary>
    public double Next(double now) => Math.Max(.001, _from == 0 ? _launched + Warmup - now : _from + seconds - now);

    /// <summary>Da chiamare a ogni giro del ciclo principale.</summary>
    /// <param name="drawn">In questo giro si è ridisegnata almeno una finestra, pannello compreso.</param>
    /// <param name="resting">Non c'è nulla da animare: la pausa che segue è voluta, quindi non è un intervallo e non può essere un ritardo.</param>
    /// <param name="windows">Quante finestre si sono presentate.</param>
    public void Tick(double now, bool drawn, bool resting, double frameRate, int windows = 1)
    {
        if (drawn && _firstFrame == 0) _firstFrame = (DateTime.Now - _process.StartTime).TotalMilliseconds;
        if (_from == 0)
        {
            if (now - _launched < Warmup) return;
            _from = now; _last = 0;
            _process.Refresh();
            _cpu = _process.TotalProcessorTime;
            _collections = GC.CollectionCount(0);
        }
        else if (now - _from < seconds) _wakes++;         // il primo giro e l'ultimo li chiede la misura stessa
        if (drawn)
        {
            _drawn++;
            _presented += windows;
            if (_last > 0 && _count < _gaps.Length)
            {
                float gap = _gaps[_count++] = (float)((now - _last) * 1000);
                if (gap > 1500.0 / frameRate && _late.Count < 20) _late.Add((now - _from, gap));
            }
            _last = resting ? 0 : now;
        }
        else if (resting) _last = 0;
        if (now - _from >= seconds && !Finished) { Write(now, frameRate); Finished = true; }
    }

    void Write(double now, double frameRate)
    {
        _process.Refresh();
        double elapsed = now - _from, cpu = (_process.TotalProcessorTime - _cpu).TotalSeconds / elapsed / Environment.ProcessorCount * 100;
        var gaps = _gaps.AsSpan(0, _count);
        int late = 0;
        foreach (float gap in gaps) if (gap > 1500.0 / frameRate) late++;
        gaps.Sort();
        float At(ReadOnlySpan<float> sorted, double share) => sorted.Length == 0 ? 0 : sorted[(int)Math.Min(sorted.Length - 1, sorted.Length * share)];
        File.WriteAllText(path, FormattableString.Invariant($"""
            durata {elapsed:0.0} s, risvegli del ciclo {_wakes}, pari a {_wakes / elapsed:0.00} al secondo
            cicli disegnati {_drawn}, pari a {_drawn / elapsed:0.00} al secondo; finestre presentate in tutto {_presented}
            intervalli tra cicli disegnati di seguito {_count}, pause volute escluse: mediano {At(gaps, .5):0.00} ms, 99% {At(gaps, .99):0.00} ms, massimo {At(gaps, 1):0.00} ms
            in ritardo (oltre 1,5 intervalli) {late}, pari a {(_count == 0 ? 0 : 100.0 * late / _count):0.000}%
            CPU {cpu:0.00}%, RAM privata {_process.PrivateMemorySize64 / 1048576.0:0} MB, raccolte di memoria {GC.CollectionCount(0) - _collections}
            primo fotogramma dopo {_firstFrame:0} ms dall'avvio
            ritardi: {string.Join(", ", _late.Select(l => FormattableString.Invariant($"{l.Gap:0} ms a {l.At:0.0} s")))}
            wallpaper, fotogrammi in ogni secondo: {string.Join(" ", _wall)}

            """));
    }
}