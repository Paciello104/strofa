using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>
/// Ogni comando in vista deve fare qualcosa che si vede, oppure dire perché adesso non può: si muove nel pannello vero e si confronta l'anteprima in più istanti.
/// Poi: ciò che si sceglie resta dopo la chiusura, non passa a un altro brano e nell'overlay vero è come nell'anteprima.
/// </summary>
sealed unsafe partial class Panel
{
    /// <summary>L'anteprima in più istanti: parole che entrano, frase intera, cambio di frase, una parte senza voce.</summary>
    byte[][] Moments(double[] times)
    {
        var shots = new byte[times.Length][];
        for (int i = 0; i < times.Length; i++)
        {
            _app.Player.Seek(times[i]); _app.Tick();
            double now = Sync.Qpc.Now;
            _studio.Next(now, _app.TimeAt(now), false, true);
            _studio.Dirty = true;
            shots[i] = View();
        }
        return shots;
    }

    double[] Instants()
    {
        var song = _app.Song!; var line = song.Lyrics.Lines[2];
        double rest = song.Show.Silence(0) is { From: < double.MaxValue } gap ? gap.From + Math.Min(3, (gap.To - gap.From) / 2) : 0;
        return [line.Words[1].Start + .07, line.Words[1].Start + .25, line.End - .15, line.End + .12, song.Lyrics.Lines[4].Words[^1].Start + .1, rest, 1.2];
    }

    /// <param name="place">La vista in cui si è già.</param>
    void Acts(string place, EditLevel level)
    {
        OpenFolds();
        var times = Instants();
        var mute = new List<string>(); int seen = 0, told = 0;
        foreach (var p in Params.All)
        {
            Wheel(200);
            if (Control(p, level) is not { } box) continue;
            seen++;
            if (_studio.IdleAt(p, level) != null || p.Id == P.OverRest) { told++; continue; }     // quella della pausa si vede solo nell'overlay vero: prove/Light.cs
            // Il disturbo digitale scatta a tratti, a sorte: pochi istanti possono cadere tutti tra uno scatto e l'altro.
            var when = p.Id == P.Glitch ? [.. times, .. Enumerable.Range(0, 40).Select(i => times[0] + i / 9.0)] : times;
            var start = Held(); var before = Moments(when);
            float value = _studio.Resolved(p, level);
            int most = 0; string tried = "";
            // Un elenco si prova voce per voce, finché una cambia l'immagine: due voci vicine possono somigliarsi.
            for (int turn = 0; turn < 3 && most < 40; turn++)
            {
                if (Control(p, level) is not { } now) { tried += " sparito"; break; }
                switch (p.Kind)
                {
                    case ParamKind.Slider: float at = (value - p.Min) / (p.Max - p.Min), to = turn == 0 ? at > .5f ? .1f : .9f : turn == 1 ? at > .5f ? .95f : .05f : .5f; Drag(Knob(now), new(now.X + now.W * to, now.Y + now.H / 2)); break;
                    case ParamKind.Choice:
                        int count = (int)p.Max - (int)p.Min + 1, next = (int)p.Min + ((int)value - (int)p.Min + 1 + turn) % count;
                        if (next == (int)value) continue;
                        Take(p, now, next); tried += " " + p.Options[next]; break;
                    default: if (turn > 0) continue; Press(new(now.X + now.W / 2, now.Y + now.H / 2)); Spell("30E060"); Key(0x1B); break;
                }
                var after = Moments(when);
                for (int i = 0; i < when.Length; i++) most = Math.Max(most, Apart(before[i], after[i]));
            }
            if (most < 40 && p.Id != P.Glitch && _studio.Hint(p, level) is { } hint) { told++; Console.WriteLine($"    {p.Label}: qui non si vede, e sotto c'è scritto «{hint}»"); }
            else if (most < 40) mute.Add($"{p.Group}, {p.Label} ({most} punti{tried})");
            for (int i = 0; i < 6 && Changed(start, Held()).Length > 0; i++) { _app.Song!.Undo(); _app.Refresh(); Step(); }
        }
        _checks.That(mute.Count == 0 && seen > 1, $"[qualità ridotta di {_app.Reduce}] {place}: {seen} comandi in vista, {seen - told} cambiano l'immagine, {told} dicono perché non possono{(mute.Count > 0 ? "; MUTI: " + string.Join(" | ", mute) : "")}");
    }

    /// <summary>Quanto costa ogni passo di un trascinamento, dal movimento del mouse al fotogramma pronto.</summary>
    void Smoothness(string audio, int what)
    {
        Begin(audio);
        if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } cover) { _app.SetCover(cover); Step(1); }
        string tab = new[] { "Testo", "Effetti", "Copertina", "Overlay" }[what];
        _app.Song!.Change(() => _app.Song.Active.Look.Set(P.Prop, 1)); _app.Refresh();
        Fit(1243, 794); Section(tab); if (what == 3) Pick("Contenuto", Role.Tab); OpenFolds();
        var found = new List<(double Mean, double Worst, string Name)>();
        foreach (var p in Params.All.Where(p => p.Kind == ParamKind.Slider))
        {
            Wheel(200);
            if (Control(p, EditLevel.Song) is not { } box) continue;
            var from = Knob(box); var times = new List<double>();
            Send(0x200, from); Send(0x201, from);
            for (int i = 1; i <= 40; i++)
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                Send(0x200, new(box.X + box.W * (.1f + .8f * (i % 20) / 20f), from.Y));
                _app.Tick();
                double now = Sync.Qpc.Now;
                _studio.Next(now, _app.TimeAt(now), false, true);
                _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target);
                _app.Gpu.Flush();
                if (i > 4) times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            Send(0x202, from); Step();
            _app.Song!.Undo(); _app.Refresh(); Step();
            found.Add((times.Average(), times.Order().ElementAt(times.Count * 95 / 100), p.Group + ", " + p.Label));
        }
        Console.WriteLine($"{tab}: {found.Count} cursori, in media {found.Average(f => f.Mean):0.0} ms a passo");
        foreach (var f in found.OrderByDescending(f => f.Mean).Take(8)) Console.WriteLine($"   {f.Mean,5:0.0} ms, quasi sempre sotto {f.Worst:0.0}   {f.Name}");
        _checks.That(found.All(f => f.Mean < 8), $"{tab}: ogni cursore si trascina senza scatti, in meno di 8 ms a passo");
    }

    /// <summary>Una personalizzazione intera, poi un altro brano, poi di nuovo il primo, poi il programma chiuso e riaperto: tutto resta, e resta dove l'ho messo.</summary>
    void Journey(string audio)
    {
        Begin(audio);
        var song = _app.Song!;
        // Un valore diverso per ogni regolazione, scritto come lo scrive il pannello, a due livelli.
        void Fill(EditLevel level, float share)
        {
            foreach (var p in Params.All)
            {
                if (p.Id is P.Template or P.Palette or P.WaveWhen or P.Prop || level == EditLevel.Global && p.Group == Params.Colors) continue;
                float value = p.Kind == ParamKind.Color ? 0x204060 + (int)p.Id * 0x010203 : p.Kind == ParamKind.Choice ? Math.Max(p.Min, (int)(p.Max * share)) : p.Min + (p.Max - p.Min) * share;
                _studio.Set(p, value, level, true);
            }
        }
        Fill(EditLevel.Global, .4f); Fill(EditLevel.Song, .7f);
        Section("Effetti"); Add("Atmosfera  ·  Pioggia"); Step(.2);
        var mine = Held(); string look = Fingerprint();
        _checks.That(mine.Count > 250, $"Personalizzate {mine.Count} voci tra questo brano e tutti i brani");
        _checks.That(_studio.Layer >= 0, "L'effetto appena aggiunto si apre, pronto da regolare");

        string other = Another(audio, "Un altro brano");
        _app.OpenAudio(other); Step(1);
        var theirs = Held();
        _checks.That(!theirs.Keys.Any(k => k.StartsWith("brano.")), "Un altro brano: nessuna scelta del primo gli è rimasta addosso" + (theirs.Keys.FirstOrDefault(k => k.StartsWith("brano.")) is { } leaked ? ": " + leaked : ""));
        _checks.That(_studio.Layer < 0, "Cambiato brano, l'effetto aperto si richiude");
        foreach (var tab in new[] { "Stile", "Testo", "Colori", "Copertina", "Sfondo", "Effetti" }) { Section(tab); Step(.05); }
        _checks.That(!Held().Keys.Any(k => k.StartsWith("brano.")), "Guardare le schede non scrive nulla");

        _app.OpenAudio(audio); Step(1);
        var back = Held();
        _checks.That(Changed(mine, back) is { Length: 0 }, "Tornato al primo brano: tutto com'era" + (Changed(mine, back) is { Length: > 0 } lost ? ", tranne " + string.Join(", ", lost.Take(8)) : ""));
        Step(1.2);
        _keep = true; Dispose(); _keep = false;
        using var again = new Panel(_photos, _folder);
        again.Begin(audio);
        var after = again.Held();
        _checks.That(Changed(mine, after) is { Length: 0 }, "Chiuso e riaperto il programma: tutto com'era" + (Changed(mine, after) is { Length: > 0 } gone ? ", tranne " + string.Join(", ", gone.Take(8)) : ""));
        _checks.That(again.Fingerprint() == look, "E l'aspetto che ne risulta è identico, valore per valore");
    }

    /// <summary>I colori delle scritte non toccano la scena, neppure quelli difficili: neri, grigi, saturi.</summary>
    void Paper(string audio)
    {
        Begin(audio);
        if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } cover) { _app.SetCover(cover); Step(1); }
        var song = _app.Song!;
        song.Change(() => { song.Active.Hidden.Add("Testo"); song.Active.Look.Set(P.PropText, 0); }); _app.Refresh(); Step();
        var ground = View();
        foreach (int back in new[] { 0, 1, 7, 9, 11 })
        {
            song.Change(() => song.Active.Look.Set(P.Backdrop, back)); _app.Refresh(); Step(); ground = View();
            foreach (var (id, code) in new[] { (P.Text, 0x101010), (P.Text, 0x505050), (P.Accent, 0x200000), (P.Accent, 0x0000FF), (P.Fade, 0x000000) })
            {
                song.Change(() => song.Active.Look.Set(id, code)); _app.Refresh(); Step();
                int moved = Apart(ground, View());
                _checks.That(moved == 0, $"Sfondo «{Params.Backdrops[back]}», {Params.Of(id).Label.ToLowerInvariant()} a {code:X6}: nella scena cambiano {moved} punti su {ground.Length / 3}");
                song.Undo(); _app.Refresh();
            }
        }
    }

    string Fingerprint() { var look = _studio.Song.Show.Base; return string.Join(",", Params.All.Select(p => look[p.Id].ToString("0.000"))) + look.TextFont + look.DisplayFont + look.OverFont + string.Join(",", look.Effects.Select(e => e.Kind + e.Amount)); }

    void Acting(string audio, int what)
    {
        Begin(audio);
        if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } cover) { _app.SetCover(cover); Step(1); }
        string[] tabs = ["Testo", "Copertina", "Sfondo", "Colori", "Overlay", "Effetti"];
        string tab = tabs[what / 2]; bool all = what % 2 == 1;
        // Ciò che serve perché ogni regolazione abbia qualcosa su cui agire.
        (P Id, float To)[] ready = tab switch { "Copertina" => [(P.Prop, 1), (P.PropText, 2), (P.PropBar, 1)], "Overlay" => [(P.OverPlate, 2), (P.OverPlateTint, 3), (P.OverColor, 3)], "Effetti" => [(P.WaveWhen, 1)], _ => [] };
        var patch = all ? _app.Settings.Global : _app.Song!.Active.Look;
        _app.Song!.Change(() => { foreach (var (id, to) in ready) patch.Set(id, to); }); _app.Song.Renew(); _app.Refresh();
        Section(tab); Pick(all ? "Tutti i brani" : "Questo brano", Role.Radio); Step(.2);
        foreach (string card in tab == "Overlay" ? OverCards[1..5] : [tab])
        {
            if (tab == "Overlay") Pick(card, Role.Tab);
            Acts($"{tab}{(card == tab ? "" : ", " + card)}, {(all ? "tutti i brani" : "questo brano")}", all ? EditLevel.Global : EditLevel.Song);
        }
    }
}
