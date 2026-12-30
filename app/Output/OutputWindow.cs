using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Studio;
using static Strofa.Native.Win32;

namespace Strofa.Output;

enum OutputKind { Visualizer, Overlay, Obs }

/// <summary>Una finestra di uscita con la propria superficie trasparente. Visualizzatore, overlay e OBS differiscono solo per le opzioni.</summary>
sealed unsafe class OutputWindow : IDisposable
{
    readonly SceneRenderer _renderer;
    readonly Surface _surface;
    readonly Settings _settings;
    Rect _restore;                                        // dove torna uscendo dallo schermo intero
    bool _maximized;                                      // e se era ingrandita
    int _moving;                                          // vero mentre la sposta il programma, non l'utente

    public OutputKind Kind { get; }
    public nint Handle { get; private set; }
    public bool Dirty { get; set; } = true;
    public bool Unlocked { get; private set; }
    public bool Fullscreen { get; private set; }
    public SceneRenderer Renderer => _renderer;
    /// <summary>I comandi sopra la scena: solo nel visualizzatore.</summary>
    public Controls? Controls { get; set; }
    /// <summary>Vero mentre la sposta il programma: la misura proposta da Windows cambiando schermo non va seguita.</summary>
    public bool Moving => _moving > 0;
    public int Width => _surface.Width;
    public int Height => _surface.Height;

    public RenderOptions Options => Kind switch
    {
        OutputKind.Visualizer => new(true, false, true),
        OutputKind.Overlay => new(false, true, true, EditFrame: Unlocked),
        _ => new(_settings.ObsBackground, false, true, LinearAlpha: true),
    };

    public OutputWindow(Gpu gpu, TextEngine text, Settings settings, OutputKind kind, Rect place)
    {
        _settings = settings;
        _renderer = new SceneRenderer(gpu, text);
        Kind = kind;
        var (style, extended, title) = kind switch
        {
            OutputKind.Visualizer => (WS_OVERLAPPEDWINDOW, 0u, "Strofa · visualizzatore"),
            // Un overlay che non riceve mai mouse, tastiera o attivazione.
            OutputKind.Overlay => (WS_POPUP, WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, "Strofa · overlay"),
            // Non è una finestra "strumento", altrimenti OBS non la elenca.
            _ => (WS_POPUP, WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE, ObsTitle),
        };
        Handle = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP | extended, App.WindowClassName, title, style, place.Left, place.Top, place.Width, place.Height, 0, 0, GetModuleHandleW(0), 0);
        if (Handle == 0) throw new InvalidOperationException("Finestra non creata: errore " + Marshal.GetLastPInvokeError());
        if ((extended & WS_EX_LAYERED) != 0) SetLayeredWindowAttributes(Handle, 0, 255, 2);
        _surface = new Surface(gpu, Handle);
        if (kind == OutputKind.Visualizer)
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, &dark, 4);
            DragAcceptFiles(Handle, true);
        }
        if (kind == OutputKind.Overlay) { UpdateCapture(); Asleep = true; }        // comparirà con la prima cosa da mostrare
    }

    public const string ObsTitle = "Strofa · uscita OBS";

    /// <summary>Con "solo sul desktop" Windows esclude l'overlay da qualsiasi cattura dello schermo. Nessun accesso ad altri programmi.</summary>
    public bool UpdateCapture()
    {
        const uint Visible = 0, ExcludeFromCapture = 0x11;
        return SetWindowDisplayAffinity(Handle, _settings.OverlayCapture == OverlayCapture.DesktopOnly ? ExcludeFromCapture : Visible);
    }

    public void Show()
    {
        const int Normal = 1, Maximized = 3, WithoutActivation = 4;
        ShowWindow(Handle, Kind != OutputKind.Visualizer ? WithoutActivation : _maximized && !Fullscreen ? Maximized : Normal);
    }

    /// <summary>Riporta la finestra davanti alle altre, anche se era ridotta a icona.</summary>
    public void Raise()
    {
        const int Restore = 9;
        if (IsIconic(Handle)) ShowWindow(Handle, Restore);
        SetForegroundWindow(Handle);
    }

    public bool Hidden => IsIconic(Handle);

    /// <summary>L'overlay non ha niente da mostrare e il programma ha tolto la finestra dallo schermo. Torna da sé, senza passare davanti a chi sta lavorando.</summary>
    public bool Asleep
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            const int Hide = 0;
            if (value) ShowWindow(Handle, Hide); else Show();
        }
    }

    public void Resize() { if (_surface.Resize()) Dirty = true; }

    public void Render(in FrameInput frame)
    {
        _renderer.Render(frame, _surface.Back, Width, Height, Options);
        Controls?.Draw(_surface.Back, Width, Height);
        _surface.Present();
        Dirty = false;
    }

    /// <summary>L'overlay: disegna il fotogramma che <see cref="SceneRenderer.Compose"/> ha appena calcolato.</summary>
    public void Paint(in FrameInput frame)
    {
        _renderer.Paint(frame, _surface.Back, Options);
        _surface.Present();
        Dirty = false;
    }

    // ------------------------------------------------------------ comportamento

    /// <summary>Overlay sbloccato: riceve il mouse per essere spostato e ridimensionato, e mostra una cornice.</summary>
    public void SetUnlocked(bool unlocked)
    {
        Unlocked = unlocked;
        nint style = GetWindowLongPtrW(Handle, GWL_EXSTYLE);
        SetWindowLongPtrW(Handle, GWL_EXSTYLE, unlocked ? style & ~(nint)WS_EX_TRANSPARENT : style | (nint)WS_EX_TRANSPARENT);
        SetWindowPos(Handle, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        Dirty = true;
    }

    /// <summary>Riempie uno schermo oppure torna una finestra. Se era già a schermo intero passa all'altro schermo senza uscirne.</summary>
    public void Fill(Display display)
    {
        if (!Fullscreen) (_restore, _maximized) = StudioWindow.PlaceOf(Handle);
        Fullscreen = true;
        const int Restore = 9;
        _moving++;
        if (IsIconic(Handle)) ShowWindow(Handle, Restore);
        _moving--;
        Style(WS_POPUP);
        Move(display.Area);
    }

    /// <param name="to">Dove diventare una finestra. Nullo: dov'era prima.</param>
    public void Shrink(Rect? to = null)
    {
        if (!Fullscreen) return;
        Fullscreen = false;
        if (to is { } place) (_restore, _maximized) = (place, false);
        Style(WS_OVERLAPPEDWINDOW);
        Move(_restore);
        const int Maximize = 3;
        if (_maximized && Shown) ShowWindow(Handle, Maximize);
    }

    /// <summary>Il posto da finestra, senza mostrarla né cambiarle stato: serve prima di aprirla.</summary>
    public void Arrange(Rect place, bool maximized) { (_restore, _maximized) = (place, maximized); if (!Fullscreen) Move(place); }

    /// <summary>Sposta la finestra, togliendola prima dallo stato ingrandito.</summary>
    public void Settle(Rect place, bool maximized)
    {
        const int Restore = 9, Maximize = 3;
        if (Fullscreen) { (_restore, _maximized) = (place, maximized); return; }
        _moving++;
        if (IsZoomed(Handle) || IsIconic(Handle)) ShowWindow(Handle, Restore);
        _moving--;
        Move(place);
        _maximized = maximized;
        if (maximized) ShowWindow(Handle, Maximize);
    }

    bool Shown => ((uint)GetWindowLongPtrW(Handle, GWL_STYLE) & WS_VISIBLE) != 0;
    void Style(uint style) => SetWindowLongPtrW(Handle, GWL_STYLE, (nint)(style | (Shown ? WS_VISIBLE : 0)));

    public void Move(Rect to)
    {
        _moving++;
        SetWindowPos(Handle, 0, to.Left, to.Top, to.Width, to.Height, SWP_NOZORDER | SWP_FRAMECHANGED | SWP_NOACTIVATE);
        // Passando a uno schermo con un altro ingrandimento Windows può correggere la misura: la si riporta a quella voluta.
        Rect now;
        if (GetWindowRect(Handle, &now) && (now.Width, now.Height) != (to.Width, to.Height)) SetWindowPos(Handle, 0, to.Left, to.Top, to.Width, to.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        _moving--;
    }

    /// <summary>Posizione da ricordare: a schermo intero vale quella precedente.</summary>
    public Rect Place => Kind != OutputKind.Visualizer ? Now : Fullscreen ? _restore : StudioWindow.PlaceOf(Handle).Place;
    public bool Maximized => Fullscreen ? _maximized : IsZoomed(Handle) || StudioWindow.PlaceOf(Handle).Maximized;
    /// <summary>Dove si trova davvero adesso.</summary>
    public Rect Now { get { Rect rect; GetWindowRect(Handle, &rect); return rect; } }
    /// <summary>Come <see cref="Now"/>, ma ridotta a icona vale il posto in cui tornerà: Windows intanto la tiene in un angolo che non è di nessuno.</summary>
    public Rect Where => Hidden ? StudioWindow.PlaceOf(Handle).Place : Now;

    /// <summary>Zona sotto il mouse per l'overlay sbloccato: bordi per ridimensionare, resto per spostare.</summary>
    public nint HitTest(int x, int y)
    {
        const int Edge = 12;
        Rect rect;
        GetWindowRect(Handle, &rect);
        int column = x < rect.Left + Edge ? 0 : x >= rect.Right - Edge ? 2 : 1, row = y < rect.Top + Edge ? 0 : y >= rect.Bottom - Edge ? 2 : 1;
        ReadOnlySpan<byte> zones = [13, 12, 14, 10, 2, 11, 16, 15, 17];
        return zones[row * 3 + column];
    }

    public void Dispose()
    {
        Controls?.Dispose();
        _renderer.Dispose();
        _surface.Dispose();
        if (Handle != 0) { DestroyWindow(Handle); Handle = 0; }
    }
}
