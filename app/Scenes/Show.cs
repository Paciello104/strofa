using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Styles;

namespace Strofa.Scenes;

/// <summary>
/// Lo spettacolo di un brano: testo, aspetto e layout di ogni frase. Lo condividono tutte le finestre.
/// L'aspetto si risolve dal generale al particolare: stile generato, preset globale, brano, scena, frase, parola.
/// </summary>
sealed class Show
{
    const double CardFrom = 0.4, CardLongest = 6.0, CardShortest = 2.2, SceneChange = 1.2, Turn = .7, Rise = 1.3;

    Variant _variant;
    Patch? _global, _limits;
    Features _features;
    Look _base = Look.Default;
    Look[] _sceneLooks = [], _lineLooks = [];
    SceneKind[] _kinds = [];
    int[] _entrances = [];
    (Param Param, Keyframe[] Keys)[] _keys = [];
    Score? _score;
    /// <summary>I valori che la partitura muove, e quanto ciò che l'utente ha cambiato ne alza o abbassa la curva.</summary>
    (Keyframe[] Keys, float Times, float Plus)[] _led = [];
    Param[] _ledBy = [];
    float[] _ledTo = [];
    double _ledAt = double.NaN;
    /// <summary>Per ogni frase, i valori che non seguono la curva: quelli che la partitura scrive per lei e quelli scelti dall'utente per la sua scena o per lei sola.</summary>
    Patch?[] _lineOwn = [];
    /// <summary>L'aspetto di prima, finché quello nuovo non l'ha sostituito del tutto. L'istante è dell'orologio, non del brano. Le frasi mancano se hanno cambiato forma: quelle passano subito.</summary>
    (Look Base, Look[] Scenes, Look[]? Lines, double Since, double Length, bool Dawn)? _before;

    public Track Track { get; }
    public LyricSheet Lyrics { get; }
    public string Title { get; }
    public string Artist { get; }
    /// <summary>Nome dello stile da cui nasce l'aspetto: in modalità casuale e adattiva lo sceglie la generazione.</summary>
    public string StyleName { get; private set; } = "";
    public Variant Variant => _variant;
    public Look Base => _base;
    public ulong Seed => _variant.Root;

    /// <summary>Scena di ogni frase e prima frase di ogni scena.</summary>
    public int[] SceneOf { get; }
    public int[] SceneStart { get; }
    /// <summary>Vero per le scene fatte di frasi che si ripetono: di solito il ritornello.</summary>
    public bool[] Repeated { get; }

    /// <summary>Come cresce e si spegne il brano.</summary>
    public Arc Arc => _score?.Arc ?? _worded?.Arc ?? _arc;
    /// <summary>La partitura che guida questa versione. Nulla se non ne ha una.</summary>
    public Score? Score => _score;
    /// <summary>Vero se la partitura muove un valore nel tempo.</summary>
    public bool Leads(P id) => Array.Exists(_ledBy, p => p.Id == id);
    /// <summary>Quanto sono rimaste indietro le cose che si muovono da sé rispetto al brano, in secondi. Zero con il movimento ridotto.</summary>
    public double Lost(double time) => _score == null || _limits?.Has(P.Motion) == true ? 0 : _score.Lost(time);
    /// <summary>La velocità di quelle stesse cose in un istante, per chi ne tiene il conto da sé.</summary>
    public float RateAt(double time) => _score == null || _limits?.Has(P.Motion) == true ? 1 : _score.RateAt(time);
    readonly Arc _arc;
    readonly Tongue _tongue;

    /// <summary>In che scrittura è un brano. I segni cinesi si usano anche in Giappone: lì però qualche sillaba in hiragana o katakana c'è sempre.</summary>
    static Tongue Speech(LyricSheet lyrics, string title)
    {
        int signs = 0, hangul = 0;
        foreach (var text in lyrics.Lines.Select(l => l.Text).Append(title))
            foreach (char c in text)
                if (c is >= '\u3040' and <= '\u30FF') return Tongue.Japanese; else if (c is >= '\uAC00' and <= '\uD7A3') hangul++; else if (SongNames.Eastern(c)) signs++;
        return hangul > signs ? Tongue.Korean : signs > 0 ? Tongue.Chinese : Tongue.None;
    }

    /// <summary>Cambia a ogni modifica che sposta o ridisegna le parole: le finestre ricostruiscono le frasi già pronte.</summary>
    public int Version { get; private set; }
    /// <summary>Cambia a ogni modifica, anche dei soli colori: chi ne tiene una copia sa quando rifarla.</summary>
    public int Revision { get; private set; }
    /// <summary>Vero se il brano ha un testo a tempo, anche quando qui se ne è conservata soltanto la scena.</summary>
    public bool Sung { get; }
    /// <summary>Vero se il cartello con titolo e artista non va mostrato.</summary>
    public bool Untitled { get; private init; }

    public Show(Track track, LyricSheet lyrics, Variant variant, Patch? global = null, Patch? limits = null, Features? features = null)
    {
        Track = track;
        Lyrics = lyrics;
        Sung = lyrics.Lines.Length > 0;
        // Un'etichetta vuota nel testo, o un file senza nome, non sono un titolo.
        Artist = string.IsNullOrWhiteSpace(lyrics.Artist) ? track.Artist : lyrics.Artist;
        Title = !string.IsNullOrWhiteSpace(lyrics.Title) ? lyrics.Title : !string.IsNullOrWhiteSpace(track.Title) ? track.Title : "Senza titolo";
        (SceneOf, SceneStart, Repeated) = Divide(lyrics.Lines);
        _arc = new(lyrics.Lines, SceneStart, Repeated, track.Duration);
        _tongue = Speech(lyrics, Title + Artist);
        _variant = variant;
        Apply(variant, global, limits, features ?? Features.Of(lyrics, null));
    }

    Show(Track track, Look look, ulong seed, bool sung)
    {
        (Track, Lyrics, Title, Artist, Sung) = (track, new(), track.Title, track.Artist, sung);
        (SceneOf, SceneStart, Repeated) = ([], [], []);
        (_variant, _base) = (new() { Seed = seed }, look);
        _arc = new([], [], [], 0);
    }

    /// <summary>La sola scena di un brano che non c'è più: quell'aspetto, com'era, senza generare nulla.</summary>
    /// <param name="sung">Vero se aveva un testo: la copertina resta dov'era anche se adesso non c'è.</param>
    /// <param name="score">La partitura che la guidava: resta il punto della città dove la camera si era fermata.</param>
    public static Show Rested(Track track, Look look, ulong seed, bool sung, string? score = null) => new(track, look, seed, sung) { _score = Score.Find(score) };

    /// <summary>In una copia senza testo: la stessa con il testo. Decide i colori di ogni istante, che nel brano cambiano da una strofa all'altra.</summary>
    Show? _worded;

    /// <summary>Una copia che vive per conto suo, con alcune scelte imposte da chi la mostra.</summary>
    /// <param name="words">Falso: senza testo, come un brano strumentale.</param>
    /// <param name="titled">Falso: senza titolo e artista.</param>
    public Show Twin(Patch own, bool words, bool titled) => SceneStart.Length == 0 && Sung ? new(Track, _base.With(own), Seed, words) { Untitled = !titled, _score = _score }
        : new(Track, words ? Lyrics : new() { Title = Lyrics.Title, Artist = Lyrics.Artist }, _variant.Copy(), _global, Over(_limits, own), _features) { Untitled = !titled, _worded = words || !Sung ? null : Twin(own, true, titled) };

    /// <summary>Riporta in una copia le modifiche fatte nel frattempo all'originale.</summary>
    public void Match(Show source, Patch own)
    {
        _worded?.Match(source, own);
        Apply(source._variant.Copy(), source._global, Over(source._limits, own), source._features, source.Turning, source.Turning && source._before!.Value.Dawn);
    }

    static Patch Over(Patch? under, Patch own)
    {
        var both = under?.Copy() ?? new();
        foreach (var (key, value) in own.Values) both.Values[key] = value;
        return both;
    }

    /// <summary>Ricalcola l'aspetto. Costa pochi millisecondi: si può chiamare mentre si trascina un cursore.</summary>
    /// <param name="limits">Valori imposti da impostazioni come "movimento ridotto": vincono su tutto.</param>
    /// <param name="turn">Vero se si deve passare gradualmente dall'aspetto di prima a questo, invece che di colpo.</param>
    /// <param name="dawn">Vero se lo sfondo è un altro, scelto adesso: compare dal buio insieme ai suoi effetti.</param>
    public void Apply(Variant variant, Patch? global, Patch? limits, Features features, bool turn = false, bool dawn = false)
    {
        (_variant, _global, _limits, _features) = (variant, global, limits, features);
        Revision++;
        if (variant.Hidden.Count > 0)
        {
            limits = limits?.Copy() ?? new();
            foreach (var (name, off) in Params.Layers) if (variant.Hidden.Contains(name)) foreach (var (id, value) in off) limits.Set(id, value);
            if (variant.Hidden.Contains(Params.Atmosphere)) limits.Effects = [];
        }
        var (look, style, plain) = StyleLibrary.Generate(variant, features, global);
        look = look.Speaking(_tongue);
        _score = Score.Find(variant.Score);
        StyleName = style.Name;
        var sceneLooks = new Look[SceneStart.Length];
        for (int s = 0; s < sceneLooks.Length; s++)
            sceneLooks[s] = (_score != null ? look : Vary(look, plain, s, variant, variant.Kept == null ? global : null)).With(variant.Scenes.GetValueOrDefault(s)).With(limits);
        look = look.With(limits);
        var lines = Lyrics.Lines;
        var kinds = Composer.Direct(lines, variant.SeedOf(Params.Layout), look.Layouts, look[P.Arc] > 0 ? i => _arc.Scenes[SceneOf[i]] : null);
        var entrances = Composer.Entrances(lines, variant.SeedOf(Params.Motion), look.Entrances);
        var lineLooks = new Look[lines.Length];
        bool same = _lineLooks.Length == lines.Length && _base.ShapesLike(look) && Waves.Fills(_base) == Waves.Fills(look);
        for (int i = 0; i < lines.Length; i++)
        {
            lineLooks[i] = sceneLooks[SceneOf[i]].With(Asked(i, look, variant)).With(WithoutElement(variant.Lines.GetValueOrDefault(i))).With(limits);
            if (lineLooks[i].Pick(P.Layout) is > 0 and var chosen) kinds[i] = Composer.Chosen(chosen);
            if (lineLooks[i].Pick(P.Entrance) is > 0 and var entrance) entrances[i] = entrance;
            same = same && kinds[i] == _kinds[i] && entrances[i] == _entrances[i] && lineLooks[i].ShapesLike(_lineLooks[i]);
        }
        _before = !turn || !same && !dawn ? null : dawn ? (Dark(_base, look), [.. _sceneLooks.Zip(sceneLooks, Dark)], same ? [.. _lineLooks.Zip(lineLooks, Dark)] : null, Sync.Qpc.Now, Rise, true) : (_base, _sceneLooks, _lineLooks, Sync.Qpc.Now, Turn, false);
        (_base, _sceneLooks, _lineLooks, _kinds, _entrances) = (look, sceneLooks, lineLooks, kinds, entrances);
        // Ciò che le impostazioni impongono non si può nemmeno animare: la protezione dai lampi e il movimento ridotto vincono anche sui punti chiave.
        _keys = [.. variant.Keys.GroupBy(k => k.Param).Where(g => Params.Find(g.Key) is { Shapes: false } p && limits?.Has(p.Id) != true).Select(g => (Params.Find(g.Key)!, g.OrderBy(k => k.Time).ToArray()))];
        Follow(variant, look, limits);
        if (!same) Version++;
    }

    /// <summary>L'aspetto di prima, ma già con lo sfondo di adesso, spento.</summary>
    static Look Dark(Look before, Look now)
    {
        var patch = new Patch();
        foreach (var p in Params.In(Params.Backdrop)) patch.Set(p.Id, now[p.Id]);
        patch.Set(P.BackLight, 0);
        return before.With(patch);
    }

    /// <summary>Prepara i valori che la partitura muove. Un cursore spostato dall'utente alza o abbassa tutta la curva; colori, scelte e punti chiave la sostituiscono.</summary>
    void Follow(Variant variant, Look look, Patch? limits)
    {
        bool copied = variant.Look.Has(P.Palette) && look.Pick(P.Palette) == 1;      // chi vuole i colori della copertina non vuole quelli scritti
        var free = (_score?.Curves ?? []).Where(c => c.Known is { } p && limits?.Has(p.Id) != true && !Array.Exists(_keys, k => k.Param == p) && (p.Kind == ParamKind.Slider || !variant.Look.Has(p.Id)) && !(copied && Params.Tones.Contains(p.Id))).ToArray();
        _ledBy = Array.ConvertAll(free, c => c.Known!);
        _led = Array.ConvertAll(free, c => { var (times, plus) = Lean(c.Known!, variant); return (c.Keys, times, plus); });
        (_ledTo, _ledAt) = (new float[free.Length], double.NaN);
        _lineOwn = _score == null ? [] : [.. Lyrics.Lines.Select((_, i) =>
        {
            Patch? own = null;
            foreach (var patch in new[] { _score.Of(Lyrics.Lines, i), variant.Scenes.GetValueOrDefault(SceneOf[i]), variant.Lines.GetValueOrDefault(i) })
                foreach (var (key, value) in patch?.Values ?? []) (own ??= new()).Values[key] = value;
            return own;
        })];
    }

    /// <summary>Come una scelta dell'utente sposta un valore scritto nella partitura: in proporzione dove ha senso, altrimenti di quanto l'ha spostato.</summary>
    static (float Times, float Plus) Lean(Param p, Variant variant)
    {
        if (!variant.Look.Values.TryGetValue(p.Key, out float chosen)) return (1, 0);
        float from = Score.Find(variant.Score)!.Look.Values.GetValueOrDefault(p.Key, p.Default);
        return p.Min >= 0 && from > 0 ? (chosen / from, 0) : (1, chosen - from);
    }

    /// <summary>Ciò che la partitura vuole per una frase, tolto quello che l'utente ha deciso per tutto il brano.</summary>
    Patch? Asked(int line, Look look, Variant variant)
    {
        if (_score?.Of(Lyrics.Lines, line) is not { } patch) return null;
        foreach (var name in patch.Names.Keys.Where(variant.Look.Names.ContainsKey).ToArray()) patch.Names.Remove(name);
        foreach (var (key, value) in patch.Values.ToArray())
        {
            if (Params.Find(key) is not { } p || !variant.Look.Has(p.Id)) continue;
            if (p.Kind != ParamKind.Slider) { patch.Values.Remove(key); continue; }
            var (times, plus) = Lean(p, variant);
            patch.Values[key] = value * times + plus;
        }
        return patch;
    }

    Look Led(Look look, Patch? own, double time)
    {
        if (_score == null || _variant.Score == null) return look;
        if (time != _ledAt)
        {
            for (int i = 0; i < _led.Length; i++) _ledTo[i] = ValueAt(_ledBy[i], _led[i].Keys, time) * _led[i].Times + _led[i].Plus;
            _ledAt = time;
        }
        return look.Led(_ledBy, _ledTo, own, Array.Exists(_score.Curves, c => c.Field.Length > 0) ? Moved(look.Effects, time) : null);
    }

    /// <summary>Gli effetti com'è scritto che siano adesso. Uno che l'utente ha regolato segue la stessa curva, più in alto o più in basso; uno che ha tolto resta tolto.</summary>
    Effect[] Moved(Effect[] layers, double time) => Array.ConvertAll(layers, layer =>
    {
        if (Array.Find(_score!.Curves, c => c.Field.Length > 0 && c.Param == layer.Kind) == null || _score.Look.Effects?.Find(e => e.Kind == layer.Kind) is not { } plain) return layer;
        var copy = layer.Copy();
        foreach (var curve in _score.Curves)
        {
            if (curve.Param != layer.Kind || curve.Field.Length == 0) continue;
            float now = ValueAt(null, curve.Keys, time);
            switch (curve.Field)
            {
                case "amount": copy.Amount = Math.Clamp(Scaled(layer.Amount, plain.Amount), 0, 2); break;
                case "density": copy.Density = Math.Clamp(Scaled(layer.Density, plain.Density), 0, 1); break;
                case "opacity": copy.Opacity = Math.Clamp(Scaled(layer.Opacity, plain.Opacity), 0, 1); break;
                case "size": copy.Size = Math.Clamp(Scaled(layer.Size, plain.Size), .3f, 3); break;
                case "depth": copy.Depth = Math.Clamp(Scaled(layer.Depth, plain.Depth), 0, 1); break;
            }
            float Scaled(float own, float from) => from > 0 ? now * own / from : now;
        }
        return copy;
    });

    /// <summary>Da chiamare quando cambiano le modifiche di frasi o parole.</summary>
    public void Rebuild() { Version++; Revision++; }

    static Patch? WithoutElement(Patch? patch)
    {
        if (patch == null || !Params.In(Params.Element).Any(p => patch.Has(p.Id))) return patch;
        var rest = patch.Copy();
        foreach (var p in Params.In(Params.Element)) rest.Clear(p.Id);
        return rest;
    }

    // ------------------------------------------------------------ scene

    /// <summary>Divide il brano dove c'è una pausa o dove comincia un gruppo di frasi ripetute.</summary>
    static (int[] SceneOf, int[] Start, bool[] Repeated) Divide(LyricLine[] lines)
    {
        var count = lines.GroupBy(l => Track.Normalize(l.Text)).ToDictionary(g => g.Key, g => g.Count());
        var often = Array.ConvertAll(lines, l => count[Track.Normalize(l.Text)] > 1);
        var starts = new List<int>();
        var sceneOf = new int[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            int length = starts.Count == 0 ? 0 : i - starts[^1];
            bool pause = i > 0 && lines[i].Start - lines[i - 1].Words[^1].End > 4;
            bool turn = i > 0 && often[i] != often[i - 1] && length >= 2 && (i + 1 >= lines.Length || often[i + 1] == often[i]);
            if (i == 0 || pause || turn || length >= 10) starts.Add(i);
            sceneOf[i] = starts.Count - 1;
        }
        var repeated = starts.Select((from, s) => { int to = s + 1 < starts.Count ? starts[s + 1] : lines.Length; return often[from..to].Count(o => o) * 2 > to - from; }).ToArray();
        return (sceneOf, [.. starts], repeated);
    }

    /// <summary>Variazione di una scena rispetto alle altre: stesso mondo visivo, luce e intensità diverse. I valori scelti dall'utente non variano.</summary>
    /// <param name="plain">L'aspetto senza ciò che è stato scelto a mano.</param>
    Look Vary(Look look, Look plain, int scene, Variant variant, Patch? global)
    {
        var rng = new Rng(Rng.Hash("scena" + scene, variant.BaseOf(Params.Light)));
        var patch = new Patch();
        float lift = Repeated[scene] ? 1.22f : rng.Range(.88f, 1.06f);
        void Lift(P id, float power) { if (!variant.Look.Has(id)) patch.Set(id, look[id] * (1 + (lift - 1) * power)); }
        float arc = look[P.Arc];
        if (arc > 0 && !variant.Look.Has(P.Size) && _arc.Scenes[scene] is Passage.Chorus or Passage.Bridge) patch.Set(P.Size, Math.Min(Params.Of(P.Size).Max, look[P.Size] * (1 + arc * (_arc.Scenes[scene] == Passage.Chorus ? .12f : -.08f))));
        // La luce delle parti la guida già l'andamento, che la fa salire e scendere invece di cambiarla di colpo.
        if (arc == 0) Lift(P.BackLight, .9f);
        Lift(P.Glow, .8f); Lift(P.Motion, .5f); Lift(P.MotesAmount, .9f); Lift(P.Camera, .6f);
        if (Repeated[scene] || rng.Chance(.3f))
        {
            // Le due luci si scambiano di posto. Quella scelta a mano resta dov'è, e l'altra non si muove: chi ne cambia una non deve vedere cambiare anche l'altra.
            if (!Own(P.LightA)) patch.Set(P.LightA, plain[P.LightB]);
            if (!Own(P.LightB)) patch.Set(P.LightB, plain[P.LightA]);
            // La sfumatura del testo segue lo scambio finché è quella ricavata dai colori della scena.
            if (!Own(P.LightA) && look.Pick(P.Fade) == Params.Blend(look.Pick(P.Base), look.Pick(P.LightA), look.Pick(P.Accent))) patch.Set(P.Fade, Params.Blend(look.Pick(P.Base), plain.Pick(P.LightB), look.Pick(P.Accent)));
        }
        return look.With(patch);

        bool Own(P id) => variant.Look.Has(id) || global?.Has(id) == true && look[id] == global.Values[Params.Of(id).Key];
    }

    // ------------------------------------------------------------ aspetto nel tempo

    /// <summary>Aspetto dell'intera immagine in un istante: sfuma tra una scena e la successiva e applica i punti chiave.</summary>
    public Look LookAt(double time)
    {
        if (_worded != null) return _worded.LookAt(time);
        if (_sceneLooks.Length == 0) return Animated(Led(Turned(_base, _before?.Base), null, time), null, time);
        int line = Lyrics.IndexAt(time + SceneChange), scene = line < 0 ? 0 : SceneOf[line];
        var look = Turned(_sceneLooks[scene], _before?.Scenes[scene]);
        if (scene > 0)
        {
            double since = time - (Lyrics.Lines[SceneStart[scene]].Start - SceneChange);
            if (since < SceneChange) look = Turned(_sceneLooks[scene - 1], _before?.Scenes[scene - 1]).Mix(look, (float)Math.Clamp(since / SceneChange, 0, 1));
        }
        return Animated(Led(look, _variant.Scenes.GetValueOrDefault(scene), time), null, time);
    }

    /// <summary>Vero finché l'aspetto sta cambiando: chi disegna deve continuare a farlo anche a brano fermo.</summary>
    public bool Turning { get { if (_before is { } old && Sync.Qpc.Now - old.Since >= old.Length) _before = null; return _before != null; } }

    Look Turned(Look now, Look? before) => before == null || !Turning ? now : before.Mix(now, (float)Math.Clamp((Sync.Qpc.Now - _before!.Value.Since) / _before!.Value.Length, 0, 1));

    /// <summary>Aspetto di una frase. Ciò che la frase ha di proprio vince sui punti chiave del brano.</summary>
    public Look LineLook(int line, double time)
    {
        if (line < 0) return Animated(Led(Turned(_base, _before?.Base), null, time), null, time);
        var look = Turned(_lineLooks[line], _before?.Lines?[line]);
        if (_score != null)
        {
            // Ciò che è stato scelto per la sua scena o per lei sola vince sulla partitura.
            look = Led(look, _lineOwn.Length > line ? _lineOwn[line] : null, time);
        }
        return Animated(look, _variant.Lines.GetValueOrDefault(line), time);
    }
    public Look LineLook(int line) => line < 0 || line >= _lineLooks.Length ? _base : _lineLooks[line];
    public Look SceneLook(int scene) => scene < 0 || scene >= _sceneLooks.Length ? _base : _sceneLooks[scene];
    public bool Animates => _keys.Length > 0;

    /// <summary>Vero se uno sfondo compare almeno in una scena.</summary>
    public bool Uses(int backdrop)
    {
        if (_base.Pick(P.Backdrop) == backdrop) return true;
        foreach (var look in _sceneLooks) if (look.Pick(P.Backdrop) == backdrop) return true;
        return false;
    }

    /// <summary>Vero se uno sfondo si vede in questo istante o tra poco: chi lo prepara ha un secondo di anticipo.</summary>
    public bool Shows(int backdrop, double time) => _base.Pick(P.Backdrop) == backdrop && !Animates && _sceneLooks.Length == 0 || LookAt(time).Pick(P.Backdrop) == backdrop || LookAt(time + 1).Pick(P.Backdrop) == backdrop;

    Look Animated(Look look, Patch? own, double time)
    {
        if (_keys.Length == 0) return look;
        var patch = new Patch();
        foreach (var (param, keys) in _keys) if (own?.Has(param.Id) != true) patch.Set(param.Id, ValueAt(param, keys, time));
        return look.With(patch);
    }

    /// <param name="param">Di che cosa è il valore; nullo se è un numero qualsiasi.</param>
    public static float ValueAt(Param? param, Keyframe[] keys, double time)
    {
        int next = Array.FindIndex(keys, k => k.Time > time);
        if (next == 0) return keys[0].Value;
        if (next < 0) return keys[^1].Value;
        var (a, b) = (keys[next - 1], keys[next]);
        if (a.Hold || param?.Kind == ParamKind.Choice) return a.Value;
        float t = (float)((time - a.Time) / Math.Max(1e-6, b.Time - a.Time));
        t = t * t * (3 - 2 * t);
        return param?.Kind == ParamKind.Color ? Look.ToHex(System.Numerics.Vector3.Lerp(Look.ToColor((int)a.Value), Look.ToColor((int)b.Value), t)) : float.Lerp(a.Value, b.Value, t);
    }

    // ------------------------------------------------------------ frasi

    // Numeri di scena usati dalle finestre: 0 e oltre le frasi, -1 il cartello, da -2 in giù le seconde voci.
    public const int CardScene = -1;
    public static int EchoScene(int index) => -2 - index;

    public SceneKind KindOf(int line, int rows = 0) => rows switch { 1 => SceneKind.Threshold, 2 => SceneKind.Karaoke, _ => _kinds[line] };
    public int EntranceOf(int line) => _entrances[line];

    /// <summary>
    /// Finestra temporale di una scena. Il cartello con il titolo apre il brano se l'introduzione
    /// è abbastanza lunga, oppure resta fisso quando il testo manca. In un overlay c'è posto per una cosa sola: lì lascia la scena alle onde.
    /// </summary>
    public (double From, double To) Window(int scene, int rows = 0, bool compact = false)
    {
        if (scene >= 0) return KindOf(scene, rows) == SceneKind.List ? ListWindow(scene) : Whole(Composer.Window(Lyrics.Lines[scene], KindOf(scene, rows), Near.Of(Lyrics.Lines, scene)));
        if (scene < CardScene) return Whole(Composer.Window(Lyrics.Second[-2 - scene], near: Near.Of(Lyrics.Second, -2 - scene)));
        if (Untitled || Sung && Lyrics.Lines.Length == 0) return (0, 0);
        if (Lyrics.Lines.Length == 0 && !(compact && Waves.In(_base, true, false))) return (CardFrom, double.MaxValue);
        double end = Lyrics.Lines.Length == 0 ? CardFrom + CardLongest : Math.Min(CardFrom + CardLongest, Lyrics.Lines[0].Start - 1.0);
        return end - CardFrom < CardShortest ? (0, 0) : (CardFrom, end + Composer.ExitTime + Composer.ExitStagger);

        static (double, double) Whole(Stay stay) => (stay.From, stay.To);
    }

    /// <summary>Vero se il brano scorre in un elenco. In un overlay piccolo diventa un karaoke: la colonna intera non ci starebbe.</summary>
    public bool Lists => _base.Pick(P.Layout) == (int)SceneKind.List + 1;

    /// <summary>
    /// La parte senza voce in corso oppure, se adesso si canta, la prossima: introduzione, pause abbastanza lunghe, finale.
    /// Un brano senza testo lo è dall'inizio alla fine. Infinito se non ce ne sono più.
    /// </summary>
    public (double From, double To) Silence(double time, int rows = 0)
    {
        var lines = Lyrics.Lines;
        double end = Track.Duration > 1 ? Track.Duration : double.MaxValue;
        for (int next = Math.Max(0, Lyrics.IndexAt(time)); next <= lines.Length; next++)
        {
            double to = next < lines.Length ? lines[next].Start - Composer.Lead : end, from = 0;
            // Un elenco resta sullo schermo tra una frase e l'altra: le onde hanno posto solo se lui ha aperto una riga per la pausa.
            if (next < lines.Length && KindOf(next, rows) == SceneKind.List)
            {
                if (RestBefore(next) is not { } rest) continue;
                from = rest;
            }
            else if (next < lines.Length && next > 0 && KindOf(next - 1, rows) == SceneKind.List) continue;
            else if (next > 0) from = Window(next - 1, rows).To - .35;       // il testo che esce e le onde che entrano si incrociano appena
            for (int i = 0; i < Lyrics.Second.Length; i++)
                if (Lyrics.Second[i].Start < to && Window(EchoScene(i)).To is var over && over > from) from = over;
            if (to > time && to - from >= Waves.Shortest) return (from, to);
        }
        return (double.MaxValue, double.MaxValue);
    }

    /// <summary>Quando comincia la pausa prima di una frase, se è abbastanza lunga da mostrare i puntini o le onde.</summary>
    double? RestBefore(int line)
    {
        double from = line == 0 ? Math.Min(1, Lyrics.Lines[0].Start) : Lyrics.Lines[line - 1].Words[^1].End + Composer.RestAfter;
        return Lyrics.Lines[line].Start - Composer.Lead - from > (Waves.On(_base, true) ? Waves.Shortest + .5 : Composer.LongRest) ? from : null;
    }

    /// <summary>Un elenco cede il posto al successivo senza dissolvenze: i due mostrano la stessa immagine nell'istante del cambio.</summary>
    (double From, double To) ListWindow(int line)
    {
        const double Instant = 1e-6;
        var lines = Lyrics.Lines;
        bool last = line + 1 == lines.Length;
        double to = last ? Math.Max(lines[line].End, lines[line].Words[^1].End) + 1.5 : _kinds[line + 1] == SceneKind.List ? From(line + 1) - Instant : Enters(line + 1) + Composer.ExitTime;
        return (line == 0 ? Math.Min(-5, From(0)) : From(line), to);

        double From(int i) => RestBefore(i) ?? Enters(i);
        double Enters(int i) => lines[i].Start - Composer.Before(lines[i].Start, Near.Of(lines, i).Before);
    }

    public Plan Compose(int scene, ViewSpec view, ITextMeasure measure)
    {
        var lines = Lyrics.Lines;
        Look Fit(Look look) => view.Compact ? look.Over() : look;
        if (scene >= 0 && KindOf(scene, view.Rows) == SceneKind.List)
            return Composer.Compose(new Brief(lines[scene], SceneKind.List, _entrances[scene], Fit(_base), _variant.SeedOf(Params.Layout))
            {
                Before = [.. lines[Math.Max(0, scene - 2)..scene].Reverse()], After = lines[Math.Min(lines.Length, scene + 1)..Math.Min(lines.Length, scene + 6)],
                Edit = _variant.Lines.GetValueOrDefault(scene), Words = word => _variant.Words.GetValueOrDefault($"{scene}:{word}"),
                Span = ListWindow(scene), Rest = RestBefore(scene), Voices = Lyrics.Second.Length > 0,
                Past = scene > 0 ? (_entrances[scene - 1], _variant.Lines.GetValueOrDefault(scene - 1), word => _variant.Words.GetValueOrDefault($"{scene - 1}:{word}")) : default,
                Near = Near.Of(lines, scene), Follows = scene > 0 && _kinds[scene - 1] == SceneKind.List, Goes = scene + 1 < lines.Length && _kinds[scene + 1] == SceneKind.List,
            }, view, measure);
        if (scene >= 0)
            return Composer.Compose(new Brief(lines[scene], KindOf(scene, view.Rows), view.Compact && _base.Pick(P.OverEnter) is > 0 and var own ? own : view.Rows == 0 ? _entrances[scene] : 0, Fit(_lineLooks[scene]), _variant.SeedOf(Params.Layout))
            {
                Below = _score != null, Near = Near.Of(lines, scene),
                Before = [.. lines[Math.Max(0, scene - 2)..scene].Reverse()], After = lines[Math.Min(lines.Length, scene + 1)..Math.Min(lines.Length, scene + 3)],
                Edit = _variant.Lines.GetValueOrDefault(scene), Words = word => _variant.Words.GetValueOrDefault($"{scene}:{word}"),
            }, view, measure);
        if (scene < CardScene) return Composer.Compose(new Brief(Lyrics.Second[-2 - scene], SceneKind.Echo, 0, Fit(_base), Seed) { Near = Near.Of(Lyrics.Second, -2 - scene) }, view, measure);
        var (from, to) = Window(CardScene, 0, view.Compact);
        return Composer.Card(Title, Artist, view, Fit(_base), measure, from, to == double.MaxValue ? to : to - Composer.ExitTime - Composer.ExitStagger, lines.Length > 0);
    }
}
