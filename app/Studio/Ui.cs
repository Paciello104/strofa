using System.Numerics;
using Strofa.Native;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Studio;

/// <summary>
/// Colori dell'interfaccia: grafite neutra, per non alterare il giudizio sui colori del brano, e un solo accento.
/// Il testo supera 4,5:1 su ogni superficie, i contorni che servono a riconoscere un comando 3:1: lo controllano le prove.
/// Con il contrasto elevato di Windows ogni voce diventa il colore corrispondente del tema: per questo le voci sono tutte diverse tra loro.
/// </summary>
static class Ink
{
    public const uint Back = 0xFF121315, Panel = 0xFF1A1B1E, Raised = 0xFF26272B, Hover = 0xFF303238, Press = 0xFF3A3C43, Selected = 0xFF34363D, Line = 0xFF2D2F34,
        Edge = 0xFF7C808A, Grip = 0xFF70747E, Text = 0xFFECEDEF, OnSelected = 0xFFECEDF0, Dim = 0xFFB4B7BE, Faint = 0xFF9DA0A9, Off = 0xFF71747D,
        Accent = 0xFFE6D7B4, AccentHot = 0xFFF2E6CA, AccentDown = 0xFFCFC09C, OnAccent = 0xFF17181B, Warn = 0xFFF5A65B, Bad = 0xFFFF8A80, Good = 0xFF86D39B, Shade = 0x60000000, Tip = 0xFF3B3D44;

    /// <summary>Che cosa diventa ogni voce con un tema a contrasto elevato. L'ordine dei colori è quello di <see cref="Preferences.Colors"/>.</summary>
    public static Dictionary<uint, uint> Themed(uint[] c) => new()
    {
        [Back] = c[0], [Panel] = c[0], [Raised] = c[6], [Hover] = c[6], [Press] = c[6], [Selected] = c[3], [Line] = c[1], [Edge] = c[1], [Grip] = c[1], [Text] = c[1], [OnSelected] = c[4], [Dim] = c[1], [Faint] = c[1],
        [Off] = c[2], [Accent] = c[3], [AccentHot] = c[3], [AccentDown] = c[3], [OnAccent] = c[4], [Warn] = c[5], [Bad] = c[5], [Good] = c[1], [Tip] = c[0],
    };
}

static class Icon
{
    public const string Screen = "\uE7F4", Edit = "\uE70F", Library = "\uE8F1", Music = "\uEC4F", Magic = "\uE790", Overlay = "\uE8A7", Settings = "\uE713", Pulse = "\uE9D9",
        Lock = "\uE72E", Unlock = "\uE785", Refresh = "\uE72C", Undo = "\uE7A7", Redo = "\uE7A6", Play = "\uE768", Pause = "\uE769", Star = "\uE734", StarOn = "\uE735",
        Delete = "\uE74D", Copy = "\uE8C8", Eye = "\uE7B3", Hidden = "\uED1A", Down = "\uE70D", Right = "\uE76C", Back = "\uE72B", Forward = "\uE72A",
        Save = "\uE74E", Album = "\uE93C", Up = "\uE70E", Import = "\uE8B5", Export = "\uEDE1", Close = "\uE711", Open = "\uE8E5", Full = "\uE740", Window = "\uE73F", Check = "\uE73E",
        Type = "\uE8D2", Network = "\uE968", Keyboard = "\uE765", Video = "\uE714", Quality = "\uE9E9", Folder = "\uE8B7", Warning = "\uE7BA", Panel = "\uE80F", Move = "\uE8AB", Search = "\uE721", Style = "\uE771", Color = "\uE790", Photo = "\uEB9F", Effects = "\uE945", Layout = "\uE8A9", Plate = "\uE7FB", Timeline = "\uE81C", Wallpaper = "\uE8B9";
}

static class Keys
{
    public const int Tab = 9, Enter = 0x0D, Esc = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Delete = 0x2E, F4 = 0x73;
}

/// <summary>Che cosa è un controllo per chi usa un lettore dello schermo: i numeri sono quelli di Windows.</summary>
static class Role { public const int Text = 41, Edit = 42, Button = 43, Check = 44, Radio = 45, Combo = 46, Slider = 51, Item = 34, Tab = 37, Alert = 8; }

/// <summary>Un controllo sullo schermo, descritto a parole.</summary>
/// <param name="On">Scelto o acceso.</param>
/// <param name="Here">Dove sta la tastiera dentro un elenco: può non essere la voce scelta.</param>
readonly record struct Node(int Id, int Role, string Name, string? Value, bool On, bool Enabled, bool Popup, Box Box, bool Here = false);

/// <summary>
/// Controlli dell'interfaccia in modalità immediata: ogni controllo è una chiamata che si disegna e risponde a mouse e tastiera.
/// Non esiste un albero di oggetti: lo stato vero è quello del programma. Si ridisegna solo quando qualcosa cambia.
/// </summary>
sealed class Ui(Painter painter)
{
    /// <summary>Le sole misure del testo: scritte fitte, note, testo, titoli.</summary>
    public const float Small = 12, Note = 13, Body = 14, Title = 16;

    // Ingresso del mouse e della tastiera per il passaggio in corso.
    public Vector2 Mouse;
    public bool Down, Pressed, Released, Double, Control, Shift;
    public float Wheel;                                  // scatti della rotella; frazioni da un touchpad
    public bool Smooth;                                  // arrivano già a piccoli passi: vanno seguiti, non addolciti
    public string Typed = "";
    public int Key;
    public bool Used;                                    // un controllo ha usato il tasto: non è una scorciatoia

    public float S = 1;                                  // scala dei DPI
    public int Active, Focus;                            // controllo trascinato, casella di testo in cui si scrive
    /// <summary>Il controllo a cui parla la tastiera.</summary>
    public int At { get; private set; }
    /// <summary>Vero se si sta usando la tastiera: solo allora il controllo si cerchia e Invio, Spazio e frecce sono suoi.</summary>
    public bool Ring;
    public int Cursor;
    public bool Again;                                   // qualcosa è cambiato: serve un altro passaggio
    /// <summary>Movimento ridotto: ogni passaggio di stato è immediato.</summary>
    public bool Calm;
    /// <summary>Qualcosa si sta ancora muovendo: serve un altro fotogramma. Non ha nulla a che fare con l'orologio del brano.</summary>
    public bool Moving;
    public Painter P => painter;
    /// <summary>Dove si trova ogni scritta e ogni controllo: lo riempiono solo le prove, per cliccare come farebbe una persona.</summary>
    public Dictionary<string, Box>? Seen;
    /// <summary>I controlli dell'ultimo disegno, per i lettori dello schermo.</summary>
    public List<Node> Nodes { get; private set; } = [];
    List<Node> _next = [];

    /// <summary>Una fermata del tasto Tab.</summary>
    readonly record struct Stop(int Id, Box Box, Box Clip, bool Popup, bool Writes, string? Tip);
    readonly List<Stop> _stops = [];
    readonly List<Action> _actions = [];
    readonly Dictionary<int, float> _scroll = [], _aim = [], _most = [], _ease = [];
    readonly Dictionary<int, int> _count = [];
    Box _clip, _view;
    int _area, _reveal, _place;                          // zona che scorre in cui si è, controllo da portare in vista, posto dell'ultima fermata
    float _grip = float.NaN, _raw, _rawAt;               // dove si è presa la barra di scorrimento; valore e mouse di un cursore trascinato
    float _dt;
    double _last;
    string? _tip, _said, _saidValue;
    Box? _tipFor;
    Action<Box>? _popup;
    Box _popupBox;
    int _popupId, _back;
    bool _inPopup;
    double _hoverSince;
    int _hover, _hoverNow;
    (int Id, double At) _nudged;
    /// <summary>La raffica di frecce è finita: la prossima è una modifica nuova, con il suo passo indietro.</summary>
    public void Settled() => _nudged = default;
    /// <summary>Istante in cui va mostrato il suggerimento del controllo sotto il mouse; 0 se non ce n'è nessuno in attesa.</summary>
    public double TipAt;

    public bool PopupOpen => _popup != null;
    /// <summary>Il riquadro a comparsa aperto, per le prove.</summary>
    public Box? Popup => _popup != null ? _popupBox : null;
    public bool OpenedBy(int id) => _popup != null && _popupId == id;
    public void ClosePopup()
    {
        if (_popup == null) return;
        (_popup, _popupId, At, _back) = (null, 0, _back, 0);
    }
    /// <summary>Rimanda un'azione alla fine del passaggio: così nessun controllo lavora su dati appena sostituiti.</summary>
    public void Do(Action action) { _actions.Add(action); Again = true; }
    /// <summary>Che cosa fare se un comando non riesce a leggere o a scrivere un file.</summary>
    public Action<Exception>? Failed;

    /// <summary>Un nuovo disegno: da qui in poi le transizioni avanzano di quanto è passato davvero, una volta sola anche se il disegno si ripete.</summary>
    public void Tick(double now) { _dt = _last > 0 && Moving ? (float)Math.Clamp(now - _last, 0, .05) : .016f; _last = now; Moving = false; }

    public void Begin(float width, float height)
    {
        _clip = _view = new(0, 0, width, height);
        (_tip, _tipFor, _said, _saidValue, Cursor, _hoverNow, Again, _inPopup, _area) = (null, null, null, null, 0, 0, false, false, 0);
        _stops.Clear(); _count.Clear(); _next.Clear();
    }

    /// <summary>Disegna ciò che sta sopra a tutto, poi esegue le azioni rimandate.</summary>
    public void End(float width, float height)
    {
        _clip = _view = new(0, 0, width, height);
        if (_popup == null) Halo(false);
        if (_popup is { } popup)
        {
            // Il secondo colpo di un doppio clic cade sul comando che lo ha appena aperto: non deve richiuderlo.
            if (Pressed && !Double && !_popupBox.Has(Mouse)) { ClosePopup(); Ring = false; Again = true; }
            else
            {
                _inPopup = true;
                P.Fill(new Box(_popupBox.X - S, _popupBox.Y + 3 * S, _popupBox.W + 2 * S, _popupBox.H), Ink.Shade, 8 * S);
                P.Fill(_popupBox, Ink.Raised, 8 * S);
                P.Stroke(_popupBox, Ink.Edge, 8 * S);
                popup(_popupBox);
                if (_popup != null) Halo(true);
                _inPopup = false;
            }
        }
        Hint(width, height);
        if (Released) (Active, _grip) = (0, float.NaN);
        if (Pressed) Settled();
        if (Pressed && !_pressHit) { if (Focus != 0 || Ring) Again = true; (Focus, Ring) = (0, false); if (_popup == null) At = 0; }
        _pressHit = false;
        Travel();
        // L'elenco si svuota prima: se un'azione non riesce, al disegno dopo non deve ripartire da sola.
        var actions = _actions.ToArray();
        _actions.Clear();
        foreach (var action in actions)
            try { action(); }
            catch (Exception error) when (Failed != null && error is IOException or UnauthorizedAccessException) { Failed!(error); }
        (Nodes, _next) = (_next, Nodes);
        (Pressed, Released, Double, Wheel, Typed, Key) = (false, false, false, 0, "", 0);
    }
    bool _pressHit;

    /// <summary>Il suggerimento di un comando: compare dopo mezzo secondo di sosta, con il mouse o con la tastiera.</summary>
    void Hint(float width, float height)
    {
        double now = Sync.Qpc.Now;
        int about = _hoverNow;
        if (_tip == null && Ring && Focus == 0 && _stops.FindIndex(s => s.Id == At && s.Popup == (_popup != null)) is >= 0 and var i && _stops[i].Tip is { } own) (_tip, _tipFor, about) = (own, _stops[i].Box, At);
        if (about != _hover) (_hover, _hoverSince) = (about, now);
        bool quiet = Down || _popup != null && !_popupTips;
        TipAt = _tip != null && !quiet && now < _hoverSince + .5 ? _hoverSince + .5 : 0;
        if (_tip == null || quiet || TipAt != 0) return;
        float size = Note * S, most = Math.Min(width - 16 * S, 420 * S);
        var lines = Wrap(_tip, Painter.Regular, size, most - 20 * S);
        float w = lines.Max(l => P.Width(l, Painter.Regular, size)) + 20 * S, h = lines.Length * 18 * S + 10 * S;
        float x = _tipFor is { } f ? f.X : Mouse.X + 12 * S, y = _tipFor is { } g ? g.Bottom + 6 * S : Mouse.Y + 22 * S, above = _tipFor is { } a ? a.Y - h - 6 * S : Mouse.Y - h - 8 * S;
        var box = new Box(Math.Clamp(x, 4 * S, Math.Max(4 * S, width - w - 4 * S)), y + h > height ? above : y, w, h);
        P.Fill(box, Ink.Tip, 5 * S);
        P.Stroke(box, Ink.Edge, 5 * S);
        for (int k = 0; k < lines.Length; k++) P.Text(lines[k], new(box.X + 10 * S, box.Y + 5 * S + k * 18 * S, box.W, 18 * S), Ink.Text, Painter.Regular, size);
    }
    bool _popupTips;                                      // nel riquadro aperto adesso i comandi hanno i loro suggerimenti

    readonly Dictionary<(string, FontSpec, int, int), string[]> _wrapped = [];
    /// <summary>Un testo diviso in righe che entrano in una larghezza.</summary>
    public string[] Wrap(string text, FontSpec font, float size, float width)
    {
        if (_wrapped.Count > 400) _wrapped.Clear();
        var key = (text, font, (int)(size * 10), (int)width);
        if (_wrapped.TryGetValue(key, out var ready)) return ready;
        var result = new List<string>();
        foreach (var part in text.Split('\n'))
        {
            var line = "";
            foreach (var word in part.Split(' '))
            {
                var longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && P.Measure(longer, font, size) > width) { result.Add(line); line = word; } else line = longer;
            }
            result.Add(line);
        }
        return _wrapped[key] = [.. result];
    }

    // ------------------------------------------------------------ tastiera

    /// <summary>Il contorno del controllo a cui parla la tastiera.</summary>
    void Halo(bool popup)
    {
        if (!Ring || _stops.FindIndex(s => s.Id == At && s.Popup == popup) is not (>= 0 and var i)) return;
        var stop = _stops[i];
        PushClip(stop.Clip.Inset(-3 * S), out var before);
        P.Stroke(stop.Box.Inset(-3 * S), Ink.Back, 8 * S, 1.5f * S);
        P.Stroke(stop.Box.Inset(-2 * S), Ink.Text, 7 * S, 2 * S);
        PopClip(before);
    }

    /// <summary>Tab e Maiusc+Tab passano da un controllo all'altro. Con un riquadro aperto restano al suo interno.</summary>
    void Travel()
    {
        bool popup = _popup != null;
        var stops = _stops.FindAll(s => s.Popup == popup);
        int now = stops.FindIndex(s => s.Id == At);
        if (Key == Keys.Tab)
        {
            (Key, Used, Again) = (0, true, true);
            if (stops.Count == 0) return;
            int to = now < 0 ? Shift ? stops.Count - 1 : 0 : (now + (Shift ? stops.Count - 1 : 1)) % stops.Count;
            Focus = stops[to].Writes ? stops[to].Id : 0;
            (At, Ring, _reveal, _place) = (stops[to].Id, true, stops[to].Id, to);
            Settled();
            if (Focus != 0) _all = true;
            return;
        }
        if (now >= 0) _place = now;
        // Il controllo non c'è più: il fuoco passa a quello che ha preso il suo posto, non si perde.
        else if (At != 0 && Ring && stops.Count > 0 && !Again) { At = stops[popup ? 0 : Math.Min(_place, stops.Count - 1)].Id; Focus = 0; Again = true; }
    }

    /// <summary>Porta la tastiera su un controllo, per esempio aprendo un'altra pagina.</summary>
    public void Go(int id) { if (id != At) (At, Focus, _reveal) = (id, 0, id); }
    public void Write(int id) => (Focus, At) = (id, id);
    /// <summary>La tastiera non è più su nessun controllo.</summary>
    public void Leave() => (At, Focus, Ring) = (0, 0, false);

    /// <summary>Dichiara una fermata del tasto Tab. Vero se la tastiera è qui.</summary>
    public bool Holds(int id, Box b, string? tip = null, bool writes = false)
    {
        _stops.Add(new(id, b, _clip, _inPopup, writes, tip));
        if (_reveal == id)
        {
            _reveal = 0;
            if (_area != 0)
            {
                float margin = 16 * S, over = _view.Y + margin - b.Y, under = b.Bottom - _view.Bottom + margin;
                if (over > 0 || under > 0) { _aim[_area] = _aim.GetValueOrDefault(_area, _scroll.GetValueOrDefault(_area)) + (over > 0 ? -over : Math.Min(under, b.Y - _view.Y - margin)); Moving = true; }
            }
        }
        return At == id && Ring && (_popup == null || _inPopup);
    }

    /// <summary>Usa un tasto, se è quello premuto: da qui in poi nessun altro lo vede.</summary>
    public bool Take(int key) { if (Key != key) return false; (Key, Used) = (0, true); return true; }

    /// <summary>Frecce su un controllo: spostamento in orizzontale e in verticale. Con <paramref name="after"/> valgono anche dopo averlo toccato con il mouse.</summary>
    public (int X, int Y) Arrows(int id, Box b, string? tip = null, bool after = false)
    {
        bool here = Holds(id, b, tip);
        if (!here && !(after && At == id && Focus == 0 && _popup == null)) return default;
        return Take(Keys.Left) ? (-1, 0) : Take(Keys.Right) ? (1, 0) : Take(Keys.Up) ? (0, -1) : Take(Keys.Down) ? (0, 1) : default;
    }

    // ------------------------------------------------------------ ciò che dice un lettore dello schermo

    /// <summary>Il nome e il valore del prossimo controllo, quando da solo non li saprebbe dire.</summary>
    public void Say(string name, string? value = null) => (_said, _saidValue) = (name, value);

    public void Tell(int id, int role, string name, Box b, bool on = false, bool enabled = true, string? value = null, bool here = false)
    {
        _next.Add(new(id, role, _said ?? name, _saidValue ?? value, on, enabled, _inPopup, _clip.Has(new(b.X + b.W / 2, b.Y + b.H / 2)) ? b : default, here));
        (_said, _saidValue) = (null, null);
    }

    // ------------------------------------------------------------ mattoni

    public static int Id(params ReadOnlySpan<object> parts) { var hash = new HashCode(); foreach (var p in parts) hash.Add(p); return hash.ToHashCode() | 1; }

    /// <summary>Un comando si riconosce dal nome, non da dove sta: così resta lui anche se la pagina scorre o cambia misura.</summary>
    int Auto(string kind, string text) { int id = Id(kind, text, _inPopup), n = _count.GetValueOrDefault(id); _count[id] = n + 1; return n == 0 ? id : Id(id, n); }

    public bool Over(Box b) => (_popup == null || _inPopup) && (Active == 0 || Active == _over) && _clip.Has(Mouse) && b.Has(Mouse);
    int _over;

    bool Over(Box b, int id) { _over = id; bool over = Over(b); _over = 0; if (over) _hoverNow = id; return over; }

    /// <summary>Un valore che raggiunge gradualmente quello richiesto. Cambiando richiesta a metà riparte da dov'è: niente code.</summary>
    public float Ease(int key, float to, float seconds)
    {
        if (!_ease.TryGetValue(key, out float now) || Calm) now = to;
        else if (now != to) { float step = _dt / seconds; now = now < to ? Math.Min(to, now + step) : Math.Max(to, now - step); if (now != to) Moving = true; }
        if (_ease.Count > 600) _ease.Clear();
        return _ease[key] = now;
    }
    float Heat(int id, bool hot) => Ease(id ^ 0x5A5A, hot ? 1 : 0, .09f);

    static uint Mix(uint a, uint b, float t)
    {
        if (t <= 0) return a; if (t >= 1) return b;
        uint At(int shift) { float x = a >> shift & 255, y = b >> shift & 255; return (uint)MathF.Round(x + (y - x) * t) << shift; }
        return At(0) | At(8) | At(16) | At(24);
    }

    /// <summary>Il riempimento di un comando: fermo, puntato, premuto.</summary>
    public uint Surface(int id, Box b, uint rest = Ink.Raised) { bool over = Over(b, id); return over && Active == id ? Ink.Press : Mix(rest, Ink.Hover, Heat(id, over)); }

    /// <summary>Vero quando il controllo viene cliccato, cioè premuto e rilasciato sullo stesso riquadro, o attivato con Invio o Spazio.</summary>
    /// <param name="stop">Falso se il tasto Tab lo salta, perché la stessa cosa si può fare con la tastiera in un altro modo.</param>
    public bool Click(int id, Box b, string? tip = null, bool stop = true, int cursor = 0)
    {
        if (tip != null) See(tip, b);
        bool keyed = stop && Holds(id, b, tip) && (Take(Keys.Enter) || Take(Keys.Space));
        bool over = Over(b, id);
        if (over) { Cursor = cursor; _tip = tip ?? _tip; }
        if (over && Pressed) { Active = id; if (stop) { (At, Ring, _pressHit) = (id, false, true); Focus = 0; } }
        return keyed || over && Released && Active == id;
    }

    /// <summary>Vero finché il mouse trascina il controllo. <paramref name="started"/> segnala l'inizio.</summary>
    public bool Drag(int id, Box b, out bool started, int cursor = 0)
    {
        bool over = Over(b, id);
        if (over || Active == id) Cursor = cursor;
        started = over && Pressed;
        if (started) Active = id;
        return Active == id && (Down || Released);
    }

    public void PushClip(Box b, out Box before) { before = _clip; _clip = Intersect(_clip, b); P.PushClip(b); }
    public void PopClip(Box before) { _clip = before; P.PopClip(); }
    static Box Intersect(Box a, Box b) { float x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y); return new(x, y, Math.Max(0, Math.Min(a.Right, b.Right) - x), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - y)); }

    /// <summary>Una scritta che si legge da sola.</summary>
    public void Label(Box b, string text, uint ink = Ink.Text, float size = Body, float align = 0, bool strong = false) { if (text.Length > 0) Tell(0, Role.Text, text, b); Letter(b, text, ink, size, align, strong); }
    /// <summary>La scritta di un controllo che il suo nome lo ha già detto.</summary>
    public void Letter(Box b, string text, uint ink = Ink.Text, float size = Body, float align = 0, bool strong = false) { See(text, b); Mark(text, b, size, align, strong ? Painter.Strong : Painter.Regular); P.Text(text, b, ink, strong ? Painter.Strong : Painter.Regular, size * S, align); }
    public void See(string name, Box b) { if (Seen != null && _clip.Has(new(b.X + b.W / 2, b.Y + b.H / 2))) Seen[name] = b; }
    /// <summary>Per le prove: dove finisce davvero ogni scritta, e se è stata accorciata.</summary>
    public List<(string Text, Box Place, bool Short)>? Marks { get; set; }
    void Mark(string text, Box b, float size, float align, FontSpec font)
    {
        if (Marks == null || text.Length == 0) return;
        float whole = P.Width(text, font, size * S), wide = Math.Min(whole, b.W), left = b.X + (b.W - wide) * align, top = b.Y + b.H / 2 - size * S * .5f;
        float x = Math.Max(left, _clip.X), y = Math.Max(top, _clip.Y), right = Math.Min(left + wide, _clip.Right), bottom = Math.Min(top + size * S, _clip.Bottom);
        if (right > x && bottom > y) Marks.Add((text, new(x, y, right - x, bottom - y), whole > MathF.Floor(b.W) + 1));
    }
    public void Glyph(Box b, string icon, uint ink, float size = 16) => P.Text(icon, b with { Y = b.Y + 1.5f * S }, ink, Painter.Icons, size * S, .5f);
    public float Wide(string text, float size = Body, bool strong = false) => P.Width(text, strong ? Painter.Strong : Painter.Regular, size * S);

    /// <param name="quiet">Un comando secondario: si vede il fondo solo quando lo si punta.</param>
    public bool Button(Box b, string text, bool primary = false, bool enabled = true, string? tip = null, bool on = false, string? icon = null, bool quiet = false, float align = .5f)
    {
        int id = Auto("b", text);
        Tell(id, Role.Button, text, b, on, enabled);
        bool click = enabled && Click(id, b, tip), over = enabled && Over(b, id), down = over && Active == id;
        if (!enabled) { if (!quiet) P.Stroke(b, Ink.Line, 6 * S); }
        else if (primary) P.Fill(b, down ? Ink.AccentDown : Mix(Ink.Accent, Ink.AccentHot, Heat(id, over)), 6 * S);
        else if (!quiet || over || on) P.Fill(b, on && !over ? Ink.Selected : Surface(id, b, quiet ? Ink.Panel : Ink.Raised), 6 * S);
        if (enabled && !quiet && !primary) Outline(b, 6);
        if (on) P.Stroke(b, Ink.Accent, 6 * S);
        uint ink = !enabled ? Ink.Off : primary ? Ink.OnAccent : on ? Ink.OnSelected : Ink.Text;
        var inner = b.Inset(10 * S, 0);
        if (icon != null)
        {
            float wide = Math.Min(inner.W - 24 * S, Wide(text, Body, primary)), x = inner.X + (inner.W - wide - 24 * S) * align;
            Glyph(new(x, b.Y, 16 * S, b.H), icon, ink);
            Letter(new(x + 24 * S, b.Y, inner.Right - x - 24 * S, b.H), text, ink, Body, 0, primary);
        }
        else Letter(inner, text, ink, Body, align, primary);
        return click;
    }

    /// <summary>Con il contrasto elevato i fondi sono uguali: a distinguere un comando è il contorno.</summary>
    public void Outline(Box b, float radius) { if (P.Themed) P.Stroke(b, Ink.Edge, radius * S); }

    public bool IconButton(Box b, string icon, string tip, bool on = false, bool enabled = true, uint? ink = null, bool toggles = false)
    {
        int id = Auto("i", tip);
        Tell(id, toggles ? Role.Check : Role.Button, tip, b, on, enabled);
        bool click = enabled && Click(id, b, tip), over = enabled && Over(b, id);
        float heat = Heat(id, over);
        if (over || heat > 0) P.Fill(b, over && Active == id ? Ink.Press : Mix(Ink.Hover & 0x00FFFFFF, Ink.Hover, heat), 6 * S);
        Glyph(b, icon, !enabled ? Ink.Off : ink ?? (on ? Ink.Accent : Ink.Dim));
        return click;
    }

    public bool Toggle(Box b, string text, bool value, string? tip = null, bool enabled = true)
    {
        int id = Auto("t", text);
        Tell(id, Role.Check, text, b, value, enabled);
        bool click = enabled && Click(id, b, tip), over = enabled && Over(b, id);
        float t = Ease(id ^ 0x3C3C, value ? 1 : 0, .11f);
        var track = new Box(b.Right - 40 * S, b.Y + b.H / 2 - 10 * S, 40 * S, 20 * S);
        P.Fill(track, value ? Ink.Accent : over ? Ink.Hover : Ink.Raised, 10 * S);
        if (!value) P.Stroke(track, enabled ? Ink.Edge : Ink.Line, 10 * S, 1.2f * S);
        P.Circle(new(track.X + 10 * S + t * 20 * S, track.Y + 10 * S), 6 * S, value ? Ink.OnAccent : enabled ? Ink.Dim : Ink.Off);
        Letter(b with { W = b.W - 52 * S }, text, enabled ? Ink.Text : Ink.Off);
        return click;
    }

    /// <summary>Scelte affiancate; restituisce quella cliccata oppure -1. Con la tastiera si cambia con le frecce.</summary>
    public int Segments(Box b, IReadOnlyList<string> options, int selected, string? tip = null)
    {
        int whole = Auto("s", options[0] + options.Count), clicked = -1;
        P.Fill(b, Ink.Back, 7 * S);
        P.Stroke(b, P.Themed ? Ink.Edge : Ink.Line, 7 * S);
        var (dx, dy) = Arrows(whole, b, tip);
        if (dx + dy != 0 && Math.Clamp(selected + dx + dy, 0, options.Count - 1) is var to && to != selected) clicked = to;
        // Larghe uguali; se a una non basta, ognuna prende posto secondo il suo nome.
        float w = (b.W - 4 * S) / options.Count, x = b.X + 2 * S, spare = b.W - 4 * S;
        bool even = true;
        foreach (string option in options) { float need = Wide(option, Note, true) + 9 * S; spare -= need; even &= need <= w; }
        for (int i = 0; i < options.Count; i++)
        {
            var cell = new Box(x, b.Y + 2 * S, even || spare < 0 ? w : Wide(options[i], Note, true) + 9 * S + spare / options.Count, b.H - 4 * S);
            x = cell.Right;
            int id = Id(whole, i);
            Tell(whole, Role.Radio, options[i], cell, i == selected);
            if (Click(id, cell, tip, stop: false) && i != selected) clicked = i;
            if (Active == id && Pressed) (At, Ring, _pressHit, Focus) = (whole, false, true, 0);
            if (i == selected) P.Fill(cell, Ink.Selected, 5 * S); else if (Over(cell, id)) P.Fill(cell, Surface(id, cell, Ink.Back), 5 * S);
            if (i == selected && !P.Themed) P.Fill(new(cell.X + cell.W / 2 - 9 * S, cell.Bottom - 3 * S, 18 * S, 2 * S), Ink.Accent, S);
            Letter(cell.Inset(4 * S, 0), options[i], i == selected ? Ink.OnSelected : Ink.Dim, Note, .5f, i == selected);
        }
        return clicked;
    }

    /// <summary>Schede con un'icona sopra il nome, larghe quanto serve al nome; restituisce quella cliccata oppure -1. Con la tastiera si cambia con le frecce.</summary>
    public int Tabs(string name, Box b, IReadOnlyList<(string Icon, string Name, string Tip)> options, int selected)
    {
        int whole = Id("schede", name), clicked = -1;
        var (dx, dy) = Arrows(whole, b);
        if (dx + dy != 0 && Math.Clamp(selected + dx + dy, 0, options.Count - 1) is var to && to != selected) clicked = to;
        float spare = b.W, x = b.X;
        foreach (var option in options) spare -= Wide(option.Name, Small, true);
        spare /= options.Count;
        for (int i = 0; i < options.Count; i++)
        {
            var cell = new Box(x, b.Y, Wide(options[i].Name, Small, true) + spare, b.H);
            x = cell.Right;
            int id = Id(whole, i);
            bool here = i == selected;
            Tell(whole, Role.Tab, options[i].Name, cell, here);
            See("scheda " + options[i].Name, cell);
            if (Click(id, cell, options[i].Tip, stop: false) && !here) clicked = i;
            if (Active == id && Pressed) (At, Ring, _pressHit, Focus) = (whole, false, true, 0);
            if (here) P.Fill(cell, Ink.Selected, 6 * S); else if (Over(cell, id)) P.Fill(cell, Surface(id, cell, Ink.Panel), 6 * S);
            if (here && !P.Themed) P.Fill(new(cell.X + cell.W / 2 - 9 * S, cell.Bottom - 3 * S, 18 * S, 2 * S), Ink.Accent, S);
            uint ink = here ? Ink.OnSelected : Ink.Dim;
            Glyph(new(cell.X, cell.Y + 6 * S, cell.W, 20 * S), options[i].Icon, ink, 16);
            Letter(new(cell.X, cell.Y + 27 * S, cell.W, 16 * S), options[i].Name, ink, Small, .5f, here);
        }
        return clicked;
    }

    /// <summary>
    /// Cursore: vero finché il valore cambia. Il pomello resta sotto il punto in cui lo si è preso; accanto al valore di partenza, segnato da una tacca,
    /// si ferma. Maiusc trascina più piano, le frecce muovono di un passo, doppio clic e Canc tornano al valore di partenza.
    /// </summary>
    public bool Slider(int id, Box b, ref float value, float min, float max, float origin, out bool started, out bool reset, float step = 0)
    {
        See("cursore " + id, b);
        Tell(id, Role.Slider, "", b, value: null);
        float range = max - min, y = b.Y + b.H / 2, t = Math.Clamp((value - min) / range, 0, 1), zero = Math.Clamp((Math.Clamp(origin, min, max) - min) / range, 0, 1), grip = 8 * S;
        bool drag = Drag(id, b.Inset(-grip, 0), out started), over = Over(b.Inset(-grip, 0), id);
        if (started)
        {
            (At, Ring, _pressHit, Focus) = (id, false, true, 0);
            _raw = Math.Abs(Mouse.X - (b.X + t * b.W)) <= grip + 2 * S ? t : (Mouse.X - b.X) / b.W;
            _rawAt = Mouse.X;
        }
        reset = Double && over;

        P.Fill(new(b.X, y - 2 * S, b.W, 4 * S), Ink.Grip, 2 * S);
        P.Fill(new(b.X + zero * b.W - S, y - 6 * S, 2 * S, 12 * S), Ink.Grip, S);
        float from = b.X + Math.Min(t, zero) * b.W, to = b.X + Math.Max(t, zero) * b.W;
        if (to - from > 1) P.Fill(new(from, y - 2 * S, to - from, 4 * S), Ink.Accent, 2 * S);
        See("pomello " + id, new(b.X + t * b.W - grip, y - grip, 2 * grip, 2 * grip));
        P.Circle(new(b.X + t * b.W, y), 9 * S, Ink.Panel);
        P.Circle(new(b.X + t * b.W, y), 7 * S, Active == id ? Ink.Accent : Mix(Ink.Dim, Ink.Text, Heat(id, over)));

        if (Keyboard(id, b, ref value, min, max, step > 0 ? step : range > 30 ? 1 : .01f, out bool first, out bool back)) { started = first; reset = back; return true; }
        if (!drag || reset) return reset;
        _raw += (Mouse.X - _rawAt) / b.W * (Shift ? .15f : 1);
        _rawAt = Mouse.X;
        float next = min + Math.Clamp(_raw, 0, 1) * range;
        if (!Shift && !Control && Math.Abs(_raw - zero) * b.W < 4 * S) next = Math.Clamp(origin, min, max);
        if (next == value) return started;
        value = next;
        return true;
    }

    bool Keyboard(int id, Box b, ref float value, float min, float max, float step, out bool started, out bool reset)
    {
        (started, reset) = (false, false);
        var (dx, dy) = Arrows(id, b, after: true);
        bool here = At == id && Focus == 0 && (Ring || _popup == null);
        float next = value + (dx - dy) * step * (Shift ? 10 : 1);
        if (here && Ring) { if (Take(Keys.PageUp)) next += step * 10; else if (Take(Keys.PageDown)) next -= step * 10; else if (Take(Keys.Home)) next = min; else if (Take(Keys.End)) next = max; }
        if (here && Take(Keys.Delete)) { started = reset = true; return true; }
        next = Math.Clamp(MathF.Round(next / step * 1000) / 1000 * step, min, max);
        if (dx + dy == 0 && Math.Abs(next - value) < step * .6f || next == value) return false;
        // Una raffica di frecce è una modifica sola: un solo passo indietro la annulla tutta.
        started = _nudged.Id != id || Sync.Qpc.Now - _nudged.At > .8;
        _nudged = (id, Sync.Qpc.Now);
        value = next;
        return true;
    }

    // ------------------------------------------------------------ caselle di testo

    int _caret;
    bool _all;                                            // tutto selezionato: scrivere sostituisce
    int _writing;

    /// <param name="whole">Il primo clic sceglie tutto: per ciò che di solito si riscrive da capo.</param>
    public bool Input(int id, Box b, ref string text, string placeholder, bool whole = false)
    {
        const int Longest = 60;
        Tell(id, Role.Edit, placeholder, b, value: text);
        Holds(id, b, writes: true);
        var inner = b.Inset(10 * S, 0);
        float size = Body * S;
        bool over = Over(b, id), done = false;
        if (over) Cursor = 32513;
        if (Focus == id && _writing != id) (_writing, _caret) = (id, text.Length);
        if (Focus == id) _caret = Math.Min(_caret, text.Length);      // il cursore è uno solo: le altre caselle non lo toccano
        float shift = Focus == id ? Math.Max(0, P.Measure(text[.._caret], Painter.Regular, size) - inner.W + 2 * S) : 0;
        if (over && Pressed)
        {
            bool fresh = Focus != id;
            (Focus, _writing, At, Ring, _all, Active, _pressHit, Again) = (id, id, id, false, false, id, true, true);
            _caret = 0;
            while (_caret < text.Length && inner.X - shift + P.Measure(text[..(_caret + 1)], Painter.Regular, size) - .5f * P.Measure(text[_caret..(_caret + 1)], Painter.Regular, size) < Mouse.X) _caret++;
            if (Double || whole && fresh) _all = text.Length > 0;
        }
        bool focused = Focus == id;
        if (focused)
        {
            foreach (char c in Typed)
            {
                if (c >= ' ' || c == '\b' && _all) { if (_all) (text, _caret, _all) = ("", 0, false); }
                else if (c == '\b' && _caret > 0) { text = text.Remove(--_caret, 1); continue; }
                if (c >= ' ' && text.Length < Longest) text = text.Insert(_caret++, c.ToString());
            }
            if (Key != 0 && Key is Keys.Left or Keys.Right or Keys.Home or Keys.End) { _caret = Key switch { Keys.Left => _all ? 0 : _caret - 1, Keys.Right => _all ? text.Length : _caret + 1, Keys.Home => 0, _ => text.Length }; _all = false; Take(Key); }
            if (Take(Keys.Delete)) { if (_all) (text, _caret, _all) = ("", 0, false); else if (_caret < text.Length) text = text.Remove(_caret, 1); }
            if (Control && Take('A')) _all = text.Length > 0;
            _caret = Math.Clamp(_caret, 0, text.Length);
            if (Take(Keys.Enter)) { done = true; Focus = 0; Ring = true; Again = true; }
            if (!_inPopup && Take(Keys.Esc)) { Focus = 0; Ring = true; Again = true; }
            shift = Math.Max(0, P.Measure(text[.._caret], Painter.Regular, size) - inner.W + 2 * S);
        }
        P.Fill(b, Ink.Back, 6 * S);
        P.Stroke(b, focused ? Ink.Accent : Ink.Edge, 6 * S, focused ? 1.5f * S : 1);
        PushClip(inner.Inset(-S, 2 * S), out var before);
        if (focused && _all && text.Length > 0) P.Fill(new(inner.X, b.Y + 7 * S, P.Measure(text, Painter.Regular, size), b.H - 14 * S), Ink.Selected);
        if (focused && text.Length > 0) { See(text, inner); P.Text(text, inner with { X = inner.X - shift, W = 1e5f }, Ink.Text, Painter.Regular, size); }
        else Letter(inner, text.Length > 0 ? text : placeholder, text.Length > 0 ? Ink.Text : Ink.Faint);
        if (focused && !_all) P.Fill(new(inner.X - shift + P.Measure(text[.._caret], Painter.Regular, size), b.Y + 7 * S, Math.Max(1, 1.5f * S), b.H - 14 * S), Ink.Accent);
        PopClip(before);
        return done;
    }

    // ------------------------------------------------------------ aree che scorrono e riquadri sovrapposti

    /// <summary>
    /// Una zona più alta del suo riquadro. La rotella avanza quanto dice Windows, con un breve addolcimento; un touchpad si segue così com'è.
    /// La barra resta sotto il punto in cui la si è presa, anche se il mouse esce dal riquadro.
    /// </summary>
    /// <param name="content">Riceve l'area disponibile con l'altezza di partenza e restituisce la y finale.</param>
    public void Scroll(int id, Box b, Func<Box, float> content)
    {
        float offset = _scroll.GetValueOrDefault(id), aim = _aim.GetValueOrDefault(id, offset), most = _most.GetValueOrDefault(id, float.MaxValue);
        bool direct = Calm;
        if (Wheel != 0 && Over(b) && most > 0)
        {
            aim -= Wheel * (Preferences.WheelLines < 0 ? b.H * .9f : Preferences.WheelLines * 30 * S);
            direct |= Smooth;
            Wheel = 0;
        }
        float Size() => Math.Max(32 * S, b.H * b.H / (b.H + most));
        if (most is > 0 and < float.MaxValue)
        {
            float size = Size(), room = b.H - size - 4 * S, top = b.Y + 2 * S + room * (offset / most);
            if (Drag(id ^ 77, new(b.Right - 14 * S, b.Y, 14 * S, b.H), out bool started))
            {
                // Sulla barra la si prende dov'è; accanto si avanza di una pagina.
                if (started) { _pressHit = true; _grip = Mouse.Y >= top && Mouse.Y < top + size ? Mouse.Y - top : float.NaN; if (float.IsNaN(_grip)) aim += Math.Sign(Mouse.Y - top) * b.H * .9f; }
                if (!float.IsNaN(_grip) && !started) { aim = (Mouse.Y - _grip - b.Y - 2 * S) / Math.Max(1, room) * most; direct = true; }
            }
        }
        aim = Math.Clamp(aim, 0, most);
        if (offset != aim)
        {
            offset += (aim - offset) * (direct ? 1 : 1 - MathF.Exp(-_dt / .035f));
            if (Math.Abs(aim - offset) < .6f) offset = aim; else Moving = true;
        }

        PushClip(b, out var before);
        var (outer, view) = (_area, _view);
        (_area, _view, _aim[id]) = (id, b, aim);
        float at = b.Y - MathF.Round(offset), height = content(b with { Y = at }) - at;
        (_area, _view) = (outer, view);
        PopClip(before);

        most = _most[id] = Math.Max(0, height - b.H);
        // Pagina su, pagina giù, inizio e fine valgono per la zona che si sta guardando, se il controllo attivo non li ha usati per sé.
        if (Key != 0 && Focus == 0 && most > 0 && (_popup == null || _inPopup) && (b.Has(Mouse) || At != 0 && _stops.Exists(s => s.Id == At && b.Has(new(s.Box.X, Math.Clamp(s.Box.Y, b.Y, b.Bottom - 1))))))
        {
            float jump = Take(Keys.PageDown) ? b.H * .9f : Take(Keys.PageUp) ? -b.H * .9f : Take(Keys.End) ? 1e6f : Take(Keys.Home) ? -1e6f : 0;
            if (jump != 0) { _aim[id] = Math.Clamp(_aim[id] + jump, 0, most); Moving = true; }
        }
        if (offset > most) { _aim[id] = offset = most; Again = true; }
        if (_aim[id] > most) _aim[id] = most;
        _scroll[id] = offset;
        if (most <= 0) return;
        float shown = Size();
        bool held = Active == (id ^ 77);
        P.Fill(new(b.Right - 9 * S, b.Y + 2 * S + (b.H - shown - 4 * S) * (offset / most), 6 * S, shown), held ? Ink.Dim : Mix(Ink.Grip, Ink.Dim, Heat(id ^ 77, Over(new(b.Right - 14 * S, b.Y, 14 * S, b.H), id ^ 77))), 3 * S);
    }

    public void ResetScroll(int id) { _scroll.Remove(id); _aim.Remove(id); _most.Remove(id); }
    /// <summary>Di quanto è scorsa una zona, per le prove.</summary>
    internal float Offset(int id) => _scroll.GetValueOrDefault(id);
    internal IEnumerable<float> Offsets => _scroll.Values;

    /// <summary>Scorre un'area quanto basta perché una sua riga si veda tutta. Se è già in vista non si muove nulla.</summary>
    public void Reveal(int id, float at, float size, float room, float whole)
    {
        float now = _aim.GetValueOrDefault(id, _scroll.GetValueOrDefault(id)), most = Math.Max(0, whole - room);
        if (at >= now && at + size <= now + room) return;
        // Un passo alla volta scorre di poco; da lontano la riga finisce al centro.
        bool near = at + size > now - room && at < now + 2 * room;
        _aim[id] = _scroll[id] = Math.Clamp(!near ? at - (room - size) / 2 : at < now ? at : at + size - room, 0, most);
    }

    public void Open(int id, Box b, Action<Box> content)
    {
        if (_popupId == id && _popup != null) { ClosePopup(); return; }
        if (_popup == null) _back = At;
        (_popup, _popupBox, _popupId, _popupTips) = (content, b, id, false);
        if (Ring) At = 0;
        Again = true;
    }
    public void TipsInPopup() => _popupTips = true;

    /// <summary>Clic su un comando che apre un riquadro. Se ne era aperto un altro, lo stesso clic chiude quello e apre questo.</summary>
    public bool Opener(int id, Box b, string? tip = null)
    {
        if (Pressed && _popup != null && !_inPopup && _popupId != id && !_popupBox.Has(Mouse) && _clip.Has(Mouse) && b.Has(Mouse)) ClosePopup();
        bool keyed = At == id && Ring && Focus == 0 && _popup == null && (Take(Keys.Down) || Take(Keys.F4));
        return Click(id, b, tip) || keyed;
    }

    /// <summary>Elenco a discesa, aperto sulla voce attuale.</summary>
    /// <param name="read">Le voci: si chiedono solo nell'istante in cui l'elenco si apre.</param>
    /// <param name="choose">Riceve l'indice della voce scelta.</param>
    public void Dropdown(int id, Box b, string current, Func<string[]> read, Action<int> choose, Box limits)
    {
        See("menu " + id, b);
        Tell(id, Role.Combo, current, b, value: current);
        bool click = Opener(id, b);
        P.Fill(b, Surface(id, b), 6 * S);
        Outline(b, 6);
        Letter(new(b.X + 10 * S, b.Y, b.W - 34 * S, b.H), current);
        Glyph(new(b.Right - 26 * S, b.Y, 20 * S, b.H), Icon.Down, Ink.Dim, 10);
        if (!click) return;
        var options = read();
        Do(() => List(id, b, [.. options.Select(o => (o, ""))], Array.IndexOf(options, current), choose, limits));
    }

    /// <summary>Un elenco di voci accanto a un comando, tutto dentro lo schermo. Frecce o iniziale per muoversi, Invio per scegliere, Esc per chiudere.</summary>
    public void List(int id, Box b, (string Text, string Note)[] options, int selected, Action<int> choose, Box limits, float width = 0)
    {
        // Sotto il comando se ci sta, altrimenti dalla parte con più spazio: mai sopra il comando stesso.
        float row = 32 * S, height = options.Length * row + 8 * S, below = limits.Bottom - b.Bottom - 4 * S, above = b.Y - 4 * S - limits.Y;
        bool down = height <= below || below >= above;
        height = Math.Min(height, Math.Min(limits.H * .7f, down ? below : above));
        width = Math.Max(b.W, width);
        int scroll = id ^ 5, marked = selected;
        ResetScroll(scroll);
        if (selected >= 0) _aim[scroll] = _scroll[scroll] = Math.Clamp(selected * row - (height - row) / 2, 0, Math.Max(0, options.Length * row + 8 * S - height));
        float x = Math.Clamp(b.X, limits.X, Math.Max(limits.X, limits.Right - width));
        Open(id, new(x, down ? b.Bottom + 4 * S : b.Y - 4 * S - height, width, height), box =>
        {
            int list = At = Id(id, "elenco");
            int to = Take(Keys.Down) ? Math.Min(marked + 1, options.Length - 1) : Take(Keys.Up) ? Math.Max(0, marked - 1) : Take(Keys.Home) ? 0 : Take(Keys.End) ? options.Length - 1
                : Take(Keys.PageDown) ? Math.Min(marked + 8, options.Length - 1) : Take(Keys.PageUp) ? Math.Max(0, marked - 8) : Typed.Length == 1 && Typed[0] > ' ' ? Starting(Typed) : -1;
            if (to >= 0) { marked = to; Ring = true; Reveal(scroll, marked * row, row, box.H - 8 * S, options.Length * row); Again = true; }
            if ((Take(Keys.Enter) || Take(Keys.Space)) && marked >= 0) { int index = marked; ClosePopup(); Do(() => choose(index)); return; }
            if (Take(Keys.Tab)) { ClosePopup(); Again = true; return; }
            Scroll(scroll, box.Inset(0, 4 * S), area =>
            {
                for (int i = 0; i < options.Length; i++)
                {
                    var cell = new Box(area.X + 4 * S, area.Y + i * row, area.W - 8 * S, row);
                    if (cell.Bottom < box.Y || cell.Y > box.Bottom) continue;      // le voci possono essere centinaia: si disegnano solo quelle in vista
                    int entry = Id(id, i);
                    Tell(list, Role.Item, options[i].Text, cell, i == selected, here: i == marked);
                    if (Click(entry, cell, stop: false)) { int index = i; ClosePopup(); Do(() => choose(index)); }
                    if (Over(cell, entry)) P.Fill(cell, Active == entry ? Ink.Press : Ink.Hover, 5 * S);
                    if (i == marked && Ring) { P.Fill(cell, Ink.Selected, 5 * S); P.Stroke(cell, Ink.Text, 5 * S, 1.5f * S); }
                    if (i == selected) Glyph(new(cell.X + 6 * S, cell.Y, 16 * S, cell.H), Icon.Check, i == marked && Ring ? Ink.OnSelected : Ink.Accent, 12);
                    float left = cell.X + 28 * S, note = options[i].Note.Length > 0 ? Wide(options[i].Note, Small) + 14 * S : 0;
                    Letter(new(left, cell.Y, cell.Right - left - 8 * S - note, cell.H), options[i].Text, i == marked && Ring ? Ink.OnSelected : Ink.Text);
                    if (note > 0) Letter(new(cell.Right - note, cell.Y, note - 8 * S, cell.H), options[i].Note, Ink.Faint, Small, 1);
                }
                return area.Y + options.Length * row;
            });
        });

        int Starting(string letter)
        {
            for (int i = 1; i <= options.Length; i++) if (options[(Math.Max(0, marked) + i) % options.Length].Text.StartsWith(letter, StringComparison.CurrentCultureIgnoreCase)) return (Math.Max(0, marked) + i) % options.Length;
            return -1;
        }
    }

    /// <summary>Selettore di colore: quadrato saturazione/luminosità, barra della tinta, valore esadecimale e colori suggeriti.</summary>
    public void OpenColors(int id, Box anchor, Box limits, uint current, uint[] suggested, Action begin, Action<int> change, Action? release = null)
    {
        float w = 240 * S, h = 268 * S, left = Math.Clamp(anchor.Right - w, limits.X, Math.Max(limits.X, limits.Right - w)), top = anchor.Bottom + 6 * S;
        // In una finestra bassa può non starci né sotto né sopra: allora va di fianco, perché il colore che si sta cambiando resti in vista.
        if (top + h > limits.Bottom) top = anchor.Y - 6 * S - h;
        if (top < limits.Y) (left, top) = (Math.Max(4 * S, anchor.X - 8 * S - w), Math.Clamp(anchor.Y - h / 2, limits.Y, Math.Max(limits.Y, limits.Bottom - h)));
        var (hue, saturation, value) = Hsv.To(current);
        string hex = (current & 0xFFFFFF).ToString("X6");
        void Set(bool started) { if (started) begin(); uint c = Hsv.From(hue, saturation, value) & 0xFFFFFF; hex = c.ToString("X6"); change((int)c); Again = true; }
        // Un colore quasi grigio o quasi nero non ha una tinta da cambiare: scegliendone una, la prende.
        void Awake() { if (saturation < .12f) saturation = .6f; if (value < .2f) value = .7f; }
        bool Nudge(int part) { bool first = _nudged.Id != part || Sync.Qpc.Now - _nudged.At > .8; _nudged = (part, Sync.Qpc.Now); return first; }
        Open(id, new(left, top, w, h), box =>
        {
            var square = new Box(box.X + 12 * S, box.Y + 12 * S, w - 24 * S, 140 * S);
            P.Gradient(square, false, 0xFFFFFFFF, Hsv.From(hue, 1, 1));
            P.Gradient(square, true, 0x00000000, 0xFF000000);
            int sv = Id(id, "sv"), bh = Id(id, "h");
            Say("Saturazione e luminosità", $"{saturation * 100:0}%, {value * 100:0}%"); Tell(sv, Role.Slider, "", square);
            if (Drag(sv, square, out bool s1, 32515)) { saturation = Math.Clamp((Mouse.X - square.X) / square.W, 0, 1); value = 1 - Math.Clamp((Mouse.Y - square.Y) / square.H, 0, 1); Set(s1); }
            if (Arrows(sv, square) is var (sx, sy) && sx + sy != 0) { saturation = Math.Clamp(saturation + sx * .02f, 0, 1); value = Math.Clamp(value - sy * .02f, 0, 1); Set(Nudge(sv)); }
            var at = new Vector2(square.X + saturation * square.W, square.Y + (1 - value) * square.H);
            P.Circle(at, 7 * S, 0xFF000000); P.Circle(at, 6 * S, 0xFFFFFFFF); P.Circle(at, 4.5f * S, Hsv.From(hue, saturation, value));
            var bar = new Box(square.X, square.Bottom + 12 * S, square.W, 14 * S);
            P.Gradient(bar, false, Hsv.From(0, 1, 1), Hsv.From(1 / 6f, 1, 1), Hsv.From(2 / 6f, 1, 1), Hsv.From(3 / 6f, 1, 1), Hsv.From(4 / 6f, 1, 1), Hsv.From(5 / 6f, 1, 1), Hsv.From(0, 1, 1));
            Say("Tinta", $"{hue * 360:0}°"); Tell(bh, Role.Slider, "", bar);
            if (Drag(bh, bar, out bool s2)) { hue = Math.Clamp((Mouse.X - bar.X) / bar.W, 0, .9999f); Awake(); Set(s2); }
            if (Arrows(bh, bar) is var (hx, hy) && hx + hy != 0) { hue = Math.Clamp(hue + (hx + hy) / 180f, 0, .9999f); Awake(); Set(Nudge(bh)); }
            P.Fill(new(bar.X + hue * bar.W - 2 * S, bar.Y - 3 * S, 4 * S, bar.H + 6 * S), 0xFFFFFFFF, 2 * S);
            var entry = new Box(bar.X, bar.Bottom + 12 * S, 92 * S, 30 * S);
            if (release != null && Button(entry with { X = entry.Right + 10 * S, W = square.Right - entry.Right - 10 * S }, "Automatico", tip: "Toglie questo colore: torna a deciderlo l'aspetto del brano")) { ClosePopup(); release(); }
            Say("Codice del colore", hex);
            string before = hex;
            Input(Id(id, "hex"), entry, ref hex, "RRGGBB", whole: true);
            // Appena il codice è completo il colore cambia, senza dover premere Invio. Tutto ciò che si scrive in una volta si annulla insieme.
            if (hex != before && hex.Trim().TrimStart('#') is { Length: 6 } clean && uint.TryParse(clean, System.Globalization.NumberStyles.HexNumber, null, out uint typed))
            {
                (hue, saturation, value) = Hsv.To(typed);
                if (Nudge(Id(id, "hex"))) begin();
                change((int)typed);
                Again = true;
            }
            for (int i = 0; i < Math.Min(8, suggested.Length); i++)
            {
                var swatch = new Box(bar.X + i * 26.8f * S, entry.Bottom + 10 * S, 24 * S, 24 * S);
                P.Fill(swatch, suggested[i] | 0xFF000000, 5 * S);
                P.Stroke(swatch, Ink.Edge, 5 * S);
                Tell(Id(id, "c", i), Role.Button, $"Colore {suggested[i] & 0xFFFFFF:X6}", swatch);
                if (Click(Id(id, "c", i), swatch)) { (hue, saturation, value) = Hsv.To(suggested[i]); Set(true); }
            }
        });
    }
}
