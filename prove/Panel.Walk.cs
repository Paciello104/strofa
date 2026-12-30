using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Studio;
using Strofa.Styles;
using System.Numerics;

namespace Strofa.Prove;

/// <summary>Una persona che usa Strofa per la prima volta: solo mouse e tastiera, una schermata a ogni passo.</summary>
sealed unsafe partial class Panel
{
    void Walk(string audio)
    {
        Fit(1259, 833); _photoSize = (1259, 833);
        if (_studio.Current == null) Shot("u00-avvio");
        // L'aspetto dell'inizio si confronta con quello di un ascolto successivo: deve nascere anche lui sapendo quanto è forte il brano. Il caso contrario è in Late.
        _app.OpenAudio(audio); Step(.05);
        for (int i = 0; i < 100 && _app.Song?.Features.Loudness == null; i++) { if (_app.Source?.Playing == true) _app.TogglePlay(); Step(.1); }
        Begin(audio);
        if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } art) { _app.SetCover(art); Step(1); }
        var song = _app.Song!;
        Section("Stile"); Shot("u01-inizio");
        var start = Values(); string style = song.Show.StyleName;

        // Un brano personalizzato per intero.
        bool All(string k) => k.StartsWith("Tutti i ") && k.EndsWith(" stili");
        Top(); for (int i = 0; i < 20 && !_studio.Ui.Seen!.Keys.Any(All); i++) Wheel(-2);
        Click(_studio.Ui.Seen!.Keys.FirstOrDefault(All) ?? "Tutti gli stili"); Look("stile Neon"); Pick("Neon", Role.Radio); Step(.3); Shot("u02-neon");
        Section("Testo"); Slide("Dimensione", .6f); Choose(P.Case, "Tutto maiuscolo"); Unfold("Luce"); Slide("Bagliore", .8f); Step(.2); Shot("u03-testo");
        Section("Colori");
        if (Control(Params.Of(P.Accent), EditLevel.Song) is { } swatch) { Press(new(swatch.X + 10, swatch.Y + 10)); Shot("u04-selettore"); Spell("FFC040"); Key(0x1B); }
        Shot("u05-colori");
        Section("Copertina"); if (Pick(P.Prop) == 0) Click("Mostra la copertina"); Choose(P.Prop, "Vinile"); Step(.2); Shot("u06-copertina");
        Section("Sfondo"); Choose(P.Backdrop, "Mare"); Step(.2); Shot("u07-sfondo");
        Section("Effetti"); Add("Atmosfera  ·  Pioggia"); Slide("Intensità", .7f); Choose(P.WaveWhen, "Accesa"); Step(.2); Shot("u08-effetti");
        _checks.That(song.Show.Base.Pick(P.Prop) == 2 && song.Show.Base.Pick(P.Backdrop) == 10 && Pick(P.Accent) == 0xFFC040 && song.Show.Base.Effects.Any(e => e.Kind == "rain"), "Otto modifiche in sei schede: ci sono tutte insieme");
        Same("Il brano personalizzato", new(true, false, true), 1920, 1080);

        // Cambia il brano mentre si trascina un cursore.
        Section("Testo");
        var mine = Values();
        Unfold("Movimento");
        if (Look("Velocità") != null && Control(Params.Of(P.Speed), EditLevel.Song) is { } bar)
        {
            var knob = Knob(bar);
            Send(0x200, knob); Send(0x201, knob); Send(0x200, knob + new Vector2(20, 0)); Step(.05);
            float left = song.Show.Base[P.Speed];
            _app.OpenAudio(Another(audio, "Arrivato nel mezzo")); Step(.8);
            Send(0x200, knob + new Vector2(80, 0)); Step(.05); Send(0x200, knob + new Vector2(-60, 0)); Step(.05); Send(0x202, knob); Step(.1);
            _checks.That(!_app.Song!.Active.Look.Values.Any() && _app.Song.Active.Look.Effects == null && !_app.Song.CanUndo, "Il brano cambia mentre si trascina un cursore: quello nuovo non riceve nulla");
            _checks.That(song.Show.Base[P.Speed] == left, "E quello di prima resta al valore che aveva");
            Shot("u09-altro-brano");
            _checks.That(_app.Notice?.Text.StartsWith("Ora suona «Arrivato nel mezzo»") == true, "Un avviso dice dove sono finite le modifiche, e offre di riprenderle");
            _app.OpenAudio(audio); Step(1); if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } back) { _app.SetCover(back); Step(1); }
            song = _app.Song!;
            _checks.That(_app.Notice == null, "Tornato quel brano, l'avviso sparisce");
            var again = Values(); again["speed"] = mine["speed"];
            var gone = mine.Where(v => again[v.Key] != v.Value && v.Key != "backLight" && !v.Key.StartsWith("motes") && !Scenario.Finish.Any(p => Params.Of(p).Key == v.Key)).Select(v => $"{v.Key} {v.Value} → {again[v.Key]}").ToArray();
            _checks.That(gone.Length == 0, "Tornando al primo brano c'è tutto" + (gone.Length > 0 ? ": " + string.Join(", ", gone.Take(12)) : ""));
        }

        // Le differenti modalità, avanti e indietro.
        var before = Held();
        Section("Overlay"); Pick("Stile", Role.Tab); Pick("Targa", Role.Radio); Step(.1); Shot("u10-overlay");
        Pick("Testo", Role.Tab); OpenFolds(); Slide("Spessore", .7f); Shot("u11-overlay-testo");
        _checks.That(Changed(before, Held()).All(k => k.StartsWith("brano.over")), "Personalizzando l'overlay cambiano solo voci dell'overlay");
        Same("L'overlay", new(false, true, true), (int)_studio.Hole.W, (int)_studio.Hole.H);
        var kept = Held();
        foreach (var place in new[] { "Wallpaper", "Visualizzatore", "Editor avanzato", "Brani", "Preset", "Copertina", "Overlay", "Stile" }) { Section(place); Step(.05); if (place is "Wallpaper" or "Visualizzatore" or "Editor avanzato" or "Brani" or "Preset") Shot("u12-" + place.ToLowerInvariant().Replace(' ', '-')); }
        _checks.That(Changed(kept, Held()).Length == 0, "Girando tra visualizzatore, wallpaper, editor, libreria e overlay non cambia nulla");

        // Da capo, e poi indietro.
        Section("Stile"); var full = Values(); Click("Torna all'aspetto di partenza"); Step(.3); Shot("u13-da-capo");
        var clean = Values();
        // Da un ascolto all'altro cambiano da sé particelle, luci del fondo e ultima mano: il resto dev'essere quello.
        var off = start.Where(v => clean[v.Key] != v.Value && !Shifts(v.Key, song.Roams(false))).Select(v => $"{v.Key} {v.Value} → {clean[v.Key]}").ToArray();
        _checks.That(off.Length == 0 && song.Show.StyleName == style && song.Active.Look.Values.Count == 0, $"«Torna all'aspetto di partenza» riporta lo stile dell'inizio, {style}, e toglie ogni scelta" + (off.Length > 0 ? ": " + string.Join(", ", off.Take(12)) : ""));
        Click("Annulla (Ctrl+Z)"); Step(.2);
        _checks.That(full.All(v => Values()[v.Key] == v.Value), "E con Annulla si riprende tutto");
        Click(StudioWindow.SaveText); Step(1.5);
        var last = Values();
        _keep = true; Dispose(); _keep = false;
        using var next = new Panel(_photos, _folder);
        next.Fit(1259, 833); next._photoSize = (1259, 833); next.Begin(audio);
        if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } same) { next._app.SetCover(same); next.Step(1); }
        next.Section("Stile"); next.Shot("u14-riaperto");
        var reopened = next.Values();
        var lost = last.Where(v => reopened[v.Key] != v.Value).Select(v => $"{v.Key} {v.Value} → {reopened[v.Key]}").ToArray();
        _checks.That(lost.Length == 0, "Chiuso e riaperto: lo stesso aspetto" + (lost.Length > 0 ? ": " + string.Join(", ", lost.Take(12)) : ""));
    }

    /// <summary>L'anteprima contro la finestra vera: stesso brano, stesso istante, disegnati con le opzioni di quella finestra e portati alla stessa misura.</summary>
    void Same(string what, RenderOptions options, int w, int h)
    {
        _studio.Dirty = true; var frame = _app.Frame(_studio.PreviewTime) with { Life = options.Compact ? 1 : _app.Life };
        using var real = new SceneRenderer(_app.Gpu, _app.Text);
        using var big = _app.Gpu.CreateTexture(w, h, Format.Bgra8);
        for (int i = 0; i < 3; i++) real.Render(frame, big.Target, w, h, options);
        var there = _app.Gpu.Read(big);
        Png.Write(Path.Combine(_photos, $"u-vero-{(options.Compact ? "overlay" : "visualizzatore")}.png"), there, w, h);
        var here = Now(out int cw, out _); var hole = _studio.Hole;
        double sum = 0; int count = 0, far = 0;
        for (int y = 4; y < hole.H - 4; y += options.Compact ? 1 : 3) for (int x = 4; x < hole.W - 4; x += options.Compact ? 1 : 3)
        {
            int px = (int)(x / hole.W * w), py = (int)(y / hole.H * h), a = ((int)(hole.Y + y) * cw + (int)(hole.X + x)) * 4, b = (py * w + px) * 4;
            // Nell'overlay l'anteprima ha un paesaggio dietro: si confronta dove la scritta è piena.
            if (options.Compact && there[b + 3] < 250) continue;
            int gap = 0; for (int c = 0; c < 3; c++) gap += Math.Abs(here[a + c] - there[b + c]);
            sum += gap / 3.0; count++; if (gap > 150) far++;
        }
        _checks.That(count > 200 && sum / count < 9 && far < count * .04, $"{what}: anteprima e finestra vera coincidono (differenza media {sum / Math.Max(1, count):0.0} su 255, lontani {far * 100.0 / Math.Max(1, count):0.0}% di {count} punti)");
    }
}
