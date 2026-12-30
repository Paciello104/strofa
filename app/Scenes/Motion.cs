using System.Numerics;
using Strofa.Render;
using Strofa.Styles;

namespace Strofa.Scenes;

/// <summary>Dove si trova una parola nella tavola dei caratteri e quale rettangolo occupa nella composizione.</summary>
struct Cell
{
    public Vector2 Center, Half;      // pixel della composizione, margine per l'alone incluso
    public Vector4 Uv;
    public float AtFrom, AtTo;        // bordi del quadrilatero rispetto alla parola: 0 inizio, 1 fine
    public float[] Cuts;              // tagli tra una lettera e l'altra, da 0 a 1 sulla larghezza del quadrilatero
    public bool Part;                 // una lettera sola
    public float Before, After;       // quanto margine vuoto si porta dietro: solo la prima e l'ultima lettera ne hanno
}

/// <summary>
/// Animazione come funzione del solo tempo del brano: nessuno stato tra un fotogramma e l'altro.
/// Pausa, spostamenti e frame rate diversi danno sempre la stessa immagine nello stesso istante.
/// </summary>
ref struct Motion
{
    readonly Plan _plan;
    readonly Cell[] _cells;
    readonly Look _look;
    readonly Span<GpuItem> _output;
    readonly Vector3 _text, _accent, _onMark;
    readonly int _mark;
    readonly float _outline;
    readonly float _speed, _force, _pulse, _glow, _beat, _opacity, _scale, _angle, _shutter;
    readonly Vector2 _move, _camera, _size;
    readonly Vector2 _low, _high;     // l'area da cui le parole non escono, nemmeno a metà di un ingresso
    readonly bool _rolls;             // le frasi scorrono: arrivate al margine sfumano invece di fermarsi
    Vector2 _from, _to;               // di quanto si sposta e si riduce la composizione in questo istante per starci
    float _hold = 1;
    readonly ulong _seed;
    double _time;
    float _fade = 1;
    Vector2 _behind;                  // spostamento delle copie che formano il volume
    float _dark;
    int _count;

    public Motion(Plan plan, Cell[] cells, Look look, ulong seed, double time, float beat, Span<GpuItem> output)
    {
        _output = output;
        (_plan, _cells, _look, _time, _seed) = (plan, cells, look, time, seed);
        bool compact = plan.View.Compact;
        (_text, _accent, _) = look.Ink(plan.View.Clear);
        // Su una targhetta la parola prende il colore del fondo, o il bianco se la targhetta è scura.
        (_mark, _outline) = (plan.Kind is SceneKind.Karaoke or SceneKind.List or SceneKind.Vertical or SceneKind.Echo ? 0 : look.Pick(P.Mark), look[P.Outline]);
        _onMark = Look.Luma(_accent) < .42f ? Vector3.One : Look.Luma(look.Color(P.Base)) < .3f ? look.Color(P.Base) * .8f : new(.04f);
        _shutter = look[P.Smear] * .036f * look[P.Speed];
        _speed = look[P.Speed]; _force = look[P.Motion]; _pulse = look[P.Pulse];
        _glow = look[P.Glow];
        _beat = 1 + .022f * beat * look[P.Beat] * _force;
        _opacity = plan.Opacity * plan.Left * look[P.Opacity];
        _size = new(plan.View.Width, plan.View.Height);
        _scale = look[P.Scale];
        _angle = plan.Turn + (look[P.Turn] + look[P.Angle]) * MathF.PI / 180;
        _move = new Vector2(look[P.MoveX], look[P.MoveY]) * _size;
        _camera = compact ? default : Camera(time, seed) * look[P.Camera];
        _rolls = plan.Kind is SceneKind.Karaoke or SceneKind.List;
        (_low, _high) = Area();
    }

    readonly (Vector2 Low, Vector2 High) Area()
    {
        var view = _plan.View;
        float rim = Safe.Edge(view);
        Vector2 low = new(view.Inset + rim, rim), high = new(view.Width - rim, view.Height - rim);
        if (_plan.Zone.To > 0 && !view.Compact) (low.X, high.X) = (Math.Max(low.X, _plan.Zone.From), Math.Min(high.X, _plan.Zone.To));
        if (!view.Compact && (_look[P.TiltX] != 0 || _look[P.TiltY] != 0))
        {
            // La prospettiva avvicina un lato, che si ingrandisce: l'area si stringe quanto basta perché anche quello resti dentro.
            var (sx, cx) = MathF.SinCos(_look[P.TiltX] * MathF.PI / 180); var (sy, cy) = MathF.SinCos(_look[P.TiltY] * MathF.PI / 180);
            float most = 1;
            for (int k = 0; k < 4; k++)
            {
                var p = (new Vector2(k % 2 == 0 ? low.X : high.X, k < 2 ? low.Y : high.Y) - _size / 2) / _size.Y;
                Vector3 r = new(p.X * cy, p.Y, -p.X * sy);
                r = new(r.X, r.Y * cx - r.Z * sx, r.Y * sx + r.Z * cx);
                float w = Math.Max(.2f, 1 + r.Z / 1.6f);
                most = Math.Max(most, Math.Max(Math.Abs(r.X / w / p.X), Math.Abs(r.Y / w / p.Y)));
            }
            (low, high) = (_size / 2 + (low - _size / 2) / most, _size / 2 + (high - _size / 2) / most);
        }
        // Chi ha portato di proposito le parole oltre il margine le ritrova lì.
        if (_plan.Moved || _move != default || _look[P.Scale] > 1 || _look[P.Turn] != 0)
        {
            var (from, to) = Extent(_scale, 1, default, true);
            var air = _size * .03f;
            (low, high) = (Vector2.Min(low, from - air), Vector2.Max(high, to + air));
        }
        return (low, high);
    }

    /// <summary>Il rettangolo che contiene tutte le parole ferme, aloni e volume compresi, con lo zoom e la rotazione dati.</summary>
    /// <param name="depth">Profondità comune; zero: ogni parola ha la sua.</param>
    /// <param name="still">Vero per non contare la camera.</param>
    readonly (Vector2 Low, Vector2 High) Extent(float zoom, float depth, Vector2 shift, bool still = false)
    {
        Vector2 low = new(float.MaxValue), high = new(float.MinValue);
        var (sin, cos) = MathF.SinCos(_angle);
        float halo = _glow > 0 || _look[P.Shadow] > 0 ? Safe.Halo : .02f, thick = _look[P.Depth] * .67f;
        foreach (var item in _plan.Items)
        {
            if (item.Context != 0) continue;
            var at = new Vector2(item.Left + item.Right, item.Top + item.Bottom) / 2 - _plan.Center;
            at = at * zoom + shift - (still ? default : _camera * _size * (depth > 0 ? depth : item.Depth));
            at = _plan.Center + _move + new Vector2(at.X * cos - at.Y * sin, at.X * sin + at.Y * cos);
            var half = Leaning(new Vector2(item.Right - item.Left, item.Bottom - item.Top) / 2, item.Angle + _angle) * zoom + new Vector2(halo * item.Size * zoom);
            low = Vector2.Min(low, at - half);
            high = Vector2.Max(high, at + half + new Vector2(.82f, .95f) * (thick * item.Size));
        }
        return (low, high);
    }

    /// <summary>Mezze misure del rettangolo che contiene un rettangolo ruotato.</summary>
    static Vector2 Leaning(Vector2 half, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        (sin, cos) = (Math.Abs(sin), Math.Abs(cos));
        return new(half.X * cos + half.Y * sin, half.X * sin + half.Y * cos);
    }

    /// <summary>
    /// Camera, zoom, battito e inclinazione allargano la frase: se in questo istante supera l'area sicura la si riduce e la si sposta quanto basta.
    /// Dipende con continuità dal tempo, quindi non si vede come uno scatto: il movimento rallenta fino al margine e lì si ferma.
    /// </summary>
    void Hold(float zoom, float depth, Vector2 shift = default)
    {
        var (low, high) = Extent(zoom * _scale * _beat, depth, shift * _scale * _beat);
        Vector2 size = high - low, room = _high - _low;
        _hold = Math.Min(1, Math.Min(room.X / Math.Max(1, size.X), room.Y / Math.Max(1, size.Y)));
        _from = (low + high) / 2;
        _to = Vector2.Clamp(_from, _low + size * _hold / 2, Vector2.Max(_low + size * _hold / 2, _high - size * _hold / 2));
    }

    /// <summary>Lento movimento a mano della camera, in frazioni dello schermo. Lo condividono fondo, particelle e testo.</summary>
    public static Vector2 Camera(double time, ulong seed)
    {
        float phase = seed % 1000 * .01f;
        return new((float)(Math.Sin(time * .11 + phase) * .011 + Math.Sin(time * .27 + phase * 2) * .004),
                   (float)(Math.Cos(time * .13 + phase) * .008 + Math.Sin(time * .31 + phase) * .003));
    }

    public int Write()
    {
        if (_plan.Kind == SceneKind.Note) { Note(); return _count; }
        if (_plan.Kind == SceneKind.Badge) { Badge(); return _count; }
        double now = _time;
        float trail = _look[P.Trail], depth = _look[P.Depth];
        if (trail > .01f)
            for (int k = 4; k > 0; k--)
            {
                _time = now - k * .034 * (.6 + trail);
                _fade = trail * .34f / k;
                Scene();
            }
        (_time, _fade) = (now, 1);
        if (depth > .01f)
        {
            // Copie scure sfalsate: danno spessore alle lettere senza geometria 3D.
            const int Layers = 7;
            var lean = new Vector2(.55f + _camera.X * 18, .75f + _camera.Y * 18);
            for (int k = Layers; k > 0; k--) { _behind = lean * (depth * .016f * k); _dark = .30f + .35f * (1 - (float)k / Layers); Scene(); }
            (_behind, _dark) = (default, 0);
        }
        Shadowed();
        Scene();
        return _count;
    }

    /// <summary>La parola chiave una seconda volta, enorme e appena visibile, dietro alla frase: riempie il vuoto senza aggiungere niente da leggere.</summary>
    void Shadowed()
    {
        float force = _look[P.Ghost];
        if (force <= 0 || _plan.View.Compact || _plan.Kind is SceneKind.Karaoke or SceneKind.List or SceneKind.Card or SceneKind.Echo or SceneKind.Vertical) return;
        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            if (!item.Key) continue;
            Vector2 ink = new(item.Right - item.Left, item.Bottom - item.Top), room = _high - _low;
            float grow = Math.Min(Math.Min(room.X * .97f / ink.X, room.Y * .94f / ink.Y), 8);
            if (grow < 1.5f) return;                               // è già grande: un'eco della stessa misura sarebbe solo confusione
            float shown = Smooth(Unit(_time - _plan.VisibleFrom, .9)) * (1 - Exit(0));
            Vector2 half = ink * grow / 2, at = _plan.Center + _move + new Vector2(_plan.Side * (Life() - .5f) * .05f * _size.X * _force, 0);
            at = Vector2.Clamp(at, _low + half, Vector2.Max(_low + half, _high - half));
            if (shown <= 0 || _count == _output.Length) return;
            _output[_count++] = new GpuItem
            {
                Box = new(at, _cells[i].Half.X, _cells[i].Half.Y), Uv = _cells[i].Uv, Turn = new(grow, 0, 0, grow), Lit = new(item.Color ?? _accent, .13f * force * shown * _opacity), Fx = new(2, .1f, .30f, 0), Clip = new(-1e6f, 1e6f, 0, 1),
            };
            return;
        }
    }

    /// <summary>Il contorno di una parola che deve ancora arrivare, fermo dove lei si fermerà. Quando arriva lo riempie.</summary>
    void Await(int i, float zoom, float depth, Vector2 shift, float exit)
    {
        if (_outline <= 0 || _dark > 0 || _fade < 1) return;
        var item = _plan.Items[i];
        double from = Math.Max(_plan.VisibleFrom, item.Since - .12) + .015 * item.Order;
        float shown = Smooth(Unit(_time - from, .35)) * (1 - Smooth(Unit(_time - item.Start - Math.Min(.25, item.Room), Math.Min(.45, .10 + 1.5 * item.Room)))) * (1 - exit);
        if (shown > 0) Push(_cells[i], item, Place(_cells[i].Center, zoom, depth) + shift, new(zoom), item.Angle, _text, 0, unlit: .75f * _outline * shown, fill: -1, outlined: true);
    }

    /// <summary>Il segno sulla parola chiave, tracciato da sinistra a destra mentre arriva. Sta sotto alla parola e si muove con lei.</summary>
    void Mark(PlanItem item, float zoom, float depth, Vector2 shift, float exit)
    {
        if (_mark == 0 || !item.Key || _dark > 0 || _fade < 1) return;
        // Più segni di fila formano una parola sola: il segno è uno, e lo disegna il primo.
        float before = item.Left, after = item.Right, above = item.Top, under = item.Bottom;
        foreach (var other in _plan.Items)
        {
            if (!other.Key || other.Row != item.Row || other.Context != item.Context) continue;
            if (other.Order < item.Order) return;
            (before, after, above, under) = (Math.Min(before, other.Left), Math.Max(after, other.Right), Math.Min(above, other.Top), Math.Max(under, other.Bottom));
        }
        float length = _mark == 2 ? .42f : .60f, drawn = OutQuint(Unit((_time - item.Start + .14) * Math.Max(_speed, .5 * length / (item.Room + .14)), length)), size = item.Size, line = item.Y + item.Box.Baseline * size;
        if (drawn <= 0 || exit >= 1) return;
        var (left, right, top, bottom, alpha) = _mark switch
        {
            1 => (before, after, Math.Max(line + .11f * size, under + .05f * size), 0f, 1f),
            2 => (before - .10f * size, after + .10f * size, above - .075f * size, under + .075f * size, 1f),
            _ => (before - .05f * size, after + .05f * size, line - .30f * size, line + .055f * size, .62f),
        };
        if (_mark == 1) bottom = top + Math.Max(2, .052f * size);
        var center = new Vector2(left + (right - left) * drawn / 2, (top + bottom) / 2);
        // Un'inclinazione propria della parola vale anche per il segno: ruota attorno alla parola, non attorno a sé.
        if (item.Angle != 0)
        {
            var (sin, cos) = MathF.SinCos(item.Angle);
            Vector2 middle = new((item.Left + item.Right) / 2, (item.Top + item.Bottom) / 2), off = center - middle;
            center = middle + new Vector2(off.X * cos - off.Y * sin, off.X * sin + off.Y * cos);
        }
        var cell = new Cell { Center = center, Half = new((right - left) * drawn / 2, (bottom - top) / 2), Uv = new(0, 0, 1, 1), AtFrom = 0, AtTo = 1, Cuts = [] };
        Push(cell, item, Place(center, zoom, depth) + shift, new(zoom), item.Angle, item.Color ?? _accent, alpha * (1 - exit), solid: true);
    }

    void Scene()
    {
        switch (_plan.Kind)
        {
            case SceneKind.Threshold when _plan.Entrance == 0: Threshold(); break;
            case SceneKind.Block when _plan.Entrance == 0 && MathF.Abs(_angle) < .001f: Block(); break;
            case SceneKind.Drift: Drift(); break;
            case SceneKind.Karaoke: Karaoke(); break;
            case SceneKind.List: List(); break;
            case SceneKind.Card: Card(); break;
            default: Words(); break;
        }
    }

    // ------------------------------------------------------------ comportamenti delle composizioni

    void Threshold()
    {
        bool compact = _plan.View.Compact;
        float zoom = compact ? 1 : 1 + .03f * _force * Life();
        Hold(zoom, 1);
        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            if (item.Entrance >= 0) { Word(i, zoom, 1, 0); continue; }
            // Ogni parola è al suo posto quando la si canta, anche se la frase è corta e lo stile è lento.
            double from = _plan.VisibleFrom + .014 * Math.Min(i, 12);
            float enter = OutCubic(Unit(_time - from, Math.Min(.42 / _speed, Math.Max(.16, 1.35 * (item.Start - from)))));
            float exit = Exit(.012 * i), hit = Hit(item, 3.0);
            const float Soft = .10f;
            Mark(item, zoom, 1, default, exit);
            var move = new Vector2(0, ((1 - enter) * .38f - exit * .30f) * item.Size * _force);
            Push(_cells[i], item, Place(_cells[i].Center, zoom, 1) + move, new(zoom * (1 + .035f * hit * _force)), item.Angle, Tone(item), enter * (1 - exit),
                unlit: Waiting(compact ? .50f : .24f) * enter * (1 - exit), fill: -Soft + Sung(item) * (1 + 2 * Soft), soft: Soft, blur: Math.Max(1 - enter, exit) * .85f, glow: .34f + .80f * hit, outlined: true);
        }
    }

    void Drift()
    {
        float life = Life();
        Hold(1 + .05f * life * _force, 0);
        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            if (_plan.Entrance > 0 || item.Entrance >= 0) { Word(i, 1 + .05f * life * item.Depth * _force, item.Depth, .02 * (_cells.Length - i)); continue; }
            var (since, rate) = Pace(item, (.16f, .25f), .13);
            Await(i, 1 + .05f * life * item.Depth * _force, item.Depth, default, Exit(.02 * (_cells.Length - i)));
            if (since <= 0) continue;
            float settle = OutQuint(Unit(since, .85)), focus = OutCubic(Unit(since, .50)), exit = Exit(.02 * (_cells.Length - i)), calm = Calm(rate);
            float alpha = Smooth(Unit(since, .24)) * (1 - exit);
            float zoom = 1 + (.05f * life + .06f * exit) * item.Depth * _force;
            float scale = zoom * (1 + (1 - settle) * (item.Key ? .24f : .12f) * _force * calm);
            var move = new Vector2((1 - settle) * _plan.Side * (item.Key ? .018f : .004f) * item.Depth * _size.X * _force * calm, 0);
            float hit = Hit(item, item.Key ? 1.6 : 2.6);
            Mark(item, zoom, item.Depth, default, exit);
            Push(_cells[i], item, Place(_cells[i].Center, zoom, item.Depth) + move, new(scale), item.Angle, Tone(item), alpha * (item.Key ? 1 : .88f),
                blur: Math.Max(1 - focus, exit), glow: item.Key ? .30f + .55f * hit : .10f + .25f * hit);
        }
    }

    void Block()
    {
        // La camera accompagna la riga che entra e finisce sull'intero blocco.
        int last = _plan.RowTop.Length - 1;
        float focus = 0, center = _plan.Center.Y;
        for (int r = 0; r <= last; r++)
        {
            float previous = r == 0 ? center : (_plan.RowTop[r - 1] + _plan.RowBottom[r - 1]) / 2;
            // Una riga che si canta in mezzo secondo non aspetta la camera: ci arriva prima della riga dopo.
            double lasts = (r < last ? _plan.RowStart[r + 1] : _plan.ExitAt) - _plan.RowStart[r];
            focus += InOut(Unit(_time - _plan.RowStart[r] + .25, Math.Clamp(lasts + .25, .30, .70))) * ((_plan.RowTop[r] + _plan.RowBottom[r]) / 2 - previous);
        }
        float whole = InOut(Unit(_time - _plan.RowStart[last], Math.Clamp(_plan.ExitAt - _plan.RowStart[last], .30, .90)));
        bool compact = _plan.View.Compact;
        float follow = compact ? 0 : (_look.Pick(P.Steady) == 1 ? .25f : 1) * _force * (1 - whole);
        float zoom = 1 + .12f * follow, shift = -focus * .30f * follow;
        Hold(zoom, .6f, new(0, shift));

        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            if (item.Entrance >= 0 || item.Angle != 0) { Word(i, zoom, .6f, 0, new(0, shift)); continue; }
            float slack = item.Size * .03f, height = _plan.RowBottom[item.Row] - _plan.RowTop[item.Row] + 2 * slack;
            float top = Place(new(0, _plan.RowTop[item.Row] - slack), zoom, .6f).Y + shift, bottom = Place(new(0, _plan.RowBottom[item.Row] + slack), zoom, .6f).Y + shift;
            float direction = item.Row % 2 == 0 ? 1 : -1;
            Await(i, zoom, .6f, new(0, shift), Exit(.035 * item.Row));
            Mark(item, zoom, .6f, new(0, shift), Exit(.035 * item.Row));
            int letters = _cells[i].Cuts.Length - 1;
            double step = Math.Min(.022, .20 / letters);
            var (began, rate) = Pace(item, (.06f + (float)step * (letters - 1), .25f + (float)step * (letters - 1)), .12);
            for (int k = 0; k < letters; k++)
            {
                double since = began - step * k;
                if (since <= 0) continue;
                float rise = 1 - OutQuint(Unit(since, .55));
                double leaving = (_time - _plan.ExitAt) / _plan.Haste - .035 * item.Row - .008 * k;
                float fall = InCubic(Unit(leaving, .38));
                if (fall >= 1) continue;
                // Il taglio serve solo a lettera in movimento, e l'alone si vede solo a taglio spento: niente bordi netti nella luce.
                bool cut = rise > .02f || leaving > 0;
                float light = Unit(.02f - rise, .02f) * (1 - Unit(leaving + .15, .15));
                float dy = (rise * direction - fall * direction) * height * zoom * 1.05f, run = -direction * height * zoom * 1.05f * 5 * MathF.Pow(1 - Unit(since, .55), 4) / .55f * rate / _speed;
                var part = Letter(_cells[i], k, item);
                Push(part, item, Place(part.Center, zoom, .6f) + new Vector2(0, shift + dy), new(zoom), 0, Tone(item), 1,
                    glow: light * (.12f + .30f * Hit(item, 1.6)), clipTop: cut ? top : -1e6f, clipBottom: cut ? bottom : 1e6f, going: new(0, run));
            }
        }
    }

    void Karaoke()
    {
        // Il passo dura quanto l'anticipo con cui parte: all'attacco la frase nuova è già quasi a posto, e la vecchia lascia leggere la sua ultima parola.
        float brisk = Math.Max(1, _speed), enter = InOut(Unit(_time - _plan.VisibleFrom, Composer.ExitTime * _plan.Lead / Composer.Lead / brisk)), exit = InOut(Unit(_time - _plan.ExitAt, Composer.ExitTime * _plan.Haste / brisk));
        // La frase sale di un posto quando entra e quando esce: chi legge vede scorrere un'unica lista.
        float shift = (1 - enter) * _plan.StepAfter - exit * _plan.StepBefore;
        float small = _plan.ContextScale, scale = float.Lerp(small, 1, enter) * float.Lerp(1, small, exit);
        const float Soft = .08f;
        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            var at = _cells[i].Center;
            if (item.Context != 0)
            {
                float near = MathF.Abs(item.Context) == 1 ? .34f : .20f;
                Push(_cells[i], item, Place(at, 1, 1) + new Vector2(0, (1 - enter) * _plan.StepAfter * .4f - exit * _plan.StepBefore * .4f), Vector2.One, 0, _text, near * enter * (1 - exit), glow: _plan.View.Compact ? -1 : 0);
                continue;
            }
            float hit = Hit(item, 2.4), sung = Sung(item);
            at = _plan.Center + (at - _plan.Center) * scale + new Vector2(0, shift);
            float alpha = enter * (1 - exit);
            Push(_cells[i], item, Place(at, 1, 1), new(scale * (1 + .02f * hit * _force)), item.Angle, item.Color ?? Vector3.Lerp(_text, _accent, Math.Min(1, hit * 1.2f)), alpha,
                unlit: Waiting(.34f) * alpha, fill: -Soft + sung * (1 + 2 * Soft), soft: Soft, blur: exit * .4f, glow: .22f + .7f * hit, outlined: true);
        }
    }

    // Aspetto di una frase dell'elenco secondo la distanza da quella corrente: precedente, corrente, successive.
    static readonly float[] Shine = [0, .20f, .40f, .38f, .28f, .19f, .11f, 0], Haze = [.6f, .35f, 0, .16f, .36f, .56f, .74f, .85f];
    const float Near = .86f;           // misura delle frasi non correnti

    void List()
    {
        var roll = _plan.Roll!;
        int count = roll.Height.Length, from = roll.Before, to = roll.Here;
        double at = roll.StepAt, room = roll.Room;
        if (roll.Dots >= 0)
        {
            if (_time < roll.StepAt) (to, at, room) = (roll.Dots, _plan.VisibleFrom, roll.StepAt - _plan.VisibleFrom);
            else from = roll.Dots;
        }
        if (from < 0) from = to;
        // Le frasi più in basso partono un attimo dopo: la colonna scorre come una fila, non come un blocco. Tutto finisce prima del passo successivo.
        double hurry = Math.Clamp(room / Roll.Usual, .2, 1) / Math.Max(1, _speed), length = Roll.Length * hurry, delay = .045 * hurry;
        Span<float> old = stackalloc float[count], next = stackalloc float[count], ease = stackalloc float[count];
        Tops(roll, from, old); Tops(roll, to, next);
        for (int e = 0; e < count; e++) ease[e] = InOut(MathF.Pow(Unit(_time - at - delay * Math.Max(0, e - to), length), .74f));
        float shown = (roll.Enters ? Smooth(Unit(_time - _plan.VisibleFrom, .6)) : 1) * (roll.Leaves ? 1 - Exit(0) : 1);

        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            int e = item.Slot;
            float t = ease[e], current = (e == from ? 1 - t : 0) + (e == to ? t : 0);
            float top = float.Lerp(old[e], next[e], t), scale = float.Lerp(Near, 1, current);
            float height = roll.Height[e] * scale, fade = Smooth(Unit(top + height - roll.Top, height)) * Smooth(Unit(roll.Bottom - top, height * .9f)) * shown;
            if (fade <= 0) continue;
            var center = new Vector2(roll.Axis + (_cells[i].Center.X - roll.Axis) * scale, top + (_cells[i].Center.Y - roll.Origin[e]) * scale);
            if (e == roll.Dots)
            {
                if (current <= 0) continue;
                // I puntini si accendono uno alla volta durante la pausa e respirano nell'attesa.
                float breath = 1 + .10f * MathF.Sin((float)_time * 2.4f + item.Order * .7f) * _force, sung = item.Word.SungAt(_time);
                Push(_cells[i], item, Place(center, 1, 1), new(breath * (.6f + .4f * current)), 0, _text, current * fade * (.28f + .72f * sung), glow: .5f * sung);
                continue;
            }
            float shine = float.Lerp(Of(Shine, Distance(roll, e, from)), Of(Shine, Distance(roll, e, to)), t) * fade, haze = float.Lerp(Of(Haze, Distance(roll, e, from)), Of(Haze, Distance(roll, e, to)), t);
            // La precedente si spegne con lo stesso disegno con cui era accesa: così il cambio di composizione non si vede.
            if (e == roll.Here) Sing(i, item, center, scale, shine, haze, current, fade, _plan.Entrance, _plan.Side);
            else if (e == roll.Before) Sing(i, item, center, scale, shine, haze, current, fade, roll.PastEntrance, roll.PastSide);
            else Push(_cells[i], item, Place(center, 1, 1), new(scale), 0, _text, shine, blur: haze, glow: Halo(haze, 0));
        }

        static float Of(float[] table, int distance) => table[Math.Clamp(distance + 2, 0, table.Length - 1)];
    }

    /// <summary>L'alone regge anche l'ombra: sulle frasi lontane e sfocate sparisce, altrimenti l'ombra sarebbe più scura del testo.</summary>
    static float Halo(float haze, float current) => Math.Max(0, .10f - .16f * haze) + .06f * current;

    /// <summary>Distanza in frasi dalla voce corrente. Durante una pausa la frase che segue i puntini è già la prima delle successive.</summary>
    static int Distance(Roll roll, int entry, int current)
    {
        if (roll.Offset[current] != Composer.Pause) return roll.Offset[entry] - roll.Offset[current];
        return roll.Offset[entry] >= 0 ? roll.Offset[entry] + 1 : roll.Offset[entry];
    }

    /// <summary>Ordinate di tutte le voci quando una di loro è quella corrente.</summary>
    static void Tops(Roll roll, int current, Span<float> tops)
    {
        tops[current] = roll.Anchor;
        for (int e = current + 1; e < tops.Length; e++) tops[e] = tops[e - 1] + Tall(e - 1);
        for (int e = current - 1; e >= 0; e--) tops[e] = tops[e + 1] - Tall(e);

        // I puntini occupano posto solo durante la pausa.
        float Tall(int e) => e == roll.Dots && e != current ? 0 : roll.Height[e] * (e == current ? 1 : Near) + roll.Gap;
    }

    /// <summary>
    /// La frase corrente dell'elenco: ogni parola si accende, si solleva e lampeggia sull'attacco. L'ingresso scelto dallo stile cambia il gesto;
    /// una nota tenuta fa passare un'onda tra le lettere.
    /// </summary>
    void Sing(int i, PlanItem item, Vector2 center, float scale, float shine, float haze, float current, float fade, int entrance, float way)
    {
        const float Soft = .10f;
        ref readonly var cell = ref _cells[i];
        int kind = item.Entrance >= 0 ? item.Entrance : entrance, letters = Math.Max(1, cell.Cuts.Length - 1);
        double since = _time - item.Start, length = item.End - item.Start;
        // Le modifiche dell'utente valgono quando la frase è in corso; da vicina sta in fila con le altre.
        center -= item.Shift * scale * (1 - current);
        scale *= float.Lerp(1 / item.Grow, 1, current);
        float hit = Hit(item, 2.2), sung = Sung(item), size = item.Size * scale, side = (item.Order % 2 == 0 ? 1 : -1) * way;
        float rise = kind switch { 2 => OutBack(Unit(since + .10, .50)) * 1.9f, 4 => Elastic(Unit(since + .06, .90)), _ => OutCubic(Unit(since + .08, .45)) } * .055f;
        float grow = kind switch { 3 => .20f, 4 => .13f, 10 => .08f, _ => .05f } * hit, turn = kind == 10 ? side * .10f * hit * _force : 0;
        var move = new Vector2(kind == 11 ? side * .16f * hit * size : 0, -rise * size) * _force * current;
        var color = Vector3.Lerp(_text, item.Color ?? Vector3.Lerp(_text, _accent, item.Key ? Math.Max(.85f, Math.Min(1, hit)) : Math.Min(1, hit * 1.1f)), current);
        float lit = float.Lerp(shine, fade, current), glow = Halo(haze, current) + (.70f * hit + (length > .7 && since > 0 && since < length ? .5f * (float)(since / length) : 0)) * current;
        float fill = -Soft + sung * (1 + 2 * Soft), zoom = scale * (1 + grow * _force * current), angle = (item.Angle + turn) * current;

        bool wave = letters > 1 && _force > .01f && (length > .75 || Plan.Splits(kind)) && since > -.3 && since < length + .6;
        if (!wave) { Push(cell, item, Place(center, 1, 1) + move, new(zoom), angle, color, lit, unlit: float.Lerp(shine, Waiting(shine), current), fill: fill, soft: Soft, blur: haze, glow: glow, outlined: current > .5f); return; }
        for (int k = 0; k < letters; k++)
        {
            float away = (float)(since - length * (k + .5) / letters) / (.16f + .10f * (float)Math.Min(1.5, length)), bump = MathF.Exp(-away * away) * _force * current;
            var part = Letter(cell, k, item);
            var at = center + (part.Center - cell.Center) * zoom;
            var lean = new Vector2(kind == 7 ? (Noise(MathF.Floor((float)_time * 24), k) - .5f) * .16f * size * bump : 0, -.10f * size * bump * (kind == 8 ? MathF.Cos(k * 1.3f) : 1));
            Push(part, item, Place(at, 1, 1) + move + lean, new(zoom * (1 + .13f * bump)), angle, color, lit, unlit: float.Lerp(shine, Waiting(shine), current), fill: fill, soft: Soft, blur: haze, glow: glow + .5f * bump, outlined: current > .5f);
        }
    }

    void Words()
    {
        float zoom = _plan.View.Compact ? 1 : 1 + .03f * _force * Life();
        Hold(zoom, 1);
        for (int i = 0; i < _cells.Length; i++) Word(i, zoom, 1, .012 * i);
    }

    void Card()
    {
        Hold(1, 1);
        for (int i = 0; i < _cells.Length; i++)
        {
            var item = _plan.Items[i];
            double since = _time - _plan.VisibleFrom - .07 * i;
            if (since <= 0) continue;
            float enter = OutCubic(Unit(since, .9 / _speed)), exit = Exit(.015 * i);
            Push(_cells[i], item, Place(_cells[i].Center, 1, 1), new(1 + ((1 - enter) * .06f + exit * .04f) * _force), 0, item.Voice ? _accent : _text, enter * (1 - exit), blur: Math.Max(1 - enter, exit), glow: .30f);
        }
    }

    void Note()
    {
        foreach (ref var cell in _cells.AsSpan())
            _output[_count++] = new GpuItem { Box = new(cell.Center, cell.Half.X, cell.Half.Y), Uv = cell.Uv, Turn = new(1, 0, 0, 1), Lit = new(_text, .85f), Fx = new(2, .1f, 0, 0), Clip = new(-1e6f, 1e6f, 0, 1) };
    }

    /// <summary>Titolo e artista del brano. <see cref="Plan.Center"/> è il centro della copertina in questo fotogramma, che li porta con sé.</summary>
    void Badge()
    {
        var (sin, cos) = MathF.SinCos(_plan.Turn);
        (sin, cos) = (sin * _plan.Zoom, cos * _plan.Zoom);
        for (int i = 0; i < _cells.Length; i++)
        {
            var (at, half) = (_cells[i].Center, _cells[i].Half);
            _output[_count++] = new GpuItem
            {
                Box = new(_plan.Center + new Vector2(at.X * cos - at.Y * sin, at.X * sin + at.Y * cos), half.X, half.Y), Uv = _cells[i].Uv, Turn = new(cos, -sin, sin, cos),
                Lit = new(_text, (_plan.Items[i].Voice ? .62f : .96f) * _plan.Opacity), Fx = new(2, .1f, 0, .10f), Clip = new(-1e6f, 1e6f, 0, 1),
            };
        }
    }

    // ------------------------------------------------------------ ingressi: l'ordine è quello di Params.Entrances

    void Word(int i, float zoom, float depth, double exitDelay, Vector2 shift = default)
    {
        var item = _plan.Items[i];
        ref readonly var cell = ref _cells[i];
        int kind = item.Entrance >= 0 ? item.Entrance : _plan.Entrance;
        if (kind == 0) kind = 1;
        bool split = Plan.Splits(kind) && cell.Cuts.Length > 1;
        int letters = split ? cell.Cuts.Length - 1 : 1;
        // In sequenza un gruppo se ne va nell'istante in cui arriva il successivo: è il cambio che dà il ritmo.
        float leaving = item.Until < double.MaxValue ? Smooth(Unit(_time - item.Until + .13, .15 / Math.Max(1, _speed))) : 0;
        if (leaving >= 1) return;
        float exit = Math.Max(Exit(exitDelay), leaving), size = item.Size, side = (item.Order % 2 == 0 ? 1 : -1) * _plan.Side, length = (float)Math.Max(.08, item.End - item.Start), row = (item.Row % 2 == 0 ? 1 : -1) * _plan.Side;
        float hit = Hit(item, item.Key ? 1.6 : 2.6), light = (item.Key ? .30f + .55f * hit : .14f + .35f * hit), strength = item.Key || item.Voice || _plan.Kind != SceneKind.Drift ? 1 : .88f;
        Await(i, zoom, depth, shift, exit);
        Mark(item, zoom, depth, shift, exit);
        var (began, rate) = Pace(item, Gait(kind, letters));
        float calm = Calm(rate);
        // Ferme le lettere, la parola torna un pezzo solo: costa meno, e tra una lettera e l'altra non può restare né una fessura né una riga di pixel accesa due volte.
        double last = kind switch
        {
            5 => began - Math.Min(.045, .34 / letters) * (letters - 1) - .5, 6 => _time - item.Start + Math.Min(.08, .2 * length) - length * .85 * (letters - 1) / letters - .3,
            7 => began - .43, 8 => began - .02 * (letters - 1) - 1, 15 => began - .75, _ => -1
        };
        if (split && last > 0) (split, letters) = (false, 1);
        for (int k = 0; k < letters; k++)
        {
            double since = began;
            float dx = 0, dy = 0, sx = 1, sy = 1, turn = 0, blur = 0, alpha = 1, glow = light;
            Vector2 going = default;      // pixel al secondo: serve solo alla scia
            switch (kind)
            {
                case 1: { float t = Smooth(Unit(since, .36)); alpha = t; blur = 1 - t; break; }
                case 2: { float t = OutQuint(Unit(since, .60)); dy = (1 - t) * .75f * size; alpha = Smooth(Unit(since, .22)); blur = (1 - t) * .4f; going.Y = -.75f * size * Braking(since, .60); break; }
                case 3: { float t = OutQuint(Unit(since, .55)); sx = sy = 1 + (1 - t) * 1.1f * _force; alpha = Smooth(Unit(since, .20)); blur = 1 - t; break; }
                case 4: { float t = Elastic(Unit(since, .85)); sx = sy = 1 + (t - 1) * .75f * _force; alpha = Unit(since, .09); break; }
                case 5:
                {
                    since -= Math.Min(.045, .34 / letters) * k;
                    float t = OutBack(Unit(since, .42)); dy = (1 - t) * .55f * size; sx = sy = .55f + .45f * t; alpha = Smooth(Unit(since, .16)); glow *= Unit(since - .3, .2);
                    break;
                }
                case 6:
                {
                    double at = _time - item.Start + Math.Min(.08, .2 * length) - length * .85 * k / letters;
                    alpha = at >= 0 ? 1 : 0; glow = at < .3 ? .2f + 1.1f * (1 - Unit(at, .3)) : light;
                    break;
                }
                case 7:
                {
                    float rest = 1 - Unit(since - .05, .38), step = MathF.Floor((float)(since / rate * _speed * 26));
                    dx = (Noise(step, k + i * 7) - .5f) * .8f * size * rest; dy = (Noise(step + 31, k + i * 3) - .5f) * .28f * size * rest;
                    alpha = since < 0 ? 0 : 1 - .5f * rest * MathF.Round(Noise(step, k + 90)); sx = 1 + (Noise(step, 5) - .5f) * .7f * rest; glow *= 1 - rest;
                    break;
                }
                case 8:
                {
                    since -= .02 * k;
                    float t = OutCubic(Unit(since, 1.0)), wave = MathF.Sin((float)since * 8 + k * .85f) * (1 - t);
                    dy = wave * .30f * size; sy = 1 + .35f * MathF.Sin((float)since * 7 + k) * (1 - t); blur = (1 - t) * .8f; alpha = Smooth(Unit(since, .38)); glow *= t;
                    // In una parola inclinata le lettere che ondeggiano si scostano di una frazione di pixel: si allargano quanto basta a toccarsi.
                    if (item.Angle != 0) sx = 1 + Math.Min(.02f, (1 - t) * .1f);
                    break;
                }
                case 9: { float t = OutCubic(Unit(since, .55)); sy = MathF.Max(.01f, MathF.Sin(t * MathF.PI / 2)); dy = (1 - sy) * .35f * size; alpha = Unit(since, .10); break; }
                case 10: { float t = OutQuint(Unit(since, .65)); turn = (1 - t) * -1.1f * side; sx = sy = .65f + .35f * t; alpha = Smooth(Unit(since, .16)); blur = (1 - t) * .4f; break; }
                case 11: { float t = OutQuint(Unit(since, .62)); dx = (1 - t) * side * .30f * _size.X; alpha = Smooth(Unit(since, .18)); blur = (1 - t) * .75f; going.X = -side * .30f * _size.X * Braking(since, .62); break; }
                case 13: { float t = OutCubic(Unit(since, .42)); blur = 1 - t; sx = sy = 1 + .05f * (1 - t) * _force; alpha = Smooth(Unit(since, .16)); break; }
                case 14:
                {
                    // Arriva di corsa e frena: metà della strada che resta ogni sette centesimi. Poi non si ferma del tutto.
                    float left = since <= 0 ? 1 : MathF.Pow(2, (float)-since / .07f), far = row * .20f * _size.X;
                    dx = left * far - row * .0035f * _size.X * MathF.Min(4, (float)Math.Max(0, since) / rate * _speed); alpha = Smooth(Unit(since, .07)); going.X = since <= 0 ? 0 : -far * left * .6931f / .07f;
                    break;
                }
                case 15:
                {
                    // Le lettere partono larghe e si stringono intorno al centro della parola.
                    float t = OutQuint(Unit(since, .75)), wide = (1 - t) * .62f;
                    (dx, dy) = wide * (Letter(cell, k, item).Center - cell.Center) is var apart ? (apart.X, apart.Y) : default; alpha = Smooth(Unit(since, .24)); blur = (1 - t) * .45f;
                    // Quando sono quasi a posto si allargano di quel che manca: tra l'una e l'altra resterebbe una fessura più stretta di un pixel.
                    sx = 1 + Math.Min(wide * _force, .02f);
                    break;
                }
                default: { float t = InOut(Unit(since, 1.15)); blur = 1 - t; sx = sy = 1 + .22f * (1 - t) * _force; alpha = Smooth(Unit(since, .30)); glow += (1 - t) * .9f; break; }
            }
            if (alpha <= 0) continue;
            if (calm < 1)
            {
                (dx, dy, turn) = (dx * calm, dy * calm, turn * calm);
                if (kind != 9) (sx, sy) = (1 + (sx - 1) * calm, 1 + (sy - 1) * calm);      // una parola capovolta deve comunque finire di girarsi
            }
            float leave = exit * _force;
            dx = dx * _force + (kind == 11 ? -leave * side * .10f * _size.X : kind == 14 ? -leave * leave * row * .14f * _size.X : 0); dy = dy * _force - (kind is 11 or 3 or >= 13 ? 0 : leave * .30f * size); turn *= _force;
            if (kind == 3) { sx += leave * .25f; sy += leave * .25f; }
            var part = split ? Letter(cell, k, item) : cell;
            Push(part, item, Place(part.Center, zoom, depth) + shift + new Vector2(dx, dy), new Vector2(sx, sy) * zoom, item.Angle + turn, Tone(item), alpha * (1 - exit) * strength,
                blur: Math.Max(Math.Clamp(blur, 0, 1), exit), glow: glow, going: going * (_force * calm * rate / _speed));
        }
    }

    // ------------------------------------------------------------ mattoni comuni

    static Cell Letter(in Cell cell, int k, PlanItem item)
    {
        float from = cell.Cuts[k], to = cell.Cuts[k + 1];
        var part = cell;
        // Le lettere stanno lungo la parola, anche quando è inclinata o scritta dall'alto in basso.
        var (sin, cos) = MathF.SinCos(item.Angle);
        part.Center += (from + to - 1) * cell.Half.X * new Vector2(cos, sin);
        part.Half.X *= to - from;
        float spare = Math.Max(0, cell.Half.X - (item.Right - item.Left) / 2);
        (part.Part, part.Before, part.After) = (true, k == 0 ? spare : 0, k == cell.Cuts.Length - 2 ? spare : 0);
        (part.AtFrom, part.AtTo) = (float.Lerp(cell.AtFrom, cell.AtTo, from), float.Lerp(cell.AtFrom, cell.AtTo, to));
        part.Uv = cell.Uv with { X = float.Lerp(cell.Uv.X, cell.Uv.Z, from), Z = float.Lerp(cell.Uv.X, cell.Uv.Z, to) };
        return part;
    }

    void Push(in Cell cell, PlanItem item, Vector2 center, Vector2 scale, float angle, Vector3 color, float alpha, float unlit = 0, float fill = 2, float soft = .1f, float blur = 0, float glow = 0,
        float clipTop = -1e6f, float clipBottom = 1e6f, Vector2 going = default, bool outlined = false, bool solid = false)
    {
        going *= _shutter * _scale;
        if (going.LengthSquared() < 4) going = default;
        float own = _opacity * item.Opacity * _fade;
        alpha *= own; unlit *= own;
        if (_count == _output.Length || alpha <= .002f && unlit <= .002f) return;
        // Trasformazione dell'intera scena: rotazione e scala attorno al centro della composizione, poi spostamento.
        float zoom = _scale * _beat;
        if (zoom != 1 || _angle != 0 || _move != default)
        {
            var from = (center - _plan.Center) * zoom;
            var (s, c) = MathF.SinCos(_angle);
            center = _plan.Center + _move + new Vector2(from.X * c - from.Y * s, from.X * s + from.Y * c);
            clipTop = _plan.Center.Y + _move.Y + (clipTop - _plan.Center.Y) * zoom;
            clipBottom = _plan.Center.Y + _move.Y + (clipBottom - _plan.Center.Y) * zoom;
            angle += _angle;
            scale *= zoom;
        }
        if (_hold != 1 || _from != _to)
        {
            center = _to + (center - _from) * _hold;
            scale *= _hold;
            if (clipTop > -1e5f) (clipTop, clipBottom) = (_to.Y + (clipTop - _from.Y) * _hold, _to.Y + (clipBottom - _from.Y) * _hold);
        }
        if (clipTop < -1e5f)
        {
            // Una parola che entra ingrandita o di corsa non passa dal bordo: parte da dove si vede intera. Con un taglio proprio è già al sicuro.
            var half = solid ? Leaning(cell.Half * Vector2.Abs(scale), angle) : Leaning(new Vector2(Math.Min(cell.Half.X - (cell.Before + cell.After) / 2, (item.Right - item.Left) / 2), (item.Bottom - item.Top) / 2) * Vector2.Abs(scale), angle)
                + new Vector2((_glow > 0 || blur > 0 ? Safe.Halo + .045f * blur + (cell.Part ? 0 : .05f * Math.Max(0, glow * _glow - .6f)) : .02f) * item.Size * Math.Max(Math.Abs(scale.X), Math.Abs(scale.Y)));
            var room = _high - _low;
            float over = _rolls ? Math.Max(_low.Y - (center.Y - half.Y), center.Y + half.Y - _high.Y) / _low.Y : 0;
            if (over > 0) { if (over >= 1) return; float seen = 1 - Smooth(over); alpha *= seen; unlit *= seen; }
            float fit = Math.Min(1, Math.Min(room.X / (2 * half.X), _rolls ? 1 : room.Y / (2 * half.Y)));
            (scale, half) = (scale * fit, half * fit);
            // Di una lettera conta dov'è l'inchiostro: il margine vuoto della prima e dell'ultima le spingerebbe addosso alle vicine.
            var (tilt, flat) = MathF.SinCos(angle);
            Vector2 aside = (cell.Before - cell.After) / 2 * scale.X * new Vector2(flat, tilt), wanted = center + aside;
            var ink = Vector2.Clamp(wanted, _low + half, Vector2.Max(_low + half, _high - half));
            if (_rolls) ink.Y = wanted.Y;
            center = ink - aside;
            // Vicino al bordo la scia si accorcia: oltre non può andare, e ferma non lascia scia.
            float free = 2 * Math.Max(0, Math.Min(ink.X - half.X - _low.X, _high.X - half.X - ink.X));
            going.X = ink.X != wanted.X ? 0 : Math.Clamp(going.X, -free, free);
        }
        // Nell'overlay l'ombra serve a leggere: resta anche alle parole senza alone. Un alone negativo vuol dire soltanto ombra.
        float light = glow * _glow * item.Glow;
        if (_plan.View.Compact && (glow < 0 || glow > 0 && _glow * item.Glow < .001f)) light = -.1f;
        if (_dark > 0) { color *= _dark; light = 0; center += _behind * item.Size * 6; }
        var (sin, cos) = MathF.SinCos(angle);
        _output[_count++] = new GpuItem
        {
            Box = new(center, cell.Half.X, cell.Half.Y), Uv = cell.Uv, Turn = new(cos * scale.X, -sin * scale.Y, sin * scale.X, cos * scale.Y),
            More = new(going == default ? default : new Vector2((cos * going.X + sin * going.Y) / scale.X, (cos * going.Y - sin * going.X) / scale.Y), outlined && _outline > 0 ? Math.Max(1.3f, item.Size * .020f) : 0, solid ? 1 : 0),
            Lit = new(color, alpha), Unlit = new(item.Color ?? _text, unlit), Fx = new(fill, item.Color == null ? soft : -soft, blur, light), Clip = new(clipTop, clipBottom, cell.AtFrom, cell.AtTo),
        };
    }

    /// <summary>Applica zoom dal centro e parallasse: gli elementi con profondità maggiore si muovono di più.</summary>
    readonly Vector2 Place(Vector2 at, float zoom, float depth) => _plan.Center + (at - _plan.Center) * zoom - _camera * _size * depth;

    readonly Vector3 Tone(PlanItem item) => item.Key && _mark == 2 ? _onMark : item.Key && _mark == 3 ? _text : item.Color ?? (item.Key ? _accent : _text);
    /// <summary>Quanto si vede ciò che non si è ancora cantato: come contorno può essere quasi pieno senza confondersi con il resto.</summary>
    readonly float Waiting(float usual) => float.Lerp(usual, .85f, _outline);
    readonly float Life() => Unit(_time - _plan.VisibleFrom, _plan.VisibleTo - _plan.VisibleFrom);
    readonly float Exit(double delay) => Smooth(Unit(_time - _plan.ExitAt - delay * _plan.Haste, Composer.ExitTime * _plan.Haste));

    /// <summary>Impulso che arriva al massimo sull'attacco della parola e poi decade. Quando attacca la successiva è già sotto la metà: accesa ce n'è una sola, quella cantata.</summary>
    readonly float Hit(PlanItem item, double decay)
    {
        double since = _time - item.Start, rise = Math.Clamp(item.Ahead, .04, .10);
        return (since < 0 ? Smooth(Unit(since + rise, rise)) : (float)Math.Exp(-since * Math.Max(decay, .9 / item.Room))) * _pulse;
    }

    /// <summary>
    /// Quanto è accesa una parola già sullo schermo. Una parola lunga si riempie piano, e il primo tratto da solo quasi non si vede: quello è accompagnato all'attacco.
    /// </summary>
    readonly float Sung(PlanItem item) => Math.Max(item.Word.SungAt(_time), .18f * Smooth(Unit(_time - item.Start, .05)));

    /// <summary>
    /// Quanto impiega ogni ingresso, dal suo inizio e a velocità normale, perché la parola si legga e perché sia ferma. Misurato con «prove tempi ingressi»:
    /// va aggiornato insieme agli ingressi, perché da qui viene l'anticipo con cui partono.
    /// </summary>
    static (float Read, float Still) Gait(int kind, int letters)
    {
        float fifth = Math.Min(.045f, .34f / letters) * (letters - 1);
        return kind switch
        {
            1 => (.22f, .32f), 2 => (.12f, .36f), 3 => (.12f, .36f), 4 => (.05f, .58f), 5 => (.02f + .95f * fifth, .18f + fifth), 7 => (0, .46f), 8 => (.24f + .01f * letters, .42f + .015f * letters), 9 => (.05f, .20f),
            10 => (.09f, .38f), 11 => (.24f, .36f), 13 => (.11f, .25f), 14 => (.26f, .38f), 15 => (.13f, .22f), _ => (.58f, .84f),
        };
    }

    /// <summary>
    /// A che punto è l'ingresso di una parola, in secondi della sua durata normale, e a che velocità va. Non parte una durata fissa sperando che basti: si legge
    /// nell'istante in cui la si canta, e si ferma prima che attacchi la successiva. Se il tempo c'è, la velocità è quella dello stile.
    /// </summary>
    /// <param name="lead">Quanto prima dell'attacco comincia di solito.</param>
    readonly (double Since, float Rate) Pace(PlanItem item, (float Read, float Still) gait, double lead = .10)
    {
        const float Fastest = 6;          // cinque centesimi: più in fretta di così non è un movimento, è un lampo
        double steady = gait.Still / (item.Room + lead);
        if (gait.Read > lead * steady) steady = (gait.Still - gait.Read) / item.Room;
        float rate = Math.Max(_speed, (float)Math.Min(Fastest, Math.Max(steady, gait.Read / Math.Max(lead, item.Ahead))));
        return ((_time - item.Start + Math.Max(lead, gait.Read / rate)) * rate, rate);
    }

    /// <summary>Un ingresso affrettato fa anche meno strada: la stessa in metà tempo confonderebbe proprio dove c'è più da leggere.</summary>
    readonly float Calm(float rate) => rate <= _speed ? 1 : MathF.Sqrt(_speed / rate);

    readonly float Noise(float a, float b) { float v = MathF.Sin(a * 12.9898f + b * 78.233f + _seed % 97) * 43758.547f; return v - MathF.Floor(v); }
    static float Unit(double value, double length) => (float)Math.Clamp(value / Math.Max(1e-6, length), 0, 1);
    /// <summary>Velocità di una frenata <see cref="OutQuint"/> lunga <paramref name="length"/> secondi, per ogni pixel di strada.</summary>
    static float Braking(double since, double length) => since <= 0 ? 0 : 5 * MathF.Pow(1 - Unit(since, length), 4) / (float)length;
    static float Smooth(float x) => x * x * (3 - 2 * x);
    static float InOut(float x) => x * x * x * (x * (x * 6 - 15) + 10);
    static float InCubic(float x) => x * x * x;
    static float OutCubic(float x) => 1 - (1 - x) * (1 - x) * (1 - x);
    static float OutQuint(float x) => 1 - MathF.Pow(1 - x, 5);
    static float OutBack(float x) { x -= 1; return 1 + x * x * (2.70158f * x + 1.70158f); }
    static float Elastic(float x) => x is 0 or 1 ? x : 1 + MathF.Pow(2, -9 * x) * MathF.Sin((x * 10 - .75f) * 2.0944f);
}
