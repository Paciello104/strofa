using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Output;
using Strofa.Render;
using Strofa.Studio;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Come si muovono i comandi, che cosa succede agli schermi e che cosa si può fare senza mouse.</summary>
sealed unsafe partial class Panel
{
    [DllImport("user32.dll")] static extern nint SendMessageW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte* keys);

    float Down() => _studio.Ui.Offsets.Where(v => v > 0).DefaultIfEmpty().Max();

    /// <summary>Un fotogramma come nel programma vero: si aspetta il tempo di uno schermo a 60 Hz, poi si disegna.</summary>
    void Frame() { Thread.Sleep(15); Step(); }

    // ------------------------------------------------------------ 13: movimenti dei comandi

    void Moves(string audio)
    {
        _app.OpenAudio(audio); Step(1.2); _app.TogglePlay(); Step(.3);
        Section("Scorciatoie"); Fit(1200, 560); Step();
        using var small = _app.Gpu.CreateTexture(1200, 560, Format.Bgra8);
        Wheel(200);

        // Rotella: parte subito, arriva presto, si ferma dove deve. Un altro scatto non si mette in coda.
        _moving = true;
        int* zero = stackalloc int[2];
        void Turn(int delta) { int* at = stackalloc int[2]; Win32.ScreenToClient(_studio.Handle, at); _studio.Input(0x20A, delta << 16, (nint)((300 - at[1]) << 16 | (700 - at[0]) & 0xFFFF)); }
        Turn(-120);
        var way = new List<float> { 0 }; var clock = Stopwatch.StartNew(); double arrived = 0;
        for (int i = 0; i < 30; i++) { Frame(); way.Add(Down()); if (arrived == 0 && way.Count > 2 && way[^1] == way[^2]) arrived = clock.Elapsed.TotalMilliseconds; }
        float notch = way[^1], most = way.Zip(way.Skip(1), (a, b) => b - a).Max();
        _checks.That(way[1] > 0 && notch > 60 && most < notch * .6f && way.Zip(way.Skip(1), (a, b) => b >= a).All(x => x), $"Rotella: uno scatto vale {notch:0} punti, si muove dal primo fotogramma ({way[1]:0} punti) e nessun fotogramma ne fa più di {most:0} (prima: 90 in uno)");
        _checks.That(arrived is > 40 and < 330, $"Rotella: ferma dopo {arrived:0} ms");
        Turn(-120); Frame(); Frame(); Turn(120); Turn(120);
        float turned = Down(); Frame(); Frame();
        _checks.That(Down() < turned, "Rotella: cambiando verso a metà si torna subito indietro, senza finire il movimento di prima");
        for (int i = 0; i < 20; i++) Frame();
        _checks.That(Down() == 0, "Rotella: due scatti giù e due su riportano al punto di partenza");
        for (int i = 0; i < 12; i++) Turn(-120);
        for (int i = 0; i < 30; i++) Frame();
        float bottom = Down();
        Turn(-120); Frame(); Frame();
        _checks.That(bottom > notch && Down() == bottom, $"Scorrimento rapido: si ferma in fondo ({bottom:0} punti) senza rimbalzo");

        // Touchpad: tanti piccoli passi insieme costano un solo disegno, e si seguono così come sono.
        for (int i = 0; i < 20; i++) Turn(120);
        for (int i = 0; i < 30; i++) Frame();
        clock.Restart();
        for (int i = 0; i < 24; i++) Turn(-10);
        double before = clock.Elapsed.TotalMilliseconds;
        Step();
        _checks.That(before < 4 && Math.Abs(Down() - Math.Min(bottom, notch * 2)) < 3, $"Touchpad: 24 passi insieme tengono occupato il programma {before:0.0} ms prima di poter disegnare (prima: 154.7 ms), e lo scorrimento li segue tutti");
        Turn(240); for (int i = 0; i < 30; i++) Frame();

        // Barra di scorrimento: resta sotto il punto in cui la si è presa, ovunque la si prenda e anche con il mouse fuori dalla finestra.
        foreach (float part in new[] { .04f, .5f, .96f })
        {
            Turn(1200); for (int i = 0; i < 20; i++) Frame(); Turn(-120); for (int i = 0; i < 20; i++) Frame();
            float at = Down(), top = _studio.Ui.Seen!.Values.Where(b => b.H > 0).Min(b => b.Y);
            var (thumb, room) = Thumb(at, bottom);
            Vector2 p = new(1195, thumb.Y + thumb.H * part);
            Send(0x200, p); Step(); Send(0x201, p); Step();
            float jumped = Math.Abs(Down() - at);
            Send(0x200, p + new Vector2(0, 20)); Step();
            float moved = Down() - at, wanted = Math.Min(20 / room * bottom, bottom - at);
            Send(0x200, new(-400, p.Y + 30)); Step();
            float outside = Down() - at, wide = Math.Min(30 / room * bottom, bottom - at);
            Send(0x202, new(-400, p.Y + 30)); Step(); Send(0x200, new(600, 300)); Step();
            _checks.That(jumped < .1f && Math.Abs(moved - wanted) < 2 && Math.Abs(outside - wide) < 2, $"Barra presa al {part * 100:0}%: presa ferma, salta di {jumped:0} punti; 20 punti di mouse la portano avanti di 20, e continua fuori dalla finestra (di {moved:0.0} e {outside:0.0}, attesi {wanted:0.0} e {wide:0.0})");
        }

        // Cursore: preso di lato non si muove; poi segue il mouse punto per punto.
        _moving = false; Fit(W, H); Section("Editor avanzato"); Click("Aspetto"); Click("Brano");
        if (Look("Dimensione") is { } title)
        {
            var bar = _studio.Ui.Seen!.Where(s => s.Key.StartsWith("cursore ")).Select(s => s.Value).Where(b => b.Y >= title.Y).MinBy(b => b.Y - title.Y);
            var q = Params.Of(P.Size); float unit = (q.Max - q.Min) / bar.W, start = Value(P.Size);
            Vector2 p = Knob(bar) + new Vector2(6, 0);
            Send(0x200, p); Send(0x201, p); Step();
            float still = Value(P.Size);
            Send(0x200, p + new Vector2(40, 0)); Step(); float a = Value(P.Size);
            Send(0x200, p + new Vector2(41, 0)); Step(); float b = Value(P.Size);
            Send(0x200, p + new Vector2(60, 300)); Step(); float c = Value(P.Size);
            Send(0x202, p + new Vector2(60, 300)); Step();
            _checks.That(still == start && Math.Abs(a - start - 40 * unit) < unit / 2 && Math.Abs(b - a - unit) < unit / 10 && Math.Abs(c - start - 60 * unit) < unit / 2, $"Cursore preso 6 punti di lato: resta a {still:0.000} (prima saltava), poi un punto di mouse vale sempre {unit:0.0000}");
            // Il valore di partenza: ci si ferma solo passandogli accanto, e una tacca dice dov'è.
            int stuck = 0; Vector2 from = Knob(bar), origin = new(bar.X + (start - q.Min) / (q.Max - q.Min) * bar.W, from.Y);
            Send(0x200, from); Send(0x201, from);
            for (int i = -20; i <= 20; i++) { Send(0x200, origin + new Vector2(i, 0)); Step(); if (Math.Abs(Value(P.Size) - start) < 1e-6) stuck++; }
            Send(0x202, origin); Step();
            _checks.That(stuck is >= 5 and <= 9, $"Cursore: si ferma sul valore di partenza per {stuck} punti, dove c'è la tacca");
            // Con le frecce un centesimo alla volta: anche i valori vicini a quello di partenza si raggiungono.
            Key(Keys.Right); float next = Value(P.Size); Key(Keys.Right);
            _checks.That(Math.Abs(next - start - .01f) < .0011f && Math.Abs(Value(P.Size) - next - .01f) < .0011f, $"Cursore: le frecce lo muovono di un centesimo ({start:0.00} → {next:0.00} → {Value(P.Size):0.00})");
        }

        // Il mouse che passa non sposta e non ingrandisce niente. Prima si lascia salvare la bozza: intanto nell'elenco dei brani compaiono i suoi comandi.
        Step(1.6);
        int seen = 0; var shifted = new List<string>();
        foreach (var view in new[] { "Stile", "Testo", "Editor avanzato", "Brani", "Preset", "Visualizzatore", "Qualità e movimento" })
        {
            Section(view); Send(0x200, new(5, H - 5)); Step();
            var rest = _studio.Ui.Nodes.ToArray();
            foreach (var node in rest)
            {
                if (node.Box.W <= 0) continue;
                Send(0x200, new(node.Box.X + node.Box.W / 2, node.Box.Y + node.Box.H / 2)); Step(); seen++;
                var now = _studio.Ui.Nodes;
                if (now.Count != rest.Length || rest.Where((r, i) => now[i].Box != r.Box).Any())
                {
                    int at = Enumerable.Range(0, Math.Min(now.Count, rest.Length)).FirstOrDefault(i => now[i].Box != rest[i].Box || now[i].Name != rest[i].Name, -1);
                    shifted.Add($"{view}: {node.Name} ({rest.Length} e {now.Count} comandi{(at < 0 ? "" : $"; «{rest[at].Name}» {rest[at].Box} diventa «{now[at].Name}» {now[at].Box}")})");
                }
            }
        }
        _checks.That(shifted.Count == 0 && seen > 150, $"Passaggio del mouse su {seen} comandi: nessuno si sposta, cresce o muove i vicini" + (shifted.Count > 0 ? ". NO: " + string.Join(", ", shifted.Take(6)) : ""));

        // Tra due viste una dissolvenza breve; un nuovo comando la interrompe invece di accodarsi.
        var past = typeof(StudioWindow).GetField("_past", BindingFlags.NonPublic | BindingFlags.Instance)!;
        _moving = true; Section("Impostazioni"); for (int i = 0; i < 20; i++) Frame();
        double Fade(Action start) { var w = Stopwatch.StartNew(); start(); while (past.GetValue(_studio) != null && w.Elapsed.TotalSeconds < 2) Frame(); return w.Elapsed.TotalMilliseconds; }
        double one = Fade(() => { Pick("Libreria", Role.Tab); }), many = Fade(() => { Pick("Personalizza", Role.Tab); Frame(); Pick("Libreria", Role.Tab); Frame(); Pick("Impostazioni", Role.Tab); });
        _checks.That(one is > 100 and < 260 && many < one + 120 && _studio.Section == Studio.Section.Settings, $"Cambio di vista: dissolvenza di {one:0} ms; tre cambi di fila finiscono in {many:0} ms, senza accodarsi");
        Pick("Libreria", Role.Tab);
        _checks.That(_studio.Section == Studio.Section.Library && _studio.Ui.Nodes.Exists(n => n.Name == "Brani"), "Cambio di vista: i comandi nuovi rispondono già dal primo fotogramma");
        _moving = false; Step();
        Fade(() => { }); Pick("Personalizza", Role.Tab);
        _checks.That(past.GetValue(_studio) == null, "Con il movimento ridotto la vista cambia subito");

        clock.Restart();
        Section("Editor avanzato"); clock.Restart();
        for (int i = 0; i < 60; i++) { _studio.Dirty = true; _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target); }
        Console.WriteLine($"       ridisegno del pannello nell'editor: {clock.Elapsed.TotalMilliseconds / 60:0.0} ms (prima: 3.0 ms)");

        (Box, float) Thumb(float at, float whole)
        {
            // Le stesse regole di chi la disegna: la barra sta a destra e occupa la parte di pagina che si vede.
            float top = 56, high = 560 - top;                     // sotto la barra in alto
            float size = Math.Max(32, high * high / (high + whole)), room = high - size - 4;
            return (new(1186, top + 2 + room * at / whole, 14, size), room);
        }
    }

    // ------------------------------------------------------------ 14: schermi e comandi sopra il visualizzatore

    void Monitors(string audio)
    {
        // Schermi finti, lontani da quelli veri: le finestre si aprono davvero, ma dove nessuno le vede.
        static Rect At(int x, int y, int w, int h) => new() { Left = x, Top = y, Right = x + w, Bottom = y + h };
        static Display Screen(string id, string name, Rect area, bool first = false) => new(id, name, area, area with { Bottom = area.Bottom - 48 }, first, 60);
        Display desk = Screen("a", "Scrivania", At(-14000, 0, 1920, 1080), true), wall = Screen("b", "Parete", At(-12080, 0, 2560, 1440)), third = Screen("c", "Terzo", At(-9520, 200, 1280, 720));
        void Screens(params Display[] now)
        {
            Displays.Pretend = () => [.. now.OrderBy(d => d.Area.Left)];
            Displays.Forget();
            SendMessageW(_studio.Handle, 0x7E, 0, 0);
            Step(.05);
        }
        OutputWindow? Window() => _app.Find(OutputKind.Visualizer);
        static bool Fits(Rect r, Rect into) => r.Left >= into.Left && r.Top >= into.Top && r.Right <= into.Right && r.Bottom <= into.Bottom;
        static bool Same(Rect a, Rect b) => (a.Left, a.Top, a.Right, a.Bottom) == (b.Left, b.Top, b.Right, b.Bottom);
        int windows() => ((System.Collections.ICollection)typeof(App).GetField("_windows", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_app)!).Count;
        const uint Move = 0x200, Press = 0x201, Release = 0x202, Twice = 0x203, KeyDown = 0x100;

        try
        {
            Win32.SetWindowPos(_studio.Handle, 0, desk.Area.Left + 200, 100, 1300, 800, 0x14); Win32.ShowWindow(_studio.Handle, 4);
            Screens(desk, wall);
            _app.OpenAudio(audio); Step(1.2);
            _checks.That(Window() == null && _app.VisualizerScreen.Id == "a", "Senza una scelta si usa lo schermo del pannello");
            _app.StartVisualizer(wall); Step(.1);
            _checks.That(Window() is { Fullscreen: true } first && Same(first.Now, wall.Area), "Scelto un altro schermo: si apre lì, a schermo intero");

            // I comandi: assenti finché nessuno li cerca, subito presenti con il mouse, via dopo due secondi e mezzo.
            var window = Window()!; var controls = window.Controls!;
            // I comandi compaiono anche quando un altro programma legge la finestra come fanno le tecnologie assistive: capita, e poi se ne vanno da soli.
            if (controls.Alpha > 0) { Console.WriteLine("       un altro programma sta leggendo le finestre: si aspetta che i comandi se ne vadano"); Step(3.4); }
            _checks.That(controls.Alpha == 0, "Appena aperto si vede solo la scena");
            nint Point(float x, float y) => (nint)((int)y << 16 | (int)x & 0xFFFF);
            void Tell(uint message, float x = 0, float y = 0, nint w = 0) => SendMessageW(window.Handle, message, w, Point(x, y));
            Tell(Move, 900, 500); Tell(Move, 905, 500); Step();
            _checks.That(controls.Alpha == 1, "Mouse mosso: i comandi compaiono al primo fotogramma");
            Step(2.2); float almost = controls.Alpha; Step(.7);
            _checks.That(almost == 1 && controls.Alpha == 0, $"Fermi da {Controls.Linger:0.0} secondi: i comandi se ne vanno");
            Box Of(string name) => controls.Ui.Nodes.Find(n => n.Name == name).Box;
            Vector2 Center(string name) { var b = Of(name); return new(b.X + b.W / 2 + controls.Region.X, b.Y + b.H / 2 + controls.Region.Y); }
            Tell(Move, 910, 500); Step();
            var back = Center("Torna al pannello");
            _checks.That(new[] { "Torna al pannello", "Pausa", "Cambia schermo", "Riduci a finestra", "Chiudi visualizzatore" }.All(t => Of(t).W > 60) && Of("Torna al pannello").W > 120, "Su uno schermo largo ogni comando ha il suo nome accanto all'icona, anche con un file audio aperto");
            Tell(Move, back.X, back.Y); Step(3);
            _checks.That(controls.Alpha == 1, "Con il mouse sopra restano, anche dopo tre secondi");

            // Un menu aperto li tiene in vista. Esc chiude prima il menu, poi lo schermo intero.
            var change = Center("Cambia schermo");
            Tell(Press, change.X, change.Y); Tell(Release, change.X, change.Y); Step();
            bool opened = controls.Ui.PopupOpen;
            Tell(Move, 900, 300); Step(3);
            _checks.That(opened && controls.Ui.PopupOpen && controls.Alpha == 1, "Con un menu aperto restano, anche con il mouse altrove");
            Tell(KeyDown, w: Keys.Esc); Step();
            bool closed = !controls.Ui.PopupOpen && window.Fullscreen;
            Tell(KeyDown, w: Keys.Esc); Step(.05);
            _checks.That(closed && !window.Fullscreen && Fits(window.Now, wall.Work), "Esc: prima chiude il menu, poi esce dallo schermo intero restando su quello schermo");
            Tell(KeyDown, w: 0x7A); Step(.05);
            _checks.That(window.Fullscreen && Same(window.Now, wall.Area), "F11 torna a schermo intero");
            // Con la tastiera: Tab entra nei comandi, che restano finché il fuoco è lì; Spazio è del comando, non del brano.
            Tell(KeyDown, w: Keys.Tab); Step(3);
            bool playing = _app.Player.Playing;
            _checks.That(controls.Alpha == 1 && controls.Ui.Ring && controls.Ui.At != 0, "Con la tastiera su un comando restano in vista");
            for (int i = 0; i < 12 && controls.Ui.Nodes.Find(n => n.Id == controls.Ui.At).Name != "Riduci a finestra"; i++) { Tell(KeyDown, w: Keys.Tab); Step(); }
            Tell(KeyDown, w: Keys.Space); Step(.05);
            _checks.That(!window.Fullscreen && _app.Player.Playing == playing, "Spazio su «Riduci a finestra» riduce la finestra e non mette in pausa il brano");
            controls.Ui.Leave();
            // Un doppio clic cambia lo schermo intero solo sulla scena, non sui comandi.
            Tell(Move, 400, 200); Tell(Move, 402, 200); Step();
            var bar = Center("Torna al pannello") + new Vector2(0, 0);
            var pause = Center("Pausa");
            Tell(Twice, pause.X, pause.Y); Tell(Release, pause.X, pause.Y); Step(.05);
            bool kept = !window.Fullscreen;
            Tell(Twice, 300, 200); Step(.05);
            _checks.That(kept && window.Fullscreen, "Doppio clic: sulla scena cambia lo schermo intero, sui comandi no");
            if (!_app.Player.Playing) _app.TogglePlay();

            // Overlay e uscita per OBS non hanno comandi: li disegna solo il visualizzatore.
            _app.SetVisible(OutputKind.Obs, true); _app.SetVisible(OutputKind.Overlay, true); Step(.1);
            _checks.That(_app.Find(OutputKind.Obs)!.Controls == null && _app.Find(OutputKind.Overlay)!.Controls == null, "Overlay e uscita per OBS non hanno mai comandi sopra la scena");
            _app.SetVisible(OutputKind.Obs, false); _app.SetVisible(OutputKind.Overlay, false);

            // Lo schermo si scollega: la finestra torna dove la si vede, il brano continua, e quando lo schermo torna ci torna anche lei.
            double heard = _app.Player.PositionAt(Qpc.Now);
            Screens(desk);
            _checks.That(windows() == 1 && !window.Fullscreen && Fits(window.Now, desk.Work), $"Scollegato lo schermo: il visualizzatore è in una finestra intera su quello rimasto ({window.Now.Width}×{window.Now.Height})");
            _checks.That(_app.Notice?.Text.Contains("Parete") == true && _app.Notice.Text.Contains("Scrivania"), "Un avviso dice quale schermo manca e dov'è finita la finestra");
            Step(.3);
            _checks.That(_app.Player.Playing && _app.Player.PositionAt(Qpc.Now) > heard, "Il brano non si è fermato");
            var moved = wall with { Area = At(-16560, 0, 2560, 1440), Work = At(-16560, 0, 2560, 1392) };
            Screens(desk, moved);
            _checks.That(windows() == 1 && window.Fullscreen && Same(window.Now, moved.Area), "Ricollegato, anche dall'altro lato: torna a schermo intero lì");
            var sharper = moved with { Area = At(-17840, 0, 3840, 2160), Work = At(-17840, 0, 3840, 2112) };
            Screens(desk, sharper);
            _checks.That(Same(window.Now, sharper.Area), "Cambiata la risoluzione: riempie quella nuova");
            Screens(desk, wall);

            // Chiuso mentre lo schermo manca: la preferenza resta, e intanto si apre dove si può.
            Screens(desk);
            _app.SetVisible(OutputKind.Visualizer, false); Step();
            _app.StartVisualizer(); Step(.05);
            _checks.That(Fits(Window()!.Now, desk.Area) && _app.Settings.Screen == "b", "Aperto senza lo schermo preferito: compare su quello che c'è, e la preferenza non si perde");
            _app.SetVisible(OutputKind.Visualizer, false);
            Screens(desk, wall, third);
            _app.StartVisualizer(); Step(.05); window = Window()!;
            _checks.That(Displays.Of(window.Now).Id == "b", "Lo schermo preferito è tornato: si apre di nuovo lì");
            _app.StartVisualizer(third); Step(.05);
            _checks.That(windows() == 1 && Window() == window && Fits(window.Now, third.Area), "Spostato su un terzo schermo più piccolo: la stessa finestra, tutta dentro");
            _app.StartVisualizer(); _app.StartVisualizer(); Step();
            _checks.That(windows() == 1, "«Mostra visualizzatore» premuto ancora: nessun duplicato");

            // Il pannello stesso, se stava sullo schermo scollegato.
            _app.SetVisible(OutputKind.Visualizer, false);
            Win32.SetWindowPos(_studio.Handle, 0, wall.Area.Left + 300, 200, 1300, 800, 0x14); Win32.ShowWindow(_studio.Handle, 4); Step(.05);
            Screens(desk);
            _checks.That(Fits(_studio.Place.Place, desk.Work), "Anche il pannello, se era su quello schermo, torna dove lo si vede");
            Win32.ShowWindow(_studio.Handle, 0);
        }
        finally { Displays.Pretend = null; Displays.Forget(); }
    }

    // ------------------------------------------------------------ 15: senza mouse, contrasto elevato, movimento ridotto

    void Hands(string audio)
    {
        byte* keys = stackalloc byte[256];
        void Hold(int key, bool down) { keys[key] = (byte)(down ? 0x80 : 0); SetKeyboardState(keys); }
        Node Here() => _studio.Ui.Nodes.Find(n => n.Id == _studio.Ui.At);
        // Un giro completo con Tab: ogni fermata ha nome e ruolo, si vede, e si torna al punto di partenza.
        List<Node> Walk(string where, List<string> bad)
        {
            Send(0x200, new(5, H - 5)); _studio.Ui.Leave(); Step();
            var stops = new List<Node>();
            for (int i = 0; i < 400; i++)
            {
                Key(Keys.Tab); Step();
                var node = Here();
                if (node.Name == null) { bad.Add($"{where}: fermata {i + 1} senza descrizione"); continue; }
                if (stops.Count > 0 && node.Id == stops[0].Id) break;
                if (string.IsNullOrWhiteSpace(node.Name)) bad.Add($"{where}: ruolo {node.Role} senza nome");
                if (node.Box.W <= 0 || node.Box.Y < 0 || node.Box.Bottom > H + 1) bad.Add($"{where}: {node.Name} non si vede");
                stops.Add(node);
            }
            return stops;
        }

        // Dal pannello iniziale a tutto il resto con la sola tastiera.
        var wrong = new List<string>();
        var home = Walk("inizio", wrong);
        _checks.That(home.Count >= 5 && home.Exists(n => n.Name == "Avvia visualizzatore") && new[] { "Personalizza aspetto", "Libreria", "Apri file audio", "Impostazioni" }.All(t => home.Exists(n => n.Name == t)), $"Pannello iniziale con Tab: {string.Join(", ", home.Select(n => n.Name))}");
        for (int i = 0; i < 10 && Here().Name != "Personalizza aspetto"; i++) Key(Keys.Tab);
        Key(Keys.Enter);
        _checks.That(_studio.Section == Studio.Section.Look && _app.Song == null, "Invio apre la voce scelta");
        _app.OpenAudio(audio); Step(1.2); _app.TogglePlay(); Step(.2);

        int total = 0;
        foreach (var view in new[] { "Stile", "Testo", "Copertina", "Sfondo", "Editor avanzato", "Brani", "Preset", "Visualizzatore", "Wallpaper", "Overlay", "OBS", "Rete locale", "Musica e testi", "Brani e salvataggio", "Qualità e movimento", "Scorciatoie", "Avanzate" })
        {
            Section(view);
            var stops = Walk(view, wrong);
            total += stops.Count;
            if (!stops.Exists(n => n.Name == "Avvia visualizzatore")) wrong.Add($"{view}: con Tab non si arriva ad «Avvia visualizzatore»");
            // Prima la barra in alto, poi il resto: l'ordine è quello in cui si legge.
            int first = stops.FindIndex(n => n.Name == "Avvia visualizzatore"), body = stops.FindIndex(n => n.Box.Y > 60);
            if (body >= 0 && first > body) wrong.Add($"{view}: la barra in alto viene dopo la pagina");
        }
        _checks.That(wrong.Count == 0, $"Tab in 17 viste: {total} fermate, tutte con un nome e in vista" + (wrong.Count > 0 ? ". NO: " + string.Join("; ", wrong.Take(8)) : ""));

        Section("Stile"); _studio.Ui.Leave();
        for (int i = 0; i < 4; i++) Key(Keys.Tab);
        var there = Here(); Key(Keys.Tab); Hold(0x10, true); Key(Keys.Tab); Hold(0x10, false);
        _checks.That(Here().Id == there.Id, "Maiusc+Tab torna al controllo di prima");
        Shot("p90-fuoco");

        // La linea del tempo: una fermata per riga, e dentro le frecce.
        Section("Editor avanzato"); _studio.Ui.Leave();
        for (int i = 0; i < 80 && Here().Name != "Frasi"; i++) Key(Keys.Tab);
        string from = Here().Value ?? ""; Key(Keys.Right); Key(Keys.Right); string to = Here().Value ?? "";
        Key(Keys.Tab); string word = Here().Value ?? ""; Key(Keys.Right);
        _checks.That(from != to && Here().Name == "Parole" && Here().Value != word && _studio.Lanes.W > 0, "Linea del tempo: Tab passa da una riga all'altra, le frecce scelgono frasi e parole");

        // Un elenco con la sola tastiera: Invio apre, le frecce scelgono, Esc chiude e il fuoco torna al suo comando.
        Section("Testo"); _studio.Ui.Leave();
        for (int i = 0; i < 80 && Here().Role != Role.Combo; i++) Key(Keys.Tab);
        var combo = Here(); Key(Keys.Enter); bool open = _studio.Ui.PopupOpen; Key(Keys.Esc);
        _checks.That(combo.Role == Role.Combo && open && !_studio.Ui.PopupOpen && Here().Id == combo.Id && _studio.Section == Studio.Section.Look, $"«{combo.Name}»: Invio apre, Esc chiude e il fuoco resta lì");
        // Mentre si scrive, i tasti non arrivano al brano.
        Section("Brani"); _studio.Ui.Leave();
        for (int i = 0; i < 80 && Here().Role != Role.Edit; i++) Key(Keys.Tab);
        bool playing = _app.Player.Playing; var layout = _studio.Song.Show.Base.Pick(P.Layout);
        foreach (char c in "d 3+") { _studio.Input(0x100, c == '+' ? 0xBB : char.ToUpperInvariant(c), 0); _studio.Input(0x102, c, 0); }
        Step();
        _checks.That(Here().Role == Role.Edit && _studio.Ui.Focus != 0 && _app.Player.Playing == playing && _studio.Song.Show.Base.Pick(P.Layout) == layout, "Scrivendo nella ricerca, «d», spazio, «3» e «+» non toccano il brano");
        Key(Keys.Esc); Section("Stile");

        // Il contrasto elevato di Windows: niente colori fissi, tutto si legge.
        Preferences.PretendContrast = true; Preferences.Read(); _studio.Preferred(); Step();
        foreach (var view in new[] { "Stile", "Editor avanzato", "Brani", "Qualità e movimento" }) { Section(view); Shot("p91-contrasto-" + view.ToLowerInvariant()); }
        var themed = Ink.Themed(Preferences.Colors);
        var inks = typeof(Ink).GetFields().Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (uint)f.GetRawConstantValue()!);
        _checks.That(inks.Where(i => i.Key is not "Shade").All(i => themed.ContainsKey(i.Value)), "Contrasto elevato: ogni colore dei comandi viene dal tema di Windows");
        // Fuori dall'anteprima ci sono solo i colori del tema, più le sfumature ai bordi delle lettere.
        Section("Qualità e movimento"); var pixels = _app.Gpu.Read(_target); int odd = 0, all = 0;
        for (int y = 0; y < H; y += 3) for (int x = 0; x < W; x += 3)
        {
            int i = (y * W + x) * 4; all++;
            float r = pixels[i + 2] / 255f, g = pixels[i + 1] / 255f, b = pixels[i] / 255f, light = MathF.Max(r, MathF.Max(g, b));
            if (light is > .12f and < .35f) odd++;
        }
        _checks.That(odd < all * .02, $"Contrasto elevato: grigi intermedi solo ai bordi delle lettere ({odd * 100.0 / all:0.0}% dei punti)");
        Preferences.PretendContrast = null; Preferences.Read(); _studio.Preferred(); Step();

        // Il movimento ridotto di Windows vale anche per Strofa, finché non si decide altro.
        bool calm = _app.Settings.Calm;
        Preferences.PretendStill = true; Preferences.Read(); _studio.Preferred();
        bool followed = _app.Settings.Calm && _studio.Ui.Calm;
        _app.Song!.Renew();
        bool scene = _app.Song.Show.Base[P.Camera] == 0 && _app.Song.Show.Base[P.Motion] == 0 && _app.Song.Show.Base[P.Flash] == 0;
        (_app.Settings.ReducedMotion, _app.Settings.FullMotion) = (false, true);
        bool chosen = !_app.Settings.Calm;
        _app.Settings.FullMotion = false; Preferences.PretendStill = null; Preferences.Read(); _studio.Preferred(); _app.Song.Renew();
        _checks.That(!calm && followed && scene && chosen, "Effetti di animazione spenti in Windows: comandi e scene si fermano da soli, e in Strofa si può decidere il contrario");
    }
}
