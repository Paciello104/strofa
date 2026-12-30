using Strofa.Lyrics;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Remote;
using static Strofa.Native.Win32;

namespace Strofa.Output;

/// <summary>Icona nell'area di notifica e menu con i comandi più usati. Tutto il resto è nel pannello.</summary>
sealed unsafe class Tray : IDisposable
{
    public const string AudioFiles = "File audio|*.mp3;*.flac;*.wav;*.m4a;*.aac;*.wma;*.ogg;*.opus|Tutti i file|*.*";

    readonly App _app;
    readonly List<Action> _actions = [];
    TrayIcon _icon;

    public nint Window { get; }

    public Tray(App app, string name)
    {
        _app = app;
        Window = CreateWindowExW(WS_EX_TOOLWINDOW, App.WindowClassName, name, WS_POPUP, 0, 0, 0, 0, 0, 0, GetModuleHandleW(0), 0);
        _icon = new TrayIcon { Size = (uint)sizeof(TrayIcon), Window = Window, Id = 1, Flags = 1 | 2 | 4, Callback = WM_TRAY, Icon = LoadIconW(GetModuleHandleW(0), 32512) };
        fixed (char* tip = _icon.Tip) "Strofa".CopyTo(new Span<char>(tip, 128));
        Add();
    }

    /// <summary>Mette l'icona accanto all'orologio; anche quando Esplora risorse riparte e l'ha dimenticata.</summary>
    public void Add() { fixed (TrayIcon* icon = &_icon) Shell_NotifyIconW(0, icon); }

    public void ShowMenu()
    {
        _actions.Clear();
        var show = _app.Show;
        var player = _app.Player;
        var visualizer = _app.Find(OutputKind.Visualizer);
        var overlay = _app.Find(OutputKind.Overlay);
        nint menu = CreatePopupMenu();

        Label(menu, show == null ? "Nessun brano" : show.Artist.Length > 0 ? $"{show.Title} — {show.Artist}" : show.Title);
        if (show != null) Label(menu, Status(_app, _app.Song!));
        Line(menu);
        Item(menu, "Apri Strofa", () => _app.SetStudio(true));
        Item(menu, "Apri file audio…", () => _app.Dialog("Scegli un file audio", AudioFiles, path => _app.OpenAudio(path)));
        if (player.Track != null)
        {
            Item(menu, player.Playing ? "Pausa\tSpazio" : "Riproduci\tSpazio", _app.TogglePlay);
            Item(menu, "Chiudi il file", player.Close);
        }
        if (_app.Song is { } song)
        {
            Item(menu, "Salva aspetto per questo brano", () => _app.KeepSong(song));
            Item(menu, "Prova un altro aspetto", () => { song.Regenerate(); _app.Refresh(); });
            nint sync = CreatePopupMenu();
            Label(sync, $"Correzione di questo brano: {song.Profile.OffsetMs:+0;-0;0} ms");
            Item(sync, "Anticipa il testo di 50 ms\t+", () => _app.ShiftLyrics(50, song));
            Item(sync, "Ritarda il testo di 50 ms\t-", () => _app.ShiftLyrics(-50, song));
            Item(sync, "Azzera", () => _app.ShiftLyrics(0, song));
            AppendMenuW(menu, MF_POPUP, sync, "Sincronizzazione");
        }
        Line(menu);
        Item(menu, visualizer == null ? "Avvia visualizzatore" : "Mostra visualizzatore", () => _app.StartVisualizer());
        if (Displays.All is { Count: > 1 } displays)
        {
            nint screens = CreatePopupMenu();
            var where = _app.VisualizerScreen;
            foreach (var display in displays) Item(screens, $"{display.Name}\t{display.About}", () => _app.StartVisualizer(display), display.Id == where.Id);
            AppendMenuW(menu, MF_POPUP, screens, visualizer == null ? "Avvia su" : "Sposta su");
        }
        if (visualizer != null)
        {
            Item(menu, "Schermo intero\tF11", _app.ToggleFullscreen, visualizer.Fullscreen);
            Item(menu, "Chiudi visualizzatore", () => _app.SetVisible(OutputKind.Visualizer, false));
        }
        Line(menu);
        var wall = _app.Wallpaper;
        Item(menu, wall.On ? "Disattiva Wallpaper" : "Attiva Wallpaper", () => wall.Set(!wall.On), wall.On);
        if (wall.On) Item(menu, wall.Paused ? "Riprendi Wallpaper" : "Sospendi Wallpaper", () => wall.Hold(!wall.Paused)); else Label(menu, "Sospendi Wallpaper");
        Line(menu);
        Item(menu, "Overlay\tCtrl+Alt+O", () => _app.SetVisible(OutputKind.Overlay, overlay == null), overlay != null);
        Item(menu, "Sposta e ridimensiona l'overlay\tCtrl+Alt+L", _app.ToggleLock, overlay?.Unlocked == true);
        Item(menu, "Uscita per OBS", () => _app.SetVisible(OutputKind.Obs, _app.Find(OutputKind.Obs) == null), _app.Find(OutputKind.Obs) != null);
        if (_app.Screens is { On: true, Hub: { } hub } local)
        {
            nint net = CreatePopupMenu();
            Label(net, local.Server!.Address + "/mobile");
            Label(net, local.Server.Address + "/tv");
            // Un telefono si può autorizzare anche con il pannello chiuso: il simbolo ha un nome, da confrontare con quello sul telefono.
            foreach (var phone in hub.Devices.Where(d => d is { Role: Role.Phone, Standing: Standing.Asking }))
            {
                Line(net);
                Item(net, $"Autorizza il telefono con {phone.Symbol.Name}", () => hub.AnswerPhone(phone.Id, true));
                Item(net, $"Rifiuta {phone.Symbol.Name}", () => hub.AnswerPhone(phone.Id, false));
            }
            Line(net);
            Item(net, "Spegni", () => { local.Stop(); _app.Refresh(); });
            AppendMenuW(menu, MF_POPUP | MF_CHECKED, net, "Schermi in rete locale");
        }
        Line(menu);
        Item(menu, "Impostazioni", () => _app.OpenSettings());
        Item(menu, "Esci da Strofa", _app.Quit);

        int* point = stackalloc int[2];
        GetCursorPos(point);
        SetForegroundWindow(Window);                       // senza, il menu non si chiude cliccando altrove
        const uint ReturnCommand = 0x100, RightButton = 2;
        int choice = TrackPopupMenu(menu, ReturnCommand | RightButton, point[0], point[1], 0, Window, null);
        DestroyMenu(menu);
        if (choice > 0) _actions[choice - 1]();
    }

    /// <summary>Che cosa si sa del testo e quanto sono affidabili i suoi tempi.</summary>
    public static string Status(App app, SongSession song)
    {
        var lyrics = song.Lyrics;
        string from = song.HandMade ? "Testo con i tuoi tempi" : app.IsOnline(song) ? "Testo da LRCLIB" : "Testo dal file";
        if (Sync(lyrics) is { } sync) return from + ": " + sync;
        return song != app.Song ? "Nessun testo associato" : app.Search switch
        {
            SearchState.Searching => "Cerco il testo su LRCLIB…",
            SearchState.NotFound => "Nessun testo trovato su LRCLIB",
            SearchState.Instrumental => "Brano strumentale: lo confermano più schede di LRCLIB",
            SearchState.Ambiguous => "Risultato incerto: su LRCLIB c'è qualcosa di simile, ma non abbastanza sicuro da mostrarlo",
            SearchState.NoLength => "Il lettore non dice quanto dura il brano: senza la durata non si può scegliere il testo giusto su LRCLIB",
            SearchState.Failed => (app.SearchRetries ? "Errore di connessione, riprovo da solo: " : "Errore di connessione: ") + app.SearchProblem,
            _ => "Nessun testo associato",
        };
    }

    /// <summary>Che cosa segue il brano: frasi, parole, niente. Nullo se non c'è un testo.</summary>
    public static string? Sync(LyricSheet lyrics) => lyrics.Lines.Length > 0
        ? (lyrics.Lines.All(l => l.WordTiming == Timing.Exact) ? "frasi e parole a tempo" : lyrics.Lines.All(l => l.WordTiming == Timing.Estimated) ? "frasi a tempo, parole stimate" : "frasi a tempo, parole in parte stimate")
            + (lyrics.Pending.Length > 0 ? $", {lyrics.Pending.Length} ancora senza tempo" : "")
        : lyrics.Unsynced ? "senza tempi" : null;

    void Item(nint menu, string text, Action action, bool on = false)
    {
        _actions.Add(action);
        AppendMenuW(menu, MF_STRING | (on ? MF_CHECKED : 0), _actions.Count, Escape(text));
    }

    static void Label(nint menu, string text) => AppendMenuW(menu, MF_STRING | MF_GRAYED, 0, Escape(text));
    static void Line(nint menu) => AppendMenuW(menu, MF_SEPARATOR, 0, null);
    static string Escape(string text) => text.Replace("&", "&&");

    public void Dispose()
    {
        fixed (TrayIcon* icon = &_icon) Shell_NotifyIconW(2, icon);
        DestroyWindow(Window);
    }
}
