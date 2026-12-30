using System.Numerics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Output;

/// <summary>Come sta lo sfondo: spento, in attesa del desktop o dello schermo scelto, sospeso a mano, fermo perché nessuno lo vede, attivo.</summary>
enum WallState { Off, Waiting, Paused, Asleep, On }

/// <summary>
/// Lo sfondo animato del desktop. Usa lo stesso motore e lo stesso aspetto del visualizzatore, ma ha una vita sua: finito il brano la scena resta,
/// senza testo e con gli effetti in movimento, finché non ne comincia un altro. Dove nessuno lo vede non disegna.
/// </summary>
sealed unsafe class Wallpaper(App app) : IDisposable
{
    const double Forever = Rhythm.Forever,
        Patience = .8,                                    // quanto si aspetta la copertina di un brano nuovo, tenendo la scena di prima
        Appears = .6,                                     // comparsa dopo l'accensione
        GivesUp = 60,                                     // per quanto si riprova ad agganciarsi: all'accesso Esplora risorse può metterci molto
        Renews = 7200;                                    // dopo due ore di effetti l'orologio riparte, dentro una dissolvenza: i numeri grandi perdono precisione
    /// <summary>Dopo quanto, da fermo, si libera la memoria della scheda video. Le prove lo accorciano.</summary>
    internal static double SleepsAfter = 10;

    /// <summary>Una scena con ciò che le serve per restare anche quando il suo brano non c'è più.</summary>
    sealed class Scene : IDisposable
    {
        public SongSession? Song;
        public Show? Source, Show;                        // lo spettacolo del brano, e la copia con le scelte dello sfondo. Nulli: nessun brano, ambiente neutro
        public int Revision;
        public ulong Seed;
        public PixelImage? Image;
        public Texture? Art, Photo;
        public string? File;                              // dov'è la copertina a piena risoluzione
        public VideoWall? Video;                          // solo se il brano se n'è andato: altrimenti è di SongArt
        public Envelope? Audio;
        public double Time, Air, Spin;
        public float Progress, Rest;

        public void Dispose() { Free(); Video?.Dispose(); Video = null; }
        public void Free() { Art?.Dispose(); Photo?.Dispose(); (Art, Photo) = (null, null); }
    }

    /// <summary>Uno schermo su cui si vede un'immagine, o una sua parte.</summary>
    sealed class Pane { public required Display Display; public int X, Y; public nint Window; public Surface? Surface; public bool Covered, Shown; }

    /// <summary>Un'immagine da disegnare: una per schermo, una sola per schermi uguali, oppure una distesa su tutti.</summary>
    sealed class Canvas
    {
        public int Width, Height;
        public Vector4 Room = new(0, 0, 1, 1);            // dove stanno copertina e testo, prima delle preferenze
        public List<Pane> Panes = [];
        public SceneRenderer? Front, Back;
        public Texture? Sheet, Blend, Held;               // immagine intera se va divisa, scena che svanisce, istante fermato di una transizione interrotta
        public double Next, Born, Slept;
        public bool Still;                                // l'ultimo fotogramma è quello che resta da sospeso: niente testo, nessuna dissolvenza a metà
        public void Redraw() => (Next, Still) = (0, false);
        public double Rate = 30;
        public Display? Fastest;                          // lo schermo che dà il ritmo, se l'immagine è su più d'uno
        double Hertz => Fastest!.Hertz;
        readonly Pulse _pulse = new();

        /// <summary>
        /// Il prossimo fotogramma, a passo con lo schermo. Un ritardo non sposta il ritmo: si salta il fotogramma perso e si riprende dove si sarebbe comunque.
        /// </summary>
        public void Advance(double now)
        {
            double step = 1 / Rate, next = Next + step;
            if (next < now) next = now + step * .5;
            Next = Math.Max(now, _pulse.Near(next, Fastest!.Area, Hertz, now));
        }
        public bool Seen => Panes.Exists(p => !p.Covered);
    }

    readonly Governor _governor = new();
    DesktopLayer? _layer;
    List<Canvas> _canvases = [];
    (int Turn, List<Canvas> Plan, nint[]? Windows)? _opened;
    Scene _now = new();
    Scene? _old;
    Texture? _black;
    (SongSession Song, ulong Seed) _awaited;
    double _awaitedSince, _started = double.MinValue, _fade, _last, _surveyAt, _retryAt, _trying, _keepAt, _lastFrame;
    readonly Queue<double> _losses = new();
    PixelImage? _keptImage;
    string _layout = "";
    int _turn;
    bool _opening, _missing, _frugal, _gaming;

    WallSettings S => app.Settings.Wallpaper;
    bool Stopped => Locked || Dark || _gaming;

    /// <summary>Sospeso dall'utente: resta l'immagine, senza testo, e non si disegna più nulla.</summary>
    public bool Paused { get; private set; }
    /// <summary>La sessione è bloccata; gli schermi sono spenti.</summary>
    public bool Locked { get; private set; }
    public bool Dark { get; private set; }
    public bool On => _layer != null;
    /// <summary>Vero se in questo momento almeno uno schermo lo mostra e lo si sta disegnando.</summary>
    public bool Shows => On && !Paused && !Stopped && _canvases.Exists(c => c.Seen);
    /// <summary>Vero se la sua barra audio ha bisogno del suono.</summary>
    public bool Waves => Shows && _now is { Show: { } show, Rest: < 1 } && Scenes.Waves.On(show.Base, show.Lyrics.Lines.Length > 0);

    public WallState State => !On ? WallState.Off : Paused ? WallState.Paused : _canvases.Count == 0 ? WallState.Waiting : Shows ? WallState.On : WallState.Asleep;
    /// <summary>Lo stato in una parola; <see cref="About"/> dice anche il perché.</summary>
    public string Brief => State switch { WallState.Off => "Disattivato", WallState.On => "Attivo", WallState.Waiting => "In attesa", _ => "Sospeso" };
    /// <summary>Lo stato in parole, per il pannello.</summary>
    public string About => State switch
    {
        WallState.Off => "Disattivato",
        WallState.Paused => "Sospeso da te",
        WallState.Waiting => _missing ? "In attesa dello schermo scelto" : "In attesa del desktop",
        WallState.Asleep => Locked ? "Sospeso: sessione bloccata" : Dark ? "Sospeso: schermi spenti" : _gaming ? "Sospeso: programma a schermo intero" : "Sospeso finché è coperto da altre finestre",
        _ => "Attivo su " + string.Join(" e ", _canvases.SelectMany(c => c.Panes).Where(p => !p.Covered).Select(p => p.Display.Name)),
    };
    /// <summary>Per la diagnostica e le prove.</summary>
    internal (int Frames, int Canvases, int Panes, double Rate, bool Frugal, int Level) Count => (Frames, _canvases.Count, _canvases.Sum(c => c.Panes.Count), _canvases.Count > 0 ? _canvases.Max(c => c.Rate) : 0, _frugal, _governor.Level);
    internal int Frames { get; private set; }
    /// <summary>Vero se ogni schermo è fermo e ha già reso la memoria della scheda video.</summary>
    internal bool Asleep => _canvases.Count > 0 && _canvases.TrueForAll(c => c.Slept < 0 && c.Sheet == null && c.Blend == null);
    internal string Layout => _layer?.Layout ?? "";
    internal SceneRenderer? Renderer => _canvases.Count > 0 ? _canvases[0].Front : null;       // solo per le prove
    internal (Show? Show, double Time, double Air, float Still, float Mix, bool Changing, Texture? Art, ulong Seed) Now => (_now.Show, _now.Time, _now.Air, _now.Rest, Mix(Qpc.Now), _old != null || _canvases.Exists(c => c.Held != null), _now.Art, _now.Seed);

    // ------------------------------------------------------------ accendere e spegnere

    public void Set(bool on)
    {
        if (on == On) return;
        S.On = on;
        Paused = false;
        if (on)
        {
            // Con un brano aperto si comincia da quello, anche se è in pausa; altrimenti dalla scena dell'ultima volta.
            _now = (app.Following ? null : Restored()) ?? new();
            (_old, _trying, _retryAt, _last, _started, _awaited) = (null, 0, 0, Qpc.Now, double.MinValue, default);
            _losses.Clear();
            _governor.Reset();
            _layer = new DesktopLayer(() => app.Post(Lost));
            Surroundings.Watch(() => { _surveyAt = 0; app.Wake(); });
        }
        else TearDown();
        app.SaveSettings();
        app.Refresh();
    }

    void TearDown()
    {
        Surroundings.Watch(null);
        Keep();
        Clear();
        _layer?.Dispose();
        _layer = null;
        _old?.Dispose();
        _now.Dispose();
        _black?.Dispose();
        (_now, _old, _black, _opened, _opening, _turn) = (new(), null, null, null, false, _turn + 1);
    }

    public void Hold(bool paused)
    {
        if (!On || Paused == paused) return;
        (Paused, _surveyAt) = (paused, 0);
        Redraw();
        app.Refresh();
    }

    /// <summary>Qualcosa non va: si torna allo sfondo di Windows e lo si dice.</summary>
    public void GiveUp(string why)
    {
        if (!On) return;
        Set(false);
        app.Notify($"Wallpaper disattivato: {why}. Sul desktop c'è di nuovo lo sfondo di Windows");
    }

    /// <summary>Le impostazioni sono cambiate: la scena resta quella, cambia come la si mostra.</summary>
    public void Changed()
    {
        if (!On) return;
        // Rifare la scena costa qualche millesimo di secondo: solo se cambia che cosa si vede, non a ogni passo di un cursore.
        if (_now.Source is { } source && _cut != (S.Cover, S.Title, S.Words, S.Place)) _now.Show = Cut(source);
        _surveyAt = 0;
        _governor.Reset();
        Redraw();
        ScreensChanged();
        app.Wake();
    }

    void Redraw() { foreach (var canvas in _canvases) canvas.Redraw(); }

    /// <summary>Schermi collegati, scollegati, spostati o cambiati di misura: si rifanno le finestre solo se cambia qualcosa.</summary>
    public void ScreensChanged()
    {
        if (!On) return;
        (_missing, _retryAt) = (false, 0);
        if (_canvases.Count > 0 && Describe(Plan()) != _layout) Clear();
        _layer!.Look();
        app.Wake();
    }

    /// <summary>Esplora risorse è ripartita: il desktop di prima, con le nostre finestre, non c'è più.</summary>
    public void DesktopReturned() { if (!On) return; _layer!.Look(); _retryAt = 0; app.Wake(); }

    /// <summary>Il PC si è appena riattivato: si controlla che tutto sia ancora al suo posto.</summary>
    public void Woken() { if (!On) return; Dark = false; Changed(); }
    public void SetLocked(bool locked) { Locked = locked; _surveyAt = 0; app.Refresh(); }
    public void SetDark(bool dark) { Dark = dark; _surveyAt = 0; app.Refresh(); }

    /// <summary>Un video di sottofondo il cui brano se n'è andato: se la scena sul desktop è ancora quella, continua lì.</summary>
    public bool Adopt(VideoWall video)
    {
        if (!On || _now.Photo == null || _now.Photo != video.Image || _now.Video != null) return false;
        _now.Video = video;
        return true;
    }

    // ------------------------------------------------------------ finestre

    /// <summary>Le immagini da disegnare con gli schermi che ci sono adesso. Vuoto se quello scelto non è collegato.</summary>
    List<Canvas> Plan()
    {
        var all = Displays.All;
        List<Display> chosen = S.Where switch
        {
            WallOn.All => all,
            WallOn.Second => all.Find(d => !d.Primary) is { } second ? [second] : [],
            WallOn.One => Displays.Find(S.Screen) is { } one ? [one] : [],
            _ => [Displays.Main],
        };
        if (S is { Wide: true, Where: WallOn.All } && chosen.Count > 1)
        {
            int left = chosen.Min(d => d.Area.Left), top = chosen.Min(d => d.Area.Top), width = chosen.Max(d => d.Area.Right) - left, height = chosen.Max(d => d.Area.Bottom) - top;
            // Lo sfondo è disteso su tutti; copertina e testo stanno interi sul principale, invece che a cavallo di due cornici.
            var main = Displays.Main.Area;
            return [new() { Width = width, Height = height, Room = new((float)(main.Left - left) / width, (float)(main.Top - top) / height, (float)main.Width / width, (float)main.Height / height),
                Panes = chosen.ConvertAll(d => new Pane { Display = d, X = d.Area.Left - left, Y = d.Area.Top - top }) }];
        }
        // Due schermi con la stessa misura mostrano la stessa immagine: la si disegna una volta.
        return [.. chosen.GroupBy(d => (d.Area.Width, d.Area.Height)).Select(g => new Canvas { Width = g.Key.Width, Height = g.Key.Height, Panes = [.. g.Select(d => new Pane { Display = d })] })];
    }

    static string Describe(List<Canvas> plan) => string.Join(';', plan.Select(c => $"{c.Width}x{c.Height} {c.Room}" + string.Concat(c.Panes.Select(p => $"[{p.Display.Id} {p.Display.Area.Left},{p.Display.Area.Top} {p.Display.Hertz}]"))));

    void Attach(double now)
    {
        if (_opened is { } opened)
        {
            _opened = null;
            _opening = false;
            if (opened.Windows == null) Failed(now, _layer!.Failure); else Dress(opened.Plan, opened.Windows, now);
        }
        if (_canvases.Count > 0 || _opening || now < _retryAt) return;
        var plan = Plan();
        if (_missing = plan.Count == 0) { _retryAt = Forever; return; }
        _opening = true;
        int turn = ++_turn;
        _layer!.Open([.. plan.SelectMany(c => c.Panes).Select(p => p.Display.Area)], windows => app.Post(() =>
        {
            if (turn == _turn) _opened = (turn, plan, windows); else if (windows != null) _layer?.Close(windows);
        }));
    }

    void Dress(List<Canvas> plan, nint[] windows, double now)
    {
        int next = 0;
        foreach (var pane in plan.SelectMany(c => c.Panes)) pane.Window = windows[next++];
        _canvases = plan;
        try { foreach (var pane in plan.SelectMany(c => c.Panes)) pane.Surface = new Surface(app.Gpu, pane.Window); }
        catch (NativeException error) when (!App.IsLost(error)) { Clear(); Failed(now, error.Message); return; }
        foreach (var canvas in plan) (canvas.Front, canvas.Back, canvas.Born) = (new(app.Gpu, app.Text), new(app.Gpu, app.Text), now);
        (_layout, _trying, _surveyAt) = (Describe(plan), 0, 0);
        app.Refresh();
    }

    void Failed(double now, string why)
    {
        if (_trying == 0) _trying = now;
        _retryAt = now + 1;
        if (now - _trying > GivesUp) GiveUp(why.Length > 0 ? "Windows non lascia mettere nulla dietro alle icone (" + why + ")" : "il desktop di Windows non risponde");
    }

    /// <summary>Le finestre sono sparite con il desktop a cui erano agganciate.</summary>
    void Lost()
    {
        if (!On) return;
        double now = Qpc.Now;
        Clear();
        _retryAt = now + .5;
        _losses.Enqueue(now);
        while (_losses.Count > 0 && now - _losses.Peek() > 120) _losses.Dequeue();
        if (_losses.Count > 4) GiveUp("un altro programma si contende il posto dietro alle icone");
        app.Refresh();
    }

    void Clear()
    {
        var windows = _canvases.SelectMany(c => c.Panes).Select(p => p.Window).Where(w => w != 0).ToArray();
        foreach (var canvas in _canvases)
        {
            foreach (var pane in canvas.Panes) pane.Surface?.Dispose();
            canvas.Front?.Dispose();
            canvas.Back?.Dispose();
            Rest(canvas);
        }
        _canvases = [];
        _turn++;
        (_opening, _opened) = (false, null);
        if (windows.Length > 0) _layer?.Close(windows);
    }

    /// <summary>Libera le superfici di lavoro: si rifanno da sole al prossimo fotogramma.</summary>
    static void Rest(Canvas canvas)
    {
        canvas.Sheet?.Dispose(); canvas.Blend?.Dispose(); canvas.Held?.Dispose();
        (canvas.Sheet, canvas.Blend, canvas.Held) = (null, null, null);
    }

    /// <summary>La scheda video si è riavviata: si libera ciò che stava lì. <see cref="Restore"/> lo ricrea su quella nuova.</summary>
    public void Release()
    {
        Clear();
        _old?.Dispose();
        _black?.Dispose();
        (_old, _black) = (null, null);
        _now.Dispose();
    }

    public void Restore()
    {
        if (!On) return;
        if (_now.Image is { } image) _now.Art = Refiner.Prepare(app.Gpu, image);
        Sharpen(_now);
        if (_now.Song != app.Song || _now.Song == null) Furnish(_now);
    }

    // ------------------------------------------------------------ ciclo

    /// <summary>Porta avanti lo sfondo. Restituisce i secondi al prossimo giro utile.</summary>
    /// <param name="time">Posizione nel brano; conta solo se il lettore è sul brano aperto.</param>
    public double Update(double now, double time, bool playing)
    {
        if (!On) return Forever;
        float passed = (float)Math.Clamp(now - _last, 0, .25);
        _last = now;
        Attach(now);
        if (!On) return Forever;
        Follow(now, time, playing, passed);
        if (_keepAt > 0 && now >= _keepAt) Keep();
        double keep = _keepAt > 0 ? _keepAt - now : Forever, retry = _canvases.Count == 0 && !_opening && _retryAt < Forever ? Math.Max(.01, _retryAt - now) : Forever;
        if (_canvases.Count == 0) return Math.Min(keep, retry);
        if (Locked || Dark) return Math.Min(keep, Doze(now));

        if (now >= _surveyAt) Survey(now, playing);
        double next = Math.Min(keep, Math.Max(.01, _surveyAt - now));
        // Sospeso a mano: il testo finisce di svanire, poi resta l'immagine.
        if (Paused && _canvases.TrueForAll(c => c.Still)) return Math.Min(keep, Doze(now));
        if (_gaming) return Math.Min(next, Doze(now));

        bool drawn = false;
        foreach (var canvas in _canvases)
        {
            if (!canvas.Seen) { next = Math.Min(next, Doze(canvas, now)); continue; }
            canvas.Slept = 0;
            if (now >= canvas.Next - .0005)
            {
                canvas.Still = _now.Rest >= 1 && Mix(now) >= 1 && now - canvas.Born > Appears;
                Render(canvas, now);
                canvas.Advance(now);
                drawn = true;
            }
            next = Math.Min(next, Math.Max(0, canvas.Next - Qpc.Now));
        }
        if (drawn)
        {
            Frames++;
            if (S.WhenLoaded && _lastFrame > 0 && now - _lastFrame < .25) _governor.Add(now, now - _lastFrame, 1 / _canvases.Where(c => c.Seen).Max(c => c.Rate));
            _lastFrame = now;
        }
        if (_old != null || _canvases.Exists(c => c.Held != null)) { if (Mix(now) >= 1) Settle(); }
        // Un'ora di musica non arriva mai fin qui: a ogni brano l'orologio riparte. Senza musica invece può passare la giornata.
        else if (_now is { Rest: >= 1, Air: > Renews }) Enter(Copy(_now), now);
        return next;
    }

    /// <summary>Fermi tutti. Restituisce tra quanto c'è ancora memoria da liberare.</summary>
    double Doze(double now) { double next = Forever; foreach (var canvas in _canvases) next = Math.Min(next, Doze(canvas, now)); return next; }
    double Doze(Canvas canvas, double now)
    {
        if (canvas.Slept == 0) canvas.Slept = now;
        if (canvas.Slept < 0) return Forever;
        if (canvas.Slept + SleepsAfter - now is > 0 and var left) return left;
        canvas.Slept = -1;                                // una volta sola
        canvas.Front!.Forget();
        canvas.Back!.Forget();
        Rest(canvas);
        app.Gpu.Flush();                                  // senza altri fotogrammi in arrivo la scheda video terrebbe ciò che si è appena liberato
        return Forever;
    }

    /// <summary>Il rettangolo che contiene tutti gli schermi con lo sfondo.</summary>
    Rect Extent()
    {
        var all = _canvases.SelectMany(c => c.Panes).Select(p => p.Display.Area).ToArray();
        return new() { Left = all.Min(a => a.Left), Top = all.Min(a => a.Top), Right = all.Max(a => a.Right), Bottom = all.Max(a => a.Bottom) };
    }

    /// <summary>Quali schermi si vedono, e a che ritmo disegnare.</summary>
    void Survey(double now, bool playing)
    {
        var before = State;
        var windows = S.WhenCovered ? Surroundings.Opaque(Extent()) : null;
        foreach (var canvas in _canvases)
            foreach (var pane in canvas.Panes)
            {
                // Prima di fermarsi a mano si disegna dappertutto: uno schermo coperto adesso, una volta scoperto, deve mostrare l'immagine giusta.
                bool covered = !Paused && windows != null && Surroundings.Covers(windows, Displays.Find(pane.Display.Id)?.Work ?? pane.Display.Area);
                if (pane.Covered && !covered) canvas.Redraw();       // torna visibile: subito, senza aspettare il suo turno
                pane.Covered = covered;
            }
        bool gaming = S.WhenGaming && Surroundings.Game(app.Find(OutputKind.Visualizer)?.Handle ?? 0);
        if (_gaming && !gaming) Redraw();
        _gaming = gaming;
        _frugal = S.Saver || S.WhenOnBattery && Surroundings.OnBattery;
        // Con la musica il testo deve restare fluido anche se nessuno tocca il PC: ci si risparmia solo senza.
        bool idle = S.WhenIdle && !playing && Surroundings.Idle > 300;
        int wanted = Math.Clamp(S.FrameRate, 5, 60);
        if (_frugal) wanted = Math.Min(wanted, 15);
        if (idle) wanted = Math.Min(wanted, wanted > 15 ? 15 : 10);
        foreach (var canvas in _canvases)
        {
            // Mai più del limite scelto, ma un divisore della frequenza dello schermo: ogni fotogramma resta visibile lo stesso tempo.
            canvas.Fastest = canvas.Panes.MaxBy(p => p.Display.Hertz)!.Display;
            double hertz = canvas.Fastest.Hertz;
            canvas.Rate = hertz / Math.Max(1, Math.Ceiling(hertz / wanted - .05));
        }
        _surveyAt = now + (_canvases.TrueForAll(c => c.Panes.TrueForAll(p => !p.Covered)) && !gaming ? .5 : .25);
        if (State != before) app.Refresh();
    }

    // ------------------------------------------------------------ scene

    /// <summary>Le scelte dello sfondo sopra quelle del brano: vincono solo qui, il brano non cambia.</summary>
    Patch Own()
    {
        var own = new Patch();
        if (!S.Cover) own.Set(P.Prop, 0);
        if (!S.Title) own.Set(P.PropText, 0);
        if (S.Place != WallPlace.Song)
            foreach (var (id, value) in new[] { (P.PropX, S.Place == WallPlace.CoverLeft ? .27f : .73f), (P.PropY, .5f), (P.PosY, .5f), (P.PropBeside, 1) }) own.Set(id, value);
        return own;
    }
    Show Cut(Show source) { _cut = (S.Cover, S.Title, S.Words, S.Place); return source.Twin(Own(), S.Words, S.Title); }
    (bool, bool, bool, WallPlace) _cut;

    Scene Of(SongSession song, double time, Scene? like) => new()
    {
        Song = song, Source = song.Show, Show = Cut(song.Show), Revision = song.Show.Revision, Seed = song.Show.Seed,
        Image = app.Art.Settled ? app.Art.Image : null, File = app.Art.Settled ? app.Art.File : null, Art = app.Art.Settled ? app.Art.Cover?.Share() : null, Photo = app.Art.Back?.Share(), Audio = app.Audio,
        Time = time, Air = like?.Air ?? Math.Max(0, time), Spin = like?.Spin ?? Math.Max(0, time), Rest = like?.Rest ?? 0, Progress = like?.Progress ?? 0,
    };

    static Scene Copy(Scene from) => new()
    {
        Song = from.Song, Source = from.Source, Show = from.Show, Revision = from.Revision, Seed = from.Seed, Image = from.Image, File = from.File, Art = from.Art?.Share(), Photo = from.Photo?.Share(),
        Time = from.Time, Rest = from.Rest, Progress = from.Progress, Video = Take(ref from.Video),
    };
    static VideoWall? Take(ref VideoWall? video) { var taken = video; video = null; return taken; }

    void Follow(double now, double time, bool playing, float passed)
    {
        var song = app.Song;
        bool live = song != null && app.Following && !Paused;
        if (live)
        {
            var (show, art) = (song!.Show, app.Art);
            // Una scena nuova comincia quando si suona: un lettore che a fine lista si ferma sull'inizio di un altro brano non porta via quella appena finita.
            // In pausa conta solo ciò che si cambia a mano, o se non c'è ancora nulla da mostrare.
            bool wanted = playing || _now.Show == null || _now.Song == song && now - song.Touched < 2;
            if ((_now.Song != song || _now.Seed != show.Seed) && wanted)
            {
                if (_awaited != (song, show.Seed)) (_awaited, _awaitedSince) = ((song, show.Seed), now);
                // La copertina arriva un attimo dopo il titolo. Intanto resta la scena di prima, ma mai a costo di perdere la prima frase.
                double first = show.Lyrics.Lines.Length > 0 ? show.Lyrics.Lines[0].Start - time : Forever;
                if (art.Settled && !song.Waiting || now - _awaitedSince > (song.Waiting ? 4 * Patience : Patience) || first < 1.2) Enter(Of(song, time, null), now);
            }
            // Stesso brano, ma è arrivata la copertina o è cambiato il testo: la composizione è la stessa e gli effetti proseguono da dove sono.
            else if (_now.Song != song || _now.Seed != show.Seed) { }
            else if (_now.Source != show || art.Settled && art.Image != _now.Image) Enter(Of(song, time, _now), now);
            else if (_now.Revision != show.Revision) { _now.Show!.Match(show, Own()); _now.Revision = show.Revision; _keepAt = now + 3; }
        }
        bool mine = live && _now.Song == song, ended = mine && song!.Track.Duration is > 1 and var length && !playing && time >= length - .25;
        if (mine)
        {
            if (!ended) (_now.Time, _now.Progress) = (time, song!.Track.Duration > 1 ? (float)Math.Clamp(time / song.Track.Duration, 0, 1) : 0);
            _now.Audio = app.Audio;
            if (app.Art.Back is { } back && back != _now.Photo) { _now.Photo?.Dispose(); _now.Photo = back.Share(); }
            // La stessa copertina, ma più grande: parte identica a quella di prima e si fa nitida da sola.
            if (app.Art is { Settled: true, Cover: { } cover } && app.Art.Image == _now.Image)
            {
                if (cover != _now.Art) { _now.Art?.Dispose(); _now.Art = cover.Share(); Redraw(); }
                if (app.Art.File is { } file && file != _now.File) { _now.File = file; _keepAt = now + 3; }
            }
        }
        float rest = _now.Rest;
        _now.Rest = Math.Clamp(rest + (mine && !ended ? -passed / .6f : passed / 1.5f), 0, 1);
        if (rest < 1 && _now.Rest >= 1 && _now.Song != null) _keepAt = now + 1;       // il brano è finito: si ricorda la scena com'è rimasta
        if (!Shows) return;
        foreach (var scene in new[] { _now, _old })
        {
            if (scene == null) continue;
            // Una partitura può rallentare la scena, ma solo mentre il brano suona: in pausa e alla fine la pioggia va come sempre.
            scene.Air += passed * S.Speed * (scene.Rest > 0 ? 1 : float.Lerp(1, scene.Show?.RateAt(scene.Time) ?? 1, app.Life));
            scene.Spin += passed * app.Life;              // chi gira lo fa con la musica: in pausa rallenta e si ferma
            if (scene.Video is not { } video) continue;
            video.Update(app.Gpu, true);
            if (video.Image is { } image && image != scene.Photo) { scene.Photo?.Dispose(); scene.Photo = image.Share(); }
        }
    }

    /// <summary>
    /// La scena nuova prende il posto di quella che si vede, in dissolvenza. Se una dissolvenza era già in corso, ciò che si vede in quell'istante
    /// diventa un'immagine ferma e si riparte da lì: cambiando brano in fretta non si accumula nulla.
    /// </summary>
    void Enter(Scene next, double now)
    {
        if (Mix(now) >= 1) Settle();                      // finita mentre nessuno la guardava
        bool busy = Mix(now) < 1 && (_old != null || _canvases.Exists(c => c.Held != null));
        foreach (var canvas in _canvases)
        {
            if (busy)
            {
                Texture? held = null;
                if (canvas.Seen && !Stopped) Compose(canvas, (held = app.Gpu.CreateTexture(canvas.Width, canvas.Height, Format.Bgra8)).Target, now, false);
                canvas.Held?.Dispose();
                canvas.Held = held;
                canvas.Back!.Forget();
            }
            else (canvas.Front, canvas.Back) = (canvas.Back, canvas.Front);
            canvas.Front!.Forget();
        }
        if (busy) { _old?.Dispose(); _now.Dispose(); _old = null; } else _old = _now;
        (_now, _started, _fade, _keepAt) = (next, now, Math.Clamp(S.Fade, .1f, 5), now + 3);
    }

    /// <summary>Fine della dissolvenza: della scena di prima non resta nulla.</summary>
    void Settle()
    {
        _old?.Dispose();
        _old = null;
        foreach (var canvas in _canvases)
        {
            canvas.Back!.Forget();
            canvas.Blend?.Dispose(); canvas.Held?.Dispose();
            (canvas.Blend, canvas.Held) = (null, null);
        }
    }

    /// <summary>Per le prove: ciò che si vede adesso su uno schermo, senza il velo che lo attenua se non lo si chiede.</summary>
    internal byte[] Picture(int index = 0, bool dim = false)
    {
        var canvas = _canvases[index];
        using var image = app.Gpu.CreateTexture(canvas.Width, canvas.Height, Format.Bgra8);
        Compose(canvas, image.Target, Qpc.Now, dim);
        return app.Gpu.Read(image);
    }

    float Mix(double now) => Smooth((now - _started) / Math.Max(.1, _fade));
    static float Smooth(double x) { float t = (float)Math.Clamp(x, 0, 1); return t * t * (3 - 2 * t); }

    // ------------------------------------------------------------ disegno

    void Render(Canvas canvas, double now)
    {
        var gpu = app.Gpu;
        float seen = Smooth((now - canvas.Born) / Appears);
        if (canvas.Panes.Count == 1 && seen >= 1)
        {
            canvas.Sheet?.Dispose();
            canvas.Sheet = null;
            Compose(canvas, canvas.Panes[0].Surface!.Back, now, true);
        }
        else
        {
            canvas.Sheet ??= gpu.CreateTexture(canvas.Width, canvas.Height, Format.Bgra8);
            Compose(canvas, canvas.Sheet.Target, now, true);
            foreach (var pane in canvas.Panes)
            {
                if (pane.Covered) continue;
                gpu.Clear(pane.Surface!.Back);
                Over(canvas, canvas.Sheet, pane.Surface.Back, seen, -pane.X, -pane.Y);
            }
        }
        foreach (var pane in canvas.Panes)
        {
            if (pane.Covered) continue;
            pane.Surface!.Present();
            if (!pane.Shown) { pane.Shown = true; _layer!.Show(pane.Window); }
        }
    }

    /// <summary>La scena di adesso e, durante una dissolvenza, ciò che resta di quella di prima.</summary>
    void Compose(Canvas canvas, void* target, double now, bool dim)
    {
        var frame = app.Frame(_now.Time);
        canvas.Front!.Render(Of(_now, frame, canvas), target, canvas.Width, canvas.Height, new RenderOptions(true, false, true));
        float left = 1 - Mix(now);
        if (left > 0 && (canvas.Held != null || _old != null))
        {
            var from = canvas.Held;
            if (from == null)
            {
                from = canvas.Blend ??= app.Gpu.CreateTexture(canvas.Width, canvas.Height, Format.Bgra8);
                canvas.Back!.Render(Of(_old!, frame, canvas), from.Target, canvas.Width, canvas.Height, new RenderOptions(true, false, true));
            }
            Over(canvas, from, target, left);
        }
        // Un velo nero uguale dappertutto: scurisce senza spostare i colori né i rapporti tra loro.
        if (dim && S.Dim > 0) Over(canvas, _black ??= app.Gpu.CreateImage([0, 0, 0, 255], 1, 1), target, Math.Min(.95f, S.Dim));
    }

    void Over(Canvas canvas, Texture from, void* target, float opacity, int x = 0, int y = 0)
    {
        var gpu = app.Gpu;
        gpu.SetTexture(5, null);
        gpu.SetTarget(target, canvas.Width, canvas.Height, x, y);
        gpu.SetConstants(new FrameConstants { Size = new(canvas.Width, canvas.Height), Bloom = opacity });
        gpu.SetTexture(5, from);
        gpu.Draw(Pass.Fade);
        gpu.SetTexture(5, null);
    }

    FrameInput Of(Scene scene, in FrameInput frame, Canvas canvas)
    {
        var quality = frame.Quality;
        if (_frugal) quality = quality with { Motes = quality.Motes * .4f, FieldScale = Math.Max(8, quality.FieldScale), Effects = false };
        return frame with
        {
            Show = scene.Show, Time = scene.Time + (1 - scene.Rest) * App.Unseen(canvas.Rate), Art = scene.Art, Photo = scene.Photo, Audio = scene.Audio, Progress = scene.Progress, Life = scene == _now ? frame.Life : 0,
            Quality = quality, Reduce = S.WhenLoaded ? _governor.Level : 0, Own = new(scene.Air, scene.Spin, scene.Rest, S.Light, S.Force, S.Zoom, Room(canvas.Room)),
        };
    }

    /// <summary>Dove stanno copertina e testo: fuori dalla zona lasciata alle icone, e spostati quanto si è scelto.</summary>
    internal Vector4 Room(Vector4 room)
    {
        float free = Math.Clamp(S.FreeSize, 0, .6f), x = room.X, y = room.Y, w = room.Z, h = room.W;
        switch (S.Free)
        {
            case WallFree.Left: (x, w) = (x + w * free, w * (1 - free)); break;
            case WallFree.Right: w *= 1 - free; break;
            case WallFree.Top: (y, h) = (y + h * free, h * (1 - free)); break;
            case WallFree.Bottom: h *= 1 - free; break;
        }
        return new(x + S.X * room.Z, y + S.Y * room.W, w, h);
    }

    // ------------------------------------------------------------ l'ultima scena, su disco

    /// <summary>Scrive la scena com'è adesso, perché il prossimo avvio cominci da qui.</summary>
    void Keep()
    {
        _keepAt = 0;
        if (_now is not { Source: { } source, Song: { } song }) return;
        var scene = new LastScene
        {
            Title = source.Title, Artist = source.Artist, Duration = song.Track.Duration, Time = Math.Max(0, _now.Time), Seed = _now.Seed, Sung = source.Sung, Score = source.Score?.Key,
            Look = source.LookAt(_now.Time).ToPatch(), CoverWidth = _now.Image?.Width ?? 0, CoverHeight = _now.Image?.Height ?? 0, CoverFile = _now.File,
        };
        try
        {
            if (_now.Image is { } image && image != _keptImage) app.Store.SaveSceneCover(_keptImage = image);
            app.Store.SaveScene(scene);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }        // al prossimo avvio si partirà dall'ambiente neutro
    }

    Scene? Restored()
    {
        if (app.Store.LoadScene() is not { } last) return null;
        var image = app.Store.LoadSceneCover(last.CoverWidth, last.CoverHeight);
        var show = Show.Rested(new Track("", last.Title, last.Artist, last.Duration), Look.Default.With(last.Look), last.Seed, last.Sung, last.Score);
        var scene = new Scene { Source = show, Show = Cut(show), Seed = last.Seed, Time = last.Time, Rest = 1, Progress = 1, Image = image, File = image == null ? null : last.CoverFile, Art = image == null ? null : Refiner.Prepare(app.Gpu, image) };
        Furnish(scene);
        Sharpen(scene);
        return scene;
    }

    /// <summary>Riprende la copertina a piena risoluzione di una scena il cui brano non c'è.</summary>
    void Sharpen(Scene scene)
    {
        if (scene.File is not { } path || !File.Exists(path)) return;
        Task.Run(() =>
        {
            var image = Artwork.Load(path).Result;
            app.Post(() => { if (image != null && On && scene == _now && scene.File == path && scene.Song == null) { Redraw(); scene.Art?.Dispose(); scene.Art = Refiner.Prepare(app.Gpu, image); } });
        });
    }

    /// <summary>Riprende la foto o il video di sottofondo di una scena il cui brano non c'è.</summary>
    void Furnish(Scene scene)
    {
        if (scene.Show is not { } show || show.Base.Picture is not { } path || !show.Uses(Params.BackImage) || !File.Exists(path)) return;
        if (VideoWall.Plays(path)) { scene.Video = new VideoWall(path, app.Wake, _ => { }); return; }
        Task.Run(() =>
        {
            var image = Artwork.Load(path, Artwork.PhotoSide).Result;
            app.Post(() => { if (image != null && On && scene == _now && scene.Photo == null) { Redraw(); scene.Photo = Refiner.Prepare(app.Gpu, image); } });
        });
    }

    public void Dispose() { if (On) TearDown(); }
}
