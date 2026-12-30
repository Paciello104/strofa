using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>La colonna delle regolazioni, per Personalizza e per l'editor avanzato, e le righe con cui è fatta ogni pagina.</summary>
sealed unsafe partial class StudioWindow
{
    Box _column;                                          // spazio disponibile; Y è la riga corrente
    Box _limits;                                          // entro cui restano i riquadri a comparsa
    int _tab;                                             // editor: 0 aspetto, 1 testo e tempi
    string _name = "", _search = "", _sought = "";
    bool _seeking;                                        // Personalizza: al posto delle schede c'è la ricerca
    readonly Dictionary<string, bool> _folds = [];        // gruppi aperti o chiusi a mano: restano come li si è lasciati

    /// <summary>Le regolazioni di dettaglio si vedono tutte solo nell'editor avanzato.</summary>
    bool Detailed => _section == Section.Editor;

    void Inspector(Box b)
    {
        _painter.Fill(b, Ink.Panel);
        _painter.Fill(new(b.X, b.Y, 1, b.H), Ink.Line);
        _limits = b.Inset(Near * S);
        if (Current == null)
        {
            Column(Ui.Id("senza brano"), b, () =>
            {
                Head(Detailed ? "Editor avanzato" : "Personalizza aspetto");
                Note(Detailed ? "Qui si lavora su scene, frasi, parole, tempi e punti chiave di un brano." : "Qui si scelgono stile, carattere, copertina e sfondo di un brano, o di tutti.");
                Note("Serve un brano su cui vedere l'effetto: quello in ascolto, uno della libreria o l'esempio.");
                if (_ui.Button(Row(36), "Scegli dalla libreria", icon: Icon.Library)) _ui.Do(() => Go(Section.Library));
            });
            return;
        }
        float head = Detailed ? EditorHead(b) : LookHead(b);
        Column(Ui.Id("sezione", _section, _seeking ? -1 : (int)_part, _tab, _level, _forAll), new(b.X, head, b.W, b.Bottom - head), () =>
        {
            if (Detailed) { if (_tab == 0) EditorSection(); else { TextPart(); TimingSection(); } }
            else if (_seeking) Found();
            else
            {
                if (_forAll) ForAll();
                switch (_part)
                {
                    case Part.Style: StyleSection(); break;
                    case Part.Type: TypeSection(); break;
                    case Part.Colors: ColorSection(); break;
                    case Part.Cover: CoverSection(); break;
                    case Part.Ground: GroundSection(); break;
                    default: EffectSection(); break;
                }
            }
        });
    }

    // ------------------------------------------------------------ righe

    /// <summary>Una colonna che scorre, larga al massimo quanto serve per leggerla bene.</summary>
    void Column(int id, Box b, Action content, float most = 0) => _ui.Scroll(id, b, area =>
    {
        float w = area.W - 2 * Pad * S - Tight * S;
        _column = new(area.X + Pad * S, area.Y + Gap * S, most > 0 ? Math.Min(w, most * S) : w, area.H);
        content();
        return _column.Y + Wide * S;
    });

    Box Row(float height, float gap = 8) { var row = _column with { H = height * S }; _column = _column with { Y = _column.Y + (height + gap) * S }; return row; }
    void Space(float height) => _column = _column with { Y = _column.Y + height * S };
    void Head(string text) { Space(8); _ui.Label(Row(24, 6), text, Ink.Text, Ui.Body, 0, true); }
    Box[] Split(Box b, int parts) { float gap = Near * S, w = (b.W - gap * (parts - 1)) / parts; return [.. Enumerable.Range(0, parts).Select(i => new Box(b.X + i * (w + gap), b.Y, w, b.H))]; }

    void Note(string text, uint ink = Ink.Dim)
    {
        foreach (var line in _ui.Wrap(text, Painter.Regular, Ui.Note * S, _column.W)) _ui.Label(Row(18, 0), line, ink, Ui.Note);
        Space(8);
    }

    /// <summary>Un gruppo che si apre e si chiude. Restituisce se è aperto e la riga del titolo.</summary>
    /// <param name="start">Come lo si trova la prima volta.</param>
    bool Fold(string title, bool start, out Box head, float spare = 0)
    {
        string key = $"{Detailed}{title}";
        bool open = _folds.GetValueOrDefault(key, start);
        head = Row(34, open ? 4 : 2);
        _painter.Fill(new(head.X, head.Y, head.W, 1), Ink.Line);
        var fold = new Box(head.X, head.Y + 3 * S, head.W - spare, head.H - 4 * S);
        int id = Ui.Id("gruppo", title);
        _ui.Say(title, open ? "aperto" : "chiuso");
        _ui.Tell(id, Role.Button, title, fold, open);
        if (_ui.Click(id, fold)) _ui.Do(() => _folds[key] = !open);
        if (_ui.Over(fold)) _painter.Fill(fold with { X = fold.X - 6 * S, W = fold.W + 6 * S }, _ui.Surface(id, fold, Ink.Panel), 5 * S);
        _ui.Glyph(new(head.X, fold.Y, 12 * S, fold.H), open ? Icon.Down : Icon.Right, Ink.Dim, 9);
        _ui.Letter(fold with { X = head.X + 20 * S, W = fold.W - 20 * S }, title, Ink.Text, Ui.Body, 0, true);
        return open;
    }

    // ------------------------------------------------------------ parametri

    Patch? Peek(EditLevel level) => level switch
    {
        EditLevel.Global => _app.Settings.Global, EditLevel.Song => Song.Active.Look, EditLevel.Scene => Song.Active.Scenes.GetValueOrDefault(SceneIndex),
        EditLevel.Line => Song.Active.Lines.GetValueOrDefault(_line), _ => Song.Active.Words.GetValueOrDefault($"{_line}:{_word}"),
    };
    int SceneIndex => _line < Song.Show.SceneOf.Length ? Song.Show.SceneOf[_line] : 0;

    internal float Resolved(Param p, EditLevel level)
    {
        if (Peek(level) is { } patch && patch.Values.TryGetValue(p.Key, out float own)) return own;
        var show = Song.Show;
        if (level is EditLevel.Line or EditLevel.Word && p.Group == Params.Element) return p.Default;
        var look = level switch { EditLevel.Global => General(), EditLevel.Scene => show.SceneLook(SceneIndex), EditLevel.Line or EditLevel.Word => show.LineLook(_line), _ => show.Animates && !p.Shapes && !show.Leads(p.Id) ? show.LookAt(PreviewTime) : show.Base };
        if (level == EditLevel.Word) return p.Id switch { P.Text => look[_word < Words().Length && Composer.Leading(Song.Lyrics.Lines[_line]) is var (first, last) && _word >= first && _word <= last ? P.Accent : P.Text], P.Entrance => 0, P.Glow => 1, _ => look[p.Id] };
        return look[p.Id];
    }

    LyricWord[] Words() => _line < Song.Lyrics.Lines.Length ? Song.Lyrics.Lines[_line].Words : [];

    /// <summary>Scrive un valore al livello scelto. Se il parametro è animato, scrive nel punto chiave dell'istante corrente.</summary>
    internal void Set(Param p, float value, EditLevel level, bool begin)
    {
        // Chi accende i colori della copertina li vuole vedere: quelli fissati a mano a questo livello la coprirebbero.
        if (p.Id == P.Palette && value == 1) { _app.FollowCover(level == EditLevel.Global); _ui.Again = true; return; }
        var song = Song;
        if (begin) song.Begin();
        if (level == EditLevel.Song && song.Active.Keys.Any(k => k.Param == p.Key)) PutKey(p, value);
        else song.PatchOf(level, _line, _word).Set(p.Id, value);
        // Uno sfondo scelto qui è una decisione, anche se è lo stesso che metterebbe la disposizione: Strofa non lo cambia più.
        if (p.Id == P.Backdrop && level <= EditLevel.Song) song.PatchOf(level, _line, _word).Names[Templates.Mark] = Templates.Mine;
        song.Touch(level == EditLevel.Word || level == EditLevel.Line && p.Group == Params.Element);
        Changed();
        _ui.Again = true;
    }

    void Clear(Param p, EditLevel level) => _ui.Do(() =>
    {
        Song.Change(() => { if (p.Id == P.Backdrop && level <= EditLevel.Song && Peek(level) is { } patch && !Templates.Assumed(patch)) Templates.Release(patch); else Peek(level)?.Clear(p.Id); }, true);
        Changed();
    });

    bool Own(P id, EditLevel level) => Peek(level)?.Has(id) == true;
    bool Keyed(Param p, EditLevel level) => level == EditLevel.Song && Song.Active.Keys.Any(k => k.Param == p.Key);
    /// <summary>Vero se una regolazione non occupa spazio: qui non può cambiare nulla e nessuno l'ha toccata.</summary>
    bool Muted(Param p, EditLevel level) => !Detailed && !Own(p.Id, level) && !Keyed(p, level) && (level != EditLevel.Global || !Inert.Local(p.Id)) && IdleAt(p, level) != null;

    /// <summary>Vero per una scelta tra spento e acceso: è un interruttore, non un elenco di due voci.</summary>
    internal static bool Flips(Param p) => p is { Kind: ParamKind.Choice, Min: 0, Options: ["No" or "Nascosta" or "Nascosto", _] };
    /// <summary>Vero se le voci sono così poche e corte da stare affiancate anche nella colonna più stretta: si vedono tutte e basta un clic.</summary>
    internal bool Spreads(Param p) => p.Kind == ParamKind.Choice && !Flips(p) && p.Options!.Length - (int)p.Min <= 3 && p.Options.Skip((int)p.Min).Max(o => _ui.Wide(o, Ui.Note, true)) + 10 * S <= 294 * S / (p.Options.Length - (int)p.Min);

    void Edit(Param p, EditLevel level)
    {
        int id = Ui.Id("p", p.Key, level);
        float value = Resolved(p, level);
        bool own = Peek(level)?.Has(p.Id) == true, keyed = level == EditLevel.Song && Song.Active.Keys.Any(k => k.Param == p.Key);
        // In Personalizza ciò che in questo brano non può cambiare nulla non si mostra, a meno che non sia già stato toccato. Nell'editor si spiega.
        string? idle = IdleAt(p, level);
        if (!_seeking && Muted(p, level)) return;
        switch (p.Kind)
        {
            case ParamKind.Slider:
                var title = Row(20, 0);
                bool animates = Animatable(p, level);
                Mark(p, level, own, title);
                _ui.Letter(title with { W = title.W - (animates ? 84 : 62) * S }, p.Label, own ? Ink.Text : Ink.Dim);
                _ui.Letter(title with { W = title.W - (animates ? 24 * S : 0) }, Number(p, value), own ? Ink.Text : Ink.Dim, Ui.Note, 1);
                if (animates) Diamond(p, value, keyed, new(title.Right - 20 * S, title.Y, 20 * S, title.H));
                var bar = Row(20, 10);
                _ui.Say(p.Label, Number(p, value));
                if (_ui.Slider(id, bar.Inset(8 * S, 0), ref value, Floor(p, level), p.Max, own || keyed ? Upper(p, level) : value, out bool started, out bool reset))
                { if (reset && !keyed) Clear(p, level); else Set(p, value, level, started); }
                break;
            case ParamKind.Choice when Flips(p):
                var flip = Row(32, 6);
                Mark(p, level, own, flip);
                _ui.See("interruttore " + id, flip);
                if (_ui.Toggle(flip, p.Label, value > .5f)) _ui.Do(() => Set(p, value > .5f ? 0 : 1, level, true));
                break;
            case ParamKind.Choice when Spreads(p):
                var name = Row(20, 2);
                Mark(p, level, own, name);
                _ui.Letter(name, p.Label, own ? Ink.Text : Ink.Dim);
                var cells = Row(32, 10);
                _ui.See("scelte " + id, cells);
                _ui.Say(p.Label);
                int first = (int)p.Min, pick = _ui.Segments(cells, p.Options![first..], (int)MathF.Round(value) - first);
                if (pick >= 0) _ui.Do(() => Set(p, pick + first, level, true));
                break;
            case ParamKind.Choice:
                var row = Row(32, 8);
                // Lo sfondo ha una voce in più: lo sceglie Strofa.
                bool all = level == EditLevel.Global, ground = p.Id == P.Backdrop && level <= EditLevel.Song && Song.CanRoam(all), roams = ground && Song.Roams(all);
                Mark(p, level, own && !roams, row);
                float named = Math.Clamp(_ui.Wide(p.Label) + 10 * S, row.W * .47f, row.W * .58f);     // un nome lungo prende un po' di posto al menu
                _ui.Letter(row with { W = named - 4 * S }, p.Label, own ? Ink.Text : Ink.Dim);
                int least = (int)p.Min;
                string chosen = roams ? "Automatico" : p.Options![(int)MathF.Round(value)];
                _ui.Say(p.Label, chosen);
                if (own && _ui.At == id && _ui.Ring && _ui.Take(Keys.Delete)) Clear(p, level);
                _ui.Dropdown(id, new(row.X + named, row.Y, row.W - named, row.H), chosen, () => ground ? ["Automatico", .. p.Options![least..]] : p.Options![least..], i => { if (!ground) Set(p, i + least, level, true); else if (i > 0) Set(p, i - 1 + least, level, true); else { Song.Roam(all); Changed(); } }, _limits);
                break;
            default:
                var line = Row(28, 6);
                Mark(p, level, own, line);
                _ui.Letter(line, p.Label, own ? Ink.Text : Ink.Dim);
                var swatch = new Box(line.Right - 48 * S, line.Y + 2 * S, 48 * S, 24 * S);
                _ui.See("colore " + id, swatch);
                _ui.Letter(line with { W = line.W - 58 * S }, ((int)value).ToString("X6"), Ink.Faint, Ui.Small, 1);
                _painter.Fill(swatch, 0xFF000000 | (uint)value, 5 * S);
                _painter.Stroke(swatch, _ui.Over(swatch) ? Ink.Text : Ink.Edge, 5 * S);
                _ui.Say(p.Label, ((int)value).ToString("X6"));
                _ui.Tell(id, Role.Button, p.Label, swatch);
                if (own && _ui.At == id && _ui.Ring && _ui.Take(Keys.Delete)) Clear(p, level);
                if (_ui.Opener(id, swatch, "Scegli il colore")) { uint now = (uint)value; _ui.Do(() => _ui.OpenColors(id, swatch, _limits, now, Suggested(), Song.Begin, c => Set(p, c, level, false), own ? () => Clear(p, level) : null)); }
                break;
        }
        Remarks(p, level, idle);
    }

    /// <summary>Il valore più basso che ha un senso qui: una foto non può rimpicciolire fino a scoprire i bordi dello schermo.</summary>
    float Floor(Param p, EditLevel level) => p.Id == P.BackScale && LookOf(level).Pick(P.Backdrop) is Params.BackImage or Params.BackCover ? 1 : p.Min;

    /// <summary>Pallino a sinistra di un valore cambiato a questo livello: cliccandolo si torna al livello superiore.</summary>
    void Mark(Param p, EditLevel level, bool own, Box row)
    {
        if (!own) return;
        var dot = new Box(row.X - 15 * S, row.Y, 14 * S, row.H);
        _painter.Circle(new(dot.X + 7 * S, dot.Y + dot.H / 2), 3 * S, Ink.Accent);
        if (_ui.Click(Ui.Id("mark", p.Key, level), dot, "Cambiato da te: clic per tornare al valore " + (level is EditLevel.Global or EditLevel.Song ? "di partenza" : "del livello superiore"), stop: false)) Clear(p, level);
    }

    static bool Animatable(Param p, EditLevel level) => level == EditLevel.Song && !p.Shapes && p.Kind == ParamKind.Slider && p.Group != Params.Overlay;

    void Diamond(Param p, float value, bool keyed, Box b)
    {
        bool here = KeyAt(p, PreviewTime) != null;
        var c = new Vector2(b.X + b.W / 2, b.Y + b.H / 2);
        float r = 5 * S;
        uint ink = here ? Ink.Warn : keyed ? Ink.Accent : _ui.Over(b) ? Ink.Text : Ink.Grip;
        for (float d = -r; d <= r; d += 1) { float half = r - Math.Abs(d); if (here || Math.Abs(d) > r - 1.5f) _painter.Line(new(c.X - half, c.Y + d), new(c.X + half, c.Y + d), ink, 1.2f); else { _painter.Line(new(c.X - half, c.Y + d), new(c.X - half + 1.6f * S, c.Y + d), ink, 1.2f); _painter.Line(new(c.X + half - 1.6f * S, c.Y + d), new(c.X + half, c.Y + d), ink, 1.2f); } }
        _ui.Tell(Ui.Id("key", p.Key), Role.Check, "Punto chiave: " + p.Label, b, here);
        if (_ui.Click(Ui.Id("key", p.Key), b, here ? "Togli il punto chiave in questo istante" : "Aggiungi un punto chiave in questo istante")) _ui.Do(() => ToggleKey(p, value));
    }

    /// <summary>Il valore che si avrebbe senza la modifica di questo livello: è il punto a cui torna il cursore.</summary>
    float Upper(Param p, EditLevel level) => level switch
    {
        EditLevel.Global or EditLevel.Song => Bare(level == EditLevel.Global)[p.Id],
        EditLevel.Scene => Song.Show.Base[p.Id],
        EditLevel.Line when p.Group != Params.Element => Song.Show.SceneLook(SceneIndex)[p.Id],
        _ => p.Id == P.Glow ? 1 : p.Default,
    };

    /// <summary>L'aspetto senza le modifiche di un livello. Si ricalcola solo quando quello mostrato è cambiato.</summary>
    Look Bare(bool all)
    {
        // Mentre si trascina un cursore il punto di partenza non cambia: non serve rifare i conti a ogni passo.
        if (_bare.Song != Song || _bare.All != all || _bare.From != Song.Show.Base && _ui.Active == 0) _bare = (Song, Song.Show.Base, all, Song.Without(all));
        return _bare.Look;
    }
    (SongSession? Song, Look? From, bool All, Look Look) _bare = (null, null, false, Look.Default);

    /// <summary>L'aspetto che verrebbe dalle sole scelte per tutti i brani: ciò che è di questo brano non deve sembrare una scelta comune.</summary>
    Look General()
    {
        if (_general.Song != Song || _general.From != Song.Show.Base) _general = (Song, Song.Show.Base, Song.General());
        return _general.Look;
    }
    (SongSession? Song, Look? From, Look Look) _general = (null, null, Look.Default);

    static string Decimal(double v, string format) => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
    static string Number(Param p, float v) => p.Max - p.Min > 30 ? $"{v:0}" + (p.Id is P.Angle or P.Turn or P.TiltX or P.TiltY or P.PropTilt or P.PropTurn ? "°" : "") : p.Id is P.Angle ? Decimal(v, "0.0") + "°" : p is { Min: >= 0, Max: <= 3 } or { Min: -1, Max: 1 } or { Id: P.WaveX or P.WaveY } ? $"{v * 100:0}%" : Decimal(v, "0.00");

    uint[] Suggested()
    {
        var look = Song.Show.Base;
        return [.. Params.Shades.Append(P.Spark).Select(c => (uint)look.Pick(c)), 0xFFFFFF, 0x000000];
    }

    /// <summary>Ciò che in Personalizza sta sotto «Altre regolazioni», oltre a quelle segnate come di dettaglio: serve di rado, ma c'è.</summary>
    static readonly HashSet<P> Second =
    [
        P.Weighty, P.Mark, P.Outline, P.Ghost, P.Fill, P.Pulse, P.Smear, P.Arc, P.Steady, P.Align,
        P.PropTurn, P.PropMirror, P.PropRound, P.Print, P.PrintMix, P.PhotoLight, P.Relief, P.Lamp, P.Aberration, P.Liquid, P.EdgeBlur, P.Halation, P.Glitch, P.WaveX, P.WaveY, P.WaveTint, P.WaveMove,
        P.OverShadowFar, P.OverShadowHard, P.OverPlateAir, P.OverPlateLine,
    ];

    /// <summary>Le righe di un gruppo: prima quelle che servono quasi sempre, poi le altre, dietro una riga sola che si apre. Ciò che si è cambiato resta sempre in vista.</summary>
    void Lines(string group, EditLevel level, IEnumerable<Param> all)
    {
        _told = null;
        var shown = all.Where(p => !Muted(p, level)).ToArray();
        if (Detailed || _search.Length > 0) { foreach (var p in all) Edit(p, level); return; }
        string key = "altre " + group;
        var rest = shown.Where(p => p.Advanced || Second.Contains(p.Id)).ToArray();
        // Una riga da aprire per una voce sola sarebbe un passaggio in più, non in meno.
        if (rest.Length < 2) rest = [];
        bool open = _folds.GetValueOrDefault(key);
        foreach (var p in shown) if (!rest.Contains(p) || !open && (Own(p.Id, level) || Keyed(p, level))) Edit(p, level);
        if (rest.Length == 0 || !open && rest.All(p => Own(p.Id, level) || Keyed(p, level))) return;
        var row = Row(28, 8);
        int id = Ui.Id("altre", group);
        string text = open ? "Meno regolazioni" : $"Altre regolazioni ({rest.Count(p => !Own(p.Id, level) && !Keyed(p, level))})";
        _ui.Say("Altre regolazioni: " + group, open ? "aperto" : "chiuso");
        _ui.Tell(id, Role.Button, "", row, open);
        if (_ui.Click(id, row)) _ui.Do(() => _folds[key] = !open);
        _painter.Fill(row, _ui.Surface(id, row, Ink.Panel), 5 * S);
        _ui.Glyph(new(row.X, row.Y, 12 * S, row.H), open ? Icon.Up : Icon.Down, Ink.Dim, 9);
        _ui.Letter(row with { X = row.X + 20 * S, W = row.W - 20 * S }, text, _ui.Over(row) ? Ink.Text : Ink.Dim, Ui.Note);
        if (open) foreach (var p in rest) Edit(p, level);
    }

    /// <summary>Un gruppo che si apre e si chiude, con il modo di riportarlo com'era se qualcosa lì dentro è stato cambiato.</summary>
    /// <param name="names">Le voci con un nome (i font) che ne fanno parte.</param>
    bool Part_(string title, bool start, EditLevel level, P[] ids, string? tools = null, string[]? names = null)
    {
        bool touched = !Detailed && Peek(level) is { } patch && (Array.Exists(ids, patch.Has) || names != null && Array.Exists(names, patch.Names.ContainsKey));
        float spare = (tools != null ? 68 : 0) + (touched ? 34 : 0);
        bool open = Fold(title, start, out var head, spare * S);
        if (tools != null) GroupTools(tools, head);
        if (touched && _ui.IconButton(new(head.Right - spare * S + 2 * S, head.Y + 2 * S, 30 * S, 30 * S), Icon.Undo, $"Ripristina: {title}. Toglie le tue scelte da questo gruppo", ink: Ink.Accent))
            _ui.Do(() => { Song.Change(() => { var own = Peek(level)!; foreach (var id in ids) own.Clear(id); foreach (var name in names ?? []) own.Names.Remove(name); }, true); Changed(); });
        return open;
    }

    /// <summary>Una riga che porta dove si regola il resto: ogni comando sta in un posto solo.</summary>
    void Link(string text, Action go)
    {
        var row = Row(32, 6);
        int id = Ui.Id("vai", text);
        _ui.Tell(id, Role.Button, text, row);
        _ui.See(text, row);
        if (_ui.Click(id, row)) _ui.Do(go);
        _painter.Fill(row, _ui.Surface(id, row, Ink.Panel), 6 * S);
        _ui.Outline(row, 6);
        _ui.Letter(row with { X = row.X + 10 * S, W = row.W - 36 * S }, text, _ui.Over(row) ? Ink.Text : Ink.Dim, Ui.Note);
        _ui.Glyph(new(row.Right - 24 * S, row.Y, 14 * S, row.H), Icon.Right, Ink.Dim, 9);
    }
    void Show_(Part part) { (_part, _seeking) = (part, false); _ui.ClosePopup(); _app.Refresh(); }

    /// <summary>Un gruppo di parametri richiudibile. In Personalizza quelli di dettaglio stanno dietro «Altre regolazioni».</summary>
    void Group(string group, EditLevel level, Func<Param, bool>? only = null, bool tools = false, bool start = true, P[]? more = null)
    {
        var all = Params.In(group).Concat((more ?? []).Select(Params.Of)).Where(p => (only == null || only(p)) && (_search.Length == 0 || p.Label.Contains(_search, StringComparison.OrdinalIgnoreCase) || Params.Title(group).Contains(_search, StringComparison.OrdinalIgnoreCase))).ToArray();
        bool fonts = group == Params.Type && level <= EditLevel.Line && _search.Length == 0;
        if (all.Length == 0 && !fonts) return;
        tools &= Params.Generated.Contains(group);
        if (!Part_(Params.Title(group), start || _search.Length > 0, level, [.. all.Select(p => p.Id)], tools ? group : null, fonts ? [.. FontRoles.Select(r => r.Key)] : null)) return;
        _told = null;
        if (group == Params.Colors) GradientBar(level);
        if (fonts) { foreach (var (key, label) in FontRoles) FontRow(key, label, level); ImportRow(); }
        if (group == Params.Colors && level <= EditLevel.Song && _search.Length == 0) ColorSource(level == EditLevel.Global);
        Lines(Params.Title(group), level, group == Params.Waves ? all.OrderBy(p => Array.IndexOf(WaveOrder, p.Id)) : all.AsEnumerable());
        if (group == Params.Colors && level != EditLevel.Word) Contrast(level);
        Space(6);
    }

    void GroupTools(string group, Box head)
    {
        bool locked = Song.Active.Locked.Contains(group);
        if (_ui.IconButton(new(head.Right - 32 * S, head.Y + 2 * S, 30 * S, 30 * S), Icon.Refresh, $"Rigenera solo: {Params.Title(group)}")) _ui.Do(() => { Song.Regenerate(group); _app.Refresh(); });
        if (_ui.IconButton(new(head.Right - 64 * S, head.Y + 2 * S, 30 * S, 30 * S), locked ? Icon.Lock : Icon.Unlock, $"{(locked ? "Sblocca" : "Blocca")}: {Params.Title(group)}. Ciò che è bloccato non cambia quando si rigenera", locked, toggles: true)) _ui.Do(() => { Song.ToggleLock(group); _app.Refresh(); });
    }

    /// <summary>Sfumatura del fondo: i due estremi sono le luci, il cursore ne sposta l'equilibrio.</summary>
    void GradientBar(EditLevel level)
    {
        if (level > EditLevel.Scene || _search.Length > 0) return;
        var row = Row(30, 8).Inset(7 * S, 4 * S);
        var (a, b, mix) = (Params.Of(P.LightA), Params.Of(P.LightB), Params.Of(P.BackMix));
        float balance = Resolved(mix, level);
        _painter.Gradient(row, false, 0xFF000000 | (uint)Resolved(a, level), 0xFF000000 | (uint)Resolved(b, level));
        _painter.Stroke(row, Ink.Edge);
        float x = row.X + (.5f - balance * .5f) * row.W;
        _painter.Fill(new(x - 3 * S, row.Y - 3 * S, 6 * S, row.H + 6 * S), 0xFFFFFFFF, 3 * S);
        int id = Ui.Id("sfumatura", level);
        _ui.Say("Equilibrio tra le due luci", $"{(balance + 1) * 50:0}%");
        _ui.Tell(id, Role.Slider, "", row);
        if (_ui.Arrows(id, row) is var (dx, dy) && dx + dy != 0) { Set(mix, Math.Clamp(balance - (dx - dy) * .05f, -1, 1), level, true); return; }
        if (!_ui.Drag(id, row.Inset(-4 * S), out bool started, 32644)) return;
        float next = 1 - 2 * Math.Clamp((_ui.Mouse.X - row.X) / row.W, 0, 1);
        if (Math.Abs(next) < .05f) next = 0;
        if (next != balance || started) Set(mix, next, level, started);
    }

    /// <summary>Dice se i colori seguono la copertina. Se a impedirlo sono colori fissati a mano, li nomina e offre di toglierli.</summary>
    /// <param name="all">Per tutti i brani: conta solo ciò che è fissato lì.</param>
    void ColorSource(bool all)
    {
        if (!all) Swatches();
        var (general, own) = (Song.Fixed(true), all ? [] : Song.Fixed(false));
        if (all && general.Length == 0) general = [.. Params.Tones.Where(_app.Settings.Global.Has)];
        if (general.Length > 0)
        {
            Note($"Fissati a mano per tutti i brani: {Names(general)}. Coprono i colori della copertina.", Ink.Warn);
            if (_ui.Button(Row(32), "Segui la copertina in tutti i brani", tip: "Toglie i colori fissati per tutti i brani. Si può annullare")) _ui.Do(() => _app.FollowCover(true));
        }
        if (own.Length > 0)
        {
            Note($"Fissati a mano in questo brano: {Names(own)}.");
            if (_ui.Button(Row(32), "Segui la copertina in questo brano", tip: "Toglie i colori fissati per questo brano. Si può annullare")) _ui.Do(() => _app.FollowCover(false));
        }
        if (all || general.Length + own.Length > 0) return;
        if (Song.Show.Base.Pick(P.Palette) != 1) return;
        if (Song.Active is { Kept: not null, KeptColors: not null, KeptFollows: false } or { Kept: not null, KeptFixed: not null })
        {
            Note(Song.Active.KeptFollows ? "Alcuni colori erano fissati per tutti i brani quando hai salvato, e restano. Gli altri seguono la copertina." : "Colori salvati con il brano in una versione precedente: se la copertina cambia, restano questi.");
            if (_ui.Button(Row(32), "Segui la copertina in questo brano", tip: "Prende i colori della copertina di adesso. Si può annullare")) _ui.Do(() => _app.FollowCover(false));
        }
        else if (Song.Active.Locked.Contains(Params.Colors)) Note("Colori bloccati: se la copertina cambia, restano questi.");
        else Note(Song.Features.Cover != null ? "I colori seguono la copertina." : "Seguiranno la copertina quando arriva; per ora sono quelli dello stile.");

        static string Names(P[] ids) => string.Join(", ", ids.Select(id => Params.Of(id).Label.ToLowerInvariant()));
    }

    /// <summary>Le tinte trovate nella copertina, com'erano nell'immagine: da qui vengono tutti i colori del brano.</summary>
    void Swatches()
    {
        if (Song.Features.Cover is not { } cover) return;
        var (main, second, third, pale, deep) = cover.Swatches;
        var row = Row(30, 4);
        var cells = Split(row, 5);
        foreach (var (cell, color, name) in new[] { (cells[0], main, "Dominante"), (cells[1], second, "Secondario"), (cells[2], third, "Terzo"), (cells[3], pale, "Tono chiaro"), (cells[4], deep, "Tono scuro") })
        {
            _painter.Fill(cell, 0xFF000000 | (uint)color, 5 * S);
            _painter.Stroke(cell, Ink.Edge, 5 * S);
            _ui.See("tinta " + name, cell);
        }
        Note(cover.Count switch { 0 => "Copertina in bianco e nero: il brano resta senza tinte.", 1 => "Copertina di una tinta sola", 2 => "Copertina con due tinte", _ => "Copertina con tre tinte" }
            + (cover.Count == 0 ? "" : (cover.Presence < .45f ? ", tenue" : cover.Presence > .95f ? ", vivace" : "") + (cover.Level < .35f ? " e scura." : cover.Level > .7f ? " e chiara." : ".")));
    }

    /// <summary>Avviso di leggibilità, con la stessa formula usata nelle prove.</summary>
    void Contrast(EditLevel level)
    {
        var look = level switch { EditLevel.Scene => Song.Show.SceneLook(SceneIndex), EditLevel.Line => Song.Show.LineLook(_line), _ => Song.Show.Base };
        bool light = Look.Luma(look.Color(P.Base)) > .5f;
        // Il motore non lascia mai il fondo più chiaro (o, sui fondi chiari, più scuro) di questi limiti.
        float ground = light ? .46f : .052f * Math.Max(1, look[P.BackLight]);
        float text = Ratio(look.Color(P.Text), ground), accent = Ratio(look.Color(P.Accent), ground);
        bool good = text >= 4.5f && accent >= 3;
        _ui.Label(Row(20, 4), good ? $"Leggibilità buona: testo {Decimal(text, "0.0")}, accento {Decimal(accent, "0.0")}" : $"Poco leggibile: testo {Decimal(text, "0.0")} (serve 4,5), accento {Decimal(accent, "0.0")} (serve 3)", good ? Ink.Good : Ink.Warn, Ui.Note);

        static float Ratio(Vector3 c, float ground) { float own = .2126f * Linear(c.X) + .7152f * Linear(c.Y) + .0722f * Linear(c.Z); return (Math.Max(own, ground) + .05f) / (Math.Min(own, ground) + .05f); }
        static float Linear(float v) => v <= .04045f ? v / 12.92f : MathF.Pow((v + .055f) / 1.055f, 2.4f);
    }

    // ------------------------------------------------------------ editor

    /// <summary>In cima a Personalizza: a che cosa si applicano le scelte, e che cosa si sta scegliendo.</summary>
    float LookHead(Box b)
    {
        float x = b.X + Pad * S, w = b.W - 2 * Pad * S, y = b.Y + Gap * S;
        Scope(new(x, y, w - 40 * S, 32 * S));
        if (_ui.IconButton(new(x + w - 32 * S, y, 32 * S, 32 * S), _seeking ? Icon.Close : Icon.Search, _seeking ? "Chiudi la ricerca" : "Cerca una regolazione", _seeking, toggles: true)) _ui.Do(() => Seek(!_seeking));
        y += 40 * S;
        var row = new Box(x, y, w, 48 * S);
        if (_seeking) { _ui.Input(SeekBox, row with { Y = row.Y + 6 * S, H = 36 * S }, ref _sought, "Che cosa vuoi cambiare? Es. font, ombra, barra"); if (!_ui.PopupOpen && _ui.Take(Keys.Esc)) _ui.Do(() => Seek(false)); }
        else if (_ui.Tabs("personalizza", row, Parts, (int)_part) is >= 0 and var part) _ui.Do(() => { (_part, _layer) = ((Part)part, -1); _ui.ClosePopup(); });
        y += 48 * S + Near * S;
        _painter.Fill(new(b.X, y, b.W, 1), Ink.Line);
        return y + 1;
    }
    static readonly (string Icon, string Name, string Tip)[] Parts =
    [
        (Icon.Style, "Stile", "L'aspetto nel suo insieme: disposizione, stile, che cosa si vede, versioni"), (Icon.Type, "Testo", "Font, dimensione, posizione, movimento e luce delle parole"),
        (Icon.Color, "Colori", "Tutti i colori: dalla copertina, delle scritte, della scena"), (Icon.Album, "Copertina", "La copertina del brano: formato, posto, luce, titolo e avanzamento"),
        (Icon.Photo, "Sfondo", "Che cosa sta dietro al testo: scena, foto o video"), (Icon.Effects, "Effetti", "Pioggia, neve e altre atmosfere, barra audio, effetti sull'immagine"),
    ];
    static readonly int SeekBox = Ui.Id("cerca in personalizza");
    void Seek(bool on) { (_seeking, _sought) = (on, ""); _ui.ClosePopup(); _ui.Focus = on ? SeekBox : 0; }

    /// <summary>A che cosa si applicano le scelte. È una sola per tutto il pannello: passando dal brano all'overlay non cambia di nascosto.</summary>
    void Scope(Box b)
    {
        int scope = _ui.Segments(b, ["Questo brano", "Tutti i brani"], _forAll ? 1 : 0, "A che cosa si applicano le scelte qui sotto");
        if (scope >= 0) _ui.Do(() => { (_forAll, _layer) = (scope == 1, -1); _ui.ClosePopup(); });
    }
    bool _forAll;                                         // le scelte valgono per tutti i brani
    EditLevel Chosen => _forAll ? EditLevel.Global : EditLevel.Song;

    float EditorHead(Box b)
    {
        float x = b.X + Pad * S, w = b.W - 2 * Pad * S, y = b.Y + Gap * S;
        int tab = _ui.Segments(new(x, y, w, 34 * S), ["Aspetto", "Testo e tempi"], _tab);
        if (tab >= 0) _ui.Do(() => { _tab = tab; _ui.ClosePopup(); });
        y += 42 * S;
        if (_tab == 0)
        {
            int level = _ui.Segments(new(x, y, w, 34 * S), ["Tutti", "Brano", "Scena", "Frase", "Parola"], (int)_level, "Che cosa si modifica. Ogni livello vince su quelli alla sua sinistra, senza cancellarli");
            if (level >= 0) _ui.Do(() => { _level = (EditLevel)level; if (_level >= EditLevel.Scene) Focus_(_line); });
            y += 42 * S;
        }
        y += Tight * S;
        _painter.Fill(new(b.X, y, b.W, 1), Ink.Line);
        return y + 1;
    }

    /// <summary>Mostra una frase in ripetizione, così si vede l'effetto di ogni modifica anche a musica ferma.</summary>
    void Focus_(int line)
    {
        if (Song.Lyrics.Lines.Length == 0) return;
        _line = Math.Clamp(line, 0, Song.Lyrics.Lines.Length - 1);
        _word = Math.Min(_word, Words().Length - 1);
        (_view, _loopSince) = (View.Loop, Qpc.Now);
    }

    void EditorSection()
    {
        var song = Song;
        var lines = song.Lyrics.Lines;
        if (_level >= EditLevel.Scene && lines.Length == 0) { Note("Questo brano non ha ancora un testo con i tempi: si possono modificare solo i livelli Tutti e Brano."); return; }
        if (_level >= EditLevel.Scene)
        {
            _line = Math.Clamp(_line, 0, lines.Length - 1);
            int scene = SceneIndex;
            string name = _level == EditLevel.Scene ? $"Scena {scene + 1} di {song.Show.SceneStart.Length}{(song.Show.Repeated[scene] ? ", ritornello" : "")}" : $"Frase {_line + 1} di {lines.Length}";
            var row = Row(32, 4);
            _ui.Label(row with { W = row.W - 72 * S }, name, Ink.Text, Ui.Body, 0, true);
            if (_ui.IconButton(new(row.Right - 66 * S, row.Y, 32 * S, 32 * S), Icon.Back, "Precedente", enabled: _line > 0)) _ui.Do(() => Step(-1));
            if (_ui.IconButton(new(row.Right - 32 * S, row.Y, 32 * S, 32 * S), Icon.Forward, "Successiva", enabled: _line < lines.Length - 1)) _ui.Do(() => Step(1));
            if (_level == EditLevel.Word) WordPicker();
            else if (_level == EditLevel.Line) Note(lines[_line].Text);
            bool any = Peek(_level) is { Empty: false };
            if (_ui.Button(Row(32), any ? "Togli tutte le modifiche di questo livello" : "Nessuna modifica a questo livello", enabled: any)) _ui.Do(() => { song.Change(() => { var patch = Peek(_level)!; patch.Values.Clear(); patch.Names.Clear(); patch.Effects = null; }, true); _app.Refresh(); });
        }
        else if (_level == EditLevel.Global) ForAll();
        if (song.Show.Lists && _level >= EditLevel.Scene) Note("In un elenco le frasi stanno insieme: carattere, dimensione e composizione valgono per tutto il brano.");
        if (_level <= EditLevel.Song) _ui.Input(Ui.Id("cerca"), Row(34), ref _search, "Cerca una regolazione"); else _search = "";

        if (_level == EditLevel.Word)
        {
            foreach (var id in new[] { P.Text, P.Entrance, P.Glow }) Edit(Params.Of(id), _level);
            Group(Params.Element, _level);
            Note("Trascina la parola nell'anteprima per spostarla; l'angolo la ingrandisce, il cerchio la ruota.");
            return;
        }
        if (_level >= EditLevel.Line) Group(Params.Element, _level);
        bool line = _level == EditLevel.Line;
        Group(Params.Colors, _level, line ? p => p.Id is P.Text or P.Accent or P.Gradient or P.Fade : _level == EditLevel.Scene ? p => p.Id != P.Palette : null, _level == EditLevel.Song);
        Group(Params.Type, _level, null, _level == EditLevel.Song);
        Group(Params.Layout, _level, null, _level == EditLevel.Song);
        Group(Params.Motion, _level, line ? p => p.Id is not (P.Camera or P.Beat or P.Arc) : null, _level == EditLevel.Song);
        Group(Params.Light, _level, line ? p => p.Id is P.Glow or P.Depth or P.Reflection : null, _level == EditLevel.Song);
        if (!line)
        {
            foreach (var group in new[] { Params.Backdrop, Params.Motes, Params.Waves, Params.Prop, Params.Effects }) Group(group, _level, null, _level == EditLevel.Song);
            if (_search.Length == 0 && Fold(Params.Atmosphere, true, out _)) Layers(_level);
            if (_level != EditLevel.Scene) Group(Params.Element, _level);
        }
        if (line) Note("Trascina la frase nell'anteprima per spostarla.");
        else if (_level == EditLevel.Song) Note("Il rombo accanto a un valore crea un punto chiave nell'istante mostrato: il valore si anima da un punto al successivo.");
    }

    void Step(int by)
    {
        if (_level == EditLevel.Scene) { int scene = Math.Clamp(SceneIndex + by, 0, Song.Show.SceneStart.Length - 1); Focus_(Song.Show.SceneStart[scene]); }
        else { _word = 0; Focus_(_line + by); }
    }

    void WordPicker()
    {
        var words = Words();
        float x = _column.X, y = _column.Y, h = 30 * S;
        for (int i = 0; i < words.Length; i++)
        {
            int index = i;
            float w = Math.Min(_column.W, _ui.Wide(words[i].Text) + 18 * S);
            if (x + w > _column.Right) { x = _column.X; y += h + 5 * S; }
            var chip = new Box(x, y, w, h);
            if (_ui.Click(Ui.Id("parola", i), chip)) _ui.Do(() => { _word = index; _app.Refresh(); });
            bool edited = Song.Active.Words.TryGetValue($"{_line}:{i}", out var patch) && !patch.Empty;
            _ui.Tell(Ui.Id("parola", i), Role.Radio, words[i].Text + (edited ? ", modificata" : ""), chip, i == _word);
            _painter.Fill(chip, i == _word ? Ink.Selected : _ui.Surface(Ui.Id("parola", i), chip), 6 * S);
            if (i == _word) _painter.Stroke(chip, Ink.Accent, 6 * S);
            _ui.Letter(chip, words[i].Text, edited ? Ink.Accent : i == _word ? Ink.OnSelected : Ink.Text, Ui.Body, .5f);
            x += w + 5 * S;
        }
        _column = _column with { Y = y + h + 12 * S };
    }
}
