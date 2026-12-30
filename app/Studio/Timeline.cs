using System.Numerics;
using Strofa.Lyrics;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>Fascia in basso: scene, frasi, parole e punti chiave nel tempo. Qui si correggono anche i tempi del testo.</summary>
sealed unsafe partial class StudioWindow
{
    Box _lanes;                                           // area del tempo, senza le etichette a sinistra
    double _from, _span = 30;                             // primo secondo visibile e durata visibile
    Keyframe? _key;
    TimingDrag? _drag;                                    // il bordo che si sta trascinando
    double _dragFrom;                                     // distanza tra il mouse e quel bordo quando lo si è preso

    double Length => Math.Max(5, Math.Max(Song.Track.Duration, Song.Lyrics.Lines.Length > 0 ? Song.Lyrics.Lines[^1].End : 0));
    float TimeX(double time) => _lanes.X + (float)((time - _from) / _span) * _lanes.W;
    double XTime(float x) => _from + (x - _lanes.X) / _lanes.W * _span;

    /// <summary>Finché non se ne sceglie una, la frase su cui si lavora è quella in corso. Vale anche con la linea del tempo nascosta.</summary>
    void Track_()
    {
        if (!_ui.Down && _view != View.Loop && (_tab == 1 || _level < EditLevel.Scene) && Song.Lyrics.IndexAt(PreviewTime) is >= 0 and var heard && heard != _line) (_line, _word) = (heard, 0);
    }

    void Timeline(Box b)
    {
        var p = _painter;
        var (song, show) = (Song, Song.Show);
        var lyrics = song.Lyrics;
        p.Fill(b, Ink.Panel);
        p.Fill(new(b.X, b.Y, b.W, 1), Ink.Line);

        // Che cosa si può fare qui, e il punto chiave scelto.
        var bar = new Box(b.X + Pad * S, b.Y + 6 * S, b.W - 2 * Pad * S, 30 * S);
        string info = _tap != null ? $"Premi Invio all'inizio di ogni frase: {_tap.Times.Count} di {_tap.Texts.Length}. Esc per annullare" : _key is { } k && Params.Find(k.Param) is { } kp ? $"{kp.Label}: {Number(kp, k.Value)} a {Clock(k.Time)}" : lyrics.Lines.Length == 0 ? "Nessun testo con i tempi" : "Rotella: ingrandisci  ·  Maiusc+rotella: scorri";
        _ui.Label(new(bar.X, bar.Y, bar.W - (_key != null ? 196 * S : 0), bar.H), info, _tap != null ? Ink.Warn : Ink.Dim, Ui.Note);
        if (_key is { } key)
        {
            if (_ui.Button(new(bar.Right - 188 * S, bar.Y, 90 * S, bar.H), "Fisso", on: key.Hold, tip: "Tiene il valore fino al punto successivo, senza passaggio graduale")) _ui.Do(() => { song.Change(() => key.Hold = !key.Hold); _app.Refresh(); });
            if (_ui.Button(new(bar.Right - 90 * S, bar.Y, 90 * S, bar.H), "Elimina", tip: "Anche con il tasto Canc")) _ui.Do(DeleteKey);
        }

        float names = 92 * S;
        _lanes = new(b.X + names, bar.Bottom + 4 * S, b.W - names - Pad * S, b.Bottom - bar.Bottom - 12 * S);
        _span = Math.Clamp(_span, 2, Length);
        double playing = PreviewTime;
        // Durante la riproduzione la vista segue il cursore; mentre si trascina qualcosa resta ferma.
        if (!_ui.Down && _view == View.Live && (playing < _from || playing > _from + _span * .92)) _from = playing - _span * .15;
        if (_ui.Over(_lanes) && _ui.Wheel != 0)
        {
            double at = XTime(_ui.Mouse.X);
            if (_ui.Shift) _from -= _ui.Wheel * _span * .15;
            else { double next = Math.Clamp(_span * Math.Pow(.8, _ui.Wheel), 2, Length); _from = at - (at - _from) * next / _span; _span = next; }
            _ui.Wheel = 0; _ui.Again = true;
        }
        _from = Math.Clamp(_from, 0, Math.Max(0, Length - _span));

        float gap = 3 * S, y = _lanes.Y, ruler = Math.Min(26 * S, (_lanes.H - 4 * gap) / 4.72f), lane = ruler;
        void Name(string text, float h) => _ui.Letter(new(b.X + Pad * S, y, names - 20 * S, h), text, Ink.Dim, Ui.Small);
        _ui.PushClip(_lanes, out var before);
        p.Fill(_lanes, Ink.Back);

        // Righello con il livello dell'audio.
        var ground = new Box(_lanes.X, y, _lanes.W, ruler);
        if (_app.Audio is { } audio && !Silent)
            for (float x = ground.X; x < ground.Right; x += 2 * S) { var a = audio.At(XTime(x)); float h = (a.W * .75f + a.Y * .25f) * (ruler - 4 * S); p.Fill(new(x, ground.Bottom - h, 1.3f * S, h), 0xFF43464E); }
        double step = new[] { .5, 1, 2, 5, 10, 15, 30, 60, 120, 300 }.First(s => s / _span * _lanes.W > 64 * S || s == 300);
        for (double t = Math.Ceiling(_from / step) * step; t < _from + _span; t += step)
        {
            p.Fill(new(TimeX(t), ground.Y, 1, ruler), Ink.Line);
            _ui.Letter(new(TimeX(t) + 4 * S, ground.Y, 60 * S, 16 * S), step < 1 ? Decimal(t, "0.0") : Clock(t), Ink.Faint, Ui.Small);
        }
        if (_ui.Drag(Ui.Id("righello"), ground, out _, 32649) && _tap == null) Scrub(XTime(_ui.Mouse.X));
        _ui.PopClip(before); Name("Tempo", ruler); _ui.PushClip(_lanes, out before);
        y += ruler + gap;

        // Scene.
        if (Lane("Scene", lane * .72f, show.SceneStart.Length == 0 ? null : $"scena {SceneIndex + 1} di {show.SceneStart.Length}") is var turn && turn != 0)
        {
            int to = show.SceneStart[Math.Clamp(SceneIndex + turn, 0, show.SceneStart.Length - 1)];
            _ui.Do(() => { Edit_(EditLevel.Scene); Focus_(to); Reach(lyrics.Lines[to].Start); _app.Refresh(); });
        }
        for (int s = 0; s < show.SceneStart.Length; s++)
        {
            int first = show.SceneStart[s], last = (s + 1 < show.SceneStart.Length ? show.SceneStart[s + 1] : lyrics.Lines.Length) - 1;
            var block = Block_(lyrics.Lines[first].Start, lyrics.Lines[last].End, y, lane * .72f);
            if (block.Right < _lanes.X || block.X > _lanes.Right) continue;
            bool chosen = _level == EditLevel.Scene && s == SceneIndex;
            if (_ui.Click(Ui.Id("scena", s), block, show.Repeated[s] ? "Ritornello o parte ripetuta" : null, stop: false)) { int line = first; _ui.Do(() => { Edit_(EditLevel.Scene); Focus_(line); _app.Refresh(); }); }
            p.Fill(block, chosen ? Ink.Selected : show.Repeated[s] ? 0xFF38332A : Ink.Raised, 4 * S);
            if (chosen) p.Stroke(block, Ink.Accent, 4 * S); else _ui.Outline(block, 4);
            _ui.Letter(block.Inset(6 * S, 0), show.Repeated[s] ? $"{s + 1} rit." : $"{s + 1}", song.Active.Scenes.TryGetValue(s, out var own) && !own.Empty ? Ink.Accent : Ink.Text, Ui.Small);
        }
        _ui.PopClip(before); Name("Scene", lane * .72f); _ui.PushClip(_lanes, out before);
        y += lane * .72f + gap;

        // Frasi.
        bool timing = _tab == 1;
        if (Lane("Frasi", lane, lyrics.Lines.Length == 0 ? null : lyrics.Lines[Math.Clamp(_line, 0, lyrics.Lines.Length - 1)].Text) is var down && down != 0)
        {
            int to = Math.Clamp(_line + down, 0, lyrics.Lines.Length - 1);
            _ui.Do(() => { if (_tab == 0 && _level < EditLevel.Line) Edit_(EditLevel.Line); _word = 0; Focus_(to); Reach(lyrics.Lines[to].Start); _app.Refresh(); });
        }
        for (int i = 0; i < lyrics.Lines.Length; i++)
        {
            var line = lyrics.Lines[i];
            var block = Block_(line.Start, line.End, y, lane);
            if (block.Right < _lanes.X || block.X > _lanes.Right) continue;
            bool chosen = i == _line;
            int index = i;
            if (timing && Handle_(Ui.Id("frase<", i), block with { W = Math.Min(8 * S, block.W / 3) }, out bool s1)) Retime(s1, line.Start, (sheet, to) => Retiming.MoveLine(sheet, index, to));
            else if (_ui.Click(Ui.Id("frase", i), block, stop: false)) _ui.Do(() => { if (_tab == 0 && _level < EditLevel.Line) Edit_(EditLevel.Line); _word = 0; Focus_(index); _app.Refresh(); });
            p.Fill(block, chosen ? Ink.Selected : _ui.Over(block) ? Ink.Hover : Ink.Raised, 4 * S);
            if (chosen) p.Stroke(block, Ink.Accent, 4 * S); else _ui.Outline(block, 4);
            if (timing) p.Fill(new(block.X + 2 * S, block.Y + 5 * S, 2 * S, block.H - 10 * S), Ink.Dim, S);
            bool edited = song.Active.Lines.TryGetValue(i, out var patch) && !patch.Empty;
            _ui.Letter(new(block.X + 8 * S, block.Y, block.W - 12 * S, block.H), line.Text, edited ? Ink.Accent : chosen ? Ink.OnSelected : Ink.Text, Ui.Small);
        }
        _ui.PopClip(before); Name("Frasi", lane); _ui.PushClip(_lanes, out before);
        y += lane + gap;

        // Parole della frase scelta.
        var words = Words();
        if (Lane("Parole", lane, words.Length == 0 ? null : words[Math.Clamp(_word, 0, words.Length - 1)] is var said && said.Guess ? said.Text + ", tempo stimato" : said.Text) is var along && along != 0)
        {
            int to = Math.Clamp(_word + along, 0, words.Length - 1);
            _ui.Do(() => { _word = to; if (_tab == 0) Edit_(EditLevel.Word); Focus_(_line); Reach(words[to].Start); _app.Refresh(); });
        }
        for (int i = 0; i < words.Length; i++)
        {
            var word = words[i];
            var block = Block_(word.Start, word.End, y, lane);
            if (block.Right < _lanes.X || block.X > _lanes.Right) continue;
            bool chosen = i == _word && _level == EditLevel.Word;
            int index = i;
            if (timing && Handle_(Ui.Id("parola<", i), block with { W = Math.Min(7 * S, block.W / 3) }, out bool s1)) Retime(s1, word.Start, (sheet, to) => Retiming.MoveWord(sheet, _line, index, to, false));
            else if (timing && Handle_(Ui.Id("parola>", i), new(block.Right - Math.Min(7 * S, block.W / 3), block.Y, Math.Min(7 * S, block.W / 3), block.H), out bool s2)) Retime(s2, word.End, (sheet, to) => Retiming.MoveWord(sheet, _line, index, to, true));
            else if (_ui.Click(Ui.Id("p", i), block, word.Guess ? "Tempo stimato: il testo indica solo quando comincia la frase" : null, stop: false)) _ui.Do(() => { _word = index; if (_tab == 0) Edit_(EditLevel.Word); Focus_(_line); _app.Refresh(); });
            // Un tempo stimato non è pieno come uno indicato: resta solo il contorno.
            p.Fill(block, chosen ? Ink.Selected : _ui.Over(block) ? Ink.Hover : word.Guess ? Ink.Panel : Ink.Raised, 4 * S);
            if (chosen || word.Guess) p.Stroke(block, chosen ? Ink.Accent : Ink.Line, 4 * S); else _ui.Outline(block, 4);
            _ui.Letter(new(block.X + 6 * S, block.Y, block.W - 8 * S, block.H), word.Text, chosen ? Ink.OnSelected : word.Guess ? Ink.Faint : Ink.Text, Ui.Small);
        }
        _ui.PopClip(before); Name("Parole", lane); _ui.PushClip(_lanes, out before);
        y += lane + gap;

        // Punti chiave: una riga sola, il colore distingue quello scelto.
        float height = Math.Max(16 * S, _lanes.Bottom - y);
        var keys = song.Active.Keys.OrderBy(k => k.Time).ToList();
        if (Lane("Punti chiave", Math.Min(height, lane), keys.Count == 0 ? null : _key is { } held && Params.Find(held.Param) is { } about ? $"{about.Label} a {Clock(held.Time)}" : "nessuno scelto") is var hop && hop != 0)
        {
            // Con Maiusc il punto scelto si sposta nel tempo, altrimenti si passa al vicino.
            if (_ui.Shift && _key is { } point && keys.Contains(point)) _ui.Do(() => { song.Change(() => point.Time = Math.Round(Math.Clamp(point.Time + hop * .05, 0, Length), 2)); Reach(point.Time); _app.Refresh(); });
            else { var to = keys[_key == null ? 0 : Math.Clamp(keys.IndexOf(_key) + hop, 0, keys.Count - 1)]; _ui.Do(() => { _key = to; Reach(to.Time); }); }
        }
        foreach (var point in song.Active.Keys)
        {
            float x = TimeX(point.Time), r = 5.5f * S;
            if (x < _lanes.X - r || x > _lanes.Right + r) continue;
            var center = new Vector2(x, y + Math.Min(height, lane) / 2);
            if (_ui.Drag(Ui.Id("chiave", point.Param, song.Active.Keys.IndexOf(point)), new(x - 8 * S, center.Y - 9 * S, 16 * S, 18 * S), out bool started, 32644))
            {
                if (started) { _key = point; song.Begin(); _ui.Again = true; }
                double time = Math.Clamp(XTime(_ui.Mouse.X), 0, Length);
                if (Math.Abs(time - point.Time) > _span / _lanes.W * 2) { point.Time = Math.Round(time, 2); song.Touch(); _ui.Again = true; _app.Refresh(); }
            }
            for (float d = -r; d <= r; d += 1) p.Line(new(x - (r - Math.Abs(d)), center.Y + d), new(x + (r - Math.Abs(d)), center.Y + d), point == _key ? Ink.Warn : Ink.Accent, 1.2f);
        }
        _ui.PopClip(before); Name("Punti chiave", Math.Min(height, lane));

        // Una riga è una sola fermata del tasto Tab: dentro ci si muove con le frecce. Zero se non si sono usate, o se la riga è vuota.
        int Lane(string name, float h, string? now)
        {
            if (now == null) return 0;
            var row = new Box(_lanes.X, y, _lanes.W, h);
            int id = Ui.Id("riga", name);
            _ui.Tell(id, Role.Combo, name, row, value: now);
            return _ui.Arrows(id, row, name == "Punti chiave" ? "Frecce per scegliere, Maiusc e frecce per spostare" : "Frecce per scegliere").X;
        }
        Box Block_(double from, double to, float top, float h) { float x = TimeX(from); return new(x, top, Math.Max(3 * S, TimeX(to) - x - 1.5f * S), h); }
        bool Handle_(int id, Box area, out bool started) => _ui.Drag(id, area, out started, 32644);
    }

    void Edit_(EditLevel level) => (_tab, _level) = (0, level);

    /// <summary>Porta in vista un istante della linea del tempo, se è fuori.</summary>
    void Reach(double time) { if (time < _from || time > _from + _span * .92) _from = Math.Clamp(time - _span * .15, 0, Math.Max(0, Length - _span)); }

    /// <summary>Sposta l'ascolto se il lettore è il nostro, altrimenti solo l'anteprima: gli altri programmi non si comandano.</summary>
    void Scrub(double time)
    {
        time = Math.Clamp(time, 0, Length);
        if (!Silent && _app.Player.Track != null) { _view = View.Live; _app.Player.Seek(Math.Max(0, time - (_app.TimeAt(Qpc.Now) - _app.Player.PositionAt(Qpc.Now)))); }
        else if (Silent) { _view = View.Live; _demoSince = Qpc.Now - time; }
        else (_view, _still) = (View.Still, time);
        _ui.Again = true;
    }

    // ------------------------------------------------------------ punti chiave

    Keyframe? KeyAt(Param p, double time) => Song.Active.Keys.Find(k => k.Param == p.Key && Math.Abs(k.Time - time) < .06);

    void PutKey(Param p, float value)
    {
        if (KeyAt(p, PreviewTime) is { } key) key.Value = value;
        else Song.Active.Keys.Add(_key = new() { Param = p.Key, Time = Math.Round(PreviewTime, 2), Value = value });
    }

    void ToggleKey(Param p, float value)
    {
        // L'anteprima si ferma sull'istante scelto: altrimenti il punto sarebbe già alle spalle.
        if (Silent || _app.Source?.Playing != true || _view != View.Live) (_still, _view) = (PreviewTime, View.Still);
        Song.Change(() => { if (KeyAt(p, PreviewTime) is { } key) { Song.Active.Keys.Remove(key); _key = null; } else PutKey(p, value); });
        _app.Refresh();
    }

    void DeleteKey()
    {
        if (_key is not { } key) return;
        Song.Change(() => Song.Active.Keys.Remove(key));
        _key = null;
        _app.Refresh();
    }

    // ------------------------------------------------------------ tempi del testo

    void TimingSection()
    {
        var (song, lyrics) = (Song, Song.Lyrics);
        if (_tap is { } tap)
        {
            int done = tap.Times.Count;
            Head("Batti il tempo");
            Note("Ascolta il brano e premi Invio (o Spazio) nel momento in cui comincia ogni frase.");
            for (int i = Math.Max(0, done - 1); i < Math.Min(tap.Texts.Length, done + 6); i++) _ui.Label(Row(26, 2), tap.Texts[i], i == done ? Ink.Text : Ink.Faint, i == done ? Ui.Title : Ui.Body, 0, i == done);
            Space(8);
            var row = Split(Row(32), 3);
            if (_ui.Button(row[0], "Adesso", true)) _ui.Do(Tap);
            if (_ui.Button(row[1], "Indietro", enabled: done > 0)) _ui.Do(() => { tap.Times.RemoveAt(done - 1); _app.Refresh(); });
            if (_ui.Button(row[2], "Fine", tip: "Tiene i tempi battuti fin qui: le frasi che mancano si possono riprendere dopo")) _ui.Do(() => StopTapping(true));
            return;
        }
        if (IsDemo) return;
        Head("Tempi");
        bool playing = !Silent && _app.Source?.Playing == true;
        if (_open != null) Note("Per battere i tempi ascoltando, avvia il brano: qui è aperto senza musica.");
        if (lyrics.Pending.Length > 0)
        {
            Note($"{(lyrics.Pending.Length == 1 ? "Una frase aspetta" : lyrics.Pending.Length + " frasi aspettano")} ancora un tempo, a partire da «{lyrics.Pending[0]}».", Ink.Text);
            if (_ui.Button(Row(34), "Continua con le frasi senza tempo", true, !Silent, "Fai partire il brano da dove vuoi e premi Invio all'inizio di ognuna")) _ui.Do(() => StartTapping(true));
        }
        if (lyrics.Unsynced) Note("Il testo c'è, ma nessuno ha indicato i tempi. Non vengono inventati: puoi crearli tu ascoltando il brano una volta.", Ink.Text);
        if (_ui.Button(Row(34), lyrics.Lines.Length > 0 ? "Rifai i tempi ascoltando" : "Crea i tempi ascoltando", lyrics.Unsynced, (lyrics.Unsynced || lyrics.Lines.Length > 0) && !Silent, "Premi Invio all'inizio di ogni frase mentre il brano suona"))
            _ui.Do(() => StartTapping(false));
        if (lyrics.Unsynced) { Head("Testo"); Note(lyrics.Plain, Ink.Dim); return; }
        if (lyrics.Lines.Length == 0) return;

        _line = Math.Clamp(_line, 0, lyrics.Lines.Length - 1);
        var line = lyrics.Lines[_line];
        Head($"Frase {_line + 1} di {lyrics.Lines.Length}");
        var nav = Row(32, 4);
        _ui.Label(nav with { W = nav.W - 72 * S }, line.Text);
        if (_ui.IconButton(new(nav.Right - 66 * S, nav.Y, 32 * S, 32 * S), Icon.Back, "Precedente", enabled: _line > 0)) _ui.Do(() => { _word = 0; Focus_(_line - 1); });
        if (_ui.IconButton(new(nav.Right - 32 * S, nav.Y, 32 * S, 32 * S), Icon.Forward, "Successiva", enabled: _line < lyrics.Lines.Length - 1)) _ui.Do(() => { _word = 0; Focus_(_line + 1); });
        Note($"Inizia a {Decimal(line.Start, "0.00")} s. Parole: {line.WordTiming switch { Timing.Exact => "tempi indicati, dal file o da te", Timing.Mixed => $"tempi misti, {line.Words.Count(w => !w.Guess)} indicati e {line.Words.Count(w => w.Guess)} stimati (in grigio)", _ => "tempi stimati" }}.");
        var shift = Split(Row(32), 4);
        foreach (var (i, by) in new[] { (0, -.1), (1, -.02), (2, .02), (3, .1) })
            if (_ui.Button(shift[i], _ui.Wide("+100 ms") + 16 * S < shift[i].W ? $"{by * 1000:+0;-0} ms" : $"{by * 1000:+0;-0}", tip: "Sposta l'inizio di questa frase, in millisecondi")) _ui.Do(() => { new TimingDrag(song).Move(sheet => Retiming.MoveLine(sheet, _line, line.Start + by)); Focus_(_line); _app.Refresh(); });
        if (_ui.Button(Row(32), "La frase comincia adesso", enabled: playing, tip: "Usa la posizione del brano in ascolto")) _ui.Do(() => { new TimingDrag(song).Move(sheet => Retiming.MoveLine(sheet, _line, _app.TimeAt(Qpc.Now))); _app.Refresh(); });
        Note("Nella linea del tempo trascina il bordo sinistro di una frase, oppure i bordi delle sue parole. Il file originale non viene toccato: le correzioni si salvano a parte.");
        if (_ui.Button(Row(32), "Esporta i tempi in un file LRC…")) _ui.Do(() => _app.Dialog("Esporta i tempi", "Testo LRC|*.lrc", path => { File.WriteAllText(path, Lrc.Write(song.Lyrics)); _app.Notify("Tempi esportati"); }, song.Track.Title + ".lrc"));
    }

    /// <summary>Un passo del trascinamento di un bordo. Il bordo segue il mouse da dov'era: premere senza muoversi non cambia nulla.</summary>
    void Retime(bool started, double edge, Func<LyricSheet, double, LyricSheet> edit)
    {
        if (started) (_drag, _dragFrom) = (new(Song), edge - XTime(_ui.Mouse.X));
        if (_drag?.Holds(Song) != true) { _drag = null; return; }
        _drag.Move(sheet => edit(sheet, XTime(_ui.Mouse.X) + _dragFrom));
        if (_ui.Released) _drag = null;
        _ui.Again = true;
        _app.Refresh();
    }

    // ------------------------------------------------------------ battere il tempo

    Tapping? _tap;
    internal List<double>? Taps => _tap?.Times;

    /// <param name="rest">Vero per battere solo le frasi rimaste senza tempo.</param>
    void StartTapping(bool rest)
    {
        (_tap, _view) = (new(Song, rest), View.Live);
        if (_app.Player.Track == null) { if (_app.Source?.Playing != true) _app.Notify("Fai partire il brano, poi premi Invio a ogni frase"); }
        else
        {
            // Chi continua riparte poco prima dell'ultima frase già a posto.
            _app.Player.Seek(rest && Song.Lyrics.Lines is [.., var last] ? Math.Max(0, last.Start - 3) : 0);
            _app.Player.SetPlaying(true);
        }
        _app.Refresh();
    }

    void Tap()
    {
        SettleTaps();
        if (_tap is not { } tap || _app.Source == null) return;
        double time = _app.TimeAt(Qpc.Now);
        if (!tap.Add(time) && tap.Times is [.., var last] && time < last - 1) _app.Notify("Il brano è tornato prima dell'ultima frase battuta: usa Indietro per rifarla, oppure Fine");
        if (tap.Done) StopTapping(true);
        _app.Refresh();
    }

    void StopTapping(bool keep)
    {
        var tap = _tap!;
        _tap = null;
        if (keep && tap.Apply() is > 0 and var count) _app.Notify(tap.Song.Lyrics.Pending.Length == 0 ? "Tempi salvati" : $"Tempi salvati per {count} frasi: le altre {tap.Song.Lyrics.Pending.Length} restano da battere");
        _app.Refresh();
    }

    /// <summary>
    /// Se il brano o il testo non sono più quelli su cui si batteva il tempo si smette, e i tempi battuti non passano ad altri.
    /// Se le frasi non ne avevano, quelli fatti restano nel loro brano; se ne avevano già, restano i vecchi.
    /// </summary>
    /// <param name="leaving">Un brano che sta per essere chiuso.</param>
    public void SettleTaps(SongSession? leaving = null)
    {
        if (_tap is not { } tap || tap.Song != leaving && Current is { } song && tap.Holds(song)) return;
        _tap = null;
        if (tap.Times.Count == 0) return;
        int kept = tap.Fresh ? tap.Apply() : 0;
        _app.Notify(kept > 0 ? $"«{tap.Song.Track.Title}»: tenuti i tempi di {kept} frasi, le altre restano da battere" : $"«{tap.Song.Track.Title}»: battuta interrotta, il testo resta com'era");
    }
}
