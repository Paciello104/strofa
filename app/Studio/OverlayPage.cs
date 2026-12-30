using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Studio;

/// <summary>La sezione dell'overlay: in alto se c'è e a che cosa si applicano le scelte, poi una scheda per ogni cosa che si può cambiare. Accanto, l'overlay com'è adesso.</summary>
sealed unsafe partial class StudioWindow
{
    static readonly (string Icon, string Name, string Tip)[] OverParts =
    [
        (Icon.Style, "Stile", "Otto aspetti già pronti, da ritoccare"), (Icon.Layout, "Contenuto", "Che cosa si vede, quanto è grande e dove sta"), (Icon.Type, "Testo", "Font, spessore, opacità e colori delle scritte"),
        (Icon.Plate, "Fondo", "Che cosa sta dietro alle parole"), (Icon.Effects, "Effetti", "Luce, ombra, contorno e movimento"), (Icon.Settings, "Altro", "Quanto lavora, e se compare nelle registrazioni"),
    ];
    /// <summary>In quale scheda sta una regolazione dell'overlay.</summary>
    static OverPart HomeOver(P id) => id switch
    {
        P.OverLayout or P.OverProp or P.OverWave or P.OverSize or P.OverAlign or P.OverX or P.OverY => OverPart.Content, P.OverWeight or P.OverOpacity or P.OverColor or P.OverText or P.OverAccent => OverPart.Type,
        P.OverPlate or P.OverPlateTint or P.OverPlateColor or P.OverPlateAlpha or P.OverPlateAir or P.OverPlateRound or P.OverPlateLine => OverPart.Plate, _ => OverPart.Light,
    };

    void OverlaySection(Box body)
    {
        bool song = Current != null;
        var panel = body with { W = Math.Clamp(body.W * .46f, 346 * S, 440 * S) };
        _painter.Fill(panel, Ink.Panel);
        _limits = panel.Inset(Near * S);
        _column = new(panel.X + Pad * S, panel.Y + Gap * S, panel.W - (2 * Pad + Tight) * S, panel.H);
        var overlay = _app.Find(OutputKind.Overlay);
        if (_ui.Toggle(Row(32, 6), "Mostra l'overlay", overlay != null, "Il solo testo, trasparente, sopra le altre finestre. Anche con Ctrl+Alt+O")) _ui.Do(() => _app.SetVisible(OutputKind.Overlay, overlay == null));
        if (_ui.Button(Row(34, 10), overlay?.Unlocked == true ? "Blocca dove si trova" : "Sposta e ridimensiona", icon: Icon.Move, on: overlay?.Unlocked == true, tip: "Sullo schermo, con il mouse. Anche con Ctrl+Alt+L")) _ui.Do(_app.ToggleLock);
        var scope = Row(32, 8);
        if (_over == OverPart.More) _ui.Label(scope, "Vale sempre, con qualsiasi brano", Ink.Dim, Ui.Note); else Scope(scope);
        if (_ui.Tabs("overlay", Row(48), OverParts, (int)_over) is >= 0 and var part) _ui.Do(() => { _over = (OverPart)part; _ui.ClosePopup(); });
        _painter.Fill(new(panel.X, _column.Y, panel.W, 1), Ink.Line);
        float top = _column.Y + 1;
        Column(Ui.Id("overlay", _over, _forAll), new(panel.X, top, panel.W, panel.Bottom - top), () =>
        {
            if (_over == OverPart.More) { OverMore(); return; }
            if (!song)
            {
                Note("Serve un brano su cui vedere l'effetto: quello in ascolto, uno della libreria o l'esempio.");
                if (_ui.Button(Row(36), "Usa un esempio", tip: "Un brano inventato, solo per vedere l'effetto delle regolazioni")) _ui.Do(UseSample);
                if (_ui.Button(Row(36), "Scegli dalla libreria", icon: Icon.Library)) _ui.Do(() => Go(Section.Library));
                return;
            }
            if (_forAll) ForAll();
            OverLook(Chosen);
        });

        // Accanto si vede l'overlay com'è adesso, con gli stessi comandi che accompagnano ogni anteprima.
        var side = new Box(panel.Right, body.Y, body.Right - panel.Right, body.H);
        _painter.Fill(new(side.X, side.Y, 1, side.H), Ink.Line);
        side = new(side.X + 1, side.Y, side.W - 1, side.H);
        if (!song) { Stage(side); return; }
        float head = 60 * S, bar = 48 * S;
        SongBar(side with { H = head });
        Stage(new(side.X, side.Y + head, side.W, side.H - head - bar));
        PreviewBar(new(side.X, side.Bottom - bar, side.W, bar), false);
    }

    /// <summary>Com'è fatto l'overlay. Ciò che dipende da una scelta spenta non si mostra: ogni scheda resta corta finché non serve altro.</summary>
    void OverLook(EditLevel level)
    {
        var look = LookOf(level);
        switch (_over)
        {
            case OverPart.Style:
                StyleTiles(level);
                bool touched = Peek(level) is { } own && (Params.In(Params.Overlay).Any(p => own.Has(p.Id)) || own.Names.ContainsKey(OverFont.Key));
                if (_ui.Button(Row(32), "Torna all'overlay di partenza", enabled: touched, icon: Icon.Undo, tip: "Toglie ogni scelta sull'overlay fatta " + (level == EditLevel.Global ? "per tutti i brani" : "per questo brano") + ". Il resto non cambia. Si può annullare"))
                    _ui.Do(() => { Song.Change(() => { var patch = Peek(level)!; foreach (var p in Params.In(Params.Overlay)) patch.Clear(p.Id); patch.Names.Remove(OverFont.Key); }, true); Changed(); });
                break;
            case OverPart.Content:
                if (Part_("Che cosa si vede", true, level, [P.OverLayout, P.OverProp, P.OverWave]))
                {
                    Edits(level, P.OverLayout, P.OverProp, P.OverWave);
                    if (look.Pick(P.OverWave) == 1 && !Waves.In(look, true, Song.Lyrics.Lines.Length > 0)) Note("Con «Come il brano» qui non si vede: in questo brano la barra è spenta, o sta nello sfondo. «Sempre accesa» la mostra solo nell'overlay.");
                }
                if (Part_("Dimensione e posizione", true, level, [P.OverSize, P.OverAlign, P.OverX, P.OverY])) { Edits(level, P.OverSize, P.OverAlign, P.OverX, P.OverY); Note("Spostano il testo dentro il riquadro. Il riquadro si sposta con «Sposta e ridimensiona»."); }
                if (Fold("Riquadro sullo schermo", true, out _)) OverPlace();
                break;
            case OverPart.Type:
                if (Part_("Carattere", true, level, [P.OverWeight, P.OverOpacity], null, [OverFont.Key])) { FontRow(OverFont.Key, OverFont.Label, level); Edits(level, P.OverWeight, P.OverOpacity); }
                Block("Colori delle scritte", true, level, P.OverColor, P.OverText, P.OverAccent);
                break;
            case OverPart.Plate:
                Block("Dietro alle parole", true, level, P.OverPlate, P.OverPlateTint, P.OverPlateColor, P.OverPlateAlpha, P.OverPlateRound, P.OverPlateAir, P.OverPlateLine);
                if (look.Pick(P.OverPlate) == 0) Note("Adesso non c'è niente. Un velo o un pannello aiutano a leggere sopra immagini chiare o piene di dettagli.");
                break;
            default:
                Block("Luce, ombra e contorno", true, level, P.OverGlow, P.OverEdge, P.OverShadow, P.OverShadowFar, P.OverShadowHard);
                Block("Movimento", true, level, P.OverEnter, P.OverMove, P.OverRest);
                break;
        }
    }

    /// <summary>Dove sta la finestra dell'overlay: è un posto sullo schermo, non fa parte dell'aspetto.</summary>
    void OverPlace()
    {
        var displays = Displays.All;
        if (displays.Count > 1)
        {
            string now = _app.OverlayScreen.Name;
            var row = Row(32);
            _ui.Letter(row with { W = row.W * .46f }, "Schermo", Ink.Dim);
            var names = displays.Select(d => d.Name).ToArray();
            _ui.Say("Schermo dell'overlay", now);
            _ui.Dropdown(Ui.Id("schermo dell'overlay"), new(row.X + row.W * .47f, row.Y, row.W * .53f, row.H), now, () => names, i => _app.MoveOverlay(displays[i]), _limits);
        }
        if (_app.Song is not { } heard) { Note("Quando suona un brano, qui gli si può riservare un posto suo."); return; }
        bool shown = _app.Find(OutputKind.Overlay) != null, kept = heard.Profile.Overlay != null;
        if (_ui.Toggle(Row(34, 2), "Posto riservato al brano in ascolto", kept, "L'overlay torna qui ogni volta che questo brano suona", enabled: shown || kept)) _ui.Do(() => _app.SetOwnPlace(!kept));
        if (!shown && !kept) Note("Mostra l'overlay per riservargli un posto.");
    }

    void OverMore()
    {
        var settings = _app.Settings;
        Head("Quanto lavora");
        int pace = _ui.Segments(Row(34), ["Automatico", "Leggero", "Fluido"], (int)settings.OverlayPace, "Quante volte al secondo può ridisegnarsi. Quando non cambia nulla non si ridisegna mai");
        if (pace >= 0) _ui.Do(() => { settings.OverlayPace = (OverlayPace)pace; _app.SaveSettings(); });
        Note(settings.OverlayPace switch
        {
            OverlayPace.Light => "Al massimo 30 volte al secondo: il consumo più basso, per i giochi più pesanti.",
            OverlayPace.Full => "Segue la frequenza dello schermo, fin dove lo permette la qualità generale di Strofa.",
            _ => "Al massimo circa 60 volte al secondo, di più solo mentre le parole corrono.",
        } + " Quando nulla si muove, non si ridisegna.");

        Head("Nelle registrazioni dello schermo");
        int mode = _ui.Segments(Row(34), ["Ovunque", "Solo a schermo", "Solo in OBS"], (int)settings.OverlayCapture);
        if (mode >= 0) _ui.Do(() => _app.SetOverlayCapture((OverlayCapture)mode));
        Note(settings.OverlayCapture switch
        {
            OverlayCapture.DesktopOnly => "Lo vedi tu, ma Windows lo esclude da registrazioni e condivisioni dello schermo.",
            OverlayCapture.RecordingOnly => "L'overlay sullo schermo è spento; il testo arriva solo alla finestra per OBS.",
            _ => "L'overlay compare anche quando si registra lo schermo intero.",
        });

        Head("Dove funziona");
        Note("Il mouse ci passa attraverso. Compare sui giochi in finestra o a schermo intero senza bordi; a schermo intero esclusivo Windows non mostra nessuna finestra sovrapposta.");
    }

    /// <summary>Gli stili pronti: ognuno si vede com'è, in piccolo.</summary>
    void StyleTiles(EditLevel level)
    {
        const int Across = 4;
        var look = LookOf(level);
        int now = OverlayStyles.Match(look);
        for (int first = 0; first < OverlayStyles.All.Length; first += Across)
        {
            var cells = Split(Row(62, 6), Across);
            for (int k = 0; k < Across && first + k < OverlayStyles.All.Length; k++)
            {
                int style = first + k, id = Ui.Id("stile dell'overlay", style);
                var (name, tip, _) = OverlayStyles.All[style];
                var cell = cells[k];
                bool on = style == now;
                _ui.Tell(id, Role.Radio, name, cell, on);
                bool click = _ui.Click(id, cell, tip);
                Miniature(cell with { H = 40 * S }, style, look);
                _painter.Stroke(cell with { H = 40 * S }, on ? Ink.Accent : _ui.Over(cell) ? Ink.Grip : Ink.Edge, 6 * S, on ? 1.6f : 1);
                _ui.Letter(new(cell.X, cell.Y + 42 * S, cell.W, 18 * S), name, on ? Ink.Text : Ink.Dim, Ui.Small, .5f, on);
                if (click) _ui.Do(() => { var under = Bare(level == EditLevel.Global); Song.Change(() => OverlayStyles.Put(Song.PatchOf(level, _line, _word), style, under)); Changed(); });
            }
        }
        Note("Cambiano come si vede, mai che cosa si vede e dove sta.");
    }

    /// <summary>Uno stile in un francobollo: il fondo, il contorno e il colore che avrebbe con questo brano.</summary>
    void Miniature(Box box, int style, Look look)
    {
        float At(P id) => OverlayStyles.Of(style, id);
        var made = look.With(Sample(style)).Over();
        var (ink, accent, _) = made.Ink(true);
        void Letters(Box at, uint color, bool strong) => _painter.Text("Aa", at, color, strong ? Painter.Strong : Painter.Regular, 17 * S, .5f);
        static uint Of(System.Numerics.Vector3 color, float alpha) => (uint)(Math.Clamp(alpha, 0, 1) * 255) << 24 | (uint)Look.ToHex(color);
        // Dietro, qualcosa di chiaro e di scuro insieme: è lì che uno stile mostra se si legge.
        _painter.Fill(box, 0xFF3B4252, 6 * S);
        _painter.Fill(new(box.X + box.W * .5f, box.Y, box.W * .5f, box.H), 0xFF8E9AAF, 6 * S);
        var plate = new Box(box.X + box.W * .5f - 21 * S, box.Y + 7 * S, 42 * S, box.H - 14 * S);
        int kind = (int)At(P.OverPlate);
        if (kind == 1) for (int i = 5; i >= 0; i--) _painter.Fill(plate.Inset((i - 3) * -1.5f * S), Of(made.Plate, At(P.OverPlateAlpha) * .24f), 10 * S);
        else if (kind > 0) { _painter.Fill(plate, Of(made.Plate, At(P.OverPlateAlpha)), At(P.OverPlateRound) * 12 * S); if (At(P.OverPlateLine) > 0) _painter.Stroke(plate, Of(accent, At(P.OverPlateLine) * 2), At(P.OverPlateRound) * 12 * S); }
        float opacity = At(P.OverOpacity), edge = At(P.OverEdge) * 2.4f * S, glow = At(P.OverGlow);
        uint dark = Of(default, .55f * At(P.OverShadow) * opacity);
        if (At(P.OverShadow) > 0) Letters(plate with { X = plate.X + S, Y = plate.Y + 1.5f * S }, dark, At(P.OverWeight) >= 0);
        if (glow > 1) for (int i = 0; i < 8; i++) Letters(plate with { X = plate.X + MathF.Cos(i * .785f) * 2 * S, Y = plate.Y + MathF.Sin(i * .785f) * 2 * S }, Of(accent, .16f), true);
        if (edge > S * .5f) for (int i = 0; i < 8; i++) Letters(plate with { X = plate.X + MathF.Cos(i * .785f) * edge, Y = plate.Y + MathF.Sin(i * .785f) * edge }, 0xFF000000, true);
        Letters(plate, Of(glow > 1 ? accent : ink, opacity), At(P.OverWeight) >= 0);
    }

    static Patch Sample(int style)
    {
        if (_samples[style] is { } ready) return ready;
        var patch = new Patch();
        foreach (var id in OverlayStyles.Touched) patch.Set(id, OverlayStyles.Of(style, id));
        return _samples[style] = patch;
    }
    static readonly Patch?[] _samples = new Patch?[OverlayStyles.All.Length];
}
