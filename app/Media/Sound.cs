using System.Numerics;

namespace Strofa.Media;

/// <summary>
/// Il suono dell'ultimo secondo e mezzo, nella forma che serve alla barra audio: il primo campione è adesso, gli altri vanno all'indietro.
/// In ogni campione x sono i bassi, y i medi, z gli alti, w l'insieme, da 0 a 1.
/// Conta il ritmo: a ogni colpo si sale subito, poi si ricade da soli, così il colpo dopo si vede. Senza suono, o con un suono fermo, non si muove nulla.
/// </summary>
sealed class Sound
{
    public const int Count = 96, Hits = 8;
    public const double Step = 1.5 / (Count - 1);

    /// <summary>In quanti secondi si ricade a un terzo dopo un colpo: i bassi più piano, gli alti più in fretta.</summary>
    const float Heavy = .17f, Usual = .13f, Light = .08f;
    /// <summary>Un colpo che conta per la forma della barra, e la distanza minima dal precedente.</summary>
    const float Strong = .3f, Apart = .09f;

    readonly (double At, Vector4 Value, Vector4 Calm)[] _heard = new (double, Vector4, Vector4)[512];
    readonly double[] _hits = new double[Hits], _granted = new double[Hits];   // quando sono arrivati gli ultimi colpi, dal più recente: tutti, e quelli concessi dalla protezione
    readonly double[] _jumps = new double[3];                  // le ultime salite concesse con la protezione dai lampi
    readonly Vector4[] _recent = new Vector4[Count], _calm = new Vector4[Count];
    int _last;                                                 // posto dell'ultimo valore ascoltato
    double _clock, _before, _shown;                            // secondi di ascolto: una pausa non lascia un vuoto nelle onde
    bool _stale, _rising;
    Ear _all, _bass, _middle, _high;
    Vector4 _punch;
    float _body, _loudest, _mean, _sinceHit;

    public Sound() { Clear(); Presence = 1; }
    /// <summary>Vero finché di questo brano non si è ascoltato nulla.</summary>
    public bool Empty => _clock == 0;

    public Vector4[] Recent { get { Lay(); return _recent; } }
    /// <summary>Lo stesso suono con la protezione dai lampi: non più di tre salite in un secondo, le altre si saltano. Restano a tempo.</summary>
    public Vector4[] Calm { get { Lay(); return _calm; } }
    /// <summary>Quanto si suona in media da un secondo a questa parte, senza i colpi.</summary>
    public Vector4 Even { get; private set; }
    /// <summary>Se adesso il brano suona più piano o più forte di come suona di solito, da -1 a 1. Segue i secondi, non i colpi.</summary>
    public float Flow { get; private set; }
    /// <summary>Un ingresso improvviso dopo un tratto piano: 1 quando arriva, poi si spegne in un paio di secondi. Mai due in meno di sei secondi.</summary>
    public float Surge => (float)(_shown - _surged is >= 0 and < 6 and var ago ? Math.Min(1, ago / .06) * Math.Exp(-ago / .8) : 0);
    double _surged; float _now, _lately, _usually, _quiet, _heardFor;

    /// <summary>L'andamento: la media dell'ultimo secondo e mezzo contro quella degli ultimi venticinque.</summary>
    void Trend(double at, float level, float passed)
    {
        if (level < 1e-4f && _usually == 0) return;
        _heardFor += passed;
        _now += (level - _now) * Part(passed, .35f);
        _lately += (level - _lately) * Part(passed, Math.Min(1.5f, _heardFor));
        _usually += (level - _usually) * Part(passed, Math.Min(25, _heardFor));
        // Conta solo dopo qualche secondo: prima non si sa ancora che cosa è «di solito».
        float sure = Math.Clamp((_heardFor - 4) / 6, 0, 1), wanted = _usually < 1e-4f ? 0 : Math.Clamp(1.6f * MathF.Log2(Math.Max(.1f, _lately / _usually)), -1, 1) * sure;
        Flow += (wanted - Flow) * Part(passed, .6f);
        // Un ingresso: di colpo si suona almeno al doppio di com'era negli ultimi due secondi, e non meno del solito. Un colpo isolato è troppo breve per contare.
        if (_heardFor > 8 && _now > _quiet * 2 && _now > _usually * .9f && _now > .01f && at - _surged > 6) _surged = at;
        _quiet += (level - _quiet) * Part(passed, 2.2f);
    }

    void Trend(double at, Vector4 bands) => Trend(at, bands.X * .45f + bands.Y * .4f + bands.Z * .15f, (float)Grain);

    /// <summary>Quanti colpi sono arrivati finora: a ognuno la barra prende un'altra forma. Con la protezione dai lampi contano solo quelli che si vedono.</summary>
    public int Struck(bool calm) => calm ? _allowed : _struck;
    int _struck, _allowed;
    /// <summary>Strada fatta dai disegni che scorrono: corre con il suono e quasi si ferma quando tace.</summary>
    public double Phase { get; private set; }
    /// <summary>Quanto le onde possono mostrarsi: resta 0 finché si cerca il testo di un brano nuovo, poi sale con gradualità.</summary>
    public float Presence { get; set; }

    /// <summary>Da quanti secondi è arrivato uno degli ultimi colpi, dal più recente.</summary>
    public float Ago(int hit, bool calm) => (float)Math.Min(99, _shown - (calm ? _granted : _hits)[hit]);

    /// <summary>
    /// Un livello che sale e scende. Conta dove sta tra il piano e il forte degli ultimi secondi, in decibel: la musica molto compressa si muove di pochi centesimi
    /// vicino al massimo, e vista così ha comunque un ritmo pieno.
    /// </summary>
    struct Ear
    {
        /// <summary>Oscillazioni più piccole di così, in decibel, non sono ritmo.</summary>
        const float Least = .6f;
        float _top, _low, _floor;
        bool _open;
        /// <summary>Il forte degli ultimi secondi, come ampiezza.</summary>
        public readonly float Top => _open ? MathF.Pow(10, _top / 20) : 0;
        public float Height, Rise;

        public void Next(float level, float passed)
        {
            float db = 20 * MathF.Log10(Math.Max(1e-4f, level));
            if (!_open) (_top, _low, _open) = (db, db - 6, true);
            _top += (db - _top) * Part(passed, db > _top ? .03f : 6);
            // Un silenzio non deve far sembrare tutto forte per i secondi dopo.
            _low = Math.Max(_low + (db - _low) * Part(passed, db < _low ? .05f : 3), _top - 18);
            Height = level < 1e-4f ? 0 : Math.Clamp((db - _low) / Math.Max(_top - _low, Least), 0, 1);
            Rise = MathF.Pow(Math.Max(0, Height - _floor), .8f);
            _floor += (Height - _floor) * Part(passed, Height < _floor ? .01f : .12f);
        }
    }

    static float Part(float passed, float time) => 1 - MathF.Exp(-passed / time);

    // ---------------------------------------------------------------- file locale: bassi, medi e alti veri

    const double Grain = .01;
    Func<double, Vector4>? _source;
    Envelope? _audio;
    long _at;                                                  // ultimo centesimo di secondo letto

    /// <summary>File locale: bassi, medi e alti veri, letti dall'analisi già fatta.</summary>
    public void Follow(Envelope audio, double time)
    {
        if (_audio != audio || _source == null) (_audio, _source) = (audio, null);
        Follow(_source ?? audio.Bands, time);
    }

    /// <param name="bands">Il suono in un istante qualunque. Va tenuto lo stesso oggetto da una volta all'altra: uno nuovo fa ricominciare l'ascolto.</param>
    public void Follow(Func<double, Vector4> bands, double time)
    {
        // Istanti fissi, ogni centesimo di secondo: se si spostassero con il fotogramma, un colpo breve cambierebbe altezza da solo.
        long now = (long)Math.Floor(time / Grain);
        if (_source != bands || now < _at - 20 || now > _at + 30)
        {
            // Un altro punto del brano: si riascoltano i secondi appena prima, quanto basta per sapere che cosa lì è piano e che cosa è forte.
            float presence = Presence;
            Clear();
            (_source, _at, Phase, Presence) = (bands, now - 500, time * .8, presence);
            // Per sapere se qui si suona più forte del solito serve sentire anche più indietro.
            for (long i = Math.Max(0, now - 3000); i < now - 500; i++) Trend((i + 1) * Grain, bands((i + 1) * Grain));
        }
        for (; _at < now; _at++) Take(bands((_at + 1) * Grain), (_at + 1) * Grain);
        (_shown, _stale) = (time, true);
    }

    void Take(Vector4 bands, double at)
    {
        const float Passed = (float)Grain;
        _bass.Next(bands.X, Passed); _middle.Next(bands.Y, Passed); _high.Next(bands.Z, Passed);
        Vector4 loud = Vector4.Min(new Vector4(_bass.Top, _middle.Top, _high.Top, 0) * 1.1f, Vector4.One), height = new(_bass.Height, _middle.Height, _high.Height, 0);
        Vector4 hit = new(_bass.Rise, _middle.Rise, _high.Rise, 0);
        _punch = Vector4.Max(_punch * Fall(Passed), hit);
        Vector4 value = (_punch * .75f + height * .25f) * loud;
        value.W = Math.Min(1, value.X * .5f + value.Y * .35f + value.Z * .3f);
        Vector4 drive = _punch * loud;
        Phase += Passed * (.03 + 2.4 * Math.Min(1, drive.X * .5f + drive.Y * .35f + drive.Z * .3f));
        Add(at, Passed, value, Math.Max(hit.X, Math.Max(hit.Y, hit.Z * .8f)));
        Trend(at, bands);
    }

    // ---------------------------------------------------------------- altro lettore: solo il livello del mixer

    /// <summary>
    /// Altro lettore: c'è solo il livello del mixer. Windows dà il massimo dell'ultimo decimo di secondo (misurato: si veda docs/12), quindi sale a tempo
    /// ma scende in ritardo: ciò che dice il ritmo sono le salite. Bassi, medi e alti qui non sono frequenze, ma lo stesso colpo che ricade più piano o più in fretta.
    /// </summary>
    public void Hear(float level, double now)
    {
        float passed = (float)Math.Clamp(now - _before, .001, .1);
        (_before, _clock) = (now, _clock + passed);
        const float Silent = .004f;
        if (_loudest < Silent && level >= Silent) _mean = level * .8f;
        _mean += (level - _mean) * Part(passed, .9f);
        // Forte vuol dire alto, piano vuol dire basso: il paragone è il tratto più forte sentito finora, e si dimentica piano, così un passaggio
        // tranquillo resta basso anche se dura. Sotto un quinto si dimentica in fretta: di solito è stato abbassato il volume del lettore.
        _loudest = Math.Max(_mean, _loudest * MathF.Exp(-passed / (_mean < _loudest * .2f ? 15 : 180)));
        float loud = _loudest < Silent ? 0 : _mean / _loudest;
        _all.Next(level, passed);
        _body += (_all.Height - _body) * Part(passed, .3f);
        _punch = Vector4.Max(_punch * Fall(passed), new Vector4(_all.Rise));
        Vector4 value = Vector4.Min(Vector4.One, _punch * .9f + new Vector4(_body * .35f)) * loud;
        Phase += passed * (.03 + 2.4 * _punch.W * loud);                // corre con i colpi, non con il volume: un suono fermo non fa scorrere niente
        Add(_clock, passed, value, _all.Rise);
        Trend(_clock, level, passed);
        (_shown, _stale) = (_clock, true);
    }

    // ---------------------------------------------------------------- comune

    static Vector4 Fall(float passed) => new(MathF.Exp(-passed / Heavy), MathF.Exp(-passed / Usual), MathF.Exp(-passed / Light), MathF.Exp(-passed / Usual));

    void Add(double at, float passed, Vector4 value, float hit)
    {
        _sinceHit += passed;
        if (hit > Strong && _sinceHit > Apart)
        {
            Push(_hits, at);
            _sinceHit = 0;
            _struck++;
        }

        // Lampi: conta quante volte si risale. Dopo tre salite in un secondo si aspetta, e intanto si può solo scendere.
        Vector4 calm = _heard[_last].Calm;
        if (value.W > calm.W + .1f) { if (!_rising && at - _jumps[2] >= 1) { Push(_jumps, at); Push(_granted, at); _allowed++; _rising = true; } }
        else if (value.W < calm.W) _rising = false;
        calm = _rising ? value : Vector4.Min(value, calm + new Vector4(passed * .3f));
        Even += (calm - Even) * Part(passed, 1.2f);
        _last = (_last + 1) % _heard.Length;
        _heard[_last] = (at, value, calm);

        static void Push(double[] times, double at) { Array.Copy(times, 0, times, 1, times.Length - 1); times[0] = at; }
    }

    /// <summary>Dispone i campioni all'indietro dall'istante mostrato, a distanze uguali.</summary>
    void Lay()
    {
        if (!_stale) return;
        _stale = false;
        int at = _last;
        for (int i = 0; i < Count; i++)
        {
            double wanted = _shown - i * Step;
            int older = at;
            while (_heard[older].At > wanted && Before(older) != _last) { at = older; older = Before(older); }
            var (from, to) = (_heard[older], _heard[at]);
            float part = to.At <= from.At ? 0 : (float)Math.Clamp((wanted - from.At) / (to.At - from.At), 0, 1);
            (_recent[i], _calm[i]) = from.At > wanted || from.At < wanted - 1 ? default : (Vector4.Lerp(from.Value, to.Value, part), Vector4.Lerp(from.Calm, to.Calm, part));
        }
        int Before(int index) => (index + _heard.Length - 1) % _heard.Length;
    }

    /// <summary>Ritmo di esempio, per regolare le onde nell'anteprima quando non c'è musica. Il pannello lo dichiara.</summary>
    public void Pretend(double time) => Follow(Example, time);

    static readonly Func<double, Vector4> Example = at =>
    {
        double t = at + 100, beat = t * 1.75 % 1, half = t * 3.5 % 1;
        float bass = MathF.Exp(-(float)beat * 4.2f), high = MathF.Exp(-(float)half * 7) * .75f, middle = .34f + .22f * (float)(Math.Sin(t * 2.3) * Math.Sin(t * .9));
        return new(bass, middle + .3f * bass, high, 0);
    };

    /// <summary>Brano nuovo: le onde ripartono da ferme. Quanto suonava forte quello di prima si ricorda: serve a capire se questo comincia piano.</summary>
    public void Clear()
    {
        const double Never = -1e6;
        Array.Fill(_heard, (Never, default, default)); Array.Clear(_recent); Array.Clear(_calm); Array.Fill(_hits, Never); Array.Fill(_granted, Never); Array.Fill(_jumps, Never);
        Even = default;
        (Flow, _surged, _now, _lately, _usually, _quiet, _heardFor) = (0, Never, 0, 0, 0, 0, 0);
        (_all, _bass, _middle, _high, _punch, _source) = (default, default, default, default, default, null);
        (_clock, _mean, _body, _sinceHit, _stale, _rising, _shown, _struck, _allowed, Presence) = (0, 0, 0, 0, false, false, 0, 0, 0, 0);
    }
}
