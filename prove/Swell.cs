using System.Diagnostics;
using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Le onde delle parti senza voce: quando compaiono, dove stanno, e se seguono davvero il suono.</summary>
static class Swell
{
    static readonly RenderOptions Full = new(true, false, true), Overlay = new(false, true, true);

    static Show Make(string lrc, int template = 0, int wave = 1, double duration = 100, Action<Patch>? more = null)
    {
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 7 };
        Templates.Put(variant.Look, template);
        variant.Look.Set(P.Wave, wave);
        variant.Look.Set(P.WaveWhen, Waves.Rests);
        more?.Invoke(variant.Look);
        return new Show(new Track("onde", "Titolo", "Artista", duration), Lrc.Parse(lrc), variant);
    }

    /// <summary>Quando e dove. Non serve l'audio.</summary>
    public static unsafe int Run()
    {
        var checks = new Checks();
        // Introduzione di 12 secondi, frasi fitte, pausa di 14 secondi, una frase, finale.
        const string Song = "[00:12.00]uno due tre\n[00:15.00]quattro cinque sei\n[00:18.00]sette otto nove\n[00:32.00]dieci undici dodici\n[00:35.00]tredici quattordici\n";
        var show = Make(Song);
        var (intro, pause, end) = (show.Silence(0), show.Silence(13), show.Silence(33));
        checks.That(intro.From == 0 && intro.To < 12 && intro.To > 11, $"Introduzione: onde da 0 a {intro.To:0.0} s, la voce comincia a 12");
        checks.That(pause.From > 18.5 && pause.From < 24 && pause.To < 32, $"Pausa: onde da {pause.From:0.0} a {pause.To:0.0} s, la voce tace da circa 20 a 32");
        checks.That(end.From > 36 && end.To == 100, $"Finale: onde da {end.From:0.0} s alla fine");
        checks.That(show.Silence(13).From > 13.1 && show.Silence(16).From > 16.1, "Tra due frasi vicine non compaiono");
        var none = Make("", duration: 157);
        checks.That(none.Silence(80) is { From: 0, To: 157 }, "Brano senza testo: onde dall'inizio alla fine");
        var list = Make(Song, Templates.List);
        checks.That(list.Silence(13) is var rolled && rolled.From > 18.5 && rolled.To < 32 && Make(Song, Templates.List).Silence(0).From <= 1, $"Elenco: stesse pause, da {rolled.From:0.0} a {rolled.To:0.0} s");

        var stage = Stage.Of(show.Base, 1920, 1080);
        float Shown(Show s, double t, int rows = 0) => Waves.At(s, s.Base, new(1920, 1080, rows > 0, rows), Stage.Of(s.Base, 1920, 1080), false, 0, 0, t).Opacity;
        double jump = 0, last = 0;
        for (double t = 0; t < 100; t += .01) { double now = Shown(show, t); jump = Math.Max(jump, Math.Abs(now - last)); last = now; }
        checks.That(jump < .04, $"Entrano ed escono con gradualità: salto massimo {jump * 100:0.0}% in un centesimo di secondo");
        checks.That(Enumerable.Range(0, 5).All(i => Shown(show, new[] { 12.0, 15, 18, 32, 35 }[i] - .3) == 0), "Quando attacca una frase sono già sparite");
        Show Usual(string lrc, float when) => Make(lrc, more: p => p.Set(P.WaveWhen, when));
        checks.That(Shown(Usual(Song, 0), 27) == 0 && Shown(Usual("", 0), 27) == 1, "Da sola: spenta nei brani con il testo, accesa in quelli senza");
        checks.That(Shown(Usual(Song, 3), 27) == 1 && Shown(Usual(Song, 2), 27) == 0 && Shown(Usual("", 2), 27) == 0, "Solo senza voce o spenta per scelta, con e senza testo");
        Together(checks, Song);
        checks.That(!Waves.In(Make(Song, more: p => p.Set(P.OverWave, 0)).Base, true, true) && Waves.In(show.Base, true, true), "Si può togliere anche solo dall'overlay");

        // Il difetto della 0.6: con la posizione scelta dall'utente la barra poteva finire fuori dallo schermo, in una scena sì e in un'altra no.
        int outside = 0, tried = 0; string which = "";
        foreach (var (w, h) in new[] { (1920f, 1080f), (1080, 1920), (1080, 1080) })
            foreach (string lrc in new[] { "", Song })
                foreach (int template in new[] { 0, Templates.Photo, Templates.List })
                    foreach (int prop in new[] { 0, 1, 2, 5, 8 })
                        foreach (int name in new[] { 0, 2 })
                            foreach (float y in new[] { -.5f, -.35f, -.1f, 0, .1f, .2f, .349f, .5f })
                                foreach (float size in new[] { .3f, 1, 2 })
                                {
                                    var s = Make(lrc, template, 3, more: p => { p.Set(P.Prop, prop); p.Set(P.PropText, name); p.Set(P.WaveY, y); p.Set(P.WaveSize, size); });
                                    foreach (double t in new[] { 4.0, 27 })
                                    {
                                        var box = Waves.At(s, s.Base, new(w, h, false), Stage.Of(s.Base, w, h, lrc.Length == 0), prop > 0 && name > 0, prop > 0 && name > 0 ? 1.45f : 0, 0, t);
                                        tried++;
                                        if (box.Opacity > .9f && box.Center.Y - box.Half.Y > -1 && box.Center.Y + box.Half.Y < h + 1 && box.Half.Y > h * .012f) continue;
                                        outside++; which = $"{w}x{h}, testo {lrc.Length > 0}, modello {template}, oggetto {prop}, nome {name}, posizione {y}, altezza {size}, istante {t}: {box}";
                                    }
                                }
        // Il cursore dell'altezza deve cambiare qualcosa in ogni scena, anche dove lo spazio è poco.
        float Tall(int template, float size)
        {
            var s = Make("", template, 3, more: p => { p.Set(P.Prop, 2); p.Set(P.WaveSize, size); });
            bool under = template != 0;
            return Waves.At(s, s.Base, new(1920, 1080, false), Stage.Of(s.Base, 1920, 1080, true), under, under ? 1.45f : 0, 0, 27).Half.Y;
        }
        checks.That(new[] { 0, Templates.Photo, Templates.List }.All(t => Tall(t, .5f) < Tall(t, 1) * .8f && Tall(t, 1.5f) > Tall(t, 1) * 1.2f), "L'altezza della barra si regola in ogni scena");
        checks.That(outside == 0, $"Sempre dentro lo schermo: {tried} combinazioni di scena, formato, posizione e altezza{(outside > 0 ? $"; {outside} fuori, per esempio {which}" : "")}");

        Travel(checks, false);
        // I paesaggi che nascono dal bordo possono uscire in parte dallo schermo, ma il loro centro no. Tutte le altre forme restano intere e si spostano lo stesso.
        int astray = 0, placed = 0; string where = "";
        for (int kind = 1; kind <= (int)Params.Of(P.Wave).Max; kind++)
            foreach (int spot in new[] { 0, 1 })
                foreach (float x in new[] { -.5f, 0, .5f })
                    foreach (float y in new[] { -.5f, 0, .5f })
                        foreach (int prop in new[] { 0, 5 })
                        {
                            var s = Make("", 0, kind, more: p => { p.Set(P.WavePlace, spot); p.Set(P.WaveX, x); p.Set(P.WaveY, y); p.Set(P.Prop, prop); });
                            var box = Waves.At(s, s.Base, new(1920, 1080, false), Stage.Of(s.Base, 1920, 1080, true), false, 0, 0, 27);
                            placed++;
                            bool land = kind is Waves.Hills or Waves.Beams or Waves.Horizon, ground = spot == 1 && kind is Waves.Blocks or Waves.Relief;
                            float reach = land ? 1 : 1920 * .24f;
                            if (box.Opacity < .9f || box.Center.X is < -1 or > 1921 || box.Center.Y is < -1 or > 1081 || x == -.5f && box.Center.X > reach || x == .5f && box.Center.X < 1920 - reach) astray++;
                            else if (!land && (box.Center.X - box.Half.X < 0 || box.Center.X + box.Half.X > 1920 || box.Center.Y - box.Half.Y < 0 || box.Center.Y + box.Half.Y * (ground && kind == Waves.Relief ? .72f : 1) > 1081 || box.Half.X < 100)) astray++;
                            else continue;
                            where = $". {astray} no, per esempio forma {kind}, posto {spot}, {x}, {y}, oggetto {prop}: {box}";
                        }
        checks.That(astray == 0, $"Posizione orizzontale: da un lato all'altro dello schermo e sempre intera, {placed} casi{where}");
        var part = Make(Song, more: p => { p.Set(P.WaveWhen, 0); p.Set(P.WavePlace, 1); });
        checks.That(Shown(part, 16) == 1 && Shown(part, 27) == 1 && !Waves.In(part.Base, true, true), "Nello sfondo: da sola si accende anche nei brani con il testo e resta mentre si canta; l'overlay non cambia");

        // L'overlay si ridisegna in una pausa solo se ci sono le onde.
        double Next(Show s, double t) => SceneRenderer.NextActivity(s, t, Overlay);
        var still = Make(Song, more: p => p.Set(P.OverWave, 0));
        checks.That(Next(show, 27) == 27 && Next(still, 27) > 31, "Overlay: nella pausa si anima con le onde, altrimenti dorme fino alla frase dopo");
        var plain = Make("", more: p => p.Set(P.OverWave, 0));
        checks.That(none.Window(Show.CardScene, 0, true).To < 8 && none.Window(Show.CardScene).To == double.MaxValue && plain.Window(Show.CardScene, 0, true).To == double.MaxValue,
            "Overlay strumentale: il titolo apre il brano e poi lascia posto alle onde; senza onde resta");
        int version = plain.Version;
        plain.Variant.Look.Set(P.OverWave, 1);
        plain.Apply(plain.Variant, null, null, Features.Of(plain.Lyrics, null));
        checks.That(plain.Version > version, "Accendendo le onde nell'overlay il titolo si ricompone subito");
        checks.That(Next(none, 90) == 90, "Overlay: brano strumentale animato per tutta la durata");

        using var gpu = new Gpu();
        using var text = new TextEngine();
        foreach (var (name, w, h, options) in new[] { ("schermo", 960, 540, Full), ("verticale", 540, 960, Full), ("overlay", 900, 200, Overlay), ("OBS trasparente", 960, 540, new RenderOptions(false, false, true)) })
        {
            using var target = gpu.CreateTexture(w, h, Format.Bgra8);
            foreach (int template in options.Compact ? new[] { 0 } : [0, Templates.Photo, Templates.List])
            {
                int least = int.MaxValue, idle = 0;
                foreach (int wave in Enumerable.Range(1, (int)Params.Of(P.Wave).Max))
                {
                    void Quiet(Patch p) { p.Set(P.Motes, 0); p.Set(P.Grain, 0); p.Set(P.Camera, 0); p.Set(P.BackSpeed, 0); p.Set(P.PhotoMove, 0); p.Set(P.PropSpin, 0); }
                    var song = Make(Song, template, wave, more: Quiet);
                    using var renderer = new SceneRenderer(gpu, text);
                    byte[] Draw(double time, float level)
                    {
                        var sound = new Media.Sound();
                        Array.Fill(sound.Recent, new Vector4(level));
                        Array.Fill(sound.Calm, new Vector4(level));
                        renderer.Render(new FrameInput(song, time, null, null, .3f, new(60, 1, false, 4), Sound: sound), target.Target, w, h, options);
                        return gpu.Read(target);
                    }
                    int Changed(double time) { byte[] a = Draw(time, 0), b = Draw(time, 1); int n = 0; for (int i = 0; i < a.Length; i += 4) if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 24) n++; return n; }
                    least = Math.Min(least, Changed(27));
                    idle = Math.Max(idle, Changed(12.6));
                }
                checks.That(least > w * h / 200 && idle == 0, $"{name}, {Templates.Names[template].ToLowerInvariant()}: il suono muove almeno {least * 100.0 / (w * h):0.0}% dell'immagine nella pausa, nulla mentre si canta");
            }
        }

        // Livello di un lettore esterno: volume basso o alto, le onde devono muoversi allo stesso modo.
        (float Low, float High) Range(float volume)
        {
            var sound = new Media.Sound();
            var seen = new List<float>();
            for (int i = 0; i < 1200; i++)
            {
                double t = i / 60.0;
                sound.Hear(volume * (.55f + .45f * MathF.Exp(-(float)(t * 2 % 1) * 6)), 1000 + t);
                if (i > 600) seen.Add(sound.Recent[0].W);
            }
            return (seen.Min(), seen.Max());
        }
        var (loud, soft) = (Range(.9f), Range(.06f));
        checks.That(loud.High > .8f && loud.Low < .4f && Math.Abs(loud.High - soft.High) < .05f && Math.Abs(loud.Low - soft.Low) < .05f, $"Volume alto o basso, stesso movimento: da {loud.Low * 100:0}% a {loud.High * 100:0}%");
        var quiet = new Media.Sound();
        for (int i = 0; i < 300; i++) quiet.Hear(0, 1 + i / 60.0);
        checks.That(quiet.Recent.All(v => v == Vector4.Zero), "Silenzio: onde ferme");
        // Musica molto compressa, come quella misurata su Spotify: il livello oscilla di pochi centesimi vicino al massimo.
        foreach (var (name, low, high) in new[] { ("compressa", .42f, .46f), ("dinamica", .25f, .46f), ("sottovoce", .08f, .11f) })
        {
            var sound = new Media.Sound();
            var random = new Rng(9);
            var seen = new List<float>();
            for (int i = 0; i < 1800; i++)
            {
                if (name == "sottovoce" && i < 300) { sound.Hear(random.Range(.3f, .46f), 1000 + i / 60.0); continue; }       // prima una parte forte: il paragone è con quella
                float kick = MathF.Exp(-(i / 60f * 2.2f % 1) * 5);
                sound.Hear(low + (high - low) * Math.Clamp(kick * .7f + random.Range(0, .3f), 0, 1), 1000 + i / 60.0);
                if (i > 900) seen.Add(sound.Recent[0].W);
            }
            var spans = seen.Chunk(30).Select(c => c.Max() - c.Min()).Order().ToArray();
            float top = seen.Average();
            checks.That(spans[spans.Length / 4] > (name == "sottovoce" ? .12f : .4f) && top < (name == "sottovoce" ? .3f : .75f), $"Musica {name}, livello tra {low:0.00} e {high:0.00}: in mezzo secondo si muovono del {spans[spans.Length / 2] * 100:0}%, altezza media {top * 100:0}%");
        }
        // Forte, poi piano a lungo, poi di nuovo forte: il tratto piano deve restare basso fino in fondo.
        var passage = new Media.Sound();
        // La barra ricade tra un colpo e l'altro: conta quanto in alto arriva in ogni secondo.
        float[] Heights(Media.Sound sound, float level, int seconds, double from) => [.. Enumerable.Range(0, seconds).Select(s => Enumerable.Range(0, 60).Max(i =>
        {
            float t = s + i / 60f;
            sound.Hear(level * (.7f + .3f * MathF.Exp(-(t * 2 % 1) * 6)), from + t);
            return sound.Recent[0].W;
        }))];
        float[] strong = Heights(passage, .8f, 20, 100), gentle = Heights(passage, .25f, 60, 120), again = Heights(passage, .8f, 10, 180);
        checks.That(strong[10..].Average() > .7f && gentle[3..].Max() < strong[10..].Average() * .55f && again[3..].Average() > strong[10..].Average() * .9f,
            $"Forte e piano: {strong[10..].Average() * 100:0}% nel forte, {gentle[5] * 100:0}% appena diventa piano, {gentle[^1] * 100:0}% dopo un minuto, {again[^1] * 100:0}% quando torna forte");
        var lowered = Heights(passage, .03f, 60, 190);
        checks.That(lowered[45..].Average() > strong[10..].Average() * .12f, $"Volume del lettore abbassato di molto: dopo un minuto la barra si muove ancora, al {lowered[45..].Average() * 100:0}%");
        passage.Clear();
        checks.That(passage.Recent.All(v => v == Vector4.Zero) && Heights(passage, .8f, 10, 300)[5..].Average() > .7f, "Brano nuovo: si riparte da fermi e si torna alti");
        // Un colpo nasce al centro e si allontana: dopo mezzo secondo deve trovarsi un terzo più in là.
        var hit = new Media.Sound();
        for (int i = 0; i < 600; i++) hit.Hear(i is >= 570 and < 573 ? .9f : .3f, 50 + i / 60.0);
        int place = Array.IndexOf(hit.Recent, hit.Recent.MaxBy(v => v.Z));
        checks.That(Math.Abs(place * Media.Sound.Step - .47) < .06, $"Un colpo di mezzo secondo fa si trova a {place * Media.Sound.Step:0.00} s dal centro");
        Beats(checks);
        return checks.Result();
    }

    /// <summary>Il ritmo, con un suono di cui si sa tutto: ogni colpo alza la barra subito, tra un colpo e l'altro ricade, e senza colpi non si muove nulla.</summary>
    static void Beats(Checks checks)
    {
        foreach (int tempo in new[] { 60, 90, 120, 150, 175 })
        {
            // Il livello come lo dà Windows: il massimo dell'ultimo decimo di secondo.
            double beat = 60.0 / tempo; int rises = 0, calm = 0, low = 0; double late = 0;
            var sound = new Media.Sound(); float last = 0, before = 0; bool up = false, held = false;
            var times = new List<double>();
            for (int i = 0; i < 20 * 60; i++)
            {
                double t = i / 60.0, since = t % beat;
                float level = .30f + .16f * MathF.Exp(-(float)Math.Max(0, since - .1) * 9);
                sound.Hear(level, 500 + t);
                float now = sound.Recent[0].W, quiet = sound.Calm[0].W;
                if (t > 6)
                {
                    if (now > last + .08f && !up) { rises++; late = Math.Max(late, since); up = true; }
                    if (now < last) { if (up && now < .45f) low++; if (now < .45f) up = false; }
                    if (quiet > before + .1f) { if (!held) { calm++; times.Add(t); } held = true; } else held = false;
                }
                (last, before) = (now, quiet);
            }
            int beats = (int)Math.Round(14 / beat), most = times.Count == 0 ? 0 : times.Max(t => times.Count(x => x >= t && x < t + 1));
            checks.That(Math.Abs(rises - beats) <= 1 && late < .04 && low >= rises - 1, $"{tempo} battiti al minuto: {rises} salite per {beats} colpi, entro {late * 1000:0} ms, e tra l'uno e l'altro ricade");
            checks.That(most <= 3 && calm >= Math.Min(beats, 28) - 1, $"  con la protezione dai lampi: {calm} salite, mai più di {most} in un secondo");
        }
        var still = new Media.Sound(); float range = 0, first = 0; double from = 0;
        for (int i = 0; i < 1200; i++)
        {
            still.Hear(.4f, 900 + i / 60.0);
            if (i == 900) (first, from) = (still.Recent[0].W, still.Phase);
            if (i > 900) range = Math.Max(range, Math.Abs(still.Recent[0].W - first));
        }
        checks.That(range < .03f && still.Phase - from < 1.5, $"Livello fermo: la barra non inventa movimenti (cambia del {range * 100:0.0}%)");
    }

    /// <summary>
    /// «Accesa» vuol dire sempre: in ogni istante del brano, nello schermo e nell'overlay, ferma nello stesso posto. E il testo, comunque composto, le lascia la sua striscia.
    /// </summary>
    static void Together(Checks checks, string song)
    {
        int hidden = 0, moved = 0, under = 0, small = 0, plans = 0, tried = 0; string which = "";
        using var text = new TextEngine();
        foreach (var (w, h, compact) in new[] { (1920f, 1080f, false), (1080, 1920, false), (1080, 1080, false), (1100, 240, true) })
            foreach (int layout in Enumerable.Range(0, (int)Params.Of(P.Layout).Max + 1))
                foreach (int kind in new[] { 1, 3, Waves.Wheel, Waves.Hills, Waves.Horizon })
                    foreach (var (prop, tall) in new[] { (0, 1f), (1, 1), (0, 1.8f) })
                    {
                        var s = Make(song, 0, kind, more: p => { p.Set(P.WaveWhen, Waves.Always); p.Set(P.Layout, layout); p.Set(P.Prop, prop); p.Set(P.PropBeside, prop); p.Set(P.PropX, .25f); p.Set(P.WaveSize, tall); });
                        var view = new ViewSpec(w, h, compact, compact && s.Lists ? 2 : 0);
                        var stage = Stage.Of(s.Base, w, h, compact: compact);
                        var place = Waves.At(s, s.Base, view, stage, false, 0, 0, 50);
                        for (double t = 1; t < 100; t += .25)
                        {
                            var now = Waves.At(s, s.Base, view, stage, false, 0, 0, t); tried++;
                            if (now.Opacity < 1) hidden++;
                            if (now.Center != place.Center || now.Half != place.Half) moved++;
                        }
                        if (place.Half.Y < h * .05f) small++;
                        for (int i = Show.CardScene; i < s.Lyrics.Lines.Length; i++)
                        {
                            var plan = s.Compose(i, view, text); plans++;
                            if (plan.Kind != SceneKind.List && plan.Items.Length > 0 && plan.Items.Max(item => item.Bottom) > stage.Floor) { under++; which = $"{w}x{h}, composizione {layout}, figura {kind}, frase {i}"; }
                            if (plan.Kind == SceneKind.List && stage.Text.Y + stage.Room / 2 > stage.Floor) under++;
                        }
                    }
        checks.That(hidden == 0, $"Accesa: sempre visibile, anche mentre si canta e anche nell'overlay ({tried} istanti, {hidden} senza)");
        checks.That(moved == 0 && small == 0, "Accesa: resta ferma nello stesso posto e con un'altezza piena");
        checks.That(under == 0, $"Accesa: {plans} frasi composte, nessuna entra nella striscia della barra{(under > 0 ? $"; {under} sì, per esempio {which}" : "")}");
        var steady = Make(song, 0, 3, more: p => p.Set(P.WaveWhen, Waves.Always));
        checks.That(new[] { 5.0, 12.6, 16, 27, 60 }.All(t => SceneRenderer.NextActivity(steady, t, Overlay) == t), "Accesa: l'overlay si ridisegna per tutto il brano");
        Look Set(params (P Id, float Value)[] some) => Make(song, 0, 3, more: p => { p.Set(P.WaveWhen, Waves.Always); foreach (var (id, value) in some) p.Set(id, value); }).Base;
        checks.That(Waves.Strip(Set(), false) > .1f && Waves.Strip(Set((P.WaveY, -.3f)), false) == 0 && Waves.Strip(Set((P.WavePlace, 1)), false) == 0 && Waves.Strip(Set((P.WaveWhen, Waves.Rests)), false) == 0
            && Waves.Strip(Set((P.OverWave, 0)), true) == 0 && !Set().ShapesLike(Set((P.WaveY, -.3f))), "Il testo riprende tutto lo schermo se la barra è spostata in alto, nello sfondo, solo nelle pause o nascosta nell'overlay");
    }

    /// <summary>Quanta luce c'è nell'immagine, cento volte al secondo, mentre la barra ascolta questi livelli del mixer. Disegnata 50 volte al secondo.</summary>
    internal static unsafe float[] Lights(Gpu gpu, TextEngine text, Texture target, int kind, int place, int way, float[] level, bool flashes = true)
    {
        var song = Make("", 0, kind, more: p => { foreach (var id in new[] { P.Motes, P.Grain, P.Camera, P.BackSpeed, P.Prop, P.BackLight }) p.Set(id, 0); p.Set(P.WavePlace, place); p.Set(P.WaveMove, way); });
        using var renderer = new SceneRenderer(gpu, text);
        var sound = new Media.Sound(); var light = new float[level.Length];
        for (int i = 0; i < level.Length; i += 2)
        {
            sound.Hear(level[i], 50 + i / 100.0);
            renderer.Render(new FrameInput(song, 40 + i / 100.0, null, null, .3f, new(60, 1, false, 4, Flashes: flashes), Sound: sound), target.Target, target.Width, target.Height, Full);
            var pixels = gpu.Read(target); long sum = 0;
            for (int k = 0; k < pixels.Length; k += 4) sum += pixels[k] + pixels[k + 1] * 2 + pixels[k + 2];
            light[i] = (float)sum / pixels.Length; if (i + 1 < light.Length) light[i + 1] = light[i];
        }
        return light;
    }

    /// <summary>Dove va la barra mentre il cursore della posizione passa da un capo all'altro: quanto si muove, dove resta ferma, dove salta.</summary>
    public static int Travel()
    {
        var checks = new Checks();
        Travel(checks, true);
        return checks.Result();
    }

    static void Travel(Checks checks, bool tell)
    {
        float still = 0, leap = 0, back = 0, shortest = 1; int tried = 0; string worst = "";
        const string Song = "[00:12.00]uno due tre\n[00:15.00]quattro cinque sei\n[00:18.00]sette otto nove\n[00:32.00]dieci undici dodici\n[00:35.00]tredici quattordici\n";
        foreach (var (name, lrc, template, prop, titled, time) in new[] { ("strumentale con copertina e titolo", "", 1, 5, true, 27.0), ("strumentale senza copertina", "", 0, 0, false, 27.0), ("strumentale, copertina senza titolo", "", 1, 5, false, 27.0),
            ("introduzione con il cartello", Song, 0, 0, false, 4.0), ("introduzione dopo il cartello", Song, 0, 0, false, 10.0), ("pausa, copertina di fianco", Song, 1, 5, true, 27.0), ("pausa, solo testo", Song, 0, 0, false, 27.0), ("pausa in un elenco", Song, 2, 5, true, 27.0) })
            foreach (int kind in tell ? [3] : Enumerable.Range(1, (int)Params.Of(P.Wave).Max))
            foreach (int place in tell ? [0] : new[] { 0, 1 })
            foreach (float size in new[] { .3f, 1 })
            {
                var seen = new List<float>();
                for (int i = 0; i <= 200; i++)
                {
                    var show = Make(lrc, template, 3, more: p => { p.Set(P.Prop, prop); p.Set(P.PropText, titled ? 2 : 0); p.Set(P.WaveY, i / 200f - .5f + .0001f); p.Set(P.WaveSize, size); p.Set(P.Wave, kind); p.Set(P.WavePlace, place); });
                    seen.Add(Waves.At(show, show.Base, new(1920, 1080, false), Stage.Of(show.Base, 1920, 1080, lrc.Length == 0), titled, titled ? 1.45f : 0, 0, time).Center.Y / 1080);
                }
                var steps = seen.Zip(seen.Skip(1), (a, b) => b - a).ToArray();
                float quiet = steps.Count(d => Math.Abs(d) < 1e-4) / (float)steps.Length, jump = steps.Max(Math.Abs);
                tried++;
                if (Math.Max(quiet, still) == quiet && quiet > .06f) worst = $"{name}, forma {kind}, posto {place}, altezza {size}";
                (still, back, shortest) = (Math.Max(still, quiet), Math.Max(back, steps.Max(d => -d)), Math.Min(shortest, seen[^1] - seen[0]));
                leap = Math.Max(leap, jump);
                if (tell) Console.WriteLine($"{name,-38} altezza {size * 100,3:0}%: da {seen[0] * 100,3:0}% a {seen[^1] * 100,3:0}%, ferma per il {steps.Count(d => Math.Abs(d) < 1e-4) * 100 / steps.Length,3}% della corsa, salto più grande {jump * 100,4:0.0}%");
            }
        checks.That(still <= .06f && leap < .015f && back < 1e-4f && shortest > .5f,
            $"Posizione verticale, {tried} casi: nessun tratto del cursore senza effetto (al massimo {still * 100:0}%), nessun salto (al massimo {leap * 100:0.0}% dello schermo a ogni passo), corsa di almeno il {shortest * 100:0}%, mai all'indietro ({back * 100:0.00}%){(worst.Length > 0 ? "; " + worst : "")}");
    }

    static unsafe double Flicker(Gpu gpu, TextEngine text, Texture target, Show show)
    {
        int w = target.Width, h = target.Height;
        using var renderer = new SceneRenderer(gpu, text);
        var (last, turns, up) = (new float[w * h / 16], new int[w * h / 16], new sbyte[w * h / 16]);
        var beat = new Media.Sound();
        Func<double, Vector4> steady = at => new(MathF.Exp(-(float)(at * 3.5 % 1) * 5));
        for (int f = 0; f <= 60; f++)
        {
            double time = 60 + f / 60.0;
            beat.Follow(steady, time);
            renderer.Render(new FrameInput(show, time, null, null, .3f, new(60, 1, false, 4, Flashes: false), Sound: beat), target.Target, w, h, Full);
            var image = gpu.Read(target);
            for (int y = 0, k = 0; y < h; y += 4)
                for (int x = 0; x < w; x += 4, k++)
                {
                    int i = (y * w + x) * 4;
                    float light = .2126f * MathF.Pow(image[i + 2] / 255f, 2.2f) + .7152f * MathF.Pow(image[i + 1] / 255f, 2.2f) + .0722f * MathF.Pow(image[i] / 255f, 2.2f);
                    if (f == 0) { last[k] = light; continue; }
                    // Il punto di svolta segue la luce finché va nello stesso verso; una svolta conta quando se ne è allontanata di un decimo.
                    if (up[k] >= 0 && light > last[k] || up[k] < 0 && light < last[k]) last[k] = light;
                    else if (Math.Abs(light - last[k]) >= .1f) { turns[k]++; up[k] = (sbyte)Math.Sign(light - last[k]); last[k] = light; }
                }
        }
        // Conta il riquadro peggiore, largo e alto un terzo dello schermo: dieci gradi di campo visivo, come nelle regole per chi soffre di epilessia fotosensibile.
        int across = w / 4, down = h / 4, wide = across / 3, tall = down / 3;
        double worst = 0;
        for (int top = 0; top + tall <= down; top += 3)
            for (int left = 0; left + wide <= across; left += 4)
            {
                int n = 0;
                for (int y = top; y < top + tall; y++) for (int x = left; x < left + wide; x++) if (turns[y * across + x] > 6) n++;
                worst = Math.Max(worst, n / (double)(wide * tall));
            }
        return worst;
    }

    /// <summary>Le forme e i movimenti: dove si vedono, da che parte viaggiano, che cosa lasciano libero e quanto lampeggiano.</summary>
    public static unsafe int Shapes()
    {
        var checks = new Checks();
        const string Song = "[00:12.00]uno due tre\n[00:15.00]quattro cinque sei\n[00:18.00]sette otto nove\n[00:32.00]dieci undici dodici\n[00:35.00]tredici quattordici\n";
        const int W = 640, H = 360;
        using var gpu = new Gpu();
        using var text = new TextEngine();
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        string[] names = Params.Of(P.Wave).Options!;
        void Quiet(Patch p) { p.Set(P.Backdrop, 2); p.Set(P.Motes, 0); p.Set(P.Grain, 0); p.Set(P.Camera, 0); p.Set(P.BackSpeed, 0); p.Set(P.PropSpin, 0); p.Set(P.Prop, 0); p.Set(P.Vignette, 0); p.Set(P.Flare, 0); p.Set(P.EdgeBlur, 0); }
        byte[] Draw(SceneRenderer renderer, Show show, double time, Func<int, Vector4> heard)
        {
            var sound = new Media.Sound();
            for (int i = 0; i < Media.Sound.Count; i++) sound.Recent[i] = sound.Calm[i] = heard(i);
            renderer.Render(new FrameInput(show, time, null, null, .3f, new(60, 1, false, 4, Flashes: true), Sound: sound), target.Target, W, H, Full);
            return gpu.Read(target);
        }
        static bool Differs(byte[] a, byte[] b, int i, int by = 24) => Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > by;
        static int Count(byte[] a, byte[] b) { int n = 0; for (int i = 0; i < a.Length; i += 4) if (Differs(a, b, i)) n++; return n; }

        var (faint, over, dim, same) = (new List<string>(), new List<string>(), new List<string>(), new List<string>());
        var seen = new List<(string Name, byte[] Image)>();
        for (int kind = 1; kind < names.Length; kind++)
        {
            Show Of(int place, Action<Patch>? more = null) => Make(Song, 0, kind, more: p => { Quiet(p); p.Set(P.WavePlace, place); if (place == 1) p.Set(P.WaveWhen, Waves.Always); more?.Invoke(p); });
            using var renderer = new SceneRenderer(gpu, text);
            var (front, behind) = (Of(0), Of(1));
            int pause = Count(Draw(renderer, front, 27, _ => default), Draw(renderer, front, 27, i => new(.8f))), sung = Count(Draw(renderer, front, 16.2, _ => default), Draw(renderer, front, 16.2, i => new(.8f)));
            int always = Count(Draw(renderer, behind, 16.2, _ => default), Draw(renderer, behind, 16.2, i => new(.8f)));
            if (pause < W * H / 200) faint.Add($"{names[kind]} {pause * 100.0 / (W * H):0.0}%");
            if (sung > 0) over.Add(names[kind]);
            if (always < W * H / 200) dim.Add($"{names[kind]} {always * 100.0 / (W * H):0.0}%");
            var image = Draw(renderer, front, 27, i => new(.7f, .5f, .6f, .6f));
            foreach (var (name, other) in seen) if (Count(image, other) < W * H / 100) same.Add($"{names[kind]} e {name}");
            seen.Add((names[kind], image));
        }
        checks.That(faint.Count == 0 && over.Count == 0, $"{names.Length - 1} forme in primo piano: tutte seguono il suono nella pausa e spariscono mentre si canta{Bad(faint)}{Bad(over)}");
        checks.That(dim.Count == 0, $"Le stesse nello sfondo: si vedono anche mentre si canta{Bad(dim)}");
        checks.That(same.Count == 0, $"Sono davvero diverse una dall'altra{Bad(same)}");

        // Un colpo solo, prima recente e poi più vecchio: da che parte è andato?
        foreach (int kind in new[] { 1, 2, 3, 4, 5, 6 })
        {
            using var renderer = new SceneRenderer(gpu, text);
            float Where(int way, int at)
            {
                var show = Make("", 0, kind, more: p => { Quiet(p); p.Set(P.WaveMove, way); p.Set(P.PropText, 0); });
                byte[] calm = Draw(renderer, show, 60, _ => new(.12f)), hit = Draw(renderer, show, 60, i => new(Math.Abs(i - at) < 4 ? .95f : .12f));
                double sum = 0, n = 0;
                for (int i = 0; i < calm.Length; i += 4) if (Differs(calm, hit, i)) { double by = Math.Abs(calm[i] - hit[i]) + Math.Abs(calm[i + 1] - hit[i + 1]) + Math.Abs(calm[i + 2] - hit[i + 2]); sum += by * (i / 4 % W) / W; n += by; }
                return n < 2000 ? float.NaN : (float)(sum / n);
            }
            var (left, right) = ((Where(1, 8), Where(1, 34)), (Where(2, 8), Where(2, 34)));
            float still = Where(3, 34), outward = Where(0, 20);
            checks.That(left.Item1 > left.Item2 + .25f && right.Item2 > right.Item1 + .25f && float.IsNaN(still) && Math.Abs(outward - .5f) < .06f,
                $"{names[kind]}: verso sinistra dal {left.Item1 * 100:0}% al {left.Item2 * 100:0}% dello schermo, verso destra dal {right.Item1 * 100:0}% al {right.Item2 * 100:0}%, dal centro resta simmetrica, sul posto non viaggia");
        }

        // Titolo e artista restano liberi ovunque si metta la barra.
        int touched = 0, checkedAt = 0;
        using (var renderer = new SceneRenderer(gpu, text))
            for (int kind = 1; kind < names.Length; kind++)
                foreach (float y in new[] { -.2f, 0, .15f, .3f })
                {
                    var show = Make("", Templates.Photo, kind, more: p => { Quiet(p); p.Set(P.Prop, 5); p.Set(P.PropText, 2); p.Set(P.PropX, .5f); p.Set(P.WaveY, y); });
                    byte[] a = Draw(renderer, show, 60, _ => default), b = Draw(renderer, show, 60, i => new(.9f));
                    if (renderer.Badge is not { } rows) continue;
                    checkedAt++;
                    for (int py = (int)rows.Top; py < rows.Bottom && py < H; py++) for (int px = (int)rows.Left; px < rows.Right; px++) if (Differs(a, b, (py * W + px) * 4)) { touched++; goto next; }
                    next:;
                }
        checks.That(checkedAt == (names.Length - 1) * 4 && touched == 0, $"Titolo e artista sotto la copertina: liberi in {checkedAt - touched} posizioni su {checkedAt}");

        // Quanto lampeggiano con la protezione accesa: musica che batte tre volte e mezza al secondo, il caso peggiore. Un punto lampeggia se la sua luce sale e scende di un decimo più di tre volte in un secondo.
        // Con le regolazioni di partenza e con altezza, reazione e intensità tutte al massimo; su un fondo scuro e su uno chiaro.
        foreach (bool paper in new[] { false, true })
        {
            double worst = 0; string where = "";
            for (int kind = 1; kind < names.Length; kind++)
                foreach (int place in new[] { 0, 1 })
                    foreach (float size in new[] { 1f, 2 })
                    {
                        double share = Flicker(gpu, text, target, Make("", 0, kind, more: p =>
                        {
                            Quiet(p); p.Set(P.WavePlace, place); p.Set(P.WaveSize, size);
                            if (size > 1) { p.Set(P.WaveForce, 2); p.Set(P.WaveLight, 1.5f); }
                            if (paper) { p.Set(P.Base, 0xEDE8DE); p.Set(P.LightA, 0xC03A20); p.Set(P.LightB, 0x7088A0); p.Set(P.Text, 0x202020); p.Set(P.Accent, 0xA02818); p.Set(P.Spark, 0xA02818); }
                        }));
                        if (share > .12) Console.WriteLine($"  {names[kind]}, {Params.Of(P.WavePlace).Options![place].ToLowerInvariant()}, altezza {size * 100:0}%{(paper ? ", fondo chiaro" : "")}: lampeggia il {share * 100:0.0}% del riquadro peggiore");
                        if (share >= worst) (worst, where) = (share, $"{names[kind]}, {Params.Of(P.WavePlace).Options![place].ToLowerInvariant()}, altezza {size * 100:0}%");
                    }
            checks.That(worst < .25, $"Protezione dai lampi, fondo {(paper ? "chiaro" : "scuro")}: nel riquadro peggiore lampeggia il {worst * 100:0.0}% dei punti ({where}), il limite è 25%");
        }
        return checks.Result();

        static string Bad(List<string> list) => list.Count == 0 ? "" : ": NO per " + string.Join(", ", list);
    }

    /// <summary>
    /// Il livello letto dal mixer mentre suona il lettore interno, confrontato con ciò che il file contiene davvero in quell'istante.
    /// Qualche secondo di suono vero dagli altoparlanti.
    /// </summary>
    public static int Mixer(string wav, double from, double seconds)
    {
        var checks = new Checks();
        var envelope = Envelope.Analyze(wav);
        using var player = new AudioPlayer(() => { });
        using var meter = new SoundMeter([Process.GetCurrentProcess().ProcessName]);
        var sound = new Media.Sound();
        player.Open(wav);
        player.Seek(from);
        player.SetPlaying(true);
        double begun = Qpc.Now, found = 0, cost = 0;
        var samples = new List<(double Time, float Heard)>();
        while (Qpc.Now - begun < seconds)
        {
            double now = Qpc.Now;
            float level = meter.Read(now);
            sound.Hear(level, now);
            if (now - begun > 1) cost = Math.Max(cost, (Qpc.Now - now) * 1000);         // le prime chiamate comprendono la compilazione del codice
            if (level > 0 && found == 0) found = now - begun;
            if (now - begun > 2.5) samples.Add((player.PositionAt(now), sound.Recent[0].W));
            Thread.Sleep(8);
        }
        checks.That(found is > 0 and < 2.5, $"Canale del mixer trovato dopo {found:0.00} s");
        // Lo scarto di tempo che fa somigliare di più il livello ascoltato all'andamento del file.
        double best = -1, shift = 0;
        for (double s = -.25; s <= .2501; s += .01)
        {
            double score = Similar(samples.Select(x => (x.Heard, envelope.Bands(x.Time - s).W)).ToArray());
            if (score > best) (best, shift) = (score, s);
        }
        checks.That(best > .5, $"Le onde seguono il suono vero: somiglianza {best:0.00} su 1 con l'analisi del file");
        checks.That(Math.Abs(shift) <= .06, $"Ritardo delle onde sul suono: {shift * 1000:0} ms");
        checks.That(cost < 1, $"Lettura del livello: al massimo {cost:0.000} ms");
        return checks.Result();
    }

    /// <summary>
    /// Tutto il percorso di un brano strumentale ascoltato da un altro programma: titolo e posizione da Windows, livello dal mixer, onde nell'overlay.
    /// Il lettore è finto ma suona davvero, quindi si sa che cosa le onde dovrebbero mostrare. Non dice nulla su Spotify, che si prova a parte.
    /// </summary>
    public static unsafe int Instrumental(string wav)
    {
        var checks = new Checks();
        string folder = Path.Combine(Path.GetTempPath(), "strofa-prove-s" + Environment.ProcessId);
        var store = new Store(folder);
        store.Save(new Settings { Spotify = true, OnlineLyrics = false, Studio = new() { Visible = false }, Overlay = new() { X = 3000, Y = 800, Width = 1178, Height = 230 } });
        var envelope = Envelope.Analyze(wav);
        using var player = new AudioPlayer(() => { });
        player.Open(wav);
        player.Seek(40);
        var fake = new Sessions.FakePlayer();
        fake.Title("Brano strumentale", "Prove", 100);
        fake.Set(40, false);
        var app = new App(store, [Process.GetCurrentProcess().ProcessName], null, "Strofa · prova strumentale");
        double Turn(double seconds, Action<double>? each = null)
        {
            double until = Qpc.Now + seconds, longest = 0;
            Win32.Message message;
            while (Qpc.Now < until)
            {
                while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                longest = Math.Max(longest, app.Tick());
                each?.Invoke(Qpc.Now);
                Thread.Sleep(5);
            }
            return longest;
        }
        app.SetVisible(Output.OutputKind.Overlay, true);      // un avvio non riapre più le finestre da solo
        Turn(1.5);
        checks.That(app.Source?.Track?.Title == "Brano strumentale" && app.Song?.Lyrics.Lines.Length == 0, "Brano senza testo riconosciuto dal lettore esterno");
        player.SetPlaying(true); fake.Set(40, true);
        Turn(3);
        var samples = new List<(double Time, float Heard)>();
        int drawn = app.Overlay.Drawn;
        Turn(9, now => samples.Add((player.PositionAt(now), app.Frame(app.TimeAt(now)).Sound!.Recent[0].W)));
        double like = Similar(samples.Select(x => (x.Heard, envelope.Bands(x.Time).W)).ToArray());
        checks.That(like > .5 && samples.Max(x => x.Heard) - samples.Min(x => x.Heard) > .4, $"Le onde dell'overlay seguono il brano: somiglianza {like:0.00} su 1, da {samples.Min(x => x.Heard) * 100:0}% a {samples.Max(x => x.Heard) * 100:0}%");
        double pace = (app.Overlay.Drawn - drawn) / 9.0;
        checks.That(pace > 25, $"Overlay animato a {pace:0} fotogrammi al secondo");
        player.SetPlaying(false); fake.Set(fake.Truth(Qpc.Now), false);
        Turn(1);
        double wait = Turn(1);
        var after = app.Frame(app.TimeAt(Qpc.Now));
        checks.That(after.Life == 0, "In pausa la barra si abbassa, non resta congelata");
        checks.That(wait > 5, $"In pausa il programma dorme: prossimo risveglio tra {(wait > 1e6 ? "mai" : $"{wait:0} s")}");
        fake.Close();
        app.Quit();
        return checks.Result();
    }

    /// <summary>Le onde con un lettore vero, mentre l'utente ascolta: legge il livello dal mixer e non comanda nulla.</summary>
    public static int Live(string player, double seconds)
    {
        var checks = new Checks();
        using var session = new WindowsSession([player], () => { });
        using var meter = new SoundMeter([player]);
        session.Start();
        for (int i = 0; i < 60 && session.Track == null; i++) Thread.Sleep(50);
        Console.WriteLine($"brano di {session.Track?.Duration:0} s, in riproduzione: {session.Playing}");
        if (!session.Playing) return 3;
        var sound = new Media.Sound();
        var waves = new List<Vector4>(); var levels = new List<float>();
        double begun = Qpc.Now;
        int told = 0; float low = 1, high = 0, calm = 1, wild = 0;
        while (Qpc.Now - begun < seconds)
        {
            double now = Qpc.Now;
            float level = meter.Read(now);
            if (session.Playing) sound.Hear(level, now);              // come il programma: in pausa non ascolta
            if (now - begun > 4 && session.Playing) { levels.Add(level); waves.Add(sound.Recent[0]); }
            (low, high, calm, wild) = (Math.Min(low, level), Math.Max(high, level), Math.Min(calm, sound.Recent[0].W), Math.Max(wild, sound.Recent[0].W));
            if (now - begun > told + 1)
            {
                told++;
                Console.WriteLine($"{told,3} s  {(session.Playing ? "suona" : "pausa")} a {session.PositionAt(now),6:0.0} s  livello {low:0.00}-{high:0.00}  onde {calm:0.00}-{wild:0.00}{(meter.Connected ? "" : "  canale non trovato")}");
                (low, high, calm, wild) = (1, 0, 1, 0);
            }
            Thread.Sleep(8);
        }
        float At(IEnumerable<float> values, double share) { var order = values.Order().ToArray(); return order[(int)((order.Length - 1) * share)]; }
        var spans = waves.Select(w => w.W).Chunk(60).Select(c => c.Max() - c.Min()).ToArray();
        Console.WriteLine($"livello: da {At(levels, .05):0.00} a {At(levels, .95):0.00}; onde, 5% e 95%: bassi {At(waves.Select(w => w.X), .05):0.00}-{At(waves.Select(w => w.X), .95):0.00}, medi {At(waves.Select(w => w.Y), .05):0.00}-{At(waves.Select(w => w.Y), .95):0.00}, alti {At(waves.Select(w => w.Z), .05):0.00}-{At(waves.Select(w => w.Z), .95):0.00}");
        if (levels.Count < 400) { Console.WriteLine("nota   troppo poco ascolto per giudicare"); return 3; }
        checks.That(meter.Connected && levels.Max() > 0, "Livello del lettore letto dal mixer");
        checks.That(At(waves.Select(w => w.W), .95) - At(waves.Select(w => w.W), .05) > .4 && At(spans, .5) > .15, $"Le onde si muovono: da {At(waves.Select(w => w.W), .05) * 100:0}% a {At(waves.Select(w => w.W), .95) * 100:0}%, in mezzo secondo di solito {At(spans, .5) * 100:0}%");
        return checks.Result();
    }

    /// <summary>
    /// Brani veri, senza suonarli: dal file si ricava il livello che il mixer darebbe, un valore ogni centesimo di secondo, e lo si dà alle onde.
    /// L'altezza media di ogni tratto di tre secondi si confronta con quanto è forte quel tratto: forte deve voler dire alto, piano basso.
    /// Si misura il primo brano dopo l'avvio e un brano che ne segue un altro altrettanto forte, come capita con un lettore che pareggia i volumi.
    /// </summary>
    public static int Dynamics(string folder)
    {
        var checks = new Checks();
        Console.WriteLine("primo brano dopo l'avvio:");
        Dynamics(folder, false, checks);
        Console.WriteLine("dopo un altro brano:");
        Dynamics(folder, true, checks);
        return checks.Result();
    }

    static unsafe void Dynamics(string folder, bool following, Checks checks)
    {
        const int Piece = 300;
        var results = new System.Collections.Concurrent.ConcurrentBag<(double Like, double Loud, double Soft, double Move, double Gap)>();
        Parallel.ForEach(Directory.GetFiles(folder), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, path =>
        {
            var raw = new List<(float Level, float Power)>();
            var sound = new Media.Sound();
            using (var file = new AudioFile(path))
            {
                int hop = file.Rate / 100, filled = 0;
                float peak = 0, power = 0;
                while (file.Next())
                    for (int f = 0; f < file.Frames; f++)
                    {
                        for (int c = 0; c < file.Channels; c++) { float v = file.Data[f * file.Channels + c]; peak = Math.Max(peak, Math.Abs(v)); power += v * v / file.Channels; }
                        if (++filled < hop) continue;
                        raw.Add((Math.Min(1, peak), power / hop));
                        (filled, peak, power) = (0, 0, 0);
                    }
            }
            // Il mixer dà il massimo dell'ultimo decimo di secondo.
            for (int i = raw.Count - 1; i >= 0; i--) { float held = raw[i].Level; for (int k = 1; k < 10 && k <= i; k++) held = Math.Max(held, raw[i - k].Level); raw[i] = (held, raw[i].Power); }
            if (following) { for (int i = 0; i < raw.Count; i++) sound.Hear(raw[i].Level, 1000 + i / 100.0); sound.Clear(); }
            var heard = raw.Select((x, i) => { sound.Hear(x.Level, 9000 + i / 100.0); return (Height: sound.Recent[0].W, x.Power); }).ToArray();
            // L'altezza di un tratto è quella dei suoi picchi: tra l'uno e l'altro la barra ricade comunque.
            var pieces = heard.Skip(200).Chunk(Piece).Where(c => c.Length == Piece).Select(c => (Height: c.Chunk(50).Average(h => h.Max(x => x.Height)), Db: 10 * Math.Log10(Math.Max(1e-6, c.Average(x => x.Power))), Move: c.Chunk(50).Average(h => h.Max(x => x.Height) - h.Min(x => x.Height)))).ToArray();
            if (pieces.Length < 12) return;
            var order = pieces.OrderBy(p => p.Db).ToArray();
            int part = Math.Max(1, order.Length / 10);
            results.Add((Similar([.. pieces.Select(p => (p.Height, (float)p.Db))]), order[^part..].Average(p => p.Height), order[..part].Average(p => p.Height), pieces.Average(p => p.Move), order[^part..].Average(p => p.Db) - order[..part].Average(p => p.Db)));
        });
        // Dove il volume non cambia quasi mai non c'è niente da distinguere.
        var wide = results.Where(r => r.Gap >= 10).ToArray();
        double Middle(IEnumerable<double> v) { var o = v.Order().ToArray(); return o.Length == 0 ? 0 : o[o.Length / 2]; }
        Console.WriteLine($"{results.Count} brani; {wide.Length} con almeno 10 dB tra il decimo più forte e quello più piano");
        Console.WriteLine($"in questi: altezza {Middle(wide.Select(r => r.Loud)) * 100:0}% nei tratti forti e {Middle(wide.Select(r => r.Soft)) * 100:0}% in quelli piani; somiglianza tra altezza e volume {Middle(wide.Select(r => r.Like)):0.00} su 1, sotto 0,5 in {wide.Count(r => r.Like < .5)}");
        Console.WriteLine($"in tutti: in mezzo secondo si muovono del {Middle(results.Select(r => r.Move)) * 100:0}%");
        // Sul livello com'è davvero (il massimo di un decimo di secondo) la 0.9.1 arrivava a 0,78 e 0,68, con i tratti piani al 41% e al 60% di quelli forti.
        checks.That(Middle(wide.Select(r => r.Like)) > (following ? .75 : .68) && Middle(wide.Select(r => r.Soft)) < Middle(wide.Select(r => r.Loud)) * (following ? .33 : .45), "Forte vuol dire alto, piano vuol dire basso");
        checks.That(Middle(wide.Select(r => r.Soft)) < (following ? .4 : .5) * Middle(wide.Select(r => r.Loud)), "Un tratto piano sta ben sotto la metà di uno forte, o appena sotto se manca il paragone");
        checks.That(Middle(results.Select(r => r.Move)) > .3, "La barra resta viva");
    }

    static double Similar((float A, float B)[] pairs)
    {
        double a = pairs.Average(p => p.A), b = pairs.Average(p => p.B), top = 0, da = 0, db = 0;
        foreach (var (x, y) in pairs) { top += (x - a) * (y - b); da += (x - a) * (x - a); db += (y - b) * (y - b); }
        return top / Math.Sqrt(Math.Max(1e-9, da * db));
    }
}
