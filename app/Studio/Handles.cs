using System.Numerics;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Studio;

/// <summary>Ciò che si può prendere e spostare direttamente nell'anteprima: frasi, parole, copertina e barra audio. Le stesse cose si fanno con i cursori, anche da tastiera.</summary>
sealed unsafe partial class StudioWindow
{
    Vector2 _grab;
    float _grabX, _grabY, _grabScale, _grabTurn;

    void PreviewInput(Box area)
    {
        if (_section == Section.Look || _section == Section.Editor && _tab == 0 && (_grabbing || HitTest(_ui.Mouse) == null)) { if (!_pulling) CoverInput(area); BarInput(area); }
        if (_section != Section.Editor || _tab != 0) return;
        var song = Song;
        var show = song.Show;
        int count = song.Lyrics.Lines.Length;
        _ui.PushClip(area, out var before);
        if (Selection() is { } box && _level is not (EditLevel.Global or EditLevel.Scene))
        {
            // Maniglie: angolo per la misura, cerchio in alto per la rotazione.
            var frame = box.Inset(-7 * S);
            _painter.Stroke(frame, Ink.Accent, 4 * S, 1.5f * S);
            var corner = new Box(frame.Right - 7 * S, frame.Bottom - 7 * S, 14 * S, 14 * S);
            var knob = new Box(frame.X + frame.W / 2 - 7 * S, frame.Y - 28 * S, 14 * S, 14 * S);
            Vector2 middle = new(frame.X + frame.W / 2, frame.Y + frame.H / 2);
            if (_ui.Drag(Ui.Id("scala"), corner.Inset(-4 * S), out bool s1, 32642))
            {
                if (s1) { _grab = _ui.Mouse; _grabScale = Value(P.Scale); song.Begin(); }
                Put(P.Scale, _grabScale * Vector2.Distance(_ui.Mouse, middle) / Math.Max(4, Vector2.Distance(_grab, middle)));
            }
            if (_ui.Drag(Ui.Id("ruota"), knob.Inset(-4 * S), out bool s2, 32646))
            {
                if (s2) { _grabTurn = Value(P.Turn); song.Begin(); }
                float angle = MathF.Atan2(_ui.Mouse.X - middle.X, middle.Y - _ui.Mouse.Y) * 180 / MathF.PI;
                Put(P.Turn, _ui.Shift ? MathF.Round(angle / 15) * 15 : MathF.Round(angle));
            }
            _painter.Line(new(middle.X, frame.Y), new(middle.X, knob.Bottom), Ink.Accent, 1.5f * S);
            _painter.Circle(new(middle.X, knob.Y + 7 * S), 6 * S, Ink.Accent);
            _painter.Fill(corner.Inset(2 * S), Ink.Accent, 2 * S);
        }

        if (_ui.Drag(Ui.Id("anteprima"), _hole, out bool started, 32646) && count > 0)
        {
            if (started)
            {
                if (HitTest(_ui.Mouse) is { } hit)
                {
                    if (hit.Line != _line || hit.Word != _word) (_line, _word) = hit;
                    if (_level == EditLevel.Scene || _level == EditLevel.Global) _level = EditLevel.Line;
                }
                (_grab, _grabX, _grabY) = (_ui.Mouse, Value(P.MoveX), Value(P.MoveY));
                _dragging = false;
            }
            var delta = _ui.Mouse - _grab;
            if (!_dragging && delta.Length() > 4 * S && _level is not (EditLevel.Global or EditLevel.Scene)) { _dragging = true; song.Begin(); }
            if (_dragging)
            {
                if (_ui.Shift) { if (Math.Abs(delta.X) > Math.Abs(delta.Y)) delta.Y = 0; else delta.X = 0; }
                Put(P.MoveX, _grabX + delta.X / _hole.W);
                Put(P.MoveY, _grabY + delta.Y / _hole.H);
            }
        }
        _ui.PopClip(before);

        float Value(P id) => Peek(_level) is { } patch && patch.Values.TryGetValue(Params.Of(id).Key, out float v) ? v : Params.Of(id).Default;
        void Put(P id, float value)
        {
            var param = Params.Of(id);
            song.PatchOf(_level, _line, _word).Set(id, Math.Clamp(value, param.Min, param.Max));
            song.Touch(_level is EditLevel.Line or EditLevel.Word);
            _app.Refresh(); _ui.Again = true;
        }
    }
    bool _dragging, _grabbing;

    /// <summary>
    /// La copertina si sposta trascinandola, l'angolo la ingrandisce, il cerchio la ruota. Le maniglie compaiono in Personalizza, scheda Copertina,
    /// oppure passandoci sopra; nell'editor avanzato le parole hanno la precedenza.
    /// </summary>
    void CoverInput(Box area)
    {
        if (_renderer.Cover is not { } cover) { _grabbing = false; return; }
        var song = Song;
        var look = song.Show.Base;
        Vector2 middle = new Vector2(_hole.X, _hole.Y) + cover.Center;
        // Riquadro dritto che contiene la copertina ruotata.
        var (sin, cos) = MathF.SinCos(cover.Turn);
        Vector2 half = new(Math.Abs(cos) * cover.Half.X + Math.Abs(sin) * cover.Half.Y, Math.Abs(sin) * cover.Half.X + Math.Abs(cos) * cover.Half.Y);
        var box = new Box(middle.X - half.X, middle.Y - half.Y, half.X * 2, half.Y * 2);
        var frame = box.Inset(-6 * S);
        var corner = new Box(frame.Right - 7 * S, frame.Bottom - 7 * S, 14 * S, 14 * S);
        var knob = new Box(middle.X - 7 * S, frame.Y - 26 * S, 14 * S, 14 * S);
        _ui.PushClip(area, out var before);
        if (_section == Section.Look && _part == Part.Cover || _grabbing || _ui.Over(new(frame.X, knob.Y - 6 * S, frame.W + 8 * S, frame.Bottom + 8 * S - knob.Y)))
        {
            _grabbing = false;
            if (_ui.Drag(Ui.Id("copertina misura"), corner.Inset(-5 * S), out bool s1, 32642))
            {
                if (s1) { (_grab, _grabScale) = (_ui.Mouse, look[P.PropSize]); song.Begin(); }
                Put(P.PropSize, _grabScale * Vector2.Distance(_ui.Mouse, middle) / Math.Max(4, Vector2.Distance(_grab, middle)));
            }
            else if (_ui.Drag(Ui.Id("copertina giro"), knob.Inset(-5 * S), out bool s2, 32646))
            {
                if (s2) song.Begin();
                float angle = MathF.Atan2(_ui.Mouse.X - middle.X, middle.Y - _ui.Mouse.Y) * 180 / MathF.PI;
                if (!s2) Put(P.PropTurn, _ui.Shift ? MathF.Round(angle / 15) * 15 : Math.Abs(angle) < 2 ? 0 : MathF.Round(angle));
            }
            else if (_ui.Drag(Ui.Id("copertina"), box, out bool s3, 32646))
            {
                if (s3) (_grab, _grabX, _grabY, _dragging) = (_ui.Mouse, look[P.PropX], look[P.PropY], false);
                var delta = _ui.Mouse - _grab;
                if (!_dragging && delta.Length() > 4 * S) { _dragging = true; song.Begin(); }
                if (_ui.Shift) { if (Math.Abs(delta.X) > Math.Abs(delta.Y)) delta.Y = 0; else delta.X = 0; }
                if (_dragging) { Put(P.PropX, _grabX + delta.X / _hole.W); Put(P.PropY, _grabY + delta.Y / Math.Max(1, _renderer.Floor)); }
                _grabbing = true;
            }
            _painter.Stroke(frame, Ink.Accent, 4 * S, 1.5f * S);
            _painter.Line(new(middle.X, frame.Y), new(middle.X, knob.Bottom), Ink.Accent, 1.5f * S);
            _painter.Circle(new(middle.X, knob.Y + 7 * S), 6 * S, Ink.Accent);
            _painter.Fill(corner.Inset(2 * S), Ink.Accent, 2 * S);
            if (_ui.Released) _grabbing = false;
        }
        _ui.PopClip(before);

        void Put(P id, float value)
        {
            var param = Params.Of(id);
            Held(id).Set(id, Math.Clamp(value, param.Min, param.Max));
            song.Touch();
            (_grabbing, _ui.Again) = (true, true);
            Changed();
        }
    }

    /// <summary>Dove si scrive ciò che si trascina: in tutti i brani, se si sta scegliendo per tutti e questo non ha già una posizione sua.</summary>
    Patch Held(P id) => _section == Section.Look && _forAll && Song.Active.Kept == null && !Song.Active.Look.Has(id) ? _app.Settings.Global : Song.Active.Look;

    bool _pulling, _grabLow;                                        // si sta trascinando la barra audio

    /// <summary>
    /// La barra audio si sposta trascinandola; l'angolo la ingrandisce, il lato la allarga. Le maniglie ci sono sempre in Personalizza, scheda Sfondo;
    /// altrove passandoci sopra, se è in primo piano. La copertina, che le sta davanti, ha la precedenza.
    /// </summary>
    void BarInput(Box area)
    {
        if (_renderer.Bar is not { } bar || _grabbing) { _pulling = false; return; }
        var song = Song;
        var look = song.Show.Base;
        bool here = _section == Section.Look && _part == Part.Effects, round = Waves.Round(look.Pick(P.Wave));
        Vector2 middle = new Vector2(_hole.X, _hole.Y) + bar.Center;
        // Solo la parte che si vede: una barra nello sfondo può essere larga quanto lo schermo, o uscirne.
        float left = Math.Max(_hole.X, middle.X - bar.Half.X), top = Math.Max(_hole.Y, middle.Y - bar.Half.Y), right = Math.Min(_hole.Right, middle.X + bar.Half.X), bottom = Math.Min(_hole.Bottom, middle.Y + bar.Half.Y);
        if (right - left < 8 * S || bottom - top < 4 * S) return;
        var frame = new Box(left, top, right - left, bottom - top).Inset(2 * S);
        if (!here && !_pulling && (Waves.Behind(look) || !_ui.Over(frame))) return;
        _ui.PushClip(area, out var before);
        // Se poggia sul fondo dello schermo cresce verso l'alto: la maniglia sta di là.
        bool low = middle.Y + bar.Half.Y > _hole.Bottom - 6 * S && middle.Y - bar.Half.Y > _hole.Y + 6 * S;
        var corner = new Box(frame.Right - 15 * S, low ? frame.Y + S : frame.Bottom - 15 * S, 14 * S, 14 * S);
        var side = new Box(frame.Right - 11 * S, frame.Y + frame.H / 2 - 9 * S, 10 * S, 18 * S);
        _pulling = false;
        if (_ui.Drag(Ui.Id("barra misura"), corner.Inset(-5 * S), out bool s1, low ? 32643 : 32642))
        {
            if (s1) { (_grab, _grabScale, _grabY, _grabLow) = (_ui.Mouse, look[P.WaveSize], bar.Half.Y, low); song.Begin(); }
            float grown = _grabLow ? (_grab.Y - _ui.Mouse.Y) / 2 : _ui.Mouse.Y - _grab.Y;
            Put(P.WaveSize, _grabScale * (1 + grown / Math.Max(8 * S, _grabY)));
        }
        else if (!round && _ui.Drag(Ui.Id("barra larghezza"), side.Inset(-5 * S), out bool s2, 32644))
        {
            if (s2) { (_grab, _grabScale, _grabX) = (_ui.Mouse, look[P.WaveWide], bar.Half.X); song.Begin(); }
            Put(P.WaveWide, _grabScale * (1 + (_ui.Mouse.X - _grab.X) / Math.Max(8 * S, _grabX)));
        }
        else if (_ui.Drag(Ui.Id("barra"), frame, out bool s3, 32646))
        {
            if (s3) (_grab, _grabX, _grabY, _dragging) = (_ui.Mouse, bar.Center.X, bar.Center.Y, false);
            var delta = _ui.Mouse - _grab;
            if (!_dragging && delta.Length() > 4 * S) { _dragging = true; song.Begin(); }
            if (_ui.Shift) { if (Math.Abs(delta.X) > Math.Abs(delta.Y)) delta.Y = 0; else delta.X = 0; }
            if (_dragging)
            {
                var (x, y) = _renderer.Reach(new Vector2(_grabX, _grabY) + delta);
                // Vicino al suo posto ci torna da sola.
                Put(P.WaveX, Math.Abs(x) < .012f ? 0 : x); Put(P.WaveY, Math.Abs(y) < .012f ? 0 : y);
            }
            _pulling = true;
        }
        _painter.Stroke(frame, Ink.Accent, 4 * S, 1.5f * S);
        _painter.Fill(corner.Inset(2 * S), Ink.Accent, 2 * S);
        if (!round) _painter.Fill(side.Inset(3 * S, 0), Ink.Accent, 2 * S);
        if (_ui.Released) _pulling = false;
        _ui.PopClip(before);

        void Put(P id, float value)
        {
            var param = Params.Of(id);
            Held(id).Set(id, Math.Clamp(value, param.Min, param.Max));
            song.Touch();
            (_pulling, _ui.Again) = (true, true);
            Changed();
        }
    }

    /// <summary>Dove si trovano sullo schermo le parole di una frase, spostamenti del brano compresi. La camera, lenta, è trascurata.</summary>
    Box? OnScreen(Plan plan, PlanItem? only)
    {
        var look = Song.Show.LookAt(PreviewTime);
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (var item in plan.Items)
        {
            if (item.Context != 0 || only != null && item != only) continue;
            left = Math.Min(left, item.Left); right = Math.Max(right, item.Right); top = Math.Min(top, item.Top); bottom = Math.Max(bottom, item.Bottom);
        }
        if (left > right) return null;
        float scale = look[P.Scale];
        Vector2 move = plan.Center + new Vector2(look[P.MoveX] * _hole.W, look[P.MoveY] * _hole.H) + new Vector2(_hole.X, _hole.Y);
        return new(move.X + (left - plan.Center.X) * scale, move.Y + (top - plan.Center.Y) * scale, (right - left) * scale, (bottom - top) * scale);
    }

    Box? Selection()
    {
        if (_renderer.PlanOf(Song.Show, _line) is not { } plan) return null;
        var (from, to) = Song.Show.Window(_line);
        if (PreviewTime < from || PreviewTime > to) return null;
        return _level == EditLevel.Word ? Array.Find(plan.Items, i => i.Holds(_word) && i.Context == 0) is { } item ? OnScreen(plan, item) : null : OnScreen(plan, null);
    }

    (int Line, int Word)? HitTest(Vector2 at)
    {
        for (int i = Math.Min(Song.Lyrics.Lines.Length - 1, Song.Lyrics.IndexAt(PreviewTime + Composer.Lead)); i >= 0 && i > Song.Lyrics.IndexAt(PreviewTime) - 2; i--)
        {
            var (from, to) = Song.Show.Window(i);
            if (PreviewTime < from || PreviewTime > to || _renderer.PlanOf(Song.Show, i) is not { } plan) continue;
            // Prima la parola colpita in pieno, poi quella appena accanto al puntatore.
            foreach (float margin in new[] { 0, -6 * S })
                foreach (var item in plan.Items) if (item.Context == 0 && OnScreen(plan, item) is { } box && box.Inset(margin).Has(at)) return (i, item.Order);
        }
        return null;
    }
}
