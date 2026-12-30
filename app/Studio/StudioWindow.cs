using System.Numerics;
using System.Runtime.InteropServices;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;
using static Strofa.Native.Win32;

namespace Strofa.Studio;

/// <summary>Dove si è nel pannello. <see cref="Start"/> è lo stato neutro in cui il programma si apre.</summary>
enum Section { Start, Look, Editor, Library, Settings }
/// <summary>Le schede di Personalizza.</summary>
enum Part { Style, Type, Colors, Cover, Ground, Effects }
/// <summary>Le schede della sezione Overlay.</summary>
enum OverPart { Style, Content, Type, Plate, Light, More }
/// <summary>Le pagine delle impostazioni.</summary>
enum Page { Visualizer, Wallpaper, Overlay, Obs, Network, Music, Songs, Quality, Keys, Advanced }

/// <summary>
/// Il pannello. L'interfaccia sta in una texture ridisegnata solo quando cambia; l'anteprima, dove c'è, passa sotto, nel riquadro lasciato trasparente.
/// Finché si resta sul pannello iniziale non si apre nessun brano e non si disegna nessuna scena.
/// </summary>
sealed unsafe partial class StudioWindow : IDisposable
{
    enum View { Live, Loop, Still, Rest }

    readonly App _app;
    readonly Gpu _gpu;
    readonly TextEngine _text;
    readonly Painter _painter;
    readonly Ui _ui;
    // Usati solo dalle prove, per sapere dove cliccare.
    internal Ui Ui => _ui;
    internal Box Hole => _hole;
    internal Box Lanes => _lanes;
    internal float X(double time) => TimeX(time);
    internal Box? WordBox(int word) => _renderer.PlanOf(Song.Show, _line) is { } plan && Array.Find(plan.Items, i => i.Holds(word) && i.Context == 0) is { } item ? OnScreen(plan, item) : null;
    readonly Access _access;
    readonly Surface _surface;
    readonly SceneRenderer _renderer;
    readonly Texture _white, _ground;
    Texture? _panel, _past, _preview, _left;              // l'interfaccia, quella della vista appena lasciata, la scena, l'ultima scena della vista lasciata
    readonly HashSet<int> _pressed = [];                  // i tasti premuti da quando è cambiato il brano: gli altri erano già giù
    (Box Hole, bool Ground)? _scene, _leftScene;          // dove stava la scena all'ultimo fotogramma, e dove stava nella vista lasciata
    SongSession? _demo, _open, _shown;                    // l'esempio, il brano aperto dalla libreria, quello mostrato l'ultima volta
    SongArt? _openArt;
    bool _dirty = true, _present, _painting, _sample, _stowed, _turn, _tracking, _stale, _composed;
    int _cursor;

    Section _section;
    Part _part;
    OverPart _over;
    Page _page;
    bool _presets;                                        // libreria: i preset invece dei brani
    EditLevel _level = EditLevel.Song;
    int _line, _word;
    View _view;
    readonly Sound _example = new();                      // ritmo di prova per le onde, quando non c'è musica
    double _still, _rest, _loopSince, _demoSince = Qpc.Now, _lastInput = Qpc.Now, _lastFrame, _busyCheck, _second, _turnedAt;
    bool _busy;
    Box _hole;                                            // riquadro dell'anteprima; vuoto se la vista non ne ha una

    public nint Handle { get; private set; }
    public double PreviewTime { get; private set; }
    public bool Hidden => _stowed || IsIconic(Handle);
    public bool Dirty { get => _dirty || _present; set => _dirty |= value; }
    public Section Section => _section;
    public bool Watching => _section == Section.Settings && (_page == Page.Advanced || _page == Page.Network && _app.Screens.Simulation != null);

    /// <summary>Il brano mostrato: quello aperto dalla libreria, altrimenti quello in ascolto, altrimenti l'esempio, se è stato chiesto. Spesso nessuno.</summary>
    public SongSession? Current => _open ?? _app.Song ?? (_sample ? _demo ??= Demo() : null);
    /// <summary>Lo stesso, dove c'è di sicuro.</summary>
    public SongSession Song => Current!;
    /// <summary>L'esempio, se è quello che si vede.</summary>
    public SongSession? Idle => IsDemo ? Current : null;
    public SongSession? Opened => _open;
    /// <summary>Il brano mostrato, se non è quello in ascolto: anche le sue modifiche vanno salvate.</summary>
    public SongSession? Quiet => _open ?? _demo;
    public SongArt Art => _openArt ?? _app.Art;
    /// <summary>Dove l'anteprima ha disegnato la copertina, in pixel dal suo angolo.</summary>
    public (Vector2 Center, Vector2 Half, float Turn)? CoverPlace => _hole.W > 0 ? _renderer.Cover : null;
    /// <summary>Dove l'anteprima ha disegnato la barra audio, in pixel dal suo angolo.</summary>
    public (Vector2 Center, Vector2 Half)? BarPlace => _hole.W > 0 ? _renderer.Bar : null;
    bool IsDemo => _open == null && _app.Song == null && _sample;
    /// <summary>Vero se il brano mostrato non è in ascolto: l'anteprima va avanti con un tempo suo.</summary>
    bool Silent => _open != null || _app.Song == null;
    /// <summary>Vero se in questa vista si vede una scena.</summary>
    public bool Previewing => _hole.W > 0 && Current != null;
    float S => _ui.S;

    public StudioWindow(App app, Gpu gpu, TextEngine text, Rect place)
    {
        (_app, _gpu, _text) = (app, gpu, text);
        _painter = new Painter(text);
        _ui = new Ui(_painter);
        Handle = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP, App.WindowClassName, "Strofa", WS_OVERLAPPEDWINDOW, place.Left, place.Top, place.Width, place.Height, 0, 0, GetModuleHandleW(0), 0);
        if (Handle == 0) throw new InvalidOperationException("Pannello non creato");
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, &dark, 4);
        DragAcceptFiles(Handle, true);
        _surface = new Surface(gpu, Handle);
        _renderer = new SceneRenderer(gpu, text);
        _white = gpu.CreateImage([255, 255, 255, 255], 1, 1);
        _ground = gpu.CreateImage(Landscape(96, 54), 96, 54);
        _access = new Access(Handle, "Strofa", _ui, node => _app.Post(() => Act(node)), node => _app.Post(() => Reach(node)));
        _ui.Failed = error => _app.Notify("Non riuscito: " + Store.Explain(error));
        _ui.S = Scale;
        Preferred();
        // Con caratteri più grandi serve una finestra più grande: quella salvata su un altro monitor può non bastare.
        var (w, h) = Least;
        if (place.Width < w || place.Height < h) SetWindowPos(Handle, 0, place.Left, place.Top, Math.Max(w, place.Width), Math.Max(h, place.Height), SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Solo per le prove: finge un monitor con un altro ingrandimento.</summary>
    internal float? Pretend { get; set; }
    float Scale => Pretend ?? GetDpiForWindow(Handle) / 96f;

    /// <summary>La misura sotto la quale i comandi si accavallerebbero, mai più grande del monitor.</summary>
    public (int W, int H) Least
    {
        get
        {
            var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
            GetMonitorInfoW(MonitorFromWindow(Handle, 2), &info);
            return ((int)Math.Min(880 * Scale, info.Work.Width), (int)Math.Min(560 * Scale, info.Work.Height));
        }
    }

    /// <summary>Movimento e contrasto come li vuole l'utente, in Windows e in Strofa.</summary>
    public void Preferred()
    {
        _ui.Calm = _app.Settings.Calm || Preferences.Contrast;
        _painter.Theme = Preferences.Contrast ? Ink.Themed(Preferences.Colors) : null;
        Dirty = true;
    }

    /// <summary>Mostra la finestra, già disegnata: il primo fotogramma che si vede è quello giusto.</summary>
    public void Show(in FrameInput frame, bool maximized)
    {
        const int Normal = 1, Maximize = 3;
        Render(frame);
        ShowWindow(Handle, maximized ? Maximize : Normal);
    }

    /// <summary>Riporta in primo piano il pannello com'era, anche se era ridotto a icona o messo da parte.</summary>
    public void Raise()
    {
        const int Restore = 9, Shown = 5;
        if (_stowed) { _stowed = false; Dirty = true; ShowWindow(Handle, Shown); }
        if (IsIconic(Handle)) ShowWindow(Handle, Restore);
        SetForegroundWindow(Handle);
    }

    /// <summary>Nasconde il pannello senza chiuderlo: il lavoro resta, la memoria delle immagini no.</summary>
    public void Stow()
    {
        const int Hide = 0;
        _ui.ClosePopup();
        (_stowed, _ui.Focus) = (true, 0);
        ShowWindow(Handle, Hide);
        foreach (var texture in new[] { _panel, _past, _preview, _left }) texture?.Dispose();
        (_panel, _past, _preview, _left, _dirty) = (null, null, null, null, true);
    }

    /// <summary>Posto della finestra, senza contare che sia ingrandita o ridotta a icona.</summary>
    public (Rect Place, bool Maximized) Place => PlaceOf(Handle);

    internal static (Rect Place, bool Maximized) PlaceOf(nint window)
    {
        Rect now;
        GetWindowRect(window, &now);
        var info = new Placement { Size = (uint)sizeof(Placement) };
        if (!IsIconic(window) && !IsZoomed(window) || !GetWindowPlacement(window, &info)) return (now, false);
        // Il posto "normale" è contato dall'area di lavoro, non dall'angolo dello schermo.
        var screen = Displays.Of(info.Normal);
        int dx = screen.Work.Left - screen.Area.Left, dy = screen.Work.Top - screen.Area.Top;
        const uint RestoreToMaximized = 2;
        return (new() { Left = info.Normal.Left + dx, Top = info.Normal.Top + dy, Right = info.Normal.Right + dx, Bottom = info.Normal.Bottom + dy }, IsZoomed(window) || (info.Flags & RestoreToMaximized) != 0);
    }

    public void Resize()
    {
        _ui.S = Scale;
        if (_surface.Resize()) Dirty = true;
    }

    /// <summary>Un paesaggio sfocato inventato, per giudicare l'overlay sopra qualcosa che somiglia a un gioco.</summary>
    static byte[] Landscape(int w, int h)
    {
        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (float)x / w, v = (float)y / h, hill = .52f + .10f * MathF.Sin(u * 7) + .05f * MathF.Sin(u * 17 + 1), sun = MathF.Exp(-((u - .7f) * (u - .7f) * 30 + (v - .3f) * (v - .3f) * 60));
                var sky = Vector3.Lerp(new(.35f, .55f, .78f), new(.86f, .80f, .70f), v / hill) + new Vector3(.3f, .25f, .15f) * sun;
                var land = Vector3.Lerp(new(.24f, .38f, .22f), new(.13f, .17f, .12f), (v - hill) / (1 - hill)) * (.85f + .15f * MathF.Sin(u * 40 + v * 13));
                var c = Vector3.Clamp(Vector3.Lerp(sky, land, Math.Clamp((v - hill) * 14 + .5f, 0, 1)), Vector3.Zero, Vector3.One);
                int i = (y * w + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)(c.Z * 255), (byte)(c.Y * 255), (byte)(c.X * 255), 255);
            }
        return pixels;
    }

    SongSession Demo()
    {
        const string Text = "[ti:Brano di esempio]\n[ar:Testo originale di Strofa]\n[00:03.00]La città respira piano\n[00:06.20]sotto un cielo di vetro\n[00:09.40]conto i passi tra le luci\n[00:12.60]e non torno più indietro\n[00:15.80](più indietro)\n[00:18.00]Resta ancora un minuto\n[00:20.60]finché il buio è muto\n[00:23.20]Resta ancora un minuto\n[00:26.00]";
        var track = new Track("esempio", "Brano di esempio", "Testo originale di Strofa", DemoLength);
        return _app.Keeper.Open(track, Lrc.Parse(Text));
    }
    const double DemoLength = 28;

    /// <summary>Un esempio originale su cui provare tutto, solo se lo si chiede. Sparisce da solo quando arriva un brano vero.</summary>
    public void UseSample() { (_sample, _demoSince) = (true, Qpc.Now - 2.6); _app.Refresh(); }     // comincia dalla prima frase, non dall'attesa

    // ------------------------------------------------------------ spostarsi nel pannello

    /// <summary>Passa a un'altra vista. Quella di prima svanisce sopra la nuova, che risponde subito.</summary>
    public void Go(Section section)
    {
        if (section == _section) return;
        (_section, _obsFor, _turn, _seeking) = (section, default, !Hidden, false);
        _ui.ClosePopup();
        _ui.Focus = 0;
        if (section != Section.Start && _ui.Ring) _ui.Go(TabId(section));
        _app.Refresh();
    }

    public void Go(Page page) { _page = page; (_obsFor, _turn) = (default, _turn || _section == Section.Settings && !Hidden); if (_section != Section.Settings) Go(Section.Settings); else _app.Refresh(); }

    /// <summary>Gli schermi sono cambiati: un elenco aperto potrebbe offrirne uno che non c'è più.</summary>
    public void ScreensChanged() { if (_ui.PopupOpen) { _ui.ClosePopup(); _ui.Focus = 0; } Dirty = true; }

    static int TabId(Section section) => Ui.Id("destinazione", section);

    /// <summary>Apre la configurazione di un brano senza ascoltarlo.</summary>
    /// <param name="before">La sessione in cui lo si stava già modificando: i suoi passi indietro restano validi.</param>
    public void OpenSong(string key, SongProfile profile, SongSession? before = null)
    {
        CloseSong();
        if (_app.Song?.Key == key) { if (before != null) _app.Song.Inherit(before); return; }
        var path = File.Exists(profile.AudioPath) ? profile.AudioPath : null;
        var lyrics = path == null ? null : LyricFile.Extensions.Select(e => Path.ChangeExtension(path, e)).FirstOrDefault(File.Exists);
        _open = _app.OpenSong(new Track(key, profile.Title, profile.Artist, profile.Duration, lyrics, profile.Album, path));
        if (before != null) _open.Inherit(before);
        SettleTaps();                                     // si batteva il tempo del brano in ascolto, ora se ne guarda un altro
        (_openArt, _demoSince) = (new SongArt(_app), Qpc.Now);
        _app.Refresh();
    }

    /// <summary>Chiude il brano aperto dalla libreria e torna a quello in ascolto.</summary>
    /// <param name="key">Solo se è questo.</param>
    /// <param name="keep">Falso se le sue modifiche non servono più, perché la configurazione sta per essere eliminata.</param>
    public void CloseSong(string? key = null, bool keep = true)
    {
        if (_open == null || key != null && _open.Key != key) return;
        if (keep) _app.Leave(_open);
        _openArt?.Dispose();
        (_open, _openArt) = (null, null);
        _app.Refresh();
    }

    /// <summary>A che punto si era, per ritrovarlo dopo aver ricostruito la finestra.</summary>
    public sealed record Memo(Section Section, Part Part, Page Page, bool Presets, bool All, int Tab, EditLevel Level, (string Key, SongProfile Profile)? Open, bool Sample, bool Stowed, OverPart Over = default);
    public Memo Recall() => new(_section, _part, _page, _presets, _forAll, _tab, _level, _open is { } open ? (open.Key, open.Profile) : null, _sample, _stowed, _over);
    public void Resume(Memo memo)
    {
        (_section, _part, _page, _presets, _forAll, _tab, _level, _sample, _stowed, _over) = (memo.Section, memo.Part, memo.Page, memo.Presets, memo.All, memo.Tab, memo.Level, memo.Sample, memo.Stowed, memo.Over);
        if (memo.Open is { } open) OpenSong(open.Key, open.Profile);
        Dirty = true;
    }

    // ------------------------------------------------------------ tempo dell'anteprima

    /// <summary>Decide quale istante mostrare e tra quanti secondi serve il prossimo fotogramma.</summary>
    /// <param name="alive">Vero se c'è ancora qualcosa da muovere: mentre suona, e per un attimo dopo la pausa.</param>
    public double Next(double now, double time, bool playing, bool alive)
    {
        SettleTaps();
        Settle();
        _openArt?.Follow(_open, null);
        // Il tempo scritto accanto all'anteprima cambia una volta al secondo; nelle altre viste non c'è niente che scorra.
        if (Watching && now - _second >= .5 || playing && Editing && now - _second >= 1) { _second = now; Dirty = true; }
        // Il suggerimento di un controllo compare dopo mezzo secondo di sosta; anche un font si prova sulla canzone solo quando il mouse ci si ferma.
        if (_ui.TipAt > 0 && now >= _ui.TipAt) { _ui.TipAt = 0; Dirty = true; }
        if (_trialAt > 0 && now >= _trialAt) { _trialAt = 0; Dirty = true; }
        double tip = Math.Min(_ui.TipAt > 0 ? _ui.TipAt - now : double.MaxValue, _trialAt > 0 ? _trialAt - now : double.MaxValue);
        if (!Previewing) { _openArt?.Update(double.NaN); return Dirty ? 0 : tip; }

        if (now - _busyCheck > 1)
        {
            // Con un gioco a schermo intero in primo piano l'anteprima quasi si ferma: nessuno la sta guardando.
            _busyCheck = now;
            int state;
            _busy = GetForegroundWindow() is var front && front != Handle && front != _app.Find(OutputKind.Visualizer)?.Handle && SHQueryUserNotificationState(&state) == 0 && state is 2 or 3;
        }
        bool moving = true;
        switch (_view)
        {
            case View.Loop when Song.Lyrics.Lines.Length > 0:
                var (from, to) = Song.Show.Window(Math.Clamp(_line, 0, Song.Lyrics.Lines.Length - 1));
                PreviewTime = from + (now - _loopSince) % Math.Max(.5, to - from);
                break;
            case View.Rest when Song.Show.Silence(_rest) is { From: < double.MaxValue } rest:
                PreviewTime = rest.From + (now - _loopSince) % Math.Min(rest.To - rest.From, 14);
                break;
            case View.Still: PreviewTime = _still; moving = false; break;
            default:
                if (Silent) PreviewTime = (now - _demoSince) % (IsDemo ? DemoLength : Length); else { PreviewTime = time; moving = alive; }
                break;
        }
        // Senza musica e senza nessuno che tocca il pannello, dopo un po' ci si ferma.
        if (moving && !alive && now - _lastInput > 120) moving = false;
        _openArt?.Update(moving ? PreviewTime : double.NaN);
        if (!moving) return Dirty ? 0 : tip;
        return Math.Min(tip, Math.Max(0, _lastFrame + (_busy ? .25 : 0) - now));
    }

    /// <summary>Allinea il pannello al brano e al testo di adesso: possono essere cambiati da un momento all'altro, anche con il mouse premuto.</summary>
    void Settle()
    {
        if (_app.Song != null) _sample = false;
        var song = Current;
        if (song != _shown)
        {
            // Un menu aperto, un trascinamento o un nome a metà lavorerebbero ancora sul brano di prima. Chi sta scrivendo altrove non se ne accorge.
            if (Editing)
            {
                if (_ui.PopupOpen || _ui.Focus == NameBox)
                {
                    if (_ui.Focus != 0) _deafUntil = Qpc.Now + 1;
                    _ui.Focus = 0;
                }
                _ui.Active = 0;
                _ui.ClosePopup();
            }
            (_shown, _line, _word, _view, _from, _key, _layer) = (song, 0, 0, View.Live, 0, null, -1);
            (_drag, _dragging, _grabbing) = (null, false, false);
            // Lo stesso vale per la tastiera: una freccia tenuta premuta su un cursore si ferma qui.
            _ui.Settled();
            if (_ui.Focus == 0) { _stale = true; _pressed.Clear(); if (_ui.Key != 0) (_ui.Key, _ui.Used) = (0, true); }
            Dirty = true;
        }
        if (song == null) return;
        // Un altro testo può avere meno frasi, e una frase meno parole.
        var lines = song.Lyrics.Lines;
        _line = Math.Clamp(_line, 0, Math.Max(0, lines.Length - 1));
        _word = lines.Length == 0 ? 0 : Math.Clamp(_word, 0, Math.Max(0, lines[_line].Words.Length - 1));
    }
    /// <summary>Vero nelle viste che modificano il brano mostrato.</summary>
    internal bool Editing => _section is not (Section.Start or Section.Settings) || _section == Section.Settings && _page == Page.Overlay;
    (int W, int H) _obsFor;                               // la misura da cui vengono i numeri nelle caselle dell'uscita per OBS
    static readonly int NameBox = Ui.Id("nome");
    double _deafUntil;                                    // chi scriveva un nome batte ancora qualche tasto: non sono comandi per il brano nuovo

    public void Render(in FrameInput frame)
    {
        if (_painting) return;
        _lastFrame = Qpc.Now;
        _present = false;
        Compose(frame, _surface.Back);
        _surface.Present();
    }

    /// <summary>Vero se l'istante mostrato ha un suono vero. Altrimenti le onde dell'anteprima seguono un ritmo di esempio, e il pannello lo dice.</summary>
    bool Hears => !Silent && (_app.Audio != null || _view == View.Live);

    const double Turning = .16;                           // quanto dura la dissolvenza tra due viste

    /// <summary>Compone anteprima e interfaccia su una destinazione grande quanto la finestra.</summary>
    internal void Compose(in FrameInput frame, void* target)
    {
        if (_dirty) Paint();
        bool preview = Previewing;
        var (options, w, h) = Preview();
        if (preview)
        {
            if (_preview?.Width != w || _preview.Height != h) { _preview?.Dispose(); _preview = _gpu.CreateTexture(w, h, Format.Bgra8); }
            var show = TrialOf(Song) ?? Song.Show;
            float progress = Song.Track.Duration > 1 ? (float)Math.Clamp(PreviewTime / Song.Track.Duration, 0, 1) : 0;
            var shown = frame with { Show = show, Time = PreviewTime, Progress = progress, Life = _view == View.Live && !Silent ? frame.Life : 1 };
            if (!Hears) { _example.Pretend(PreviewTime); shown = shown with { Sound = _example }; }
            if (_openArt != null) shown = shown with { Art = _openArt.Cover, Photo = _openArt.Back, Audio = null };
            _renderer.Render(options.Compact ? shown with { Life = 1 } : shown, _preview.Target, w, h, options);
        }
        _scene = preview ? (_hole, !options.Background) : null;

        _gpu.SetTarget(target, _surface.Width, _surface.Height);
        _gpu.Clear(target);
        if (preview)
        {
            if (!options.Background) Copy(_ground, _hole);
            Copy(_preview!, _hole);
        }
        var whole = new Box(0, 0, _surface.Width, _surface.Height);
        Copy(_panel!, whole);
        float head = _lanes.W > 0 ? TimeX(PreviewTime) : -1;
        if (_lanes.W > 0 && head >= _lanes.X && head <= _lanes.Right) Copy(_white, new(head - S * .75f, _lanes.Y, MathF.Max(1, 1.5f * S), _lanes.H));
        if (_past != null)
        {
            float left = 1 - (float)((Qpc.Now - _turnedAt) / Turning);
            if (left <= 0 || _past.Width != _surface.Width || _past.Height != _surface.Height) { _past.Dispose(); _left?.Dispose(); (_past, _left) = (null, null); }
            else
            {
                _gpu.SetConstants(new FrameConstants { Bloom = left * left * left });
                // L'anteprima di prima svanisce insieme ai suoi comandi: nel pannello al suo posto c'è un foro, che da solo mostrerebbe di colpo la vista nuova.
                if (_left != null && _leftScene is { } old)
                {
                    if (old.Ground) Copy(_ground, old.Hole, Pass.Fade);
                    Copy(_left, old.Hole, Pass.Fade);
                }
                Copy(_past, whole, Pass.Fade);
                _present = true;
            }
        }
        _gpu.SetTexture(5, null);
        _composed = true;

        void Copy(Texture source, Box to, Pass pass = Pass.Copy) => CopyTo(target, source, to, pass);
    }

    void CopyTo(void* target, Texture source, Box to, Pass pass = Pass.Copy)
    {
        _gpu.SetTarget(target, (int)MathF.Round(to.W), (int)MathF.Round(to.H), (int)MathF.Round(to.X), (int)MathF.Round(to.Y));
        _gpu.SetTexture(5, source);
        _gpu.Draw(pass);
    }

    /// <summary>Che cosa mostra l'anteprima: il visualizzatore, l'overlay con le sue proporzioni oppure il formato per OBS.</summary>
    (RenderOptions Options, int W, int H) Preview()
    {
        var settings = _app.Settings;
        var options = _section != Section.Settings ? new RenderOptions(true, false, true) : _page == Page.Obs ? new(settings.ObsBackground, false, true) : new(false, true, true);
        return (options, Math.Max(16, (int)_hole.W), Math.Max(16, (int)_hole.H));
    }

    float Aspect()
    {
        // La forma dello schermo su cui andrà il visualizzatore: su uno più largo la stessa scena si compone in un altro modo.
        if (_section != Section.Settings) return _app.VisualizerScreen.Area is { Width: > 0, Height: > 0 } area ? Math.Clamp((float)area.Width / area.Height, .5f, 4) : 16f / 9;
        var settings = _app.Settings;
        bool obs = _page == Page.Obs;
        var place = obs ? settings.Obs : _app.Find(OutputKind.Overlay)?.Place is { } rect ? new() { Width = rect.Width, Height = rect.Height } : settings.Overlay;
        return place.Width > 0 && place.Height > 0 ? Math.Clamp((float)place.Width / place.Height, .3f, 12) : obs ? 16f / 9 : 46 * 16f / (17 * 9);
    }

    // ------------------------------------------------------------ disegno dell'interfaccia

    void Paint()
    {
        _painting = true;
        try
        {
            float w = _surface.Width, h = _surface.Height;
            // Un clic può cambiare ciò che è già stato disegnato: in quel caso si ripassa, al massimo poche volte.
            _painter.Allow();
            _ui.Tick(Qpc.Now);
            for (int pass = 0; pass < 3; pass++)
            {
                if (_panel?.Width != _surface.Width || _panel.Height != _surface.Height) { _panel?.Dispose(); _panel = _gpu.CreateTexture(_surface.Width, _surface.Height, Format.Bgra8); }
                Settle();
                (_dirty, _unfinished, _wanted, _trialAt) = (false, false, null, 0);
                _painter.Begin(_gpu, _panel);
                _ui.Begin(w, h);
                try
                {
                    Layout(w, h);
                    _ui.End(w, h);
                }
                finally { _painter.End(); }
                if (_turn)
                {
                    // Cambio di vista: ciò che si vedeva resta da parte e svanisce, mentre la vista nuova è già sotto.
                    _turn = false;
                    if (!_ui.Calm)
                    {
                        // Due cambi di fila prima che si sia visto il primo: a svanire resta la vista che c'era sullo schermo.
                        if (_past == null || _composed)
                        {
                            (_past, _panel) = (_panel, Recycled());
                            _leftScene = _preview != null ? _scene : null;
                            if (_leftScene != null) (_left, _preview) = (_preview, _left);
                        }
                        (_turnedAt, _composed, _ui.Again) = (Qpc.Now, false, true);
                    }
                }
                if (!_ui.Again) break;
            }
            _cursor = _ui.Cursor;
            Attempt();
            _access.Announce();
            // Il resto di un elenco si scrive al prossimo fotogramma, e così un movimento a metà.
            _dirty |= _unfinished || _ui.Moving;
        }
        finally { _painting = false; }

        Texture? Recycled() { var old = _past; if (old != null && (old.Width, old.Height) == (_surface.Width, _surface.Height)) return old; old?.Dispose(); return null; }
    }

    // ------------------------------------------------------------ messaggi

    void Repaint() { Paint(); _present = true; }

    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);

    public nint? Input(uint message, nint w, nint l)
    {
        if (_painting) return null;
        var at = new Vector2((short)l, (short)(l >> 16));
        _ui.Control = GetKeyState(0x11) < 0; _ui.Shift = GetKeyState(0x10) < 0;
        switch (message)
        {
            case WM_GETOBJECT: return _access.Answer(w, l);
            case WM_MOUSEMOVE:
                if (at == _ui.Mouse) return 0;
                if (!_tracking) _tracking = TrackLeave(Handle);
                (_ui.Mouse, _lastInput, Dirty) = (at, Qpc.Now, true);
                return 0;
            case WM_MOUSELEAVE:
                // Il mouse è uscito: nessun comando resta acceso come se fosse ancora lì.
                _tracking = false;
                if (!_ui.Down) (_ui.Mouse, Dirty) = (new(-1000, -1000), true);
                return 0;
            case WM_LBUTTONDOWN or WM_LBUTTONDBLCLK:
                SetCapture(Handle);
                (_ui.Mouse, _ui.Down, _ui.Pressed, _ui.Double, _lastInput) = (at, true, true, message == WM_LBUTTONDBLCLK, Qpc.Now);
                Repaint();
                return 0;
            case WM_LBUTTONUP:
                (_ui.Mouse, _ui.Down, _ui.Released) = (at, false, true);
                ReleaseCapture();
                Repaint();
                return 0;
            case WM_CAPTURECHANGED:
                if (_ui.Down) { (_ui.Down, _ui.Released) = (false, true); Repaint(); }
                return 0;
            case WM_MOUSEWHEEL:
                int* point = stackalloc int[2] { (short)l, (short)(l >> 16) };
                ScreenToClient(Handle, point);
                int turned = (short)(w >> 16);
                // Un touchpad manda decine di passi per fotogramma: si sommano, e si ridisegna una volta sola.
                (_ui.Mouse, _ui.Wheel, _ui.Smooth, _lastInput, Dirty) = (new(point[0], point[1]), _ui.Wheel + turned / 120f, turned % 120 != 0, Qpc.Now, true);
                return 0;
            case WM_CHAR when _ui.Focus != 0 || _ui.PopupOpen: if (!_ui.Control) { _ui.Typed = ((char)w).ToString(); Repaint(); } return 0;
            case WM_SETCURSOR when (l & 0xFFFF) == 1: SetCursor(LoadCursorW(0, _cursor == 0 ? 32512 : _cursor)); return 1;
            case WM_KEYDOWN:
                // Un tasto ancora giù da quando suonava il brano di prima non deve regolare quello nuovo: si aspetta che venga premuto di nuovo.
                if (_stale && (l >> 30 & 1) == 0) _pressed.Add((int)w);
                if (_stale && !_pressed.Contains((int)w)) return 0;
                return Press((int)w) ? 0 : null;
            // Passando a un altro programma un menu aperto si chiude; una finestra di scelta di Strofa, invece, gli appartiene.
            case WM_ACTIVATE when (w & 0xFFFF) == 0 && (l == 0 || GetWindow(l, 4) != Handle): if (_ui.PopupOpen) { _ui.ClosePopup(); _ui.Focus = 0; Dirty = true; } return null;
        }
        return null;
    }

    /// <summary>Attiva un controllo per conto di un lettore dello schermo: dove si vede si clicca, altrimenti lo si porta in vista.</summary>
    void Act(Node node)
    {
        if (Array.Find([.. _ui.Nodes], n => n.Id == node.Id && n.Name == node.Name) is not { Name: not null } now) return;
        if (now.Box.W <= 0) { _ui.Go(now.Id); _ui.Ring = true; Repaint(); return; }
        _ui.Mouse = new(now.Box.X + now.Box.W / 2, now.Box.Y + now.Box.H / 2);
        (_ui.Down, _ui.Pressed) = (true, true);
        Repaint();
        (_ui.Down, _ui.Released) = (false, true);
        Repaint();
        _ui.Mouse = new(-1000, -1000);
        Dirty = true;
    }

    /// <summary>Porta la tastiera su un controllo e lo fa vedere.</summary>
    void Reach(Node node)
    {
        if (node.Role == Role.Edit) _ui.Write(node.Id); else _ui.Go(node.Id);
        (_ui.Ring, Dirty) = (true, true);
    }

    bool Press(int key)
    {
        _lastInput = Qpc.Now;
        bool popup = _ui.PopupOpen;
        if (_ui.Focus != 0)
        {
            // Mentre si scrive nessun tasto arriva al brano.
            if (_ui.Control && key == 'V') _ui.Typed = PasteText(Handle)?.ReplaceLineEndings(" ") ?? "";
            else if (key is Keys.Tab or Keys.Enter or Keys.Esc or (>= Keys.PageUp and <= Keys.Down) or Keys.Delete || _ui.Control && key == 'A') (_ui.Key, _ui.Used) = (key, false);
            else return true;
            Repaint();
            // Una casella dentro un riquadro: Esc chiude il riquadro, se non se n'è già occupato lui.
            if (popup && key == Keys.Esc && !_ui.Used && _ui.PopupOpen) { _ui.ClosePopup(); (_ui.Focus, Dirty) = (0, true); }
            return true;
        }
        if (Qpc.Now < _deafUntil) { _deafUntil = Qpc.Now + 1; return true; }
        // Prima il controllo attivo o il riquadro aperto; ciò che non usano può essere una scorciatoia.
        if (!_ui.Control && (popup || _ui.At != 0 || key is Keys.Tab or (>= Keys.PageUp and <= Keys.Home)))
        {
            (_ui.Key, _ui.Used) = (key, false);
            Repaint();
            if (_ui.Used) return true;
            if (popup) { if (key == Keys.Esc && _ui.PopupOpen) { _ui.ClosePopup(); Dirty = true; } return true; }
        }
        if (key == Keys.Esc && _tap == null && _ui.Ring) { _ui.Ring = false; Dirty = true; return true; }
        if (_section == Section.Start) return false;      // qui non c'è un brano aperto: i suoi tasti non fanno nulla
        if (Current == null) return false;
        if (_section != Section.Settings || _page == Page.Overlay)
        {
            if (_ui.Control && key == 'Z') { if (_ui.Shift) Redo(); else Undo(); return true; }
            if (_ui.Control && key == 'Y') { Redo(); return true; }
        }
        if (_ui.Control && key == 'S') { if (!IsDemo) _app.KeepSong(Song); return true; }
        if (_tap != null)
        {
            if (key == Keys.Esc) { StopTapping(false); return true; }
            if (key is Keys.Enter or Keys.Space) { Tap(); return true; }
        }
        if (key == Keys.Delete && _key != null) { DeleteKey(); return true; }
        if (_ui.Control || _section is not (Section.Look or Section.Editor) && key != Keys.Space) return false;
        if (key == Keys.Space) _view = View.Live;
        bool known = _app.Key(key, IsDemo ? null : Song);
        Dirty |= known;
        return known;
    }

    public void Dispose()
    {
        SettleTaps(_tap?.Song);
        CloseSong();
        if (_demo != null && _app.Settings.AutoSave) _app.Leave(_demo);
        _access.Dispose();
        _renderer.Dispose();
        _painter.Dispose();
        foreach (var texture in new[] { _panel, _past, _preview, _left }) texture?.Dispose();
        _white.Dispose();
        _ground.Dispose();
        _surface.Dispose();
        if (Handle != 0) { var handle = Handle; Handle = 0; DestroyWindow(handle); }
    }
}
