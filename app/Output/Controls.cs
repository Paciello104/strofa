using System.Numerics;
using Strofa.Native;
using Strofa.Render;
using Strofa.Studio;
using Strofa.Sync;
using static Strofa.Native.Win32;

namespace Strofa.Output;

/// <summary>
/// I comandi sopra il visualizzatore, per chi non conosce i tasti. Compaiono appena si muove il mouse o si preme un tasto e se ne vanno da soli,
/// ma mai mentre li si usa. Stanno solo in quella finestra: overlay e uscita per OBS non li hanno.
/// Quando non c'è musica qui si scrive anche che cosa fare.
/// </summary>
sealed unsafe class Controls : IDisposable
{
    public const double Linger = 2.5;                     // secondi senza toccare nulla prima di sparire

    readonly App _app;
    readonly Gpu _gpu;
    readonly OutputWindow _window;
    readonly Painter _painter;
    readonly Ui _ui;
    readonly Access _access;
    Texture? _sheet;
    Box _region, _bar;                                    // la parte di finestra su cui si disegna; dove stanno i comandi
    double _touched = -100;
    float _alpha;
    double _last;
    bool _dirty = true, _painting, _hidden, _held;
    string? _calm;
    bool _tracking;                                       // Windows avviserà quando il mouse esce
    int _at = int.MinValue;                               // ultimo posto del mouse: Windows ripete il messaggio anche a mouse fermo

    internal Ui Ui => _ui;
    /// <summary>Quanto si vedono i comandi, da 0 a 1.</summary>
    internal float Alpha => _alpha;
    internal Box Region => _region;

    public Controls(App app, Gpu gpu, TextEngine text, OutputWindow window)
    {
        (_app, _gpu, _window) = (app, gpu, window);
        _painter = new Painter(text);
        _ui = new Ui(_painter) { S = GetDpiForWindow(window.Handle) / 96f };
        _access = new Access(window.Handle, "Strofa, visualizzatore", _ui, node => app.Post(() => Act(node)),
            node => app.Post(() => { Touch(); _ui.Go(node.Id); _ui.Ring = true; Repaint(); }));
        _ui.Failed = error => app.Notify("Non riuscito: " + Profiles.Store.Explain(error));
        Preferred();
    }

    public void Preferred()
    {
        _ui.Calm = _app.Settings.Calm || Preferences.Contrast;
        _painter.Theme = Preferences.Contrast ? Ink.Themed(Preferences.Colors) : null;
        _dirty = true;
    }

    public void Refresh() => _dirty = true;
    public void Resize() { _ui.S = GetDpiForWindow(_window.Handle) / 96f; _ui.ClosePopup(); _dirty = true; }

    /// <summary>Vero se qualcuno li sta usando: il mouse ci sta sopra, un elenco è aperto, la tastiera è su uno di loro.</summary>
    bool Busy => _ui.PopupOpen || _ui.Ring && _ui.At != 0 || _ui.Down || _held || _alpha > 0 && _bar.Has(_ui.Mouse);
    /// <summary>Senza musica e con il collegamento spento l'unico modo di andare avanti è un comando: resta in vista.</summary>
    bool Needed => _calm != null && _app.Listening == Listening.Off;
    bool Wanted(double now) => Needed || now - _touched < Linger || Busy;

    /// <summary>Un giro del ciclo: vero se la finestra va ridisegnata per i comandi.</summary>
    public bool Attend(double now)
    {
        string? calm = _app.Song != null ? null : _app.Listening switch
        {
            Listening.Off => "Il collegamento con Spotify è spento.\nRiaccendilo, o apri un file audio",
            Listening.Found or Listening.File => null,    // il brano sta arrivando
            _ => "Avvia un brano su Spotify o apri un file audio",
        };
        if (calm != _calm) (_calm, _dirty) = (calm, true);
        bool wanted = Wanted(now);
        float goal = wanted ? 1 : 0, passed = (float)Math.Clamp(now - _last, 0, .05);
        _last = now;
        // Compaiono subito, se ne vanno piano.
        if (_alpha != goal) { _alpha = _ui.Calm || goal == 1 ? goal : Math.Max(0, _alpha - passed / .2f); _dirty = true; if (_alpha == 0) { _ui.ClosePopup(); _ui.Leave(); } }
        if (!wanted && !_hidden && _window.Fullscreen && Inside()) { _hidden = true; SetCursor(0); }
        return _dirty || _ui.Moving || _ui.TipAt > 0 && now >= _ui.TipAt;
    }

    /// <summary>Secondi al prossimo momento in cui cambia qualcosa da solo.</summary>
    public double Wait(double now) => _dirty || _ui.Moving || _alpha is > 0 and < 1 ? 0 : _alpha > 0 && !Busy && !Needed ? Math.Max(.01, _touched + Linger - now) : _ui.TipAt > 0 ? Math.Max(0, _ui.TipAt - now) : Rhythm.Forever;

    bool Inside() { int* point = stackalloc int[2]; GetCursorPos(point); return WindowFromPoint((uint)point[0] | (long)point[1] << 32) == _window.Handle; }

    void Touch() { (_touched, _dirty) = (Qpc.Now, true); if (_hidden) { _hidden = false; if (Inside()) SetCursor(LoadCursorW(0, 32512)); } _app.Wake(); }

    // ------------------------------------------------------------ disegno

    /// <summary>Disegna i comandi sopra il fotogramma già pronto.</summary>
    public void Draw(void* target, int width, int height)
    {
        if (_alpha <= 0 && _calm == null) { _dirty = false; return; }
        if (_dirty || _ui.Moving || _ui.TipAt > 0) Paint(width, height);
        _gpu.SetTarget(target, (int)_region.W, (int)_region.H, (int)_region.X, (int)_region.Y);
        _gpu.SetConstants(new FrameConstants { Bloom = _calm != null ? 1 : _alpha });
        _gpu.SetTexture(5, _sheet);
        _gpu.Draw(Pass.Fade);
        _gpu.SetTexture(5, null);
    }

    void Paint(int width, int height)
    {
        _painting = true;
        try
        {
            float s = _ui.S;
            // Bastano i comandi e lo spazio di un elenco aperto; con il messaggio al centro serve tutta la finestra.
            float w = _calm != null ? width : Math.Min(width, MathF.Round(1000 * s)), h = _calm != null ? height : Math.Min(height, MathF.Round(320 * s));
            var region = new Box(MathF.Floor((width - w) / 2), height - h, w, h);
            if (region != _region) { _ui.Mouse += new Vector2(_region.X - region.X, _region.Y - region.Y); _region = region; }
            _access.Origin = new(_region.X, _region.Y);
            if (_sheet?.Width != (int)w || _sheet.Height != (int)h) { _sheet?.Dispose(); _sheet = _gpu.CreateTexture((int)w, (int)h, Format.Bgra8); }
            _painter.Allow();
            _ui.Tick(Qpc.Now);
            for (int pass = 0; pass < 3; pass++)
            {
                _dirty = false;
                _painter.Begin(_gpu, _sheet);
                _ui.Begin(w, h);
                if (_calm != null) Message(w, h);
                if (_alpha > 0) Bar(w, h); else _bar = default;
                _ui.End(w, h);
                _painter.End();
                if (!_ui.Again) break;
            }
            _access.Announce();
        }
        finally { _painting = false; }
    }

    void Message(float w, float h)
    {
        float s = _ui.S, size = Math.Clamp(h / s * .026f, 16, 26), row = size * 1.45f * s;
        var lines = _ui.Wrap(_calm!, Painter.Regular, size * s, Math.Min(w - 48 * s, 640 * s));
        float y = h * .46f - lines.Length * row / 2;
        foreach (var line in lines) { _ui.Label(new(24 * s, y, w - 48 * s, row), line, 0xFFD6D8DD, size, .5f); y += row; }
    }

    void Bar(float w, float h)
    {
        float s = _ui.S, side = 40 * s, gap = 4 * s;
        var displays = Displays.All;
        var here = Displays.Of(_window.Handle);
        var player = _app.Player;
        var items = new List<(string Text, string Icon, Action Do, bool Menu)> { ("Torna al pannello", Icon.Panel, () => _app.SetStudio(true), false) };
        if (Needed) items.Add(("Riaccendi il collegamento", Icon.Music, () => _app.SetSpotify(true), false));
        if (_calm != null) items.Add(("Apri file audio", Icon.Open, () => _app.Dialog("Scegli un file audio", Tray.AudioFiles, path => _app.OpenAudio(path)), false));
        if (player.Track != null) items.Add((player.Playing ? "Pausa" : "Riproduci", player.Playing ? Icon.Pause : Icon.Play, _app.TogglePlay, false));
        if (displays.Count > 1) items.Add(("Cambia schermo", Icon.Move, () => { }, true));
        items.Add((_window.Fullscreen ? "Riduci a finestra" : "Schermo intero", _window.Fullscreen ? Icon.Window : Icon.Full, _app.ToggleFullscreen, false));
        items.Add(("Chiudi visualizzatore", Icon.Close, () => _app.Post(() => _app.SetVisible(OutputKind.Visualizer, false)), false));

        // Con le parole se ci stanno; altrimenti restano le icone, con il nome nel suggerimento.
        float Wide(string text) => MathF.Ceiling(_ui.Wide(text)) + 52 * s;
        bool words = items.Sum(i => Wide(i.Text) + gap) + gap < w - 32 * s;
        float total = items.Sum(i => (words ? Wide(i.Text) : side) + gap) + gap;
        _bar = new(MathF.Round((w - total) / 2), h - side - 2 * gap - Math.Min(24 * s, h * .06f), total, side + 2 * gap);
        _painter.Fill(_bar, 0xF21A1B1E, 9 * s);
        _painter.Stroke(_bar, Ink.Edge, 9 * s);
        float x = _bar.X + gap;
        foreach (var (text, icon, act, menu) in items)
        {
            var box = new Box(x, _bar.Y + gap, words ? Wide(text) : side, side);
            x = box.Right + gap;
            if (menu)
            {
                int id = Ui.Id("cambia schermo");
                _ui.Tell(id, Role.Combo, text, box, value: here.Name);
                _ui.See(text, box);
                if (_ui.Opener(id, box, words ? null : text)) _ui.Do(() => _ui.List(id, box, [.. displays.Select(d => (d.Name, d.About))], displays.FindIndex(d => d.Id == here.Id), i => _app.Post(() => _app.StartVisualizer(displays[i])), new(8 * s, 8 * s, w - 16 * s, h - 16 * s), 280 * s));
                if (_ui.Over(box) || _ui.OpenedBy(id)) _painter.Fill(box, _ui.Surface(id, box, Ink.Panel), 6 * s);
                _ui.Glyph(box with { X = box.X + (words ? 14 * s : 0), W = words ? 16 * s : side }, icon, Ink.Text);
                if (words) _ui.Letter(box with { X = box.X + 38 * s, W = box.W - 40 * s }, text);
            }
            else if (words ? _ui.Button(box, text, icon: icon, quiet: true) : _ui.IconButton(box, icon, text, ink: Ink.Text)) _ui.Do(act);
        }
    }

    // ------------------------------------------------------------ messaggi

    void Repaint() { if (!_painting) { Paint(_window.Width, _window.Height); _window.Dirty = true; } }

    void Act(Node node)
    {
        if (_ui.Nodes.Find(n => n.Id == node.Id && n.Name == node.Name) is not { Name: not null, Box.W: > 0 } now) return;
        Touch();
        _ui.Mouse = new(now.Box.X + now.Box.W / 2, now.Box.Y + now.Box.H / 2);
        (_ui.Down, _ui.Pressed) = (true, true);
        Repaint();
        (_ui.Down, _ui.Released) = (false, true);
        Repaint();
        _ui.Mouse = new(-1000, -1000);
    }

    /// <summary>Restituisce nullo se il messaggio non riguarda i comandi.</summary>
    public nint? Input(uint message, nint w, nint l)
    {
        if (_painting) return null;
        var at = new Vector2((short)l - _region.X, (short)(l >> 16) - _region.Y);
        bool over = _alpha > 0 && (_bar.Has(at) || _ui.Popup?.Has(at) == true);
        _ui.Control = GetKeyState(0x11) < 0; _ui.Shift = GetKeyState(0x10) < 0;
        switch (message)
        {
            // Un lettore dello schermo non muove il mouse: basta che arrivi qui, e i comandi compaiono.
            case WM_GETOBJECT: if (_access.Answer(w, l) is not { } answer) return null; Touch(); return answer;
            case WM_MOUSEMOVE:
                if ((int)l == _at) return 0;
                if (!_tracking) _tracking = TrackLeave(_window.Handle);
                bool first = _at == int.MinValue;
                (_at, _ui.Mouse) = ((int)l, at);
                if (!first) Touch(); else _dirty = true;  // la finestra è comparsa sotto un mouse fermo: nessuno li ha chiesti
                return 0;
            case WM_MOUSELEAVE:
                // Uscito passando sopra un comando: se lo si credesse ancora lì, i comandi non sparirebbero più.
                _tracking = false;
                if (!_held) (_ui.Mouse, _at, _dirty) = (new(-1000, -1000), int.MaxValue, true);
                return 0;
            case WM_LBUTTONDOWN or WM_LBUTTONDBLCLK when over || _ui.PopupOpen:
                Touch();
                SetCapture(_window.Handle);
                (_ui.Mouse, _ui.Down, _ui.Pressed, _ui.Double, _held) = (at, true, true, message == WM_LBUTTONDBLCLK, true);
                Repaint();
                return 0;
            case WM_LBUTTONUP when _held:
                Touch();
                (_ui.Mouse, _ui.Down, _ui.Released, _held) = (at, false, true, false);
                ReleaseCapture();
                Repaint();
                return 0;
            case WM_CAPTURECHANGED:
                if (_ui.Down) { (_ui.Down, _ui.Released, _held) = (false, true, false); Repaint(); }
                return 0;
            case WM_SETCURSOR when (l & 0xFFFF) == 1: SetCursor(_hidden ? 0 : LoadCursorW(0, _ui.Cursor == 0 ? 32512 : _ui.Cursor)); return 1;
            case WM_KEYDOWN:
                Touch();
                int key = (int)w;
                _alpha = 1;
                if (key == Keys.Esc)
                {
                    if (_ui.PopupOpen) { _ui.ClosePopup(); return 0; }
                    if (!_window.Fullscreen && _ui.Ring) { _ui.Ring = false; return 0; }
                    return null;
                }
                if (key != Keys.Tab && !_ui.PopupOpen && !(_ui.Ring && _ui.At != 0)) return null;
                (_ui.Key, _ui.Used) = (key, false);
                Repaint();
                return _ui.Used || _ui.PopupOpen ? 0 : null;
        }
        return null;
    }

    public void Dispose() { _access.Dispose(); _sheet?.Dispose(); _painter.Dispose(); }
}
