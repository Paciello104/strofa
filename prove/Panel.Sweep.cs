using System.Numerics;
using System.Text.Json;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>
/// Ogni regolazione del pannello, una per una, a ogni livello: deve scrivere solo la sua voce, nel posto giusto, tornare com'era con Annulla e sparire con il pallino.
/// Poi i colori, che restano ciascuno nel suo campo, e la barra audio trascinata nell'anteprima.
/// </summary>
sealed unsafe partial class Panel
{
    /// <summary>Tutto ciò che il brano e le impostazioni comuni tengono, una riga per voce.</summary>
    Dictionary<string, string> Held()
    {
        var found = new Dictionary<string, string>();
        void Add(string where, Patch patch)
        {
            foreach (var (key, value) in patch.Values) found[$"{where}.{key}"] = value.ToString("0.0000");
            foreach (var (key, value) in patch.Names) found[$"{where}.{key}"] = value;
            if (patch.Effects != null) found[$"{where}.effetti"] = JsonSerializer.Serialize(patch.Effects);
        }
        var variant = _studio.Song.Active;
        Add("tutti", _app.Settings.Global); Add("brano", variant.Look);
        foreach (var (i, patch) in variant.Scenes) Add($"scena {i}", patch);
        foreach (var (i, patch) in variant.Lines) Add($"frase {i}", patch);
        foreach (var (i, patch) in variant.Words) Add($"parola {i}", patch);
        found["nascosti"] = string.Join(",", variant.Hidden); found["punti chiave"] = variant.Keys.Count.ToString();
        found["stile"] = variant.Style + variant.Seed + variant.Mode;
        return found;
    }

    static string[] Changed(Dictionary<string, string> a, Dictionary<string, string> b) => [.. a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k)).Order()];

    /// <summary>Apre tutti i gruppi della colonna.</summary>
    void OpenFolds()
    {
        Wheel(200);
        for (int still = 0; still < 2;)
        {
            while (_studio.Ui.Nodes.Find(n => n.Value == "chiuso" && !n.Name.StartsWith("Regola: ") && n.Box.W > 0) is { Name: not null } fold) Press(new(fold.Box.X + fold.Box.W / 2, fold.Box.Y + fold.Box.H / 2));
            float before = _studio.Ui.Seen!.Values.Sum(b => b.Y);
            Wheel(-3);
            still = _studio.Ui.Seen!.Values.Sum(b => b.Y) == before ? still + 1 : 0;
        }
        Wheel(200);
    }

    /// <summary>Il comando di una regolazione, se la colonna lo mostra: cursore, elenco o colore. Si scorre dal punto in cui si è, poi dall'alto.</summary>
    Box? Control(Param p, EditLevel level)
    {
        string key = (p.Kind == ParamKind.Slider ? "cursore " : p.Kind == ParamKind.Color ? "colore " : StudioWindow.Flips(p) ? "interruttore " : _studio.Spreads(p) ? "scelte " : "menu ") + Ui.Id("p", p.Key, level);
        float bottom = Client().Height - 30;
        for (int i = 0, still = 0; i < 90 && still < 3; i++)
        {
            if (_studio.Ui.Seen!.TryGetValue(key, out var box) && box.Bottom < bottom) return box;
            float before = _studio.Ui.Seen.Values.Sum(b => b.Y);
            Wheel(-2);
            still = _studio.Ui.Seen!.Values.Sum(b => b.Y) == before ? still + 1 : 0;
        }
        return null;
    }

    /// <summary>Le voci che una scelta trascina con sé, dichiarate: tutto il resto deve restare fermo.</summary>
    static bool Follows(P id, string key) => id == P.Palette && Params.Shades.Any(c => key.EndsWith("." + Params.Of(c).Key))
        || id == P.Backdrop && key.EndsWith("." + Templates.Mark);        // il segno che lo sfondo l'ha scelto la persona, e non la disposizione

    void Sweep(string title, EditLevel level, string where)
    {
        OpenFolds();
        var song = _studio.Song;
        var bad = new List<string>(); var seen = new List<string>();
        foreach (var p in Params.All.OrderBy(p => p.Group == Params.Waves ? 1 : 0))
        {
            Wheel(200);
            if (Control(p, level) is not { } box) continue;
            seen.Add(p.Key);
            var start = Held(); int past = Past();
            float before = _studio.Resolved(p, level);
            void Change()
            {
                if (_studio.Ui.Popup != null) bad.Add($"{p.Label}: c'era un riquadro aperto");
                if (Control(p, level) is not { } now) { bad.Add($"{p.Label}: sparito"); return; }
                switch (p.Kind)
                {
                    case ParamKind.Slider:
                        float at = (before - p.Min) / (p.Max - p.Min), to = at > .5f ? .2f : .8f;
                        Drag(Knob(now), new(now.X + now.W * to, now.Y + now.H / 2));
                        break;
                    case ParamKind.Choice:
                        int next = (int)before >= (int)p.Max ? (int)before - 1 : (int)before + 1;
                        if (p.Id is P.WaveWhen) next = before == 1 ? 0 : 1;
                        if (next < (int)p.Min) next = (int)before + 1;
                        Take(p, now, next);
                        break;
                    default:
                        Press(new(now.X + now.W / 2, now.Y + now.H / 2)); Spell(((int)before == 0x3C78B4 ? 0xB4783C : 0x3C78B4).ToString("X6")); Key(0x1B);
                        break;
                }
            }
            Change();
            var after = Held();
            string own = $"{where}.{p.Key}";
            string[] changed = Changed(start, after);
            if (!changed.Contains(own)) bad.Add($"{p.Label}: non scrive in {where}" + (changed.Length > 0 ? " ma " + string.Join(", ", changed) : ""));
            if (changed.Where(k => k != own && !Follows(p.Id, k)).ToArray() is { Length: > 0 } extra) bad.Add($"{p.Label}: cambia anche {string.Join(", ", extra)}");
            if (_studio.Resolved(p, level) == before) bad.Add($"{p.Label}: il valore mostrato resta {before}");
            if (changed.Length == 0) continue;
            int steps = 0;
            while (Changed(start, Held()).Length > 0 && steps++ < 4) Click("Annulla (Ctrl+Z)");
            if (steps != 1) bad.Add(steps > 4 ? $"{p.Label}: Annulla non torna com'era ({string.Join(", ", Changed(start, Held()))})" : $"{p.Label}: {steps} annulli per una modifica sola");
            if (start.ContainsKey(own)) continue;
            // Di nuovo, poi via con il pallino accanto al nome.
            Wheel(200); Change();
            Wheel(200);
            if (Control(p, level) is not { } again) bad.Add($"{p.Label}: non lo ritrovo"); else
            {
                // Il pallino sta a sinistra della riga: per un cursore quella sopra la barra, per gli altri la stessa.
                float unit = _studio.Ui.S;
                if (p.Kind == ParamKind.Slider) Press(new(again.X - 16 * unit, again.Y - 10 * unit));
                else if (_studio.Spreads(p)) Press(new(again.X - 8 * unit, again.Y - 12 * unit));
                else if (_studio.Ui.Seen!.TryGetValue(p.Label, out var name)) Press(new(name.X - 8 * unit, again.Y + again.H / 2));
            }
            if (Changed(start, Held()).Where(k => k == own || !Follows(p.Id, k)).ToArray() is { Length: > 0 } left) { bad.Add($"{p.Label}: il pallino lascia {string.Join(", ", left)}"); Shot($"x-pallino-{level}-{p.Key}"); }
            for (int i = 0; i < 4 && Changed(start, Held()).Length > 0; i++) Click("Annulla (Ctrl+Z)");
        }
        _checks.That(bad.Count == 0 && seen.Count > 0, $"{title}: {seen.Count} regolazioni, ognuna cambia solo se stessa, si annulla con un passo e si toglie con il pallino{(bad.Count > 0 ? $"; {bad.Count} NO: " + string.Join(" | ", bad) : "")}");
        int Past() => song.CanUndo ? 1 : 0;
    }

    /// <summary>Sceglie una voce, com'è fatto il comando: interruttore, voci affiancate o elenco.</summary>
    void Take(Param p, Box box, int option)
    {
        if (_studio.Spreads(p)) { int first = (int)p.Min, count = p.Options!.Length - first; Press(new(box.X + box.W * (option - first + .5f) / count, box.Y + box.H / 2)); return; }
        Press(new(box.X + box.W / 2, box.Y + box.H / 2));
        if (!StudioWindow.Flips(p)) FromList(p.Options![option]);
    }

    /// <summary>Scrive un codice nel selettore di colore aperto.</summary>
    void Spell(string code)
    {
        if (_studio.Ui.Nodes.Find(n => n.Name == "Codice del colore") is not { Name: not null } entry) { _checks.That(false, "il selettore di colore non ha il codice"); return; }
        Press(new(entry.Box.X + entry.Box.W / 2, entry.Box.Y + entry.Box.H / 2));
        Type(code);
    }

    void Begin(string audio)
    {
        _app.OpenAudio(audio); Step(1.2);
        _app.TogglePlay(); Step(.1);
        _app.Player.Seek(_app.Song!.Lyrics.Lines[2].Words[1].Start + .2); Step(.5);
    }

    /// <summary>Tutte le regolazioni di Personalizza, una scheda alla volta. Per il brano e per tutti i brani.</summary>
    void Knobs(string audio, int tab)
    {
        Begin(audio);
        string name = new[] { "", "Testo", "Sfondo", "Copertina", "Colori", "Effetti" }[tab];
        Section(name);
        if (tab == 3 && Pick(P.Prop) == 0) Click("Mostra la copertina");
        if (tab == 5) { _app.Song!.Change(() => _app.Song.Active.Look.Set(P.WaveWhen, 1)); _app.Refresh(); Step(); }
        OpenFolds(); Strip("p90-" + name.ToLowerInvariant());
        Pick("Questo brano", Role.Radio); Sweep($"{name}, questo brano", EditLevel.Song, "brano");
        Pick("Tutti i brani", Role.Radio); Sweep($"{name}, tutti i brani", EditLevel.Global, "tutti");
        Pick("Questo brano", Role.Radio);
    }

    /// <summary>Tutte le regolazioni dell'editor, a un livello.</summary>
    void Knobs(string audio, EditLevel level)
    {
        Begin(audio);
        Section("Editor avanzato");
        var song = _studio.Song;
        int line = song.Show.Lyrics.IndexAt(_studio.PreviewTime);
        string[] names = ["Tutti", "Brano", "Scena", "Frase", "Parola"];
        Pick(names[(int)level], Role.Radio); Step(.2);
        if (level == EditLevel.Word) { Wheel(200); Click(song.Lyrics.Lines[line].Words[0].Text); }
        OpenFolds(); Strip("p91-editor-" + names[(int)level].ToLowerInvariant());
        Sweep($"Editor, {names[(int)level].ToLowerInvariant()}", level, level switch { EditLevel.Global => "tutti", EditLevel.Song => "brano", EditLevel.Scene => $"scena {song.Show.SceneOf[line]}", EditLevel.Line => $"frase {line}", _ => $"parola {line}:0" });
    }

    /// <summary>Fotografa la colonna dall'alto in basso.</summary>
    void Strip(string name)
    {
        Wheel(200);
        for (int i = 0; i < 12; i++)
        {
            Shot($"{name}-{i + 1}");
            float before = _studio.Ui.Seen!.Values.Sum(b => b.Y);
            Wheel(-6);
            if (_studio.Ui.Seen!.Values.Sum(b => b.Y) == before) break;
        }
        Wheel(200);
    }

    /// <summary>I punti dell'anteprima, tutti e tre i colori.</summary>
    byte[] View()
    {
        _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target);
        var pixels = _app.Gpu.Read(_target); var hole = _studio.Hole; var part = new List<byte>();
        for (int y = (int)hole.Y + 2; y < hole.Bottom - 2; y += 2) for (int x = (int)hole.X + 2; x < hole.Right - 2; x += 2) for (int c = 0; c < 3; c++) part.Add(pixels[(y * W + x) * 4 + c]);
        return [.. part];
    }
    static int Apart(byte[] a, byte[] b) { int n = 0; for (int i = 0; i < a.Length; i += 3) if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 3) n++; return n; }

    /// <summary>Un interruttore: lo stesso nome può essere anche quello di una scheda.</summary>
    void Toggle(string name)
    {
        for (int i = 0; i < 40; i++)
        {
            if (_studio.Ui.Nodes.FindLast(n => n.Name == name && n.Role == Role.Check && n.Box.Bottom < Client().Height - 10) is { Name: not null, Box.W: > 0 } node) { Press(new(node.Box.X + node.Box.W / 2, node.Box.Y + node.Box.H / 2)); return; }
            Wheel(-2);
        }
        _checks.That(false, $"non c'è l'interruttore «{name}»");
    }

    /// <summary>I colori delle scritte cambiati dal pannello vero, guardando l'anteprima: lo sfondo non si muove di un punto.</summary>
    void Paints(string audio)
    {
        Begin(audio);
        var song = _app.Song!;
        // Senza testo l'anteprima mostra solo la scena: è il confronto più severo.
        Section("Stile"); Unfold("Mostra o nascondi"); Toggle("Testo");
        _checks.That(song.Active.Hidden.Count == 1, "Testo nascosto: resta la scena");
        Section("Colori"); OpenFolds();
        var ground = View();
        _checks.That(Apart(ground, View()) == 0, "In pausa l'anteprima è ferma: ogni differenza viene da una regolazione");
        Slide("Sfumatura nel testo", .8f);
        foreach (var (id, code) in new[] { (P.Text, "20FF40"), (P.Accent, "FF2020"), (P.Fade, "FFE000") })
        {
            Wheel(200); if (Control(Params.Of(id), EditLevel.Song) is { } box) { Press(new(box.X + 10, box.Y + 10)); Spell(code); Key(0x1B); }
            _checks.That(Pick(id) == Convert.ToInt32(code, 16) && Apart(ground, View()) == 0, $"{Params.Of(id).Label} a {code}: nella scena cambiano {Apart(ground, View())} punti");
        }
        Section("Stile"); Unfold("Mostra o nascondi"); Toggle("Testo"); Section("Colori"); Step(.2);
        Shot("p92-colori-testo");
        var worded = View();
        // E al contrario: i colori della scena lasciano com'erano quelli scelti per le scritte.
        foreach (var id in Params.Ground)
        {
            Wheel(200); if (Control(Params.Of(id), EditLevel.Song) is { } box) { Press(new(box.X + 10, box.Y + 10)); Spell("406080"); Key(0x1B); }
        }
        _checks.That(Pick(P.Text) == 0x20FF40 && Pick(P.Accent) == 0xFF2020 && Pick(P.Fade) == 0xFFE000 && Params.Ground.All(id => Pick(id) == 0x406080) && Apart(worded, View()) > 5000, "Quattro colori dello sfondo cambiati: quelli delle scritte sono rimasti");
        Shot("p93-colori-sfondo");
        // Selettore: Automatico toglie la scelta; la tinta funziona anche partendo dal grigio.
        Wheel(200);
        if (Control(Params.Of(P.Text), EditLevel.Song) is { } swatch) { Press(new(swatch.X + 10, swatch.Y + 10)); Shot("p94-selettore"); Click("Automatico"); }
        _checks.That(!song.Active.Look.Has(P.Text) && Pick(P.Text) != 0x20FF40 && _studio.Ui.Popup == null, "«Automatico» nel selettore: il colore torna a deciderlo l'aspetto");
        Wheel(200);
        if (Control(Params.Of(P.Text), EditLevel.Song) is { } gray)
        {
            Press(new(gray.X + 10, gray.Y + 10)); Spell("808080");
            if (_studio.Ui.Nodes.Find(n => n.Name == "Tinta") is { Name: not null } hue) Press(new(hue.Box.X + hue.Box.W * .33f, hue.Box.Y + hue.Box.H / 2));
            Key(0x1B);
        }
        var (_, saturation, _) = Hsv.To((uint)Pick(P.Text));
        _checks.That(saturation > .5f, $"Scegliendo una tinta partendo da un grigio il colore si accende: {Pick(P.Text):X6}");

        // Una scelta più precisa copre quella generale: il pannello lo dice e offre di toglierla.
        song.Change(() => { song.Active.Lines[2] = new(); song.Active.Lines[2].Set(P.Size, 1.4f); song.Active.Lines[4] = new(); song.Active.Lines[4].Set(P.Size, .7f); }); _app.Refresh(); Step();
        Section("Testo"); Wheel(200); Look("Dimensione");
        _checks.That(Has("Altra scelta in 2 frasi"), "Una dimensione scelta in due frasi: sotto quella del brano c'è scritto");
        Shot("p95-coperta");
        Click("Togli");
        _checks.That(!song.Active.Lines.Values.Any(l => l.Has(P.Size)) && !Has("Altra scelta in 2 frasi"), "«Togli»: vale di nuovo quella del brano");
        Click("Annulla (Ctrl+Z)");
        _checks.That(song.Active.Lines.Values.Count(l => l.Has(P.Size)) == 2, "E Annulla la riporta");
    }

    /// <summary>La barra audio presa nell'anteprima: segue il mouse, torna al suo posto, si ingrandisce e si allarga dalle maniglie.</summary>
    void Bars(string audio)
    {
        Begin(audio);
        var song = _app.Song!;
        Section("Effetti"); Unfold(Params.Title(Params.Waves));
        Choose(P.WaveWhen, "Solo senza voce"); Click("Guarda la barra"); Step(1.2);
        Vector2 Hole() => new(_studio.Hole.X, _studio.Hole.Y);
        (Vector2 Center, Vector2 Half) Bar() => _studio.BarPlace ?? (new(-1), default);
        Vector2 Middle() => Hole() + Bar().Center;
        void Pull(string name, Vector2 by, float slack = 3)
        {
            var from = Bar().Center;
            Drag(Middle(), Middle() + by);
            var gone = Bar().Center - from;
            _checks.That((gone - by).Length() < slack, $"{name}: trascinata di {by.X:0},{by.Y:0}, si sposta di {gone.X:0},{gone.Y:0}");
        }
        _checks.That(_studio.BarPlace != null, "La barra si vede nell'anteprima"); Shot("p96-barra");
        var home = Bar();
        Pull("Barra in primo piano", new(-160, -90)); Pull("Ancora", new(240, 150)); Shot("p96-barra-spostata");
        _checks.That(song.Active.Look.Has(P.WaveX) && song.Active.Look.Has(P.WaveY) && !song.Active.Look.Has(P.MoveX) && song.Active.Lines.Count == 0, "Si sposta la barra, non il testo");
        Drag(Middle(), Middle() + home.Center - Bar().Center + new Vector2(3, -3));
        _checks.That(Value(P.WaveX) == 0 && Value(P.WaveY) == 0, "Riportata vicino al suo posto ci torna da sola");
        Drag(Middle(), Middle() + new Vector2(-4000, -4000));
        _checks.That(Bar().Center.X - Bar().Half.X is >= 0 and < 24 && Bar().Center.Y - Bar().Half.Y is > 0 and < 24 && Value(P.WaveX) < -.499f, $"Tirata oltre lo schermo si ferma al bordo: a sinistra {Bar().Center.X - Bar().Half.X:0}, in alto {Bar().Center.Y - Bar().Half.Y:0}");
        for (int i = 0; i < 4; i++) Click("Annulla (Ctrl+Z)");
        _checks.That((Bar().Center - home.Center).Length() < 1 && !song.Active.Look.Has(P.WaveX), "Quattro spostamenti, quattro annulli: al posto di prima");
        // Maniglie: angolo e lato.
        Vector2 Corner(bool top = false) { var (c, h) = Bar(); var hole = _studio.Hole; float s = _studio.Ui.S; return new(Math.Min(hole.Right, hole.X + c.X + h.X) - 10 * s, top ? Math.Max(hole.Y, hole.Y + c.Y - h.Y) + 10 * s : Math.Min(hole.Bottom, hole.Y + c.Y + h.Y) - 10 * s); }
        float tall = Bar().Half.Y; Drag(Corner(), Corner() + new Vector2(0, 40));
        _checks.That(Math.Abs(Bar().Half.Y - tall - 40) < 4 && Value(P.WaveSize) > 1, $"Dall'angolo si ingrandisce: da {tall:0} a {Bar().Half.Y:0} punti, altezza {Value(P.WaveSize) * 100:0}%");
        float wide = Bar().Half.X; var side = new Vector2(Corner().X + 4, Middle().Y); Drag(side, side - new Vector2(200, 0));
        _checks.That(Math.Abs(wide - Bar().Half.X - 200) < 15 && Value(P.WaveWide) < 1, $"Dal lato si restringe: da {wide:0} a {Bar().Half.X:0} punti, larghezza {Value(P.WaveWide) * 100:0}%");
        Shot("p96-barra-maniglie");
        Pull("Stretta", new(150, 60));

        // Tutte le forme, davanti e dietro: si prendono e seguono il mouse.
        var names = Params.Of(P.Wave).Options!;
        foreach (int place in new[] { 0, 1 })
        {
            var lost = new List<string>();
            for (int kind = 1; kind < names.Length; kind++)
            {
                song.Change(() => { foreach (var id in new[] { P.WaveX, P.WaveY, P.WaveSize, P.WaveWide }) song.Active.Look.Clear(id); song.Active.Look.Set(P.Wave, kind); song.Active.Look.Set(P.WavePlace, place); }); _app.Refresh(); Step(.05);
                var from = Bar().Center; var at = Hole() + new Vector2(from.X, Math.Clamp(from.Y, 30, _studio.Hole.H - 30)); var by = new Vector2(70, from.Y > _studio.Hole.H * .6f ? -60 : 50);
                Drag(at, at + by);
                if ((Bar().Center - from - by).Length() > 5) lost.Add($"{names[kind]} {(Bar().Center - from).X:0},{(Bar().Center - from).Y:0} invece di {by.X:0},{by.Y:0}");
                if (kind is 5 or 7 or 9 or 12) Shot($"p97-barra-{place}-{kind}");
            }
            _checks.That(lost.Count == 0, $"{names.Length - 1} forme {Params.Of(P.WavePlace).Options![place].ToLowerInvariant()}: tutte seguono il mouse{(lost.Count > 0 ? "; NO: " + string.Join(", ", lost) : "")}");
        }
        // Colline: poggiano sul fondo, quindi crescono verso l'alto.
        song.Change(() => { foreach (var id in new[] { P.WaveX, P.WaveY }) song.Active.Look.Clear(id); song.Active.Look.Set(P.Wave, Waves.Hills); }); _app.Refresh(); Step(.05);
        tall = Bar().Half.Y; var grip = Corner(top: true); Drag(grip, grip - new Vector2(0, 60));
        _checks.That(Math.Abs(Bar().Half.Y - tall - 30) < 4, $"Le colline si alzano dalla maniglia in alto: il bordo sale di {(Bar().Half.Y - tall) * 2:0} punti su 60");
        // In un elenco e per tutti i brani.
        song.Change(() => { foreach (var p in Params.In(Params.Waves)) song.Active.Look.Clear(p.Id); song.Active.Look.Set(P.WaveWhen, Waves.Rests); song.Active.Look.Set(P.Layout, 7); }); _app.Refresh(); Step(.2);
        Pull("In un elenco", new(60, 120)); Shot("p98-barra-elenco");
        song.Change(() => { foreach (var p in Params.In(Params.Waves)) song.Active.Look.Clear(p.Id); song.Active.Look.Clear(P.Layout); }); _app.Refresh();
        Pick("Tutti i brani", Role.Radio); Unfold(Params.Title(Params.Waves)); Choose(P.WaveWhen, "Solo senza voce"); Step(.2);
        Pull("Per tutti i brani", new(-80, 60));
        _checks.That(_app.Settings.Global.Has(P.WaveX) && !song.Active.Look.Has(P.WaveX), "Scegliendo per tutti i brani si scrive lì, non nel brano");
        Pick("Questo brano", Role.Radio);
        // Accesa: c'è anche mentre si canta, sotto al testo; spostata in alto segue il mouse, e il testo riprende tutto lo schermo.
        song.Change(() => { foreach (var p in Params.In(Params.Waves)) song.Active.Look.Clear(p.Id); }); _app.Refresh();
        Choose(P.WaveWhen, "Accesa"); Click("Segui il brano"); Step(.4); Shot("p98-barra-accesa");
        _checks.That(_studio.BarPlace is { } low && low.Center.Y > _studio.Hole.H * .8f && !Has("Guarda la barra") && Waves.Strip(song.Show.Base, false) > .1f, $"Accesa: si vede seguendo il brano, in basso, a {Bar().Center.Y / _studio.Hole.H * 100:0}% dell'altezza");
        float start = Value(P.WaveY);
        Pull("Accesa", new(30, -_studio.Hole.H * .4f)); Shot("p98-barra-accesa-spostata");
        _checks.That(Waves.Strip(song.Show.Base, false) == 0, "Accesa e spostata in alto: il testo riprende tutto lo schermo");
        Click("Annulla (Ctrl+Z)");
        _checks.That(Waves.Strip(song.Show.Base, false) > .1f && Value(P.WaveY) == start, "Con Annulla torna al suo posto, e il testo le rifà spazio");
        // Nell'editor la parola ha la precedenza sulla barra che le sta dietro.
        song.Change(() => { song.Active.Look.Set(P.WavePlace, 1); song.Active.Look.Set(P.Wave, Waves.Hills); }); _app.Refresh();
        Click("Segui il brano"); Section("Editor avanzato"); Pick("Frase", Role.Radio); Step(.3);
        float was = Value(P.WaveY); var word = Hole() + new Vector2(_studio.Hole.W, _studio.Hole.H) / 2; Drag(word, word + new Vector2(40, 30));
        _checks.That(Value(P.WaveY) == was && song.Active.Lines.Values.Any(l => l.Has(P.MoveX)), "Editor: trascinando una frase si sposta la frase, non la barra dietro");
    }
}
