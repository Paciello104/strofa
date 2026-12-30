using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Remote;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;
using Strofa.Sync;
using Strofa.Output;
using static Strofa.Native.Win32;

namespace Strofa;

/// <summary>Che cosa si sa della musica: niente ancora, collegamento spento, un lettore con un brano, un file aperto qui.</summary>
enum Listening { Waiting, Off, Found, File }

/// <summary>Un avviso breve, con al massimo un'azione.</summary>
sealed record Notice(string Text, string? Name, Action? Do);

/// <summary>Coordina sorgenti, spettacolo e finestre in un solo ciclo. Se nulla si muove, il ciclo dorme.</summary>
sealed unsafe class App : IDisposable
{
    public const string WindowClassName = "Strofa";
    const int HotkeyOverlay = 1, HotkeyLock = 2;
    const nint RepaintTimer = 1;

    static App? _current;

    readonly Store _store;
    readonly Settings _settings;
    readonly AutoResetEvent _wake = new(false);
    readonly ConcurrentQueue<Action> _posted = new();     // risultati di lavori in altri thread, applicati dal ciclo principale
    readonly nint _frameTimer = CreateWaitableTimerExW(0, 0, 2, 0x1F0003);        // alta risoluzione
    readonly AudioPlayer _player;
    readonly LocalScreens _screens;                       // schermi in rete locale: spenta finché non la si accende
    CancellationTokenSource? _analysis;                   // lettura in corso dell'audio, per le onde
    readonly OnlineLyrics _online;
    readonly LyricsSearch _search;
    internal readonly OpenCatalog Catalog;
    internal readonly Covers Covers;
    /// <summary>Vero se si possono consultare gli archivi aperti.</summary>
    public bool Catalogued => _settings.OnlineCatalog ?? _settings.OnlineLyrics;
    readonly List<OutputWindow> _windows = [];
    readonly Tray _tray;
    readonly string[] _allowedApps;
    readonly FrameLog? _log;
    readonly Governor _governor = new();

    Gpu _gpu;
    TextEngine _text;
    readonly FontLibrary _fonts;                          // i font dell'utente: li vede solo Strofa
    bool _fontsChanged;                                   // in Windows è stato installato o tolto un font
    WindowsSession? _session;
    StudioWindow? _studio;
    SongSession? _song;
    Envelope? _audio;
    readonly SongArt _art;
    readonly Overlay _overlay;
    readonly Wallpaper _wall;
    readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");      // Esplora risorse è ripartita: icona e sfondo vanno rimessi
    bool _turning;
    readonly Sound _sound = new();
    SoundMeter? _meter;                                   // solo per i lettori esterni
    readonly SongKeeper _keeper;                          // modifiche in attesa di arrivare su disco
    int _written = -1;                                    // a quale stato dell'archivio corrisponde ciò che mostra il pannello
    string? _reported;                                    // ultimo errore di salvataggio già annunciato
    double _nextFrame, _noteAt, _noticeUntil, _listened;
    float _life;                                          // le onde si svegliano con la musica e si abbassano in pausa
    bool _diagnostics, _quit, _quiet;
    Notice? _notice;
    string? _left;                                        // il brano di cui parla l'avviso, se dice che è rimasto a metà
    string? _shownNote;                                   // _shownNote nulla: finestra nuova o ridimensionata, la nota va rifatta

    (IPlaybackSource? Source, int Listening) _heard;      // quale ascolto mostra il brano aperto
    readonly Dictionary<IPlaybackSource, (int Listening, Take? Take)> _takes = [];   // la composizione dell'ultimo ascolto di ogni lettore

    // Contatori della diagnostica.
    int _frames;
    double _framesSince, _worstGap, _lastFrame, _drawTime;

    internal Gpu Gpu => _gpu;
    internal TextEngine Text => _text;
    public FontLibrary Fonts => _fonts;
    public Settings Settings => _settings;
    public Store Store => _store;
    public SongKeeper Keeper => _keeper;
    public SongSession? Song => _song;
    public Show? Show => _song?.Show;
    public Wallpaper Wallpaper => _wall;
    /// <summary>Vero se il lettore è sul brano aperto, e non già sul prossimo.</summary>
    public bool Following => _song != null && Source?.Track == _song.Track;
    /// <summary>Quanto è sveglia la musica: 1 mentre suona, 0 poco dopo una pausa.</summary>
    public float Life => _life;
    /// <summary>Il brano su cui lavora il pannello: quello aperto dalla libreria, quello in ascolto, altrimenti l'esempio, se lo si è chiesto.</summary>
    SongSession? Edited => _studio?.Current ?? _song;
    public AudioPlayer Player => _player;
    public LocalScreens Screens => _screens;
    public Envelope? Audio => _audio;
    /// <summary>Vero se di questo brano c'è un suono da mostrare, letto dal file o ascoltato poco fa.</summary>
    public bool Heard => _audio != null || !_sound.Empty;
    public SongArt Art => _art;
    public Overlay Overlay => _overlay;
    public bool Diagnostics => _diagnostics;
    public SearchState Search => _search.State;
    public string? SearchProblem => _search.Problem;
    public bool SearchRetries => _search.Retrying;
    /// <summary>I passi dell'ultima ricerca del brano in ascolto.</summary>
    public SearchNote? SearchNote => _search.Note;
    public Notice? Notice => _notice;
    public double FrameRate { get; private set; }
    public double DrawMilliseconds { get; private set; }
    public int Reduce => _governor.Level;
    /// <summary>Quanti giri ha fatto il ciclo principale: le prove controllano che a riposo si fermi.</summary>
    internal int Turns { get; private set; }
    public StudioWindow? Studio => _studio;
    public IPlaybackSource? Source => _player.Track != null ? _player : _session?.Track != null ? _session : null;
    public OutputWindow? Find(OutputKind kind) => _windows.Find(w => w.Kind == kind);
    public Listening Listening => _player.Track != null ? Listening.File : !_settings.Spotify ? Listening.Off : _session?.Track != null ? Listening.Found : Listening.Waiting;
    /// <summary>Come si chiama il lettore che si sta seguendo.</summary>
    public string PlayerName => _session?.App is { Length: > 0 } app && !app.Contains("Spotify", StringComparison.OrdinalIgnoreCase) ? "Lettore" : "Spotify";

    /// <summary>Strofa è già aperta: si mostra il suo pannello invece di avviarne un'altra.</summary>
    public static void ShowOther(string name)
    {
        nint window = FindWindowW(WindowClassName, name);
        if (window == 0) { MessageBoxW(0, "È già aperta un'altra versione di Strofa.\n\nChiudila dal menu dell'icona accanto all'orologio, poi riapri questa.", "Strofa", 0x40); return; }
        GetWindowThreadProcessId(window, out uint process);
        AllowSetForegroundWindow(process);
        PostMessageW(window, WM_TRAY, 1, (nint)WM_LBUTTONDBLCLK);
    }

    public App(Store store, string[] allowedApps, FrameLog? log = null, string name = "Strofa · controllo")
    {
        _current = this;
        _log = log;
        _store = store;
        _settings = store.LoadSettings();
        if (_settings.Version < 2) { _settings.Version = 2; _settings.Visualizer.Visible = false; }      // il pannello contiene già l'anteprima
        StyleLibrary.SetCustom(store.LoadStyles());
        _keeper = new SongKeeper(store, _settings);
        Known();
        Catalog = new OpenCatalog(store.CatalogCache, () => Catalogued);
        Covers = new Covers(store.CoverCache, Catalog, () => Catalogued);
        _online = new OnlineLyrics(store.LyricsCache, () => _settings.OnlineLyrics, names: Catalog);
        _search = new LyricsSearch(_online, () => _settings.OnlineLyrics, action => Post(() => { action(); Refresh(); }), UseFound);
        _allowedApps = allowedApps;
        _gpu = new Gpu();
        _text = new TextEngine();
        _fonts = new FontLibrary(Path.Combine(store.Folder, "caratteri"), _text);
        _art = new SongArt(this);
        _overlay = new Overlay(this);
        _wall = new Wallpaper(this);
        RegisterWindowClass();
        // Anche in pausa: dopo uno spostamento le finestre devono mostrare il punto nuovo. Gli schermi in rete lo sanno senza passare dal ciclo principale.
        _player = new AudioPlayer(() => { _screens?.Nudge(); Post(Refresh); });
        _screens = new LocalScreens(_player, () => Post(() => { if (_studio != null) _studio.Dirty = true; }));
        _tray = new Tray(this, name);
        const uint ControlAlt = 0x4003;                                           // Ctrl + Alt, senza ripetizione
        // Se un altro programma le usa già lo dice la pagina delle scorciatoie: all'avvio il pannello resta tranquillo.
        Surroundings.Tell(_tray.Window);
        TakenKeys = string.Join(" e ", new[] { (HotkeyOverlay, 'O'), (HotkeyLock, 'L') }.Where(k => Shortcuts && !RegisterHotKey(_tray.Window, k.Item1, ControlAlt, k.Item2)).Select(k => "Ctrl+Alt+" + k.Item2));
        if (_settings.Spotify) StartSession();
        // Un nuovo avvio ricorda dove stavano le finestre, ma non ne riapre nessuna: si trova sempre il pannello, e il resto lo si chiede.
        foreach (var kind in Enum.GetValues<OutputKind>()) PlaceOf(kind).Visible = false;
    }

    /// <summary>Apre il pannello, e solo ciò che è stato chiesto avviando il programma. Lo sfondo del desktop invece torna da sé, se era acceso.</summary>
    /// <param name="quiet">Avviato da Windows: solo l'icona accanto all'orologio, senza pannello.</param>
    public void Start(bool file, bool visualizer, bool quiet = false)
    {
        if (quiet) _quiet = true; else SetStudio(true);
        if (_settings.Wallpaper.On) _wall.Set(true);
        if (file) Arrive();
        if (visualizer) { UpdateSong(); StartVisualizer(); }
    }

    // ------------------------------------------------------------ ciclo principale

    public void Run()
    {
        if (_studio == null && !_quiet) SetStudio(true);
        nint* handles = stackalloc nint[2] { _wake.SafeWaitHandle.DangerousGetHandle(), _frameTimer };
        Message message;
        while (!_quit)
        {
            while (PeekMessageW(&message, 0, 0, 0, 1))
            {
                if (message.Id == WM_QUIT) return;
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
            double wait = Tick();
            if (wait < 3600)
            {
                long due = -Math.Max(1, (long)(wait * 1e7));
                SetWaitableTimer(_frameTimer, &due, 0, 0, 0, false);
            }
            const uint AllInput = 0x4FF, InputAvailable = 4, Forever = 0xFFFFFFFF;
            MsgWaitForMultipleObjectsEx(wait < 3600 ? 2u : 1u, handles, Forever, AllInput, InputAvailable);
        }
    }

    /// <summary>Esegue un'azione nel ciclo principale, da qualsiasi thread.</summary>
    public void Post(Action action) { _posted.Enqueue(action); _wake.Set(); }
    public void Wake() => _wake.Set();

    /// <summary>
    /// Posizione nel testo. Prima dell'inizio quando il lettore è già passato a un altro brano e se ne aspetta la durata:
    /// lo sfondo resta quello di prima, ma le sue frasi non devono comparire sul brano nuovo.
    /// </summary>
    public double TimeAt(double now) => Source is not { } source ? 0 : _song != null && _song.Track != source.Track ? -1 : source.PositionAt(now) + Offset;

    /// <summary>
    /// Quanto dopo la consegna un fotogramma arriva sullo schermo. Misurato con «prove tempi schermo»: 12 ms a 165 Hz e 15 a 60, perché Windows lo compone
    /// a un aggiornamento e lo mostra a quello dopo.
    /// </summary>
    const double Delivery = .013;

    /// <summary>
    /// Di quanto il testo va disegnato in anticipo perché sia giusto quando lo si vede: la consegna, più metà del tempo in cui il fotogramma resta fermo. A 30 fotogrammi
    /// al secondo sono 30 ms: senza, ogni parola arriverebbe sempre tardi di altrettanto.
    /// </summary>
    internal static double Unseen(double rate) => Delivery + .5 / rate;

    internal FrameInput Frame(double time)
    {
        if (_audio != null) _sound.Follow(_audio, time - Offset);
        return new(Show, time, _art.Cover, _audio, _song?.Track.Duration is > 1 and var length ? (float)Math.Clamp(time / length, 0, 1) : 0, Quality.Of(_settings), _governor.Level, _art.Back, _sound, _life);
    }

    /// <summary>Correzione scelta dall'utente, in secondi: sposta il testo, non il suono.</summary>
    double Offset => (_settings.OffsetMs + (_song?.Profile.OffsetMs ?? 0)) / 1000.0;

    /// <summary>Tiene aggiornato il suono per le onde. Di un lettore esterno si conosce solo il livello, come nel mixer di Windows.</summary>
    void Listen(double now, bool playing)
    {
        // Finché si cerca il testo non si sa se il brano è cantato: le onde aspettano la risposta.
        float passed = now - _listened is > 0 and < .1 and var since ? (float)since : .02f;
        _listened = now;
        _sound.Presence = Search == SearchState.Searching ? 0 : Math.Min(1, _sound.Presence + passed / .8f);
        _life = Math.Clamp(_life + passed / (playing ? .25f : -.5f), 0, 1);
        if (playing && _meter != null && Source == _session && Waving) _sound.Hear(_meter.Read(now), now);
    }

    /// <summary>Vero se da qualche parte si vede la barra audio: solo allora serve sapere quanto suona forte la musica.</summary>
    bool Waving => _wall.Waves || Show is { } show && show.Lyrics.Lines.Length > 0 is var sung
        && (Waves.On(show.Base, sung) && ShowsArt || Waves.In(show.Base, true, sung) && Find(OutputKind.Overlay) != null);
    /// <summary>Vero se in pausa c'è ancora qualcosa che si posa o svanisce.</summary>
    bool Settling => _life > 0 && (Waving || Find(OutputKind.Overlay) != null && Show?.Base.Pick(P.OverRest) == 1);

    /// <summary>Disegna ciò che serve adesso e restituisce i secondi da attendere prima del prossimo fotogramma.</summary>
    internal double Tick()
    {
        Turns++;
        while (_posted.TryDequeue(out var action)) action();
        if (_fontsChanged) { _fontsChanged = false; _text.Refresh(); Refresh(); }
        if (_screensChanged) { _screensChanged = false; ScreensChanged(); }
        double now = Qpc.Now;
        UpdateSong();
        _screens.Follow(_song?.Track, _song?.Lyrics, Offset, _settings.Calm);
        _search.Check(_song);
        bool playing = Source?.Playing == true;
        double time = TimeAt(now);
        _art.Follow(_song ?? _studio?.Idle, _song != null ? _session : null);
        Settle(now, time);
        UpdateNote(now, time);

        Judge(now);
        double rate = Cadence(Quality.Of(_settings).FrameRate);
        bool due = now >= _nextFrame - 0.0005, drawn = false, moving = false, hidden = _studio is not { Hidden: false };
        int presented = 0;                                // finestre ridisegnate in questo giro, pannello compreso
        bool alive = playing || Settling;                 // appena in pausa le onde hanno mezzo secondo per posarsi, e l'overlay per svanire
        if (due) Listen(now, playing);
        double panel = double.MaxValue;                   // secondi al prossimo fotogramma del pannello
        double next = double.MaxValue;
        long started = Stopwatch.GetTimestamp();
        bool busy = false;                                // il pannello ridisegna i suoi comandi: succede mentre li si usa
        // Mentre arrivano i colori della copertina si ridisegna anche a brano fermo, fino all'ultimo fotogramma compreso.
        if (due) { _art.Pass(now); if (_studio?.Art is { } other && other != _art) other.Pass(now); }
        bool turning = Show?.Turning == true || _art.Turning || _studio is { Hidden: false, Previewing: true } && (_studio.Current?.Show.Turning == true || _studio.Art.Turning);
        if (turning || _turning) { foreach (var window in _windows) if (window.Kind != OutputKind.Overlay) window.Dirty = true; if (_studio != null) _studio.Dirty = true; }
        _turning = turning;
        try
        {
            if (!hidden) panel = _studio!.Next(now, time, playing, alive);
            // Un video di sfondo scorre solo mentre lo si vede scorrere.
            _art.Update(playing && _windows.Exists(w => !w.Hidden && w.Options.Background) || _wall.Shows ? time : double.NaN, panel <= 0 && _studio!.Art == _art ? _studio.PreviewTime : double.NaN);
            foreach (var window in _windows)
            {
                if (window.Hidden || window.Kind == OutputKind.Overlay) continue;
                if (window.Controls?.Attend(now) == true) window.Dirty = true;
                double seen = time + Unseen(rate), activity = alive ? SceneRenderer.NextActivity(Show, seen, window.Options) - seen + time : double.MaxValue;
                if (due && (window.Dirty || activity <= time)) { window.Render(window.Kind == OutputKind.Visualizer && !hidden && _studio!.TrialOf(_song) is { } trial ? Frame(seen) with { Show = trial } : Frame(seen)); drawn = true; presented++; }
                next = window.Dirty || turning ? time : Math.Min(next, activity);
            }
            if (!hidden)
            {
                moving = panel <= 0;
                // Mai oltre la frequenza scelta, neppure se un mouse da 1000 Hz chiede un ridisegno a ogni movimento.
                busy = _studio!.Dirty;
                if (due && (_studio.Dirty || moving)) { _studio.Render(Frame(_studio.PreviewTime)); drawn |= moving; presented++; }
            }
        }
        catch (NativeException error) when (IsLost(error)) { RecoverDevice(); return 0.1; }
        double wall = Rhythm.Forever, over;
        try { over = _overlay.Update(now, time, playing, alive, turning); }
        catch (NativeException error) when (IsLost(error)) { RecoverDevice(); return 0.1; }
        try { wall = _wall.Update(now, time, playing); }
        catch (NativeException error) when (IsLost(error)) { RecoverDevice(); return 0.1; }
        // Lo sfondo è l'unica parte che dipende da come è fatto il desktop: se qualcosa non va si spegne lui, e il resto continua.
        catch (Exception error) when (error is NativeException or InvalidOperationException) { _wall.GiveUp(error.Message); }

        // La fluidità si giudica sulle animazioni: un pannello fermo che cambia un numero non ne fa parte.
        if (drawn)
        {
            _drawTime += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            CountFrame(now, rate, !busy);
        }
        if (_log != null)
        {
            _log.Wall(now, _wall.Frames);
            _log.Tick(now, presented > 0, next > time && !moving, rate, presented);
            if (_log.Finished) _quit = true;
        }
        if (due) _nextFrame = Math.Max(_nextFrame + 1.0 / rate, now);

        double save = _keeper.Attend(now, _song, _studio?.Quiet) - now;
        if (_keeper.Problem != _reported)
        {
            // Nel pannello il problema resta scritto finché non si risolve; se il pannello non si vede, lo dice un avviso.
            if ((_reported = _keeper.Problem) != null && _studio is not { Hidden: false }) Notify("Modifiche non salvate: " + _reported, "Apri il pannello", () => SetStudio(true));
            if (_studio != null) _studio.Dirty = true;
        }


        if (_store.Version != _written) { _written = _store.Version; if (_studio != null) _studio.Dirty = true; }     // il pannello dice che cosa è su disco

        // Un avviso che nessuno può leggere non tiene sveglio il programma.
        bool watched = _notice != null && (!hidden || Find(OutputKind.Visualizer) is { Hidden: false }) || _diagnostics && Find(OutputKind.Visualizer) is { Hidden: false } || !hidden && _studio!.Watching;
        double wait = Rhythm.Wait(_nextFrame - Qpc.Now, next == double.MaxValue ? Rhythm.Forever : next - time, panel, hidden, _studio?.Dirty == true, playing, watched, save);
        if (Find(OutputKind.Visualizer) is { Hidden: false, Controls: { } controls } && controls.Wait(now) is var shown && shown < wait) wait = Math.Max(shown, Math.Max(0, _nextFrame - Qpc.Now));
        wait = Math.Min(wait, Math.Max(0, Math.Min(wall, over)));
        if (_song is { Waiting: true }) wait = Math.Min(wait, .1);
        return _log == null ? wait : Math.Min(wait, _log.Next(Qpc.Now));
    }

    /// <summary>La scheda video è stata tolta, ripristinata o ha cambiato driver.</summary>
    public static bool IsLost(NativeException error) => (uint)error.Code is 0x887A0005 or 0x887A0007 or 0x887A0020;

    /// <summary>
    /// La frequenza vera, vicina a quella scelta ma divisibile per quella dello schermo: con 60 fotogrammi su uno schermo da 164 Hz ogni fotogramma
    /// resterebbe visibile ora due e ora tre volte, e il movimento andrebbe a scatti anche senza perderne nessuno.
    /// </summary>
    double Cadence(int wanted)
    {
        nint window = Find(OutputKind.Visualizer) is { Hidden: false } shown ? shown.Handle : _studio is { Hidden: false } ? _studio.Handle : 0;
        if (window != _pacedFor.Window || Qpc.Now - _pacedFor.At > 1) _pacedFor = (window, Qpc.Now, Displays.Of(window).Hertz);
        return Paced(_pacedFor.Hertz, wanted);
    }
    /// <summary>Un sottomultiplo della frequenza dello schermo, mai sotto i fotogrammi chiesti: a 164 Hz chi ne vuole 60 ne ha 82, non 55.</summary>
    internal static double Paced(double hertz, int wanted) => hertz / Math.Max(1, Math.Floor(hertz / wanted + .05));
    (nint Window, double At, double Hertz) _pacedFor = (-1, 0, 60);

    /// <summary>Che cosa vale «Automatico» in questo momento: a batteria si risparmia, altrimenti dipende dalla scheda video.</summary>
    void Judge(double now)
    {
        if (now < _judge) return;
        _judge = now + 2;
        var best = Surroundings.OnBattery ? QualityProfile.Medium : _gpu.Ample ? QualityProfile.Ultra : QualityProfile.High;
        if (best == Quality.Automatic) return;
        Quality.Automatic = best;
        if (_settings.Quality == QualityProfile.Auto) Refresh();
    }
    double _judge;

    /// <param name="judged">Falso mentre si usano i comandi del pannello: chi trascina un cursore non deve veder sparire gli effetti che sta regolando.</param>
    void CountFrame(double now, double rate, bool judged)
    {
        _frames++;
        if (_lastFrame > 0 && now - _lastFrame < 0.25)
        {
            _worstGap = Math.Max(_worstGap, now - _lastFrame);
            if (judged && (_settings.AdaptiveQuality || _settings.Quality == QualityProfile.Auto) && _governor.Add(now, now - _lastFrame, 1.0 / rate)) Refresh();
        }
        _lastFrame = now;
        if (now - _framesSince < 1) return;
        FrameRate = _frames / (now - _framesSince);
        DrawMilliseconds = _drawTime / Math.Max(1, _frames);
        (_frames, _drawTime, _framesSince) = (0, 0, now);
    }

    public void Refresh()
    {
        foreach (var window in _windows) window.Dirty = true;
        if (_studio != null) _studio.Dirty = true;
        _wake.Set();
    }

    // ------------------------------------------------------------ brano e testo

    void UpdateSong()
    {
        var (source, track) = (Source, Source?.Track);
        int listening = source?.Listening ?? 0;
        if (_song?.Track == track)
        {
            if (_song == null || _heard == (source, listening)) return;
            // Lo stesso brano da capo: resta aperto com'è, cambiano solo gli effetti.
            _heard = (source, listening);
            _waited = Qpc.Now;
            _song.Hear(Informed(_song));
            Refresh();
            return;
        }
        // La durata fa parte dell'identità di un brano e di solito arriva un attimo dopo il titolo: caricarlo prima vorrebbe dire cambiargli aspetto subito dopo.
        if (Source == _session && _session is { Waiting: true }) return;
        if (_song != null && _heard.Source is { } last) _takes[last] = (_heard.Listening, _song.Active.Take);
        if (_song != null && track?.Completes(_song.Track) == true) { _studio?.SettleTaps(_song); _keeper.Complete(_song, track); }
        else if (_song != null) { Leave(_song); Interrupted(_song, track); }
        if (Asking?.Song == _song) Asking = null;
        (_song, _audio) = (null, null);
        _analysis?.Cancel();
        _search.Cancel();
        _sound.Clear();
        if (track != null)
        {
            Load(track);
            if (_left == _song!.Key) Hush();                // è tornato il brano che si stava modificando: l'avviso che offriva di riprenderlo non serve più
            _heard = (source, listening);
            // Lo stesso ascolto di prima: si è saputa la durata, il lettore era sparito un momento, o si è ascoltato altro nel frattempo.
            if (_takes.TryGetValue(source!, out var before) && before.Listening == listening && before.Take is { } take) _song!.Resume(take);
            else _song!.Hear(false);
            _waited = Qpc.Now;
        }
        Refresh();
    }

    /// <summary>Quanto si aspettano testo, copertina e notizie prima di scegliere sfondo ed effetti con ciò che si sa.</summary>
    const double Patience = 2.5, Slow = 1.2;
    double _waited;                                       // quando è cominciato l'ascolto

    /// <summary>
    /// Vero se di un brano si sa già tutto ciò che serve per scegliere come mostrarlo. Un lettore può mandare il titolo un attimo prima della copertina: che non ce
    /// ne sia una si crede solo dopo un poco.
    /// </summary>
    bool Informed(SongSession song) => Search != SearchState.Searching && _art.Shows(song) && !song.Wonders && (song.Features.Cover != null || Source != _session || Qpc.Now - _waited > Slow);

    /// <summary>
    /// Sceglie sfondo ed effetti appena testo, copertina e generi ci sono, o quando si è aspettato abbastanza. Si fa una volta per ascolto: ciò che arriva dopo non li cambia più.
    /// </summary>
    void Settle(double now, double time)
    {
        if (_song is not { Waiting: true } song) return;
        bool near = song.Lyrics.Lines is [var first, ..] && first.Start - time < 1;
        if (!near && now - _waited < Patience && !Informed(song)) return;
        song.Decide(now - _waited > .05);
        Refresh();
    }

    /// <summary>Il brano è cambiato mentre lo si modificava: si dice dove è finito il lavoro, e come riprenderlo.</summary>
    void Interrupted(SongSession song, Track? next)
    {
        if (next == null || song.Touched == 0 || Qpc.Now - song.Touched > 120 || _studio is not { Hidden: false, Opened: null, Editing: true }) return;
        Notify($"Ora suona «{next.Title}». Le modifiche a «{song.Show.Title}» " + (_settings.AutoSave ? "sono salvate come bozza" : "sono da parte, non ancora salvate"), "Continua a modificarlo", () => _studio?.OpenSong(song.Key, song.Profile, song));
        _left = song.Key;
    }

    /// <summary>Come cambia l'aspetto dei brani non fissati. Vale subito, anche per il brano che sta suonando.</summary>
    public void SetLooks(LookChoice looks)
    {
        _settings.Looks = looks;
        SaveSettings();
        _song?.Hear();
        if (Edited != _song) Edited?.Hear();
        Refresh();
    }

    /// <summary>
    /// Che cosa si sa di chi suona: serve una volta per artista, poi se ne ricordano generi e identità. Una domanda all'archivio aperto, fuori dal disegno;
    /// se la ricerca è spenta o l'archivio non risponde si decide con copertina, testo e ritmo.
    /// </summary>
    void Learn(SongSession song)
    {
        if (Catalog.Known(song.Track) is { } known) song.SetFacts(known, true);
        else if (!Catalogued || song.Track.Artist.Length == 0) song.SetFacts(null, true);
        if (!song.Wonders) return;
        var stop = (_learning = new()).Token;
        Task.Run(() => Catalog.Later(song.Track, stop), stop).ContinueWith(asked =>
        {
            // Se l'archivio non ha risposto si riproverà al prossimo ascolto.
            if (asked.IsCompletedSuccessfully && asked.Result.Answered) Post(() => { song.SetFacts(asked.Result.Note ?? new(), true); if (_song == song) Reconsider(); });
        });
    }
    CancellationTokenSource? _learning;

    /// <summary>È arrivato qualcosa che la composizione non sapeva: se nessuna parola è ancora comparsa, ne tiene conto.</summary>
    internal void Reconsider() { if (_song?.Revise(TimeAt(Qpc.Now)) == true) Refresh(); }

    void Load(Track track)
    {
        _studio?.CloseSong(_store.KeyOf(track));             // aperto dalla libreria e ora in ascolto: resta un solo punto in cui si modifica
        _song = OpenSong(track);
        _learning?.Cancel();
        Learn(_song);
        ArrangeOverlay();
        if (track.Path is { } audio) Analyze(track, audio);
        SearchLyrics(false);
    }

    /// <summary>Legge tutto l'audio per le onde. Ha la precedenza più bassa, perché intanto si può giocare, e si ferma appena si ascolta altro.</summary>
    void Analyze(Track track, string audio)
    {
        var stop = (_analysis = new()).Token;
        new Thread(() =>
        {
            try
            {
                if (stop.WaitHandle.WaitOne(250)) return;      // chi passa in fretta da un file all'altro non ne fa leggere nessuno
                var envelope = Envelope.Analyze(audio, stop);
                Post(() => { if (_song?.Track == track) { _audio = envelope; _song.SetLoudness(envelope.Loudness); Reconsider(); Refresh(); } });
            }
            catch (OperationCanceledException) { }
            catch (NativeException) { }               // file ascoltabile ma non analizzabile: si resta senza reazione alla musica
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Lettura dell'audio" }.Start();
    }

    /// <summary>Un brano con il suo profilo e il suo testo, comprese le modifiche che aspettano ancora di essere salvate.</summary>
    public SongSession OpenSong(Track track)
    {
        var song = _keeper.Open(track, Elsewhere(track));
        if (song.Welcome() is { } written) Notify($"Per questo brano c'è un preset scritto apposta: «{written.Name}». Le tue versioni ci sono ancora", "Usa la mia", () => { if (song.Active.Score != null) { song.UseWritten(false); Refresh(); } });
        if (_keeper.Unreadable is { } problem) Notify("Testo non leggibile: " + problem);
        return song;
    }

    /// <summary>Dove può essere il testo di un brano che non ne ha uno scelto a mano: accanto all'audio, nella cartella dei testi, tra quelli già scaricati.</summary>
    IEnumerable<string?> Elsewhere(Track track)
    {
        yield return track.LyricsHint;
        yield return Store.FindLyrics(_settings.LyricsFolder, track);
        yield return _online.Cached(track.Key) ?? _online.Cached(_store.KeyOf(track));
    }

    /// <summary>Un brano esce di scena: le sue modifiche vanno su disco, oppure restano da parte finché non le si salva.</summary>
    public void Leave(SongSession song) { _studio?.SettleTaps(song); _keeper.Leave(song); }

    /// <summary>Da dove viene il testo, detto per intero.</summary>
    public string Origin(SongSession song) => song.LyricsFile is not { } file ? song.Lyrics.Lines.Length > 0 ? "scritto da Strofa per l'esempio" : "nessun testo"
        : _store.IsEdited(file) || _store.IsConserved(file) ? "tempi tuoi, in un file di Strofa"
        : IsOnline(song) ? "LRCLIB"
        : (song.Profile.LyricsPath == file ? "scelto da te: " : file == song.Track.LyricsHint ? "accanto all'audio: " : "cartella dei testi: ") + Path.GetFileName(file);

    /// <summary>Le scorciatoie valide ovunque che un altro programma usa già; vuoto se funzionano tutte.</summary>
    public string TakenKeys { get; }
    /// <summary>Solo per le prove: spento, i tasti rapidi restano alla Strofa che si sta usando davvero.</summary>
    internal static bool Shortcuts { get; set; } = true;

    /// <summary>Che cosa è al sicuro delle modifiche a un brano, in poche parole.</summary>
    public string Kept(SongSession song) => _keeper.StateOf(song) switch
    {
        DraftState.Unsaved => "Modifiche non salvate", DraftState.Saving => "Salvo la bozza…", DraftState.Draft => "Bozza salvata da sola",
        DraftState.Fixed => "Aspetto fissato", DraftState.DraftAfter => "Bozza salvata da sola, diversa dall'aspetto fissato", _ => "Nessuna modifica",
    };

    /// <summary>Vero se il testo arriva da LRCLIB e non da un file dell'utente.</summary>
    public bool IsOnline(SongSession song) => song.LyricsFile?.StartsWith(_store.LyricsCache, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Cerca il testo su LRCLIB, se il brano non ne ha uno e l'utente non ha spento la ricerca in rete.</summary>
    /// <param name="again">Vero se richiesta a mano: cerca anche se un testo c'è già o se prima non si era trovato nulla.</param>
    public void SearchLyrics(bool again)
    {
        if (_song == null) _search.Cancel();
        else if (!_search.Start(_song, again) && again) Notify("La ricerca dei testi in rete è spenta: si riaccende in Impostazioni");
        Refresh();
    }

    void UseFound(SongSession song, string path, Arrival why)
    {
        if (_keeper.Read(path) is not { } lyrics || lyrics.Lines.Length == 0 && !lyrics.Unsynced) return;
        // Un testo migliore entra subito solo se nessuna frase è ancora comparsa: a metà brano cambierebbe la scena sotto gli occhi. Altrimenti c'è dal prossimo ascolto.
        if (why == Arrival.Better && (song.Lyrics.Lines is [var first, ..] && TimeAt(Qpc.Now) > first.Start - 1 || Lrc.Write(song.Lyrics) == Lrc.Write(lyrics))) return;
        if (why != Arrival.Asked) { song.UseLyrics(lyrics, edited: false); song.LyricsFile = path; if (song == _song) Reconsider(); }
        else if (song.LyricsFile == path && Lrc.Write(song.Lyrics) == Lrc.Write(lyrics)) Notify("Su LRCLIB c'è lo stesso testo che stai usando");
        // Chiesto a mano, è una scelta come quella di un file: si ricorda, e si può annullare.
        else Replacing(song, "Conserva e usa quello nuovo", () => { song.AssignLyrics(path, lyrics); Notify("Testo trovato su LRCLIB"); Refresh(); });
    }

    /// <returns>Falso se il file non si apre: allora resta tutto com'era.</returns>
    public bool OpenAudio(string path)
    {
        try { _player.Open(path); }
        catch (Exception error) when (error is NativeException or IOException or UnauthorizedAccessException) { Notify("Audio non aperto, resta tutto com'era. " + Store.Explain(error)); return false; }
        Arrive();
        _wake.Set();
        return true;
    }

    public void AssignLyrics(string path)
    {
        if (Real is not { } song) { Notify("Avvia prima un brano su Spotify o apri un file audio, poi scegli il suo testo"); return; }
        if (_keeper.Read(path) is not { } lyrics) { Notify("Testo non leggibile: " + (_keeper.Unreadable ?? "il file non c'è più")); return; }
        if (lyrics.Lines.Length == 0 && !lyrics.Unsynced) { Notify("Nel file non c'è un testo riconoscibile"); return; }
        Replacing(song, "Conserva e sostituisci", () =>
        {
            song.AssignLyrics(path, lyrics);
            if (!path.StartsWith(_store.LyricsCache, StringComparison.OrdinalIgnoreCase)) _settings.LyricsFolder = Path.GetDirectoryName(path);
            if (lyrics.Unsynced) Notify("Il file contiene il testo ma nessun tempo: puoi crearli in Editor avanzato, Testo e tempi");
            Refresh();
        });
    }

    /// <summary>Una domanda che aspetta nel pannello, senza finestre sopra un gioco. Riguarda un brano solo: se esce di scena decade.</summary>
    public sealed record Question(SongSession Song, string Text, string Yes, Action Then);
    public Question? Asking { get; private set; }

    public void Reply(bool yes)
    {
        var question = Asking;
        Asking = null;
        if (yes && question != null && question.Song == Edited) question.Then();
        Refresh();
    }

    /// <summary>
    /// Prima che un altro testo prenda il posto di tempi corretti a mano si chiede: conservarli in un file a parte o lasciare tutto com'è.
    /// Con il pannello chiuso non c'è dove chiederlo, quindi si conservano sempre.
    /// </summary>
    void Replacing(SongSession song, string yes, Action then)
    {
        if (!song.HandMade || !song.LyricsEdited && _store.IsConserved(song.LyricsFile)) { then(); return; }
        if (_studio is { Hidden: false }) { Asking = new(song, "Questo brano ha tempi corretti da te.", yes, Go); Refresh(); }
        else Go();

        void Go()
        {
            try { _store.Conserve(song.Key, song.Lyrics); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Notify("Testo non sostituito, i tuoi tempi non si possono conservare: " + Store.Explain(error)); return; }
            Notify("I tuoi tempi di prima sono al sicuro: li ritrovi in Personalizza, Testo");
            then();
        }
    }

    /// <summary>Il brano su cui lavora il pannello, se non è l'esempio.</summary>
    SongSession? Real => Edited is { } song && song != _studio?.Idle ? song : null;

    public void SetCover(string? path)
    {
        if (Real is not { } song) return;
        song.Change(() => { song.Profile.CoverPath = path; foreach (var variant in song.Profile.Variants) variant.KeptColors = null; });
        Refresh();
    }

    /// <summary>Accende o spegne gli archivi aperti. Vale subito, anche per il brano che sta suonando.</summary>
    public void SetCatalog(bool on) { _settings.OnlineCatalog = on; SaveSettings(); if (on) _art.Again(); Refresh(); }

    /// <summary>Foto di sottofondo, per questo brano o per tutti. Nulla: torna la copertina di ogni brano.</summary>
    public void SetPhoto(string? path, bool all)
    {
        if (Edited is not { } song) return;
        song.UsePhoto(all, path);
        if (all && song != _song) _song?.Renew();
        Refresh();
    }

    /// <summary>I colori seguono la copertina, in questo brano o in tutti. È una modifica come le altre: si annulla e si ritocca.</summary>
    public void FollowCover(bool all)
    {
        if (Edited is not { } song) return;
        song.FollowCover(all);
        if (all && song != _song) _song?.Renew();
        Refresh();
    }

    public void SetLayout(SceneKind? kind, SongSession? song)
    {
        if (song == null) return;
        song.Change(() => { if (kind is { } k) song.Active.Look.Set(P.Layout, (int)k + 1); else song.Active.Look.Clear(P.Layout); });
        Refresh();
    }

    public void ShiftLyrics(int milliseconds, SongSession? song)
    {
        if (song == null) return;
        song.Change(() => song.Profile.OffsetMs = milliseconds == 0 ? 0 : song.Profile.OffsetMs + milliseconds);
        Notify($"Correzione del brano: {song.Profile.OffsetMs:+0;-0;0} ms");
        Refresh();
    }

    public void SaveSong() { if (_song != null) _keeper.Save(_song); }

    /// <summary>Riprova a scrivere ciò che non è arrivato su disco.</summary>
    public void Retry()
    {
        bool songs = _keeper.Retry(_song, _studio?.Quiet);
        if (SettingsProblem != null) SaveSettings();
        if ((songs ? SettingsProblem : _keeper.Problem) is { } problem) Notify("Ancora non riesco a salvare: " + problem); else Notify("Modifiche salvate");
        Refresh();
    }

    /// <summary>Perché le impostazioni non sono arrivate su disco. Il pannello lo mostra finché non ci arrivano.</summary>
    public string? SettingsProblem { get; private set; }

    public void SaveSettings()
    {
        string? before = SettingsProblem;
        try { _store.Save(_settings); SettingsProblem = null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { SettingsProblem = Store.Explain(error); }
        if (SettingsProblem == before) return;
        if (SettingsProblem != null && _studio is not { Hidden: false }) Notify("Impostazioni non salvate: " + SettingsProblem, "Apri il pannello", () => SetStudio(true));
        if (_studio != null) _studio.Dirty = true;
    }

    /// <summary>Il pulsante "Salva aspetto per questo brano".</summary>
    public void KeepSong(SongSession song)
    {
        WindowPlace? place = null;
        if (song == _song && Find(OutputKind.Overlay) is { } overlay) Remember(place = new(), overlay.Place);
        Notify(_keeper.Keep(song, place) ? $"Aspetto salvato: «{song.Show.Title}» tornerà sempre così" : "Aspetto non salvato: " + _keeper.Problem);
        _reported = _keeper.Problem;
        Refresh();
    }

    /// <summary>Copia l'aspetto di un brano su un altro che non è in ascolto, comprese le modifiche che là aspettano di essere salvate.</summary>
    public void CopyLook(SongSession song, string key, SongProfile profile)
    {
        if (_song is { } heard && heard.Key == key) heard.TakeFrom(song.Profile);
        else if (Array.Find(_keeper.Drafts, d => d.Key == key) is { } draft) draft.TakeFrom(song.Profile);
        else song.CopyTo(key, profile);
        Notify($"Aspetto copiato su {profile.Title}");
        Refresh();
    }

    /// <summary>Elimina la configurazione di un brano. Se è quello in ascolto, riparte dalla generazione.</summary>
    public void DeleteSong(string key) => Replace(key, () => _store.DeleteSong(key));
    public void RestoreSong(string key) => Replace(key, () => _store.RestoreSong(key));

    void Replace(string key, Action change)
    {
        if (!_keeper.Release(key, _song, _studio?.Opened)) { Notify("Le ultime modifiche non si possono salvare, quindi resta tutto com'è: " + _keeper.Problem); return; }
        _studio?.CloseSong(key, keep: false);
        if (_song?.Key == key) _song = null;                 // il prossimo giro lo rilegge da disco
        try { change(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Notify("Non riuscito: " + Store.Explain(error)); }
        Refresh();
    }

    /// <summary>Importa una configurazione esportata. Se il brano ne ha già una, le versioni si aggiungono a quelle che ci sono.</summary>
    void ImportSong(SongProfile imported)
    {
        var key = imported.Key!;
        // Un aspetto scelto e portato qui da un file deve restare, non cambiare al primo ascolto.
        foreach (var variant in imported.Variants) SongSession.Anchor(variant, new(.5f, null, ""), _settings);
        if (Edited is { } song && song.Key == key) song.Merge(imported);
        else if (_song is { } heard && heard.Key == key) heard.Merge(imported);
        else if (Array.Find(_keeper.Drafts, d => d.Key == key) is { } draft) draft.Merge(imported);
        else
        {
            var present = _store.Songs().Find(s => s.Key == key).Profile;
            if (present != null) SongSession.Join(present, imported);
            _store.Save(key, present ?? imported);
            if (present == null && imported.Saved != null) _store.Keep(key);
        }
        Notify("Aspetto importato: " + imported.Title);
        Refresh();
    }

    // ------------------------------------------------------------ comandi

    public void TogglePlay() { if (_player.Track != null) _player.SetPlaying(!_player.Playing); }
    public void Skip(double seconds) => _player.Seek(_player.PositionAt(Qpc.Now) + seconds);

    /// <summary>Apre una finestra di scelta di un file. Nel frattempo il disegno continua, guidato da un timer.</summary>
    /// <param name="saveAs">Nome proposto per un file da scrivere; la sua estensione è quella che avrà il file.</param>
    /// <param name="about">Il brano a cui serve il file. Mentre la finestra è aperta la musica va avanti: se cambia brano, il file non va a quello nuovo.</param>
    public void Dialog(string title, string filter, Action<string> chosen, string? saveAs = null, SongSession? about = null) => Ask(title, filter, false, paths => Use(paths[0], chosen, about), saveAs);

    void Ask(string title, string filter, bool many, Action<string[]> chosen, string? saveAs = null) => Post(() =>
    {
        // Al prossimo giro, non subito: chi la chiede è un pulsante, e mentre il pannello lo sta disegnando nulla potrebbe muoversi.
        nint owner = GetForegroundWindow() is var front && Find(OutputKind.Visualizer) is { } shown && shown.Handle == front ? front : _studio is { Hidden: false } ? _studio.Handle : _tray.Window;
        // Il titolo di un brano può contenere segni che Windows non accetta: con quelli la finestra non si aprirebbe nemmeno.
        if (saveAs != null) saveAs = string.Join('-', saveAs.Split(Path.GetInvalidFileNameChars()));
        SetTimer(owner, RepaintTimer, 15, 0);
        string[] paths;
        try { paths = ChooseFiles(owner, title, filter, saveAs, many); }
        finally { KillTimer(owner, RepaintTimer); }
        if (paths.Length > 0) chosen(paths);
    });

    // ------------------------------------------------------------ font dell'utente

    /// <summary>Fa scegliere uno o più font e li aggiunge alla libreria privata.</summary>
    public void ImportFonts() => Ask("Importa font", FontLibrary.Filter, true, ImportFonts);

    /// <summary>Leggere e copiare i file può durare, e intanto la canzone va avanti: lo fa un altro thread.</summary>
    public void ImportFonts(IReadOnlyList<string> files) => Task.Run(() => { var ready = _fonts.Prepare(files); Post(() => Imported(_fonts.Accept(ready))); });

    void Imported(FontImport result)
    {
        var said = new List<string>();
        if (result.Added.Length > 0) said.Add((result.Added.Length == 1 ? "Font importato: " : $"{result.Added.Length} font importati: ") + List(result.Added));
        if (result.Known.Length > 0) said.Add("già nella libreria: " + List(result.Known));
        if (result.Failed.Length > 0) said.Add(result.Failed.Length == 1 ? $"«{result.Failed[0].File}» non si può usare: {result.Failed[0].Why}" : $"{result.Failed.Length} file non si possono usare: {List([.. result.Failed.Select(f => f.File)])}");
        if (said.Count > 0) Notify(char.ToUpper(said[0][0]) + string.Join("; ", said)[1..]);
        if (result.Added.Concat(result.Known).ToArray() is { Length: > 0 } shown) _studio?.ShowFonts(shown);
        Refresh();

        static string List(string[] names) => string.Join(", ", names.Take(3)) + (names.Length > 3 ? $" e altri {names.Length - 3}" : "");
    }

    /// <summary>Toglie una famiglia dalla libreria privata, con quelle che stanno negli stessi file.</summary>
    public void RemoveFont(string family)
    {
        string[] gone;
        try { gone = _fonts.Remove(family); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NativeException) { Notify("Font non tolto: " + Store.Explain(error)); return; }
        _settings.FavouriteFonts.RemoveAll(gone.Contains); _settings.RecentFonts.RemoveAll(gone.Contains);
        SaveSettings();
        Notify((gone.Length == 1 ? "Font tolto: " : "Font tolti: ") + string.Join(", ", gone));
        Refresh();
    }

    /// <summary>Usa un file scelto dall'utente. Può essere qualsiasi cosa, o essere occupato: ciò che va storto diventa un avviso, mai una chiusura.</summary>
    internal void Use(string path, Action<string> chosen, SongSession? about = null)
    {
        if (about != null && about.Key != Edited?.Key) { Notify($"Intanto è cambiato brano: il file scelto per «{about.Show.Title}» non è stato usato"); return; }
        try { chosen(path); }
        catch (Exception error) { Notify("Non riuscito: " + (error is UnauthorizedAccessException ? "Windows non permette di usare quel file o quella cartella" : Store.Explain(error))); }
    }

    /// <summary>Salva le impostazioni e le applica a ciò che è sullo schermo.</summary>
    public void SettingsChanged()
    {
        SaveSettings();
        _governor.Reset();
        _song?.Renew();
        if (Edited != _song) Edited?.Renew();
        PreferencesChanged();
    }

    void PreferencesChanged()
    {
        _studio?.Preferred();
        foreach (var window in _windows) window.Controls?.Preferred();
        _wall.Changed();
        Refresh();
    }

    public void SetSpotify(bool enabled)
    {
        _settings.Spotify = enabled;
        SaveSettings();
        if (enabled) StartSession();
        else { _session?.Dispose(); _meter?.Dispose(); (_session, _meter) = (null, null); Refresh(); }
    }

    void StartSession()
    {
        _session = new WindowsSession(_allowedApps, () => Post(Refresh));
        _meter = new SoundMeter(_allowedApps);
        _session.Start();
    }

    public void ToggleDiagnostics() { _diagnostics = !_diagnostics; _noteAt = 0; _worstGap = 0; Refresh(); }

    public void Quit()
    {
        _studio?.SettleTaps(_song);
        if (_keeper.Close([_song, _studio?.Opened], AskToSave, AskToRetry)) _quit = true;
        Refresh();
    }

    Answer AskToSave(int songs)
    {
        const uint YesNoCancel = 3, QuestionMark = 0x20;
        return MessageBoxW(_studio is { Hidden: false } ? _studio.Handle : 0, $"Ci sono modifiche non salvate in {(songs == 1 ? "un brano" : songs + " brani")}. Vuoi salvarle prima di uscire?", "Strofa", YesNoCancel | QuestionMark) switch { 6 => Answer.Save, 7 => Answer.Discard, _ => Answer.Cancel };
    }

    Answer AskToRetry(string problem)
    {
        const uint CancelTryContinue = 6, Warning = 0x30;
        return MessageBoxW(_studio is { Hidden: false } ? _studio.Handle : 0, $"Non riesco a salvare le ultime modifiche.\n{problem}\n\nRiprova: tenta di nuovo.\nContinua: esce e le scarta.\nAnnulla: Strofa resta aperta e le conserva.", "Strofa", CancelTryContinue | Warning) switch { 10 => Answer.Save, 11 => Answer.Discard, _ => Answer.Cancel };
    }

    /// <summary>Breve avviso nel pannello, o nel visualizzatore se il pannello non si vede: niente finestre di dialogo sopra un gioco.</summary>
    /// <param name="name">Un'azione possibile, con ciò che fa.</param>
    public void Notify(string text, string? name = null, Action? act = null)
    {
        _notice = text.Length == 0 ? null : new(text, name, act);
        _left = null;
        _noticeUntil = Qpc.Now + (act != null ? 10 : 5);
        _noteAt = 0;
        if (_studio != null) _studio.Dirty = true;
        _wake.Set();
    }
    public void Hush() => Notify("");

    void UpdateNote(double now, double time)
    {
        if (now < _noteAt) return;
        _noteAt = now + 0.5;
        if (_notice != null && now > _noticeUntil) { _notice = null; Refresh(); }
        if (Find(OutputKind.Visualizer) is not { } window) return;
        // Sullo schermo dedicato resta solo la musica: gli avvisi ci vanno quando il pannello non si vede, o quando è lì che si sta lavorando.
        var note = _studio is not { Hidden: false } || GetForegroundWindow() == window.Handle ? _notice?.Text ?? "" : "";
        if (_diagnostics) note = Describe(now, time) + (note.Length > 0 ? "\n\n" + note : "");
        if (note == _shownNote) return;
        _shownNote = note;
        window.Renderer.SetNote(note, window.Height);
        window.Dirty = true;
    }

    public string Describe(double now, double time)
    {
        var origin = Source switch
        {
            AudioPlayer => "lettore interno, posizione dal clock audio",
            WindowsSession s => $"Windows, {s.Updates} aggiornamenti, ultimo {now - s.LastUpdate:0.0} s fa, scarto {s.LastError * 1000:+0;-0;0} ms, spostamenti {s.Seeks}\n{(_meter?.Connected == true ? $"livello del suono dal mixer {_meter.Level * 100:0}%" : "livello del suono non ancora letto")}",
            _ => "nessuna sorgente",
        };
        int line = Show?.Lyrics.IndexAt(time) ?? -1;
        var words = line < 0 ? "-" : Show!.Lyrics.Lines[line].WordTiming switch { Timing.Exact => "tempi delle parole indicati", Timing.Mixed => "tempi delle parole in parte indicati, in parte stimati", _ => "tempi delle parole stimati" };
        var text = $"{Show?.Title ?? "nessun brano"} · {TimeSpan.FromSeconds(Math.Max(0, time)):mm\\:ss\\.ff}\n{origin}\n{words}, correzione {_settings.OffsetMs + (_song?.Profile.OffsetMs ?? 0):+0;-0;0} ms\n"
            + $"{FrameRate:0.0} fps, intervallo peggiore {_worstGap * 1000:0.0} ms, preparazione del fotogramma {DrawMilliseconds:0.00} ms\nRAM privata {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB, qualità {(_governor.Level == 0 ? "piena" : _governor.Level == 1 ? "ridotta di un livello" : $"ridotta di {_governor.Level} livelli")}";
        _worstGap = 0;
        return (_player.Problem ?? _session?.Problem ?? SearchProblem) is { } problem ? text + "\n" + problem : text;
    }

    // ------------------------------------------------------------ finestre

    /// <summary>Vero se almeno una finestra mostra lo sfondo: con il solo overlay foto e video non servono.</summary>
    public bool ShowsGrounds => _wall.On || _studio is { Hidden: false, Section: not Section.Start } || _windows.Exists(w => w.Options.Background);

    /// <summary>Vero se la copertina si vede da qualche parte. Con il solo testo di un overlay non occupa la scheda video.</summary>
    public bool ShowsArt => _wall.On || _studio is { Hidden: false } || _windows.Exists(w => w.Kind != OutputKind.Overlay) || Find(OutputKind.Overlay) is { } overlay && Show is { } show && SceneRenderer.PropOf(show.Base, overlay.Options) > 0;

    WindowPlace PlaceOf(OutputKind kind) => kind switch { OutputKind.Overlay => _settings.Overlay, OutputKind.Obs => _settings.Obs, _ => _settings.Visualizer };

    /// <summary>Accende gli schermi in rete locale sull'interfaccia con quell'indirizzo. Solo se è di questo PC ed è privato.</summary>
    public void StartScreens(string address)
    {
        if (Network.All().Find(n => n.Address.ToString() == address) is { } network) _screens.Start(network);
        else Notify($"{address} non è un indirizzo privato di questo PC: gli schermi in rete locale restano spenti");
    }

    /// <summary>Apre il pannello o lo riporta in primo piano com'era. Falso: lo chiude, e con lui il brano aperto dalla libreria.</summary>
    /// <param name="hidden">Per le prove: il pannello esiste ma la sua finestra non compare.</param>
    public void SetStudio(bool visible, bool hidden = false)
    {
        _settings.Studio.Visible = true;                  // le versioni precedenti lo leggono all'avvio
        if (visible && _studio == null)
        {
            _studio = new StudioWindow(this, _gpu, _text, PanelPlace());
            if (!hidden) _studio.Show(Frame(0), _settings.Studio.Maximized);
        }
        else if (visible) _studio!.Raise();
        else if (_studio != null)
        {
            RememberStudio();
            _studio.Dispose();
            _studio = null;
        }
        SaveSettings();
        _wake.Set();
    }

    /// <summary>Apre il pannello sulla pagina delle impostazioni usata per ultima, o su quella chiesta.</summary>
    public void OpenSettings(Page? page = null)
    {
        SetStudio(true);
        if (page is { } wanted) _studio!.Go(wanted); else _studio!.Go(Section.Settings);
    }

    /// <summary>È cambiato qualcosa che riguarda solo lo sfondo del desktop.</summary>
    public void WallChanged() { SaveSettings(); _wall.Changed(); Refresh(); }

    public bool Autostarts => Autostart.On;
    /// <summary>Accende o spegne l'avvio con Windows. Una copia che usa un'altra cartella dei dati riparte con quella.</summary>
    public void SetAutostart(bool on)
    {
        try { Autostart.Set(on, _store.Folder == Store.DefaultFolder ? null : _store.Folder); }
        catch (Exception error) when (error is NativeException or IOException or UnauthorizedAccessException) { Notify("Non riesco a cambiare l'avvio con Windows: " + error.Message); }
        Refresh();
    }

    /// <summary>L'avvio con Windows, se è acceso, da adesso fa partire questa versione.</summary>
    public static void RenewAutostart()
    {
        try { Autostart.Renew(); }
        catch (Exception error) when (error is NativeException or IOException or UnauthorizedAccessException) { }        // resta quello di prima
    }

    void RememberStudio() { var (place, maximized) = _studio!.Place; Remember(_settings.Studio, place); _settings.Studio.Maximized = maximized; }

    public void SetVisible(OutputKind kind, bool visible)
    {
        var place = PlaceOf(kind);
        // Riaccendere l'overlay a mano vale più della scelta "solo in OBS", che lo tiene spento.
        if (visible && kind == OutputKind.Overlay && _settings.OverlayCapture == OverlayCapture.RecordingOnly) _settings.OverlayCapture = OverlayCapture.Everywhere;
        if (visible && Find(kind) == null)
        {
            var window = new OutputWindow(_gpu, _text, _settings, kind, kind switch { OutputKind.Obs => ObsPlace(place), OutputKind.Overlay => OverlayPlace(), _ => VisualizerPlace(VisualizerScreen) });
            _shownNote = null;
            if (kind == OutputKind.Visualizer)
            {
                // Si prepara tutto prima di mostrarla: il primo fotogramma che si vede è già la scena, al suo posto.
                var screen = VisualizerScreen;
                bool full = OpensFull;
                window.Controls = new Controls(this, _gpu, _text, window);
                window.Arrange(VisualizerPlace(screen), _settings.Visualizer.Maximized);
                if (full) window.Fill(screen);
                (_home, _away, _noteAt) = (screen.Id, null, 0);
                _windows.Add(window);
                window.Resize();
                window.Controls.Resize();
                double now = Qpc.Now, time = TimeAt(now);
                UpdateNote(now, time);
                window.Controls.Attend(now);
                window.Render(Frame(time));
                window.Show();
                SetForegroundWindow(window.Handle);
            }
            else { _windows.Add(window); if (kind != OutputKind.Overlay) window.Show(); }      // l'overlay si mostra da sé, quando ha qualcosa da mostrare
        }
        else if (!visible && Find(kind) is { } window)
        {
            RememberPlace(window);
            _windows.Remove(window);
            window.Dispose();
        }
        SaveSettings();
        Refresh();
    }

    // ------------------------------------------------------------ visualizzatore e schermi

    string? _home;                                        // lo schermo su cui l'utente tiene il visualizzatore
    (string Id, string Name, bool Full, Rect Place, bool Maximized)? _away;   // com'era, se quello schermo è stato scollegato
    bool _screensChanged;

    Display PanelScreen => _studio is { Hidden: false } ? Displays.Of(_studio.Handle) : Displays.Of(PanelPlace());

    /// <summary>Lo schermo del visualizzatore: quello su cui è aperto, altrimenti quello scelto, altrimenti quello del pannello.</summary>
    public Display VisualizerScreen => Find(OutputKind.Visualizer) is { } window ? Displays.Of(window.Where) : Displays.Find(_settings.Screen) ?? PanelScreen;

    /// <summary>Se si aprirà a schermo intero. Finché non lo si è deciso: sì su uno schermo diverso da quello del pannello, no se lo coprirebbe.</summary>
    public bool OpensFull => _settings.Visualizer.Full ?? VisualizerScreen.Id != PanelScreen.Id;

    /// <summary>Dove sta la finestra su uno schermo: dov'era, se era lì; altrimenti al centro, grande uguale se ci sta.</summary>
    Rect VisualizerPlace(Display screen)
    {
        var saved = _settings.Visualizer;
        var place = new Rect { Left = saved.X, Top = saved.Y, Right = saved.X + saved.Width, Bottom = saved.Y + saved.Height };
        if (saved.Width > 0 && Displays.Of(place).Id == screen.Id) return Displays.Visible(place, screen);
        var fresh = Within(screen.Work, 62, 62, 50);
        if (saved.Width <= 0 || saved.Width > screen.Work.Width || saved.Height > screen.Work.Height) return fresh;
        int left = screen.Work.Left + (screen.Work.Width - saved.Width) / 2, top = screen.Work.Top + (screen.Work.Height - saved.Height) / 2;
        return new() { Left = left, Top = top, Right = left + saved.Width, Bottom = top + saved.Height };
    }

    /// <summary>Il comando principale: apre il visualizzatore, oppure lo riporta davanti. Non tocca mai la riproduzione.</summary>
    /// <param name="on">Lo schermo scelto adesso. Nullo: quello di sempre.</param>
    public void StartVisualizer(Display? on = null)
    {
        // L'elenco da cui lo si sceglie può essere rimasto aperto mentre lo schermo veniva scollegato.
        if (on != null && (on = Connected(on)) == null) return;
        if (on != null) _settings.Screen = on.Id;
        if (Find(OutputKind.Visualizer) is not { } window) { SetVisible(OutputKind.Visualizer, true); return; }
        if (on != null && Displays.Of(window.Where).Id != on.Id)
        {
            RememberPlace(window);
            (_home, _away) = (on.Id, null);
            _settings.Screen = on.Id;
            if (window.Fullscreen) { window.Fill(on); window.Settle(VisualizerPlace(on), false); } else window.Settle(VisualizerPlace(on), window.Maximized);
        }
        window.Raise();
        SaveSettings();
        Refresh();
    }

    /// <summary>Sceglie lo schermo senza aprire nulla.</summary>
    public void PreferScreen(Display screen) { if (Connected(screen) == null) return; _settings.Screen = screen.Id; SaveSettings(); Refresh(); }

    Display? Connected(Display screen)
    {
        var there = Displays.Find(screen.Id);
        if (there == null) { Notify($"{screen.Name} non è più collegato"); Refresh(); }
        return there;
    }

    public void ToggleFullscreen()
    {
        if (Find(OutputKind.Visualizer) is not { } window) return;
        if (window.Fullscreen) window.Shrink(); else window.Fill(Displays.Of(window.Where));
        _settings.Visualizer.Full = window.Fullscreen;
        SaveSettings();
        Refresh();
    }

    /// <summary>L'utente ha spostato il visualizzatore trascinandolo: da qui in poi si apre lì.</summary>
    void VisualizerMoved(OutputWindow window)
    {
        (_home, _away) = (Displays.Of(window.Now).Id, null);
        if (_settings.Screen != null || _home != PanelScreen.Id) _settings.Screen = _home;
        RememberPlace(window);
        SaveSettings();
        if (_studio != null) _studio.Dirty = true;
    }

    /// <summary>Uno schermo collegato, scollegato o cambiato di misura: ogni finestra deve restare dove la si può vedere.</summary>
    void ScreensChanged()
    {
        Displays.Forget();
        _pacedFor.Window = -1;
        _studio?.ScreensChanged();
        if (Find(OutputKind.Visualizer) is { } window)
        {
            window.Controls?.Resize();                    // anche qui un elenco degli schermi aperto non vale più
            if (_away is { } away && Displays.Find(away.Id) is { } back)
            {
                // Lo schermo è tornato: il visualizzatore ci torna com'era.
                (_away, _home) = (null, away.Id);
                window.Shrink(away.Place);
                window.Settle(Displays.Visible(away.Place, back), away.Maximized);
                if (away.Full) window.Fill(back);
            }
            else if (_away == null && Displays.Find(_home) is null)
            {
                string name = _screenNames.GetValueOrDefault(_home ?? "", "Lo schermo");
                _away = (_home ?? "", name, window.Fullscreen, window.Place, window.Maximized);
                var here = PanelScreen;
                var place = Within(here.Work, 62, 62, 50);
                if (window.Fullscreen) window.Shrink(place); else window.Settle(place, false);
                Notify($"{name} non è più collegato: il visualizzatore è ora in una finestra su {here.Name}");
            }
            else if (window.Fullscreen) { if (!window.Hidden) window.Move(Displays.Of(window.Now).Area); }
            else if (_away == null && Displays.Find(_home) is { } home && !window.Hidden && !window.Maximized) window.Settle(Displays.Visible(window.Now, home), false);
        }
        foreach (var other in _windows) if (other.Kind != OutputKind.Visualizer && !other.Unlocked) other.Move(other.Kind == OutputKind.Obs ? ObsPlace(_settings.Obs) : OverlayPlace());
        if (_studio is { Hidden: false } studio && !IsZoomed(studio.Handle))
        {
            var (now, _) = studio.Place;
            var seen = Displays.Visible(now, Displays.Of(now));
            if ((seen.Left, seen.Top, seen.Right, seen.Bottom) != (now.Left, now.Top, now.Right, now.Bottom)) SetWindowPos(studio.Handle, 0, seen.Left, seen.Top, seen.Width, seen.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        }
        _wall.ScreensChanged();
        Known();
        Refresh();
    }
    readonly Dictionary<string, string> _screenNames = []; // per poter nominare uno schermo che non c'è più
    void Known() { foreach (var d in Displays.All) _screenNames[d.Id] = d.Name; }

    static void Remember(WindowPlace place, Rect rect) => (place.X, place.Y, place.Width, place.Height) = (rect.Left, rect.Top, rect.Width, rect.Height);

    /// <summary>L'overlay di un brano che ha un posto suo non diventa il posto di tutti.</summary>
    void RememberPlace(OutputWindow window)
    {
        if (window.Kind == OutputKind.Obs || window.Kind == OutputKind.Overlay && _song?.Profile.Overlay != null) return;
        // Un visualizzatore sfrattato da uno schermo scollegato ricorda il posto che aveva là.
        if (window.Kind == OutputKind.Visualizer) { var (place, maximized) = _away is { } away ? (away.Place, away.Maximized) : (window.Place, window.Maximized); Remember(_settings.Visualizer, place); _settings.Visualizer.Maximized = maximized; }
        else Remember(PlaceOf(window.Kind), window.Place);
    }

    Rect OverlayPlace() => Resolve(_song?.Profile.Overlay ?? _settings.Overlay, 46, 17, 93);

    /// <summary>Porta l'overlay dove questo brano lo vuole.</summary>
    void ArrangeOverlay()
    {
        if (Find(OutputKind.Overlay) is not { Unlocked: false } overlay) return;
        var (now, wanted) = (overlay.Place, OverlayPlace());
        if ((now.Left, now.Top, now.Right, now.Bottom) != (wanted.Left, wanted.Top, wanted.Right, wanted.Bottom)) overlay.Move(wanted);
    }

    /// <summary>L'utente ha spostato l'overlay: vale da qui in poi per tutti i brani, tranne quelli che hanno un posto loro.</summary>
    void OverlayMoved(OutputWindow overlay)
    {
        if (_song is { Profile.Overlay: { } own } song) song.Change(() => Remember(own, overlay.Place));
        else { Remember(_settings.Overlay, overlay.Place); SaveSettings(); }
    }

    /// <summary>Dà a questo brano un posto suo per l'overlay, oppure lo toglie.</summary>
    public void SetOwnPlace(bool own)
    {
        if (_song is not { } song || own && Find(OutputKind.Overlay) == null) return;
        song.Change(() => { if (own) Remember(song.Profile.Overlay = new(), Find(OutputKind.Overlay)!.Place); else song.Profile.Overlay = null; });
        ArrangeOverlay();
        Refresh();
    }

    /// <summary>Appena oltre l'angolo dell'area dei monitor: OBS la cattura, sul desktop non dà fastidio.</summary>
    static Rect ObsPlace(WindowPlace place)
    {
        int x = GetSystemMetrics(76) + GetSystemMetrics(78), y = GetSystemMetrics(77) + GetSystemMetrics(79);
        return new() { Left = x, Top = y, Right = x + (place.Width > 0 ? place.Width : 1920), Bottom = y + (place.Height > 0 ? place.Height : 1080) };
    }

    /// <summary>Posizione salvata se è ancora su un monitor collegato, altrimenti quella predefinita, in percentuali dell'area di lavoro.</summary>
    static Rect Resolve(WindowPlace place, int width, int height, int fromTop)
    {
        var saved = new Rect { Left = place.X, Top = place.Y, Right = place.X + place.Width, Bottom = place.Y + place.Height };
        if (place.Width > 0 && Displays.All.Exists(d => Displays.Shared(saved, d.Area) > 0)) return Displays.Visible(saved, Displays.Of(saved));
        return Within(Displays.Main.Work, width, height, fromTop);
    }

    /// <summary>Il posto del pannello. La prima volta sta al centro, grande quanto basta per lavorarci: uno schermo largo non deve allargare anche i vuoti.</summary>
    Rect PanelPlace()
    {
        if (_settings.Studio.Width > 0) return Resolve(_settings.Studio, 78, 82, 50);
        var area = Displays.Main.Work;
        float scale = GetDpiForSystem() / 96f;
        return Within(area, (int)Math.Min(78, 144000 * scale / area.Width), (int)Math.Min(82, 90000 * scale / area.Height), 50);
    }

    static Rect Within(Rect area, int width, int height, int fromTop)
    {
        int w = area.Width * width / 100, h = area.Height * height / 100, left = area.Left + (area.Width - w) / 2, top = area.Top + (area.Height - h) * fromTop / 100;
        return new() { Left = left, Top = top, Right = left + w, Bottom = top + h };
    }

    /// <summary>Misura e contenuto dell'uscita per OBS.</summary>
    public void SetObs(int width, int height, bool background)
    {
        (_settings.Obs.Width, _settings.Obs.Height, _settings.ObsBackground) = (width, height, background);
        if (Find(OutputKind.Obs) is { } window) window.Move(ObsPlace(_settings.Obs));
        SaveSettings();
        Refresh();
    }

    public void SetOverlayCapture(OverlayCapture mode)
    {
        bool wasOff = _settings.OverlayCapture == OverlayCapture.RecordingOnly;
        _settings.OverlayCapture = mode;
        if (mode == OverlayCapture.RecordingOnly) { SetVisible(OutputKind.Obs, true); SetVisible(OutputKind.Overlay, false); }
        else if (wasOff) SetVisible(OutputKind.Overlay, true);
        else if (Find(OutputKind.Overlay) is { } overlay && !overlay.UpdateCapture()) Notify("Questa versione di Windows non permette di escludere l'overlay dalle registrazioni");
        SaveSettings();
        Refresh();
    }

    /// <summary>Porta l'overlay su un monitor, nella posizione predefinita.</summary>
    /// <summary>Lo schermo dell'overlay: quello su cui sta, o su cui comparirebbe.</summary>
    public Display OverlayScreen => Displays.Of(Find(OutputKind.Overlay)?.Now ?? OverlayPlace());

    public void MoveOverlay(Display screen)
    {
        if (Connected(screen) is not { } display) return;
        SetVisible(OutputKind.Overlay, true);
        Find(OutputKind.Overlay)!.Move(Within(display.Work, 46, 17, 93));
        OverlayMoved(Find(OutputKind.Overlay)!);
    }

    public void ToggleLock()
    {
        if (Find(OutputKind.Overlay) is not { } overlay) { SetVisible(OutputKind.Overlay, true); overlay = Find(OutputKind.Overlay)!; }
        overlay.SetUnlocked(!overlay.Unlocked);
        if (!overlay.Unlocked) OverlayMoved(overlay);
        Refresh();
    }

    /// <summary>Driver aggiornato o scheda ripristinata: si ricostruisce tutto e si continua dallo stesso punto.</summary>
    internal void RecoverDevice()
    {
        var kinds = _windows.ConvertAll(w => w.Kind);
        var (full, chosen, away) = (Find(OutputKind.Visualizer)?.Fullscreen, _settings.Visualizer.Full, _away);
        var memo = _studio?.Recall();
        foreach (var kind in kinds) SetVisible(kind, false);
        if (memo != null) SetStudio(false);
        _wall.Release();
        _art.Release();
        _gpu.Dispose();
        _gpu = new Gpu();
        _art.Restore();
        _wall.Restore();
        // Si ritrova tutto dov'era: la stessa vista nel pannello, lo stesso schermo per il visualizzatore.
        if (memo != null) { SetStudio(true, memo.Stowed); _studio!.Resume(memo); }
        if (full != null) _settings.Visualizer.Full = full;
        foreach (var kind in kinds) SetVisible(kind, true);
        (_settings.Visualizer.Full, _away) = (chosen, away);
    }

    // ------------------------------------------------------------ messaggi di Windows

    static void RegisterWindowClass()
    {
        fixed (char* name = WindowClassName)
        {
            var type = new WindowClass { Style = 8, Proc = &OnMessage, Instance = GetModuleHandleW(0), Icon = LoadIconW(GetModuleHandleW(0), 32512), Cursor = LoadCursorW(0, 32512), Name = name };
            RegisterClassW(&type);
        }
    }

    [UnmanagedCallersOnly]
    static nint OnMessage(nint handle, uint message, nint w, nint l)
    {
        try { if (_current?.Handle(handle, message, w, l) is { } result) return result; }
        catch (Exception error) { _current!.Notify(error.Message); }
        return DefWindowProcW(handle, message, w, l);
    }

    nint? Handle(nint handle, uint message, nint w, nint l)
    {
        if (message == _taskbarCreated && handle == _tray.Window) { _tray.Add(); _wall.DesktopReturned(); return 0; }
        switch (message)
        {
            // Windows ferma il ciclo principale mentre si trascina una finestra o si tiene aperto un menu: disegna il timer.
            case WM_ENTERSIZEMOVE or WM_ENTERMENULOOP: SetTimer(handle, RepaintTimer, 15, 0); return null;
            case WM_EXITSIZEMOVE or WM_EXITMENULOOP: KillTimer(handle, RepaintTimer); break;
            case WM_TIMER when w == RepaintTimer: Tick(); return 0;
            case WM_WTSSESSION_CHANGE:
                const int Lock = 7, Unlock = 8;
                if (w is Lock or Unlock) _wall.SetLocked(w == Lock);
                return 0;
            case WM_POWERBROADCAST when handle == _tray.Window:
                const int Resumed = 0x12, Setting = 0x8013;
                // L'unico valore chiesto è lo stato degli schermi, che sta dopo l'identificativo e la misura: 0 spenti, 1 accesi, 2 attenuati.
                if (w == Setting && l != 0) _wall.SetDark(*(int*)(l + 20) == 0); else if (w == Resumed) _wall.Woken();
                return 1;
            case WM_FONTCHANGE: _fontsChanged = true; _wake.Set(); return 0;
            // Windows lo dice a ogni finestra, e più volte: le finestre si sistemano una volta sola, al prossimo giro. L'elenco degli schermi invece non vale più da subito.
            case WM_DISPLAYCHANGE: Displays.Forget(); _screensChanged = true; _wake.Set(); return null;
            case WM_SETTINGCHANGE or WM_SYSCOLORCHANGE when handle == _tray.Window || handle == _studio?.Handle:
                var before = (Preferences.Still, Preferences.Contrast, Preferences.WheelLines, string.Join(',', Preferences.Colors));
                Preferences.Read();
                if (before != (Preferences.Still, Preferences.Contrast, Preferences.WheelLines, string.Join(',', Preferences.Colors))) { _song?.Renew(); PreferencesChanged(); }
                const nint WorkArea = 0x2F;
                if (message == WM_SETTINGCHANGE && w == WorkArea) Displays.Forget();
                return null;
            case WM_HOTKEY when w == HotkeyOverlay: SetVisible(OutputKind.Overlay, Find(OutputKind.Overlay) == null); return 0;
            case WM_HOTKEY when w == HotkeyLock: ToggleLock(); return 0;
            case WM_TRAY when (uint)(l & 0xFFFF) is WM_LBUTTONUP or WM_LBUTTONDBLCLK: SetStudio(true); return 0;
            case WM_TRAY when (uint)(l & 0xFFFF) is WM_RBUTTONUP: _tray.ShowMenu(); return 0;
        }

        if (_studio != null && handle == _studio.Handle)
        {
            switch (message)
            {
                case WM_SIZE:
                    const int Minimized = 1;
                    if (w != Minimized) { _studio.Resize(); _studio.Dirty = true; }    // tornato visibile, si aggiorna subito
                    Tick();
                    return 0;
                case WM_DPICHANGED: MoveTo(handle, l); _studio.Resize(); return 0;
                case WM_GETMINMAXINFO: (((MinMax*)l)->MinW, ((MinMax*)l)->MinH) = _studio.Least; return 0;
                case WM_DROPFILES: Drop(w); return 0;
                // Con altre finestre, con lo sfondo del desktop o con gli schermi in rete accesi, si chiude solo il pannello: il resto continua dall'icona accanto all'orologio.
                case WM_CLOSE: if (_windows.Count > 0 || _wall.On || _screens.On) { RememberStudio(); SaveSettings(); _studio.Stow(); } else Quit(); return 0;
                default: return _studio.Input(message, w, l);
            }
        }
        if (_windows.Find(x => x.Handle == handle) is not { } window) return null;
        switch (message)
        {
            case WM_SIZE: window.Resize(); window.Controls?.Resize(); _shownNote = null; _noteAt = 0; if (!window.Moving) Tick(); return 0;
            // A schermo intero la misura è quella dello schermo, qualunque sia il suo ingrandimento.
            case WM_DPICHANGED when window.Kind == OutputKind.Visualizer:
                if (window.Fullscreen && !window.Moving) window.Move(Displays.Of(window.Now).Area); else if (!window.Moving) MoveTo(handle, l);
                window.Controls?.Resize();
                return 0;
            case WM_EXITSIZEMOVE when window.Kind == OutputKind.Visualizer: VisualizerMoved(window); return null;
            // Win+Maiusc+freccia sposta una finestra senza trascinarla.
            case WM_MOVE when window.Kind == OutputKind.Visualizer && !window.Moving && !window.Fullscreen && (GetKeyState(0x5B) < 0 || GetKeyState(0x5C) < 0): _posted.Enqueue(() => { if (_windows.Contains(window)) VisualizerMoved(window); }); return null;
            case WM_GETMINMAXINFO: ((MinMax*)l)->MinW = 200; ((MinMax*)l)->MinH = 60; return 0;
            case WM_NCHITTEST when window.Unlocked: return window.HitTest((short)l, (short)(l >> 16));
            case WM_RBUTTONUP: _tray.ShowMenu(); return 0;
        }
        if (window.Controls?.Input(message, w, l) is { } done) return done;
        switch (message)
        {
            case WM_LBUTTONDBLCLK when window.Kind == OutputKind.Visualizer: ToggleFullscreen(); return 0;
            case WM_KEYDOWN when window.Kind == OutputKind.Visualizer:
                if ((int)w == 0x7A || (int)w == 0x1B && window.Fullscreen) { ToggleFullscreen(); return 0; }
                return Key((int)w, _song) ? 0 : null;
            case WM_DROPFILES: Drop(w); return 0;
            case WM_CLOSE: SetVisible(window.Kind, false); return 0;
        }
        return null;
    }

    static void MoveTo(nint handle, nint l)
    {
        var rect = *(Rect*)l;
        SetWindowPos(handle, 0, rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Tasti comuni a visualizzatore e pannello.</summary>
    /// <param name="song">Il brano a cui si applicano: quello in ascolto, o quello aperto nel pannello.</param>
    public bool Key(int key, SongSession? song)
    {
        switch (key)
        {
            case ' ': TogglePlay(); break;
            case 0x25: Skip(-5); break;
            case 0x27: Skip(5); break;
            case '0': SetLayout(null, song); break;
            case >= '1' and <= '9': SetLayout(Composer.Chosen(key - '0'), song); break;
            case 'D': ToggleDiagnostics(); break;
            case 0xBB or 0x6B: ShiftLyrics(50, song); break;
            case 0xBD or 0x6D: ShiftLyrics(-50, song); break;
            default: return false;
        }
        return true;
    }

    void Drop(nint drop)
    {
        char* path = stackalloc char[1024];
        uint count = DragQueryFileW(drop, 0xFFFFFFFF, null, 0);
        var files = new List<string>();
        for (uint i = 0; i < count; i++) if (DragQueryFileW(drop, i, path, 1024) != 0) files.Add(new string(path));
        DragFinish(drop);
        try { OpenAll(files); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Notify("Non riuscito: " + Store.Explain(error)); }
    }

    /// <summary>Un file aperto apposta, dal pannello iniziale o da Windows: si va a vederlo.</summary>
    public void Arrive() { if (_studio is { Section: Section.Start }) _studio.Go(Section.Look); }

    /// <summary>File trascinati insieme: testo e immagini vanno al brano che arriva con loro, non a quello di prima.</summary>
    public void OpenAll(IReadOnlyList<string> files)
    {
        // I font non riguardano nessun brano: vanno tutti insieme nella libreria.
        if (files.Where(FontLibrary.IsFont).ToArray() is { Length: > 0 } fonts) { ImportFonts(fonts); files = [.. files.Except(fonts)]; }
        Dropped.Open(files, music =>
        {
            if (!OpenAudio(music)) return false;
            if (files.Count > 1) { _studio?.CloseSong(); UpdateSong(); }
            return true;
        }, OpenAny);
    }

    /// <summary>Un file qualsiasi portato dall'utente: testo, immagine, stile o audio.</summary>
    public void OpenAny(string file)
    {
        var extension = Path.GetExtension(file).ToLowerInvariant();
        if (Dropped.IsLyrics(file)) AssignLyrics(file);
        else if (Dropped.IsPicture(file) || VideoWall.Plays(file) && Real != null) UseImage(file);
        else if (extension == ".json") Import(file);
        else OpenAudio(file);
    }

    /// <summary>Un file esportato da Strofa: la configurazione di un brano oppure uno stile.</summary>
    public void Import(string file) { if (Store.ReadSong(file) is { } song) ImportSong(song); else ImportStyle(file); }

    /// <summary>Un'immagine trascinata va dove si vede: sullo sfondo se lo sfondo è una foto, altrimenti al posto della copertina.</summary>
    void UseImage(string file)
    {
        if (Real is not { } song) { Notify("Avvia prima un brano, poi trascina la sua immagine"); return; }
        bool video = VideoWall.Plays(file), ground = video || song.Show.Base.Pick(P.Backdrop) == Params.BackImage;
        if (ground) SetPhoto(file, false); else SetCover(file);
        Notify(video ? "Video di sottofondo scelto per questo brano" : ground ? "Foto di sottofondo cambiata per questo brano" : "Copertina cambiata per questo brano");
    }

    public void ImportStyle(string file)
    {
        if (Store.ReadStyle(file) is not { } style) { Notify("Il file non è un preset né un aspetto esportato da Strofa"); return; }
        if (StyleLibrary.Find(style.Name) is { Custom: false }) style.Name += " (importato)";
        _store.SaveStyle(style);
        StyleLibrary.SetCustom(_store.LoadStyles());
        Notify($"Preset importato: {style.Name}");
        Refresh();
    }

    public void Dispose()
    {
        foreach (var window in _windows) RememberPlace(window);
        if (_studio != null) RememberStudio();
        // Se si arriva qui da "Esci" è già tutto deciso; altrimenti si salva ciò che si può, senza domande.
        _keeper.Close([_song, _studio?.Opened], _ => Answer.Discard, _ => Answer.Discard);
        SaveSettings();
        _screens.Dispose();                               // per primi: gli schermi si oscurano subito
        _wall.Dispose();                                  // si toglie dal desktop, ma la preferenza resta: al prossimo avvio torna
        Surroundings.Hush(_tray.Window);
        _tray.Dispose();
        _session?.Dispose();
        _meter?.Dispose();
        _player.Dispose();
        _studio?.Dispose();
        foreach (var window in _windows) window.Dispose();
        _windows.Clear();
        _art.Dispose();
        _text.Dispose();
        _gpu.Dispose();
        _current = null;
    }
}
