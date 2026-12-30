using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

static unsafe partial class Walls
{
    public static int Run(int part)
    {
        int failed = 0;
        var parts = new Action<Checks>[] { Rules, Life, Places, Thrift, Outside };
        for (int i = 0; i < parts.Length; i++)
        {
            if (part != 0 && part != i + 1) continue;
            var checks = new Checks();
            parts[i](checks);
            failed += checks.Result();
        }
        return failed;
    }

    static readonly RenderOptions Whole = new(true, false, true);
    const string Words = "[00:02.00]una frase inventata per la prova\n[00:08.00]un'altra frase più lunga della prima\n[00:14.00]la terza\n[00:20.00]e l'ultima\n";

    // ------------------------------------------------------------ 1: regole e immagini, senza finestre

    static void Rules(Checks checks)
    {
        var fresh = new Settings().Wallpaper;
        checks.That(fresh is { On: false, FrameRate: 30, Where: WallOn.Main, Cover: true, Words: true, Title: true, Dim: 0 } && fresh.Fade is >= .8f and <= 1.5f, "Alla prima installazione è spento; 30 fotogrammi, dissolvenza tra 0,8 e 1,5 secondi");

        Rect R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
        var area = R(0, 0, 1920, 1080);
        checks.That(!Surroundings.Covers([], area) && Surroundings.Covers([R(0, 0, 1920, 1080)], area) && Surroundings.Covers([R(-8, -8, 1928, 1088)], area) && !Surroundings.Covers([R(0, 0, 1900, 1080)], area), "Uno schermo è coperto da una finestra ingrandita, non da una quasi");
        checks.That(Surroundings.Covers([R(0, 0, 960, 1080), R(960, 0, 1920, 1080)], area) && !Surroundings.Covers([R(0, 0, 960, 1080), R(960, 0, 1920, 900)], area) && Surroundings.Covers([R(0, 0, 961, 541), R(959, 0, 1920, 541), R(0, 540, 1920, 1080)], area), "Due o tre finestre affiancate lo coprono solo se insieme non lasciano buchi");
        checks.That(!Surroundings.Covers([R(2000, 0, 3920, 1080)], area), "Una finestra su un altro schermo non conta");

        const uint App = 0x14CF0000, Bare = 0x94000000, Layered = 0x80000, Through = 0x20, Composed = 0x200000, Tool = 0x80;
        checks.That(Surroundings.Solid(0x100, App, false) && Surroundings.Solid(Composed | 0x100, App, false) && Surroundings.Solid(Composed | Layered | 0x100, App, true) && Surroundings.Solid(Composed, Bare, false) && Surroundings.Solid(8, Bare, false),
            "Coprono: programmi normali, quelli a strati ma opachi, un browser a schermo intero, un gioco senza bordi");
        checks.That(!Surroundings.Solid(Layered | Through | Composed | Tool, Bare, true) && !Surroundings.Solid(Layered | Composed, Bare, true) && !Surroundings.Solid(Layered, App, false) && !Surroundings.Solid(Composed | Tool | 8, Bare, false),
            "Non coprono: overlay, finestre traslucide, pannelli trasparenti sempre in primo piano");

        using var gpu = new Gpu(); using var text = new TextEngine();
        using var plain = new SceneRenderer(gpu, text); using var own = new SceneRenderer(gpu, text);
        const int W = 960, H = 540;
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var picture = new byte[128 * 128 * 4];
        for (int i = 0; i < picture.Length; i += 4) (picture[i], picture[i + 1], picture[i + 2], picture[i + 3]) = ((byte)(i / 4 % 128 * 2), (byte)(i / 512 * 1.5), 190, 255);
        using var art = gpu.CreateImage(picture, 128, 128);
        var lyrics = Lrc.Parse(Words);
        byte[] Draw(SceneRenderer renderer, Show? show, double time, Ambient? ambient, Texture? cover = null)
        {
            renderer.Render(new FrameInput(show, time, cover ?? art, null, .4f, Quality.Of(new Settings())) { Own = ambient }, target.Target, W, H, Whole);
            return gpu.Read(target);
        }
        Ambient Plain(double t) => new(t, t, 0, 1, 1, 1, new(0, 0, 1, 1));

        // La scheda video, sotto carico, in qualche caso arrotonda in modo diverso due disegni identici. Quanto, lo dice il visualizzatore confrontato con sé stesso.
        if (Environment.GetEnvironmentVariable("STROFA_RIPETI") is { } times)
        {
            var again = new Show(new Track("sfondo", "Titolo", "Artista", 60), lyrics, new Variant { Mode = GenerationMode.Hybrid, Style = "Dark Aesthetic", Seed = 3 });
            var first = Draw(plain, again, 9.5, null); int self = 0, other = 0, peak = 0;
            for (int i = 0; i < int.Parse(times); i++)
            {
                plain.Forget(); own.Forget();             // testo e superfici si rifanno da capo, come in due finestre diverse
                var one = Draw(plain, again, 9.5, null); var two = Draw(own, again, 9.5, Plain(9.5));
                if (Differs(first, one) > 0) self++;
                if (Differs(first, two) > 0) other++;
                for (int k = 0; k < one.Length; k++) peak = Math.Max(peak, Math.Max(Math.Abs(one[k] - first[k]), Math.Abs(two[k] - first[k])));
            }
            Console.WriteLine($"su {times} disegni uguali: visualizzatore diverso da sé {self} volte, sfondo diverso dal visualizzatore {other}, al massimo {peak} livelli su 255");
            return;
        }

        // Con le impostazioni di serie lo sfondo è la stessa immagine del visualizzatore, punto per punto.
        double most = 0; string where = ""; int seen = 0;
        foreach (var style in StyleLibrary.All)
            foreach (ulong seed in new ulong[] { 3, 11 })
            {
                var show = new Show(new Track("sfondo", "Titolo", "Artista", 60), lyrics, new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = seed });
                foreach (double time in new[] { 1.0, 9.5, 17 })
                {
                    double off = Differs(Draw(plain, show, time, null), Draw(own, show, time, Plain(time)));
                    seen++; if (off > 0) { File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "strofa-diverso-a.bin"), Draw(plain, show, time, null)); File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "strofa-diverso-b.bin"), Draw(own, show, time, Plain(time))); } if (off > 0) Console.WriteLine($"       {style.Name}, seme {seed}, a {time} s: {off:0.0000}, massimo {Draw(plain, show, time, null).Zip(Draw(own, show, time, Plain(time))).Max(p => Math.Abs(p.First - p.Second))}");
                    if (off > most) (most, where) = (off, $"{style.Name}, seme {seed}, a {time} s");
                }
            }
        checks.That(most == 0, $"{seen} istanti di {StyleLibrary.All.Count()} stili: con le impostazioni di serie è identico al visualizzatore ({(most == 0 ? "nessun punto diverso" : $"differenza {most:0.000} con {where}")})");

        var scene = new Show(new Track("sfondo", "Titolo", "Artista", 60), lyrics, new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 7 });
        var normal = Draw(own, scene, 9.5, Plain(9.5));
        double Moved(Ambient a) => Differs(normal, Draw(own, scene, 9.5, a));
        checks.That(Average(Draw(own, scene, 9.5, Plain(9.5) with { Light = .4f })) < Average(normal) * .95, "La luminosità scurisce lo sfondo");
        checks.That(Moved(Plain(9.5) with { Zoom = 1.4f }) > .2 && Moved(Plain(9.5) with { Zoom = .7f }) > .2, "Il testo si può ingrandire e rimpicciolire");
        checks.That(Moved(Plain(9.5) with { Room = new(.25f, 0, .75f, 1) }) > .2, "Lasciando libera una zona, copertina e testo si spostano");
        // Nella zona lasciata alle icone resta solo lo sfondo: lì l'immagine è la stessa con e senza testo, titolo e copertina.
        double busiest = 0; string notes = "";
        foreach (var (free, x0, y0, x1, y1) in new (Vector4, float, float, float, float)[] { (new(.2f, 0, .8f, 1), 0, 0, .2f, 1), (new(0, 0, .8f, 1), .8f, 0, 1, 1), (new(0, .2f, 1, .8f), 0, 0, 1, .2f), (new(0, 0, 1, .8f), 0, .8f, 1, 1) })
            foreach (var time in new[] { 5.0, 9.5 })
            {
                var bare = new Patch(); bare.Set(P.Prop, 0); bare.Set(P.PropText, 0); bare.Set(P.WaveWhen, 2);
                var (with, without) = (Draw(own, scene, time, Plain(time) with { Room = free }), Draw(plain, scene.Twin(bare, false, false), time, Plain(time) with { Room = free }));
                double sum = 0; int n = 0;
                for (int y = (int)(y0 * H); y < (int)(y1 * H); y++) for (int x = (int)(x0 * W); x < (int)(x1 * W); x++) { int i = (y * W + x) * 4; for (int c = 0; c < 3; c++) sum += Math.Abs(with[i + c] - without[i + c]); n += 3; }
                busiest = Math.Max(busiest, sum / n); notes += $"{free.X:0.0},{free.Y:0.0} a {time}: {sum / n:0.00}  ";
                if (Environment.GetEnvironmentVariable("STROFA_FOTO") is { } folder0) { Png.Write(Path.Combine(folder0, $"zona-{free.X}-{free.Y}-{time}-con.png"), with, W, H); Png.Write(Path.Combine(folder0, $"zona-{free.X}-{free.Y}-{time}-senza.png"), without, W, H); }
            }
        Console.WriteLine("       " + notes);
        checks.That(busiest < 1, $"La zona lasciata alle icone resta sgombra: {busiest:0.00} livelli su 255 tra con e senza testo e copertina");

        // Una scena finita: niente testo, copertina ferma al suo posto, tutto il resto che si muove.
        var (rested, later) = (Draw(own, scene, 9.5, Plain(9.5) with { Rest = 1 }), Draw(own, scene, 9.5, Plain(9.5) with { Rest = 1, Air = 12.5 }));
        var silent = Draw(plain, Show.Rested(new Track("", scene.Title, scene.Artist, 60), scene.LookAt(9.5), scene.Seed, true), 9.5, Plain(9.5) with { Rest = 1 });
        checks.That(Differs(normal, rested) > .2 && Differs(rested, silent) < .02, $"A brano finito il testo non c'è più ({Differs(normal, rested):0.00} e {Differs(rested, silent):0.00})");
        checks.That(Differs(rested, later) > .1, "E gli effetti continuano a muoversi");
        checks.That(Differs(Draw(own, scene, 9.5, Plain(9.5) with { Rest = 1, Air = 1e5 }), Draw(own, scene, 9.5, Plain(9.5) with { Rest = 1, Air = 1e5 + 2 })) > .05, "Anche dopo più di un giorno di effetti");

        // La scena salvata e ripresa al prossimo avvio è la stessa.
        double worst = 0; where = "";
        foreach (var style in StyleLibrary.All)
        {
            var show = new Show(new Track("sfondo", "Titolo", "Artista", 60), lyrics, new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 5 });
            var last = new LastScene { Title = "Titolo", Artist = "Artista", Duration = 60, Time = 9.5, Seed = show.Seed, Sung = show.Sung, Look = show.LookAt(9.5).ToPatch() };
            var back = Show.Rested(new Track("", last.Title, last.Artist, last.Duration), Look.Default.With(last.Look), last.Seed, last.Sung);
            double off = Differs(Draw(plain, show.Twin(new Patch(), true, true), 9.5, Plain(9.5) with { Rest = 1 }), Draw(own, back.Twin(new Patch(), true, true), 9.5, Plain(9.5) with { Rest = 1 }));
            if (off > worst) (worst, where) = (off, style.Name);
        }
        checks.That(worst < .6, $"La scena ripresa da disco è quella lasciata: differenza massima {worst:0.00} livelli su 255{(worst > 0 ? " con " + where : "")}");

        string folder = Path.Combine(Path.GetTempPath(), "strofa-prove-w-disco" + Environment.ProcessId);
        var store = new Store(folder);
        checks.That(store.LoadScene() == null, "Senza una scena salvata non se ne inventa una");
        store.SaveScene(new LastScene { Title = "Titolo", Time = 9.5, Seed = 77, Look = scene.LookAt(9.5).ToPatch(), CoverWidth = 128, CoverHeight = 128 });
        store.SaveSceneCover(new PixelImage(picture, 128, 128));
        checks.That(store.LoadScene() is { Title: "Titolo", Seed: 77, CoverWidth: 128 } && store.LoadSceneCover(128, 128)?.Bgra.AsSpan().SequenceEqual(picture) == true && store.LoadSceneCover(64, 128) == null, "Scritta e riletta, copertina compresa; una copertina di misura diversa si scarta");
        foreach (var file in Directory.GetFiles(folder, "sfondo*")) File.WriteAllText(file, "{ rotto");
        checks.That(store.LoadScene() == null, "Un file rovinato non ferma l'avvio");
        Directory.Delete(folder, true);
    }

    // ------------------------------------------------------------ 2: la vita di una scena

    static void Life(Checks checks)
    {
        using var rig = new Rig("vita");
        var (app, wall) = (rig.App, rig.Wall);
        string songs = Path.Combine(rig.Folder, "brani"), a = Track(songs, "Alfa", Red, 14), b = Track(songs, "Beta", Blue, 14), c = Track(songs, "Gamma", Green, 14);

        checks.That(wall.State == WallState.Off && !app.Settings.Wallpaper.On, "Al primo avvio è spento");
        rig.On();
        checks.That(wall.State == WallState.On && wall.Count.Panes == 1, $"Un comando lo accende: {wall.About}, {wall.Layout}");
        checks.That(app.Find(OutputKind.Visualizer) == null && app.Studio == null, "Non apre altre finestre");
        rig.Turn(1);
        var idle = wall.Picture(); rig.Turn(1.5);
        checks.That(wall.Now.Show == null && Average(idle) > 1 && Differs(idle, wall.Picture()) > .02, $"Mai ascoltato nulla: un ambiente neutro che si muove, luce media {Average(idle):0} su 255");

        app.OpenAudio(a);
        bool black = false; float mixes = 0; int steps = 0; float before = 0; double jump = 0;
        rig.Until(() => wall.Now.Show != null);
        rig.Until(() => { float mix = wall.Now.Mix; if (mix is > 0 and < 1) steps++; jump = Math.Max(jump, mix - before); before = mix; mixes = Math.Max(mixes, mix); black |= Average(wall.Picture()) < 1; return !wall.Now.Changing; });
        checks.That(steps > 10 && jump < .25 && !black, $"Comincia un brano: la scena entra in dissolvenza, {steps} passi, mai nera");
        var red = Tint(wall.Picture());
        checks.That(red.X > red.Z * 1.3f, $"I colori sono quelli della copertina rossa ({red.X:0}, {red.Y:0}, {red.Z:0})");
        checks.That(wall.Now.Seed == app.Show!.Seed && Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "Stessa composizione del visualizzatore, stessa posizione nel brano");
        app.Player.Seek(5); rig.Turn(.3);
        checks.That(Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05 && wall.Now is { Still: 0, Changing: false }, "Dopo uno spostamento il testo è subito al punto giusto, senza cambiare scena");

        // Pausa.
        var seed = wall.Now.Seed;
        app.TogglePlay(); rig.Turn(.8);
        var (held, air) = (wall.Now.Time, wall.Now.Air);
        var still = wall.Picture(); rig.Turn(1.5);
        var after = wall.Picture();
        checks.That(wall.Now.Time == held && wall.Now.Still == 0 && wall.Now.Seed == seed, $"In pausa il testo resta fermo a {held:0.00} s e la scena è la stessa");
        checks.That(wall.Now.Air > air + 1.2 && Differs(still, after) > .02, $"Gli effetti continuano: differenza {Differs(still, after):0.00} in un secondo e mezzo");
        app.TogglePlay(); rig.Turn(.3);
        checks.That(wall.Now.Seed == seed && Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "Alla ripresa continua da lì");

        // Fine.
        app.Player.Seek(13.2); rig.Turn(.2);
        var words = wall.Now;
        rig.Until(() => wall.Now.Still >= 1, 5);
        checks.That(!app.Player.Playing && wall.Now is { Still: 1 } now && now.Seed == seed && now.Show == words.Show, "Finito il brano il testo svanisce e la scena resta quella");
        var end = wall.Picture(); rig.Turn(2);
        var ends = wall.Picture();
        checks.That(Tint(ends) is var tint && tint.X > tint.Z * 1.3f && Differs(end, ends) > .02 && wall.State == WallState.On, "Copertina e colori dell'ultimo brano, con gli effetti in movimento");
        app.Player.Close(); rig.Turn(1.5);
        checks.That(app.Song == null && wall.Now.Seed == seed && Differs(ends, wall.Picture()) < 30 && Tint(wall.Picture()).X > Tint(wall.Picture()).Z * 1.3f, "Chiuso il lettore, la scena è ancora lì");
        int written = Directory.GetFiles(rig.Folder, "sfondo*").Length;
        checks.That(written >= 2, "L'ultima scena è su disco");

        // Ore senza musica, accelerate: dopo due ore di effetti l'orologio riparte dentro una dissolvenza.
        rig.S.Speed = 1500; int turns = 0; double last = 0, sharpest = 0; float dimmest = 255;
        for (int i = 0; i < 90; i++) { rig.Turn(.2); var n = wall.Now; if (n.Air < last) turns++; last = n.Air; dimmest = Math.Min(dimmest, (float)Average(wall.Picture())); sharpest = Math.Max(sharpest, n.Air); }
        rig.S.Speed = 1; rig.Turn(1.5);
        checks.That(turns >= 2 && sharpest < 12000 && dimmest > 1 && wall.Now.Seed == seed && Tint(wall.Picture()).X > Tint(wall.Picture()).Z * 1.3f, $"Circa sette ore di effetti in 18 secondi: scena uguale, mai nera, orologio ripartito {turns} volte");

        // Cambi rapidi: resta solo l'ultimo.
        foreach (var path in new[] { b, c, a, b, c }) { app.OpenAudio(path); rig.Turn(.12); }
        rig.Until(() => wall.Now.Show?.Title == "Gamma" && !wall.Now.Changing);
        rig.Turn(.8);
        var green = Tint(wall.Picture());
        checks.That(wall.Now.Show?.Title == "Gamma" && wall.Now.Seed == app.Show!.Seed && green.Y > green.X * 1.2f && green.Y > green.Z * 1.2f, $"Cinque brani in mezzo secondo: alla fine c'è solo l'ultimo, con i suoi colori ({green.X:0}, {green.Y:0}, {green.Z:0})");
        checks.That(Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "E il testo è al punto giusto");
        // Un cambio a metà dissolvenza riparte da ciò che si vede, senza salti.
        app.OpenAudio(a); rig.Until(() => wall.Now.Show?.Title == "Alfa" && wall.Now.Mix > .4);
        var mid = wall.Picture();
        app.OpenAudio(b); rig.Until(() => wall.Now.Show?.Title == "Beta");
        double leap = Differs(mid, wall.Picture()), whole = 0;
        rig.Until(() => !wall.Now.Changing); whole = Differs(mid, wall.Picture());
        checks.That(leap < whole * .5, $"Interrotta a metà, la dissolvenza riparte da ciò che si vede: {leap:0.0} livelli di differenza contro {whole:0.0} a fine passaggio");

        // Configurazione salvata.
        app.OpenAudio(c); rig.Until(() => wall.Now.Show?.Title == "Gamma" && !wall.Now.Changing);
        app.KeepSong(app.Song!); var kept = app.Show!.Seed; var look = app.Show.LookAt(5).ToPatch().Values.OrderBy(v => v.Key).ToArray();
        app.OpenAudio(a); rig.Until(() => wall.Now.Show?.Title == "Alfa");
        app.OpenAudio(c); rig.Until(() => wall.Now.Show?.Title == "Gamma" && !wall.Now.Changing);
        checks.That(wall.Now.Seed == kept && wall.Now.Show!.LookAt(5).ToPatch().Values.OrderBy(v => v.Key).SequenceEqual(look), "Un brano con la configurazione salvata torna identico");

        // Ciò che non deve cambiare la scena.
        seed = wall.Now.Seed;
        app.SetStudio(true, hidden: true); rig.Turn(.3);
        app.SetVisible(OutputKind.Overlay, true); rig.Turn(.3);
        bool same = wall.Now.Seed == seed && !wall.Now.Changing;
        app.SetVisible(OutputKind.Overlay, false); app.SetStudio(false); rig.Turn(.3);
        checks.That(same && wall.Now.Seed == seed && !wall.Now.Changing, "Aprire e chiudere editor e overlay non cambia la scena");
        app.Song!.Change(() => app.Song.Active.Look.Set(P.Backdrop, 1)); rig.Turn(.4);
        checks.That(wall.Now.Show!.Base.Pick(P.Backdrop) == app.Show!.Base.Pick(P.Backdrop) && !wall.Now.Changing, "Una modifica fatta nell'editor si vede subito anche sul desktop");

        // Sospeso e ripreso a mano.
        wall.Hold(true);
        rig.Until(() => wall.Now.Still >= 1); rig.Turn(.5);
        var frozen = wall.Frames; rig.Turn(1.2);
        checks.That(wall.State == WallState.Paused && wall.Frames == frozen, "Sospeso: l'immagine resta senza testo e non si disegna più nulla");
        wall.Hold(false); rig.Turn(1);
        checks.That(wall.State == WallState.On && wall.Frames > frozen + 5 && wall.Now.Still == 0 && Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "Ripreso: torna il testo, al punto in cui è adesso il brano");

        // Preferenze.
        var full = wall.Picture(0, true);
        rig.S.Dim = .6f; wall.Changed(); rig.Turn(.2); var dimmed = wall.Picture(0, true);
        var (t0, t1) = (Vector3.Normalize(Tint(full)), Vector3.Normalize(Tint(dimmed)));
        checks.That(Average(dimmed) < Average(full) * .55 && Vector3.Distance(t0, t1) < .08f, $"Attenuato del 60%: luce da {Average(full):0} a {Average(dimmed):0}, stessi colori");
        rig.S.Dim = 0; rig.S.Words = rig.S.Title = rig.S.Cover = false; wall.Changed(); rig.Turn(.2);
        checks.That(wall.Now.Show!.Lyrics.Lines.Length == 0 || wall.Now.Show.LookAt(5).Pick(P.Prop) == 0, "Testo, titolo e copertina si tolgono solo dallo sfondo");
        checks.That(app.Show!.Lyrics.Lines.Length > 0 && !wall.Now.Changing, "Il visualizzatore li ha ancora, e la scena è la stessa");
        rig.S.Words = rig.S.Title = rig.S.Cover = true; wall.Changed();

        // Spento, riacceso, riavviato.
        var window = Children(rig.Shell).ToArray();
        wall.Set(false); rig.Turn(.3);
        checks.That(window.Length == 1 && !Children(rig.Shell).Any() && wall.State == WallState.Off && !rig.Store.LoadSettings().Wallpaper.On, "Spento: la finestra sparisce subito dal desktop");
        checks.That(app.Song != null && app.Player.Playing, "La musica e il resto continuano");
        wall.Set(true); rig.Until(() => wall.State == WallState.On); app.Player.Seek(3); rig.Turn(3.5);
        seed = wall.Now.Seed; string title = wall.Now.Show!.Title;
        rig.Restart();
        checks.That(rig.Store.LoadSettings().Wallpaper.On, "Chiudendo Strofa la preferenza resta accesa");
        checks.That(!Children(rig.Shell).Any(), "E il desktop torna com'era");
        rig.App.Start(false, false, true); rig.Until(() => rig.Wall.State == WallState.On); rig.Turn(.8);
        checks.That(rig.App.Studio == null && rig.Wall.State == WallState.On, "Avviato in area di notifica: nessun pannello, lo sfondo è tornato");
        var restored = rig.Wall.Picture();
        checks.That(rig.Wall.Now.Seed == seed && rig.Wall.Now.Show?.Title == title && rig.Wall.Now is { Still: 1, Art: not null } && Tint(restored) is var g && g.Y > g.X, "Con l'ultima scena dell'altra volta, copertina compresa");
    }

    static IEnumerable<nint> Children(Shell shell)
    {
        var found = new List<nint>();
        shell.Do(() => { for (nint at = GetWindow(shell.Parent, 5); at != 0; at = GetWindow(at, 2)) if (ClassOf(at) == "Strofa.Sfondo") found.Add(at); });
        return found;
    }

    /// <summary>Le classi dei figli del desktop, dalla più vicina a chi guarda.</summary>
    static string Order(Shell shell)
    {
        var found = new List<string>();
        shell.Do(() => { for (nint at = GetWindow(shell.Desktop, 5); at != 0; at = GetWindow(at, 2)) found.Add(ClassOf(at)); });
        return string.Join(" › ", found);
    }

    // ------------------------------------------------------------ 3: schermi e desktop

    static void Places(Checks checks)
    {
        using var rig = new Rig("schermi");
        var (app, wall) = (rig.App, rig.Wall);
        string songs = Path.Combine(rig.Folder, "brani"), a = Track(songs, "Alfa", Red, 60);
        Display main = Fake("uno", 0, 0, 1280, 720, true, 165), twin = Fake("due", 1280, 0, 1280, 720), tall = Fake("tre", 2560, -200, 540, 960), big = Fake("quattro", 1280, 0, 1600, 900);
        rig.Screens = [main, tall];
        Displays.Forget();
        app.OpenAudio(a);
        rig.On(); rig.Turn(1.5);
        Rect[] Where() { var places = new List<Rect>(); foreach (nint child in Children(rig.Shell)) { Rect r; Win32.GetWindowRect(child, &r); places.Add(r); } return [.. places.OrderBy(p => p.Left)]; }
        bool On(params Display[] wanted) => Where() is var places && places.Length == wanted.Length && places.Zip(wanted.OrderBy(w => w.Area.Left)).All(p => (p.First.Left, p.First.Top, p.First.Right, p.First.Bottom) == (p.Second.Area.Left, p.Second.Area.Top, p.Second.Area.Right, p.Second.Area.Bottom));
        void Choose(WallOn where, string? screen = null, bool wide = false) { (rig.S.Where, rig.S.Screen, rig.S.Wide) = (where, screen, wide); wall.Changed(); rig.Until(() => wall.State != WallState.Waiting, 2); rig.Turn(.2); }
        void Plug(params Display[] screens) { rig.Screens = [.. screens]; rig.Say(Win32.WM_DISPLAYCHANGE); rig.Turn(.8); }

        checks.That(On(main), "Di serie sta solo sullo schermo principale");
        checks.That(Order(rig.Shell).StartsWith("SHELLDLL_DefView › Strofa.Sfondo › WorkerW"), "Dietro alle icone, davanti allo sfondo di Windows: " + Order(rig.Shell));
        Choose(WallOn.Second); checks.That(On(tall) && wall.Picture().Length == 540 * 960 * 4, "Solo sul secondario, verticale, alla sua misura");
        Choose(WallOn.One, "tre"); checks.That(On(tall), "Su uno preciso");
        Choose(WallOn.All); checks.That(On(main, tall) && wall.Count is { Canvases: 2, Panes: 2 }, "Su tutti, ognuno con la sua misura");
        var seed = wall.Now.Seed;
        checks.That(seed == app.Show!.Seed && !wall.Now.Changing, "Cambiare schermo non cambia la scena");
        Choose(WallOn.All, wide: true); checks.That(On(main, tall) && wall.Count is { Canvases: 1, Panes: 2 } && wall.Picture().Length == (2560 + 540) * 960 * 4, "Panoramico: una sola immagine distesa su tutti");
        Choose(WallOn.All);

        Plug(main, tall, twin with { Area = twin.Area }); checks.That(On(main, twin, tall) && wall.Count is { Canvases: 2, Panes: 3 }, "Collegato un terzo schermo: lo sfondo arriva anche lì, e due schermi uguali condividono il disegno");
        Plug(main, twin); checks.That(On(main, twin) && wall.Count is { Canvases: 1, Panes: 2 } && wall.Now.Seed == seed, "Scollegato uno: gli altri continuano con la stessa scena");
        Choose(WallOn.One, "due"); Plug(main);
        checks.That(!Where().Any() && wall.State == WallState.Waiting && wall.On && wall.About.Contains("schermo scelto"), "Scollegato lo schermo scelto: aspetta, e lo dice, senza spostarsi altrove");
        double wait = app.Tick();
        Plug(main, twin with { Id = "due" }); checks.That(On(twin) && wall.State == WallState.On, "Ricollegato, riprende da solo");
        Choose(WallOn.Main); Plug(main with { Primary = false }, twin with { Primary = true });
        checks.That(On(twin), "Cambia lo schermo principale: lo segue");
        Plug(main with { Primary = false }, big with { Primary = true });
        checks.That(On(big) && wall.Picture().Length == 1600 * 900 * 4 && wall.Now.Seed == seed, "Cambia la risoluzione: si ridisegna alla misura nuova, stessa scena");
        Plug(main, tall); rig.Turn(.5);
        checks.That(On(main), "Tornano gli schermi di prima");

        // Il desktop cambia sotto.
        rig.Shell.Do(() => Win32.SetWindowPos(Children0(rig.Shell.Desktop), 1, 0, 0, 0, 0, 0x13));
        bool below = !Order(rig.Shell).StartsWith("SHELLDLL_DefView › Strofa.Sfondo"); rig.Turn(1.6);
        checks.That(below && Order(rig.Shell).StartsWith("SHELLDLL_DefView › Strofa.Sfondo › WorkerW"), "Se Windows riordina le finestre del desktop, torna al suo posto da solo");
        rig.Shell.Crash();
        rig.Until(() => wall.State == WallState.Waiting, 3);
        checks.That(wall.On && wall.State == WallState.Waiting, "Esplora risorse sparisce: lo sfondo aspetta");
        rig.Turn(2.2); rig.Shell.Return();
        checks.That(rig.Until(() => wall.State == WallState.On, 4) && On(main) && wall.Now.Seed == seed, "Quando torna, lo sfondo torna con la stessa scena");
        rig.Turn(.8);
        checks.That(Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "E il testo è al punto giusto");

        // Scheda video riavviata.
        app.RecoverDevice(); rig.Until(() => wall.State == WallState.On); rig.Turn(1);
        var tint = Tint(wall.Picture());
        checks.That(wall.State == WallState.On && wall.Now.Seed == seed && wall.Now.Art != null && tint.X > tint.Z * 1.3f, "La scheda video si riavvia: la scena torna con la sua copertina");
        rig.App.Player.Close(); rig.Turn(2);
        app.RecoverDevice(); rig.Until(() => wall.State == WallState.On); rig.Turn(.5);
        tint = Tint(wall.Picture());
        checks.That(wall.Now.Seed == seed && wall.Now.Art != null && tint.X > tint.Z * 1.3f, "Anche a brano finito");

        // Un altro programma vuole lo stesso posto e non smette.
        bool fighting = true;
        var rival = new Thread(() => { while (fighting) { rig.Shell.Do(() => { nint ours = Children0(rig.Shell.Desktop); if (ours != 0) Win32.SetWindowPos(ours, 1, 0, 0, 0, 0, 0x13); }); Thread.Sleep(40); } });
        rival.Start();
        bool quit = rig.Until(() => !wall.On, 70);
        fighting = false; rival.Join();
        checks.That(quit && app.Notice?.Text.Contains("Wallpaper disattivato") == true && !Where().Any(), "Se il posto dietro alle icone è conteso si spegne da solo e lo dice");
        checks.That(app.Settings.Wallpaper.On == false, "E non riprova al prossimo avvio");
    }

    static nint Children0(nint desktop) { for (nint at = GetWindow(desktop, 5); at != 0; at = GetWindow(at, 2)) if (ClassOf(at) == "Strofa.Sfondo") return at; return 0; }

    // ------------------------------------------------------------ 4: risparmio

    static void Thrift(Checks checks)
    {
        Wallpaper.SleepsAfter = 1.5;
        using var rig = new Rig("risparmio", merged: false);
        var (app, wall) = (rig.App, rig.Wall);
        string songs = Path.Combine(rig.Folder, "brani"), a = Track(songs, "Alfa", Red, 90);
        Display main = Fake("uno", 0, 0, 1280, 720, true, 60), side = Fake("due", 1280, 0, 960, 540, false, 60);
        rig.Screens = [main, side]; Displays.Forget();
        rig.S.Where = WallOn.All;
        app.OpenAudio(a);
        rig.On(); rig.Turn(2);
        checks.That(wall.State == WallState.On && wall.Layout.Contains("sua"), "Funziona anche con il desktop di Windows 11 23H2 e precedenti: " + wall.Layout);

        foreach (var (limit, least, most) in new[] { (15, 13.0, 16.0), (30, 26, 31.5), (60, 50, 62) })
        {
            rig.S.FrameRate = limit; wall.Changed(); rig.Turn(.3);
            double got = rig.Rate(2);
            checks.That(got >= least && got <= most, $"Limite {limit}: {got:0.0} fotogrammi al secondo");
        }
        rig.S.FrameRate = 30; wall.Changed();
        List<Rect> windows = [];
        Surroundings.PretendWindows = () => windows;
        windows = [main.Area]; rig.Turn(.8);
        checks.That(wall.State == WallState.On && wall.Count.Panes == 2, "Coperto il primo schermo, il secondo continua");
        var seed = wall.Now.Seed;
        windows = [main.Area, side.Area]; rig.Turn(.8);
        int frames = wall.Frames; int turns = app.Turns; rig.Turn(2);
        checks.That(wall.State == WallState.Asleep && wall.Frames == frames, "Coperti tutti e due: nessun fotogramma");
        double air = wall.Now.Air; rig.Turn(.5);
        checks.That(wall.Now.Air == air, "Nemmeno gli effetti avanzano per niente");
        windows = []; double at = Qpc.Now; rig.Until(() => wall.Frames > frames, 2);
        double woke = (Qpc.Now - at) * 1000;
        checks.That(woke < 330 && wall.Now.Seed == seed && Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, $"Torna visibile: ridisegna entro {woke:0} ms, dal punto giusto del brano e con la stessa scena");
        rig.S.WhenCovered = false; wall.Changed(); windows = [main.Area, side.Area]; rig.Turn(.6);
        checks.That(wall.State == WallState.On && rig.Rate(.6) > 20, "Tolta l'opzione, continua anche coperto");
        rig.S.WhenCovered = true; windows = []; wall.Changed();

        Surroundings.PretendGame = true; rig.Turn(.7);
        checks.That(wall.State == WallState.On, "Un programma a schermo intero non lo ferma ovunque, se non lo si chiede");
        rig.S.WhenGaming = true; wall.Changed(); rig.Turn(.7); frames = wall.Frames; rig.Turn(1);
        checks.That(wall.State == WallState.Asleep && wall.Frames == frames && wall.About.Contains("schermo intero") && wall.Brief == "Sospeso", "Chiesto: si ferma su tutti gli schermi, e lo dice");
        Surroundings.PretendGame = false; rig.Turn(.8);
        checks.That(wall.State == WallState.On && wall.Frames > frames + 5, "Chiuso il programma, riparte");

        Surroundings.PretendBattery = true; rig.Turn(.8);
        checks.That(wall.Count is { Frugal: true, Rate: 15 } && rig.Rate(1.5) < 16.5 && Quality.Automatic == QualityProfile.Medium, "A batteria: 15 fotogrammi e qualità ridotta, anche per «Automatico»");
        Surroundings.PretendBattery = false; rig.Turn(.8);
        checks.That(wall.Count is { Frugal: false, Rate: 30 }, "Di nuovo in carica, torna com'era");
        rig.S.Saver = true; wall.Changed(); rig.Turn(.3);
        checks.That(wall.Count is { Frugal: true, Rate: 15 }, "Il risparmio si può chiedere sempre");
        rig.S.Saver = false; wall.Changed();
        Surroundings.PretendIdle = 1000; rig.Turn(.8);
        checks.That(wall.Count.Rate == 30, "Con la musica il testo resta fluido anche se nessuno tocca il PC");
        app.TogglePlay(); rig.Turn(.8);
        checks.That(wall.Count.Rate == 15, "Senza musica e senza nessuno al PC, 15 fotogrammi");
        Surroundings.PretendIdle = 0; rig.Turn(.8);
        checks.That(wall.Count.Rate == 30, "Al primo tocco torna a 30");
        app.TogglePlay();

        wall.SetLocked(true); rig.Turn(.3); frames = wall.Frames; rig.Turn(1);
        checks.That(wall.State == WallState.Asleep && wall.Frames == frames, "Sessione bloccata: fermo");
        checks.That(rig.Until(() => wall.Asleep, 3), "E la memoria della scheda video è libera");
        wall.SetLocked(false); rig.Turn(.5);
        checks.That(wall.State == WallState.On && wall.Frames > frames && wall.Now.Seed == seed, "Sbloccata: riparte con la stessa scena");
        wall.SetDark(true); rig.Turn(.3); frames = wall.Frames; rig.Turn(1);
        checks.That(wall.Frames == frames, "Schermi spenti: fermo");
        wall.Woken(); rig.Turn(.6);
        checks.That(wall.State == WallState.On && wall.Frames > frames && Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "Riattivato il PC: riparte dal punto giusto");

        // A riposo il programma dorme davvero: si contano i giri del ciclo, non si chiede al programma.
        wall.Hold(true); app.TogglePlay(); rig.Until(() => wall.Now.Still >= 1); rig.Turn(.2);
        var held = wall.Picture();
        checks.That(rig.Until(() => wall.Asleep, 3), "Sospeso: dopo un po' rende la memoria della scheda video");
        rig.Turn(1.5);
        turns = app.Turns;
        double wait = 0; for (int i = 0; i < 5; i++) wait = app.Tick();
        checks.That(wait > 5, $"Sospeso e senza musica: prossimo risveglio {(wait > 1e6 ? "mai" : $"tra {wait:0} s")}");
        double turned = Differs(held, wall.Picture());
        checks.That(turned < .5, $"Al risveglio l'immagine è quella di prima (differenza {turned:0.000})");
        wall.Hold(false);

        // Troppo lavoro: i fotogrammi arrivano tardi e si tolgono effetti; passato il momento, tornano.
        app.TogglePlay(); rig.Turn(1);
        for (double until = Qpc.Now + 5; Qpc.Now < until; Thread.Sleep(70)) app.Tick();
        int level = wall.Count.Level;
        checks.That(level > 0, $"PC in affanno: qualità ridotta di {level} gradini");
        rig.S.WhenLoaded = false; wall.Changed(); rig.Turn(.3);
        checks.That(wall.Count.Level == 0, "Spenta l'opzione, la qualità è di nuovo piena");
    }

    /// <summary>Quanta memoria usano tanti brani di fila, divisa tra quella di .NET e il resto.</summary>
    public static int Memory(int songs)
    {
        var fake = new Sessions.FakePlayer(); var random = new Random(7);
        fake.Title("Inizio", "Prove", 120); fake.Set(5, true);
        using (var rig = new Rig("memoria", players: [System.Diagnostics.Process.GetCurrentProcess().ProcessName]))
        {
            rig.On();
            SortedDictionary<string, int>? first = null;
            for (int n = 0; n < songs; n++)
            {
                if (n == 20 || n == songs - 1)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    var handles = Handles.Now();
                    if (first == null) first = handles;
                    else foreach (var (kind, count) in handles) if (count != first.GetValueOrDefault(kind)) Console.WriteLine($"       {kind}: da {first.GetValueOrDefault(kind)} a {count}");
                    Console.WriteLine($"       fili di esecuzione {System.Diagnostics.Process.GetCurrentProcess().Threads.Count}");
                }
                fake.Cover(Painted(rig.Folder, random, n)); fake.Title("Brano sintetico " + n, "Prove", 120 + n % 60); fake.Set(n % 3 == 0 ? 40 : 1, true);
                rig.Turn(1.6);
                if (n % 5 != 4) continue;
                var process = System.Diagnostics.Process.GetCurrentProcess();
                var info = GC.GetGCMemoryInfo();
                double before = process.PrivateMemorySize64 / 1048576.0, used = GC.GetTotalMemory(false) / 1048576.0, held = info.TotalCommittedBytes / 1048576.0;
                if (n % 10 == 9) { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); process.Refresh(); }
                Console.WriteLine($"{n + 1,4} brani: privata {before,4:0} MB, .NET usata {used,4:0} e tenuta {held,4:0}, handle {process.HandleCount}, raccolte {GC.CollectionCount(0)}/{GC.CollectionCount(2)}" + (n % 10 == 9 ? $"; dopo la pulizia privata {process.PrivateMemorySize64 / 1048576.0:0}, .NET {GC.GetTotalMemory(false) / 1048576.0:0}" : "") + $"; fondo {rig.App.Show?.Base.Pick(Strofa.Styles.P.Backdrop)}");
            }
        }
        fake.Close();
        return 0;
    }

    /// <summary>Lo stesso stato di riposo, a sessione bloccata e memoria pulita, ogni 40 brani: se qualcosa resta indietro, qui sale.</summary>
    public static int Rests(int songs)
    {
        Wallpaper.SleepsAfter = .4;
        var checks = new Checks();
        var fake = new Sessions.FakePlayer(); var random = new Random(7);
        fake.Title("Inizio", "Prove", 120); fake.Set(5, true);
        var all = new List<(double Private, int Handles, int Threads)>();
        using (var rig = new Rig("riposo", players: [System.Diagnostics.Process.GetCurrentProcess().ProcessName]))
        {
            rig.On(); var seen = new HashSet<string>();
            for (int n = 0; n <= songs; n++)
            {
                fake.Cover(Painted(rig.Folder, random, n)); fake.Title("Brano sintetico " + n, "Prove", 120 + n % 60); fake.Set(n % 3 == 0 ? 40 : 1, true);
                rig.Turn(.6); if (rig.Wall.Now.Show?.Title is { } title) seen.Add(title);
                if (n % 40 != 20) continue;
                rig.Turn(1.5); rig.Wall.SetLocked(true); rig.Until(() => rig.Wall.Asleep, 3);
                for (int i = 0; i < 2; i++) { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); }
                Thread.Sleep(500);
                var process = System.Diagnostics.Process.GetCurrentProcess();
                all.Add((process.PrivateMemorySize64 / 1048576.0, process.HandleCount, process.Threads.Count));
                Console.WriteLine($"       dopo {n + 1,3} brani: a riposo {all[^1].Private:0.0} MB, handle {all[^1].Handles}, fili {all[^1].Threads}");
                rig.Wall.SetLocked(false);
            }
            checks.That(seen.Count > songs * .8, $"Entrati davvero nello sfondo: {seen.Count} brani");
        }
        fake.Close();
        // Pendenza della retta che passa meglio tra le misure, senza la prima.
        var rows = all.Skip(1).Select((a, i) => (X: i * 40.0, Y: a.Private)).ToList(); double mx = rows.Average(r => r.X), my = rows.Average(r => r.Y);
        double slope = rows.Sum(r => (r.X - mx) * (r.Y - my)) / rows.Sum(r => (r.X - mx) * (r.X - mx));
        checks.That(slope * 100 < 5, $"Ogni cento brani la memoria a riposo cambia di {slope * 100:+0.0;-0.0} MB");
        return checks.Result();
    }

    static byte[] Painted(string folder, Random random, int n)
    {
        var pixels = new byte[300 * 300 * 4]; var (r, g, b) = (random.Next(256), random.Next(256), random.Next(256));
        for (int i = 0; i < pixels.Length; i += 4) { int x = i / 4 % 300, y = i / 1200; bool a = (x / 60 + y / 60 + n) % 3 == 0; pixels[i] = (byte)(a ? b : x * b / 300); pixels[i + 1] = (byte)(a ? g : y * g / 300); pixels[i + 2] = (byte)(a ? r : 255 - r); pixels[i + 3] = 255; }
        string path = Path.Combine(folder, "copertina-di-prova.png"); Png.Write(path, pixels, 300, 300); return File.ReadAllBytes(path);
    }

    // ------------------------------------------------------------ 5: lettore esterno, come Spotify

    static void Outside(Checks checks)
    {
        var fake = new Sessions.FakePlayer();
        fake.Title("Primo", "Prove", 40); fake.Set(5, true);
        using var rig = new Rig("esterno", players: [System.Diagnostics.Process.GetCurrentProcess().ProcessName]);
        var (app, wall) = (rig.App, rig.Wall);
        rig.On();
        checks.That(rig.Until(() => wall.Now.Show?.Title == "Primo", 5), "Il brano del lettore esterno arriva sullo sfondo");
        rig.Turn(1.5);
        checks.That(Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05 && wall.Now.Still == 0, "Con la sua posizione");
        var seed = wall.Now.Seed;
        fake.Set(fake.Truth(Qpc.Now), false); rig.Turn(1.5);
        checks.That(wall.Now.Seed == seed && wall.Now.Still == 0 && Math.Abs(wall.Now.Time - app.TimeAt(Qpc.Now)) < .05, "Pausa: scena e posizione restano");
        double held = wall.Now.Time; rig.Turn(3);
        checks.That(wall.Now.Time == held && wall.State == WallState.On, "Anche se la pausa dura");
        fake.Set(held, true); rig.Turn(.5);
        // Fine della coda: molti lettori si fermano sull'inizio del brano dopo.
        fake.Set(39.7, true); rig.Turn(.8); fake.Title("Secondo", "Prove", 50); fake.Set(0, false); rig.Turn(3);
        checks.That(wall.Now.Seed == seed && wall.Now.Show?.Title == "Primo" && wall.Now.Still >= 1, "Finita la coda e fermo sull'inizio di un altro brano: resta la scena di quello finito, senza testo");
        fake.Set(0, true);
        checks.That(rig.Until(() => wall.Now.Show?.Title == "Secondo" && !wall.Now.Changing, 5), "Quando parte davvero, entra");
        rig.Turn(.5); seed = wall.Now.Seed;
        fake.Close();
        bool gone = rig.Until(() => app.Source?.Track == null, 6); rig.Turn(2);
        checks.That(gone && wall.State == WallState.On && wall.Now.Seed == seed && wall.Now is { Still: 1, Changing: false }, "Chiuso il lettore: lo sfondo continua con la sua ultima scena");
        int frames = wall.Frames; var picture = wall.Picture(); rig.Turn(5);
        checks.That(wall.Frames > frames + 100 && Differs(picture, wall.Picture()) > .01, "E resta animato");
    }
}
