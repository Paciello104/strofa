using System.Numerics;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Render;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Sfondi ed effetti scelti da soli: quanto variano, quanto si addicono al brano, quando si scelgono, e che cosa non deve cambiarli.</summary>
static partial class Variety
{
    public static int Run(int part)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-f" + Environment.ProcessId);
        try
        {
            if (part is 0 or 1) { Broad(checks, "impostazioni nuove", new Settings()); Broad(checks, "«Foto e brano» per tutti", Laid()); Broad(checks, "«Sempre nuovo»", new Settings { Looks = LookChoice.Fresh }); }
            if (part is 0 or 2) { Fitting(checks); Unknown(checks); Tidy(checks); }
            if (part is 0 or 3) { Timing(checks, Path.Combine(folder, "a")); Manual(checks, Path.Combine(folder, "b")); Saved(checks, Path.Combine(folder, "c")); Colours(checks); }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return checks.Result();
    }

    /// <summary>Quanto lavora la scheda video a 2560×1440 con le composizioni che escono davvero, senza aprire finestre. La copertina, che prima c'era sempre, è il confronto.</summary>
    public static unsafe int Weight(int slice, int of)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-g" + Environment.ProcessId);
        const int W = 2560, H = 1440;
        using var gpu = new Gpu(); using var text = new TextEngine(); using var renderer = new SceneRenderer(gpu, text);
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var cost = new Dictionary<int, List<(double Ms, string What)>>();
        try
        {
            var (store, settings) = (new Store(folder), new Settings()); int n = 0;
            for (int turn = 0; turn < 5; turn++)
                foreach (var tune in Tunes)
                {
                    var song = Open(store, settings, tune); song.Hear();
                    if (n++ % of != slice - 1) continue;
                    var image = Paint(tune.Colors);
                    using var art = gpu.CreateImage(image.Bgra, image.Width, image.Height);
                    var times = new List<double>();
                    for (int i = 0; i < 24; i++)
                    {
                        var frame = new FrameInput(song.Show, 20 + i / 60.0, art, null, .3f, new(60, 1, true, 4));
                        double ms = gpu.Measure(() => renderer.Render(frame, target.Target, W, H, new RenderOptions(true, false, true)));
                        if (i > 7) times.Add(ms);
                    }
                    times.Sort();
                    var look = song.Show.Base; int back = look.Pick(P.Backdrop);
                    if (!cost.TryGetValue(back, out var list)) cost[back] = list = [];
                    list.Add((times[times.Count / 2], $"{song.Show.StyleName}, {string.Join("+", look.Effects.Select(e => e.Kind))}"));
                }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        foreach (var (back, list) in cost.OrderByDescending(c => c.Value.Average(x => x.Ms)))
            Console.WriteLine($"  {Params.Backdrops[back],-15} in media {list.Average(x => x.Ms):0.00} ms, al massimo {list.Max(x => x.Ms):0.00} ({list.MaxBy(x => x.Ms).What})");
        var all = cost.Values.SelectMany(l => l).ToArray();
        checks.That(all.Max(x => x.Ms) < 8, $"{all.Length} composizioni a 2560×1440: in media {all.Average(x => x.Ms):0.00} ms per fotogramma, al massimo {all.Max(x => x.Ms):0.00}. A 60 al secondo ce ne sono 16,7");
        return checks.Result();
    }

    /// <summary>Il programma intero con un lettore finto che manda la copertina subito, tardi o mai: quando si sceglie lo sfondo, e che cosa fa ciò che arriva dopo.</summary>
    public static unsafe int Patient(string one, string two)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-w" + Environment.ProcessId);
        var store = new Store(folder);
        store.Save(new Settings { Spotify = true, OnlineLyrics = false, Studio = new() { Visible = false } });
        var fake = new Sessions.FakePlayer();
        var app = new App(store, [System.Diagnostics.Process.GetCurrentProcess().ProcessName], null, "Strofa · prova attesa");
        void Turn(double seconds, Func<bool>? until = null)
        {
            Win32.Message message;
            for (double end = Sync.Qpc.Now + seconds; Sync.Qpc.Now < end && until?.Invoke() != true; Thread.Sleep(4))
            {
                while (Win32.PeekMessageW(&message, 0, 0, 0, 1)) Win32.DispatchMessageW(&message);
                app.Tick();
            }
        }
        string Scene() { var look = app.Song!.Show.Base; return Params.Backdrops[look.Pick(P.Backdrop)] + "|" + string.Join(",", look.Effects.Select(e => JsonSerializer.Serialize(e, StoreJson.Default.Effect))); }
        int Tint() => app.Song!.Show.Base.Pick(P.LightA);
        // Da quando il brano compare a quando lo sfondo è scelto.
        double Wait(string title, byte[]? cover, double late)
        {
            if (cover != null && late == 0) fake.Cover(cover); else fake.Cover([]);
            fake.Title(title, "Lettore lento", 180); fake.Set(0, true);
            double from = Sync.Qpc.Now;
            Turn(3, () => app.Song?.Track.Title == title);
            double shown = Sync.Qpc.Now - from; bool sent = late == 0, dim = false;
            Turn(6, () =>
            {
                if (!sent && Sync.Qpc.Now - from > late) { sent = true; fake.Cover(cover!); fake.Title(title, "Lettore lento", 180); }
                if (app.Song!.Waiting) dim |= app.Song.Show.Base[P.BackLight] == 0 && app.Song.Show.Base.Effects.Length == 0;
                return !app.Song.Waiting;
            });
            double took = Sync.Qpc.Now - from;
            Console.WriteLine($"       {title}: compare dopo {shown:0.00} s, sfondo scelto dopo {took:0.00} s, copertina {(app.Song!.Features.Cover != null ? "arrivata" : "mancante")} ({Params.Backdrops[app.Song!.Show.Base.Pick(P.Backdrop)]}){(dim ? ", prima il fondo era buio" : "")}");
            return took;
        }
        try
        {
            var (first, second) = (File.ReadAllBytes(one), File.ReadAllBytes(two));
            checks.That(Wait("Subito", first, 0) < 1.5, "Copertina subito: lo sfondo si sceglie appena c'è, senza aspettare oltre");
            checks.That(Wait("Tardi", second, .6) is > .5 and < 1.6 && app.Song!.Features.Cover != null, "Copertina mandata sei decimi dopo il titolo: la si aspetta, e lo sfondo nasce con i suoi colori");
            checks.That(Wait("Mai", null, 99) is > 1 and < 2.8, "Copertina mai arrivata: si sceglie lo stesso, dopo poco più di un secondo");
            string scene = Scene(); int tint = Tint();
            fake.Cover(second); fake.Title("Mai", "Lettore lento", 180); Turn(2.5, () => Tint() != tint); Turn(.5);
            checks.That(Scene() == scene, "La copertina che arriva dopo non cambia lo sfondo né gli effetti");
            checks.That(Tint() != tint, "Cambia i colori");
            fake.Set(fake.Truth(Sync.Qpc.Now), false); Turn(.6); fake.Set(fake.Truth(Sync.Qpc.Now), true); Turn(.6); fake.Set(90, true); Turn(.6);
            checks.That(Scene() == scene, "Pausa, ripresa e spostamento nel brano: la stessa scena");
            Wait("Subito", first, 0); fake.Cover(second); string other = Scene();
            Wait("Mai", second, 0);
            checks.That(Scene() != scene && Scene().Split('|')[0] != scene.Split('|')[0], $"Riascoltato, il brano ha un altro sfondo: {scene.Split('|')[0]}, poi {Scene().Split('|')[0]}");
        }
        finally { fake.Close(); app.Quit(); try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { } }
        return checks.Result();
    }

    /// <summary>
    /// Si legge? Ascolti veri, con le copertine più scomode, senza testo: di ogni immagine conta il punto più chiaro e il più scuro, sole e luna compresi.
    /// Le particelle non contano: sono punti che passano.
    /// </summary>
    public static unsafe int Legible(int slice, int of)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-l" + Environment.ProcessId);
        const int W = 480, H = 270;
        var bare = new LyricSheet { Lines = [.. Lrc.Parse("[00:00.10]a").Lines] };         // poi si vede solo il fondo
        uint[][] covers = [[0xFFFFFF], [0xFFE600], [0xE60014], [0x0A14FA], [0x14C83C], [0x101014], [0xF8D8E8, 0x60C0F0], [0xFF8A3C, 0x3A1C5C, 0xFFD8A0], [0x0C1430, 0x3C6CD0, 0xE8F0FF]];
        using var gpu = new Gpu(); using var text = new TextEngine(); using var renderer = new SceneRenderer(gpu, text);
        using var target = gpu.CreateTexture(W, H, Format.Bgra8);
        var worst = new Dictionary<int, (float Main, float Accent, string Where)>(); int seen = 0, low = 0;
        try
        {
            for (int c = 0; c < covers.Length; c++)
            {
                if (c % of != slice - 1) continue;
                var image = Paint(covers[c]);
                using var art = gpu.CreateImage(image.Bgra, image.Width, image.Height);
                foreach (var looks in new[] { LookChoice.Identity, LookChoice.Fresh })
                {
                    var (store, settings) = (new Store(Path.Combine(folder, c + looks.ToString())), new Settings { Looks = looks });
                    for (int turn = 0; turn < 4; turn++)
                        foreach (var tune in Tunes)
                        {
                            var song = Open(store, settings, tune with { Colors = covers[c] });
                            song.Hear();
                            var variant = song.Active.Copy();
                            variant.Take = song.Active.Take! with { Look = song.Active.Take.Look.Copy() };
                            if (variant.Take.Look.Effects is { } own) variant.Take.Look.Effects = [.. own.Where(e => Effects.Find(e.Kind)?.Pass != EffectPass.Motes)];
                            variant.Look.Set(P.Prop, 0); variant.Look.Set(P.Grain, 0); variant.Look.Set(P.WaveWhen, 2);
                            var show = new Show(song.Track, bare, variant, features: song.Features);
                            foreach (double time in new[] { 20.0, 74 })
                            {
                                renderer.Render(new FrameInput(show, time, art, null, 0, new(60, 1, true, 4)), target.Target, W, H, new RenderOptions(true, false, false));
                                var pixels = gpu.Read(target);
                                var light = new float[W * H];
                                for (int i = 0; i < light.Length; i++) light[i] = Pictures.Luminance(new Vector3(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]) / 255f);
                                Array.Sort(light);
                                float dark = light[(int)(light.Length * .005)], bright = light[(int)(light.Length * .995)];
                                float Least(P id) => Math.Min(Pictures.Ratio(show.Base.Color(id), dark), Pictures.Ratio(show.Base.Color(id), bright));
                                var (main, accent, where) = worst.GetValueOrDefault(show.Base.Pick(P.Backdrop), (99, 99, ""));
                                float t = Least(P.Text), a = Least(P.Accent);
                                if (Math.Min(t / 4.5f, a / 3) < Math.Min(main / 4.5f, accent / 3)) where = $"{show.StyleName}, copertina {c + 1}, luce {show.Base[P.BackLight]:0.00}, {string.Join("+", show.Base.Effects.Select(e => e.Kind))}";
                                worst[show.Base.Pick(P.Backdrop)] = (Math.Min(main, t), Math.Min(accent, a), where);
                                seen++; if (t < 4.5f || a < 3) low++;
                                if (Environment.GetEnvironmentVariable("STROFA_LUCI") != null) Console.WriteLine($"LUCE;{Params.Backdrops[show.Base.Pick(P.Backdrop)]};{show.Base[P.BackLight]:0.00};{Math.Min(t / 4.5f, a / 3):0.000};{string.Join("+", show.Base.Effects.Select(e => e.Kind))};{show.StyleName};{c + 1};{bright:0.000};{time}");
                            }
                        }
                }
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        foreach (var (ground, (main, accent, where)) in worst.OrderBy(w => w.Key))
            checks.That(main >= 3 && accent >= 2, $"{Params.Backdrops[ground]}: testo {main:0.0}:1, accento {accent:0.0}:1 nel caso peggiore ({where})");
        checks.That(low < seen * .008, $"{seen} immagini, {worst.Count} sfondi: {low} sotto 4,5:1 per il testo o 3:1 per l'accento, nel punto più scomodo dell'immagine");
        return checks.Result();
    }

    // ------------------------------------------------------------ varietà

    static void Broad(Checks checks, string name, Settings settings)
    {
        var seen = Listen(settings, 8);
        double Share(int count) => 100.0 * count / seen.Count;
        var backs = seen.GroupBy(s => s.Back).ToDictionary(g => g.Key, g => g.Count());
        double cover = Share(seen.Count(s => Cover(s.Back)));
        checks.That(cover is > 1 and < 10, $"{name}, {seen.Count} ascolti: la copertina fa da sfondo nel {cover:0.0}%");
        checks.That(backs.Count == Params.Backdrops.Length - 1 && backs.Values.Min() >= 3 && Share(backs.Values.Max()) < 13, $"escono tutti gli sfondi che non hanno bisogno di una foto scelta, il più frequente nel {Share(backs.Values.Max()):0.0}%");
        checks.That(seen.Zip(seen.Skip(1)).All(p => p.First.Back != p.Second.Back && !(Cover(p.First.Back) && Cover(p.Second.Back))), "mai lo stesso in due brani di seguito");
        var kinds = seen.SelectMany(s => s.Kinds.Split('+', StringSplitOptions.RemoveEmptyEntries)).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        checks.That(kinds.Count == Effects.All.Length, $"escono tutti i {Effects.All.Length} effetti" + string.Concat(Effects.All.Where(e => !kinds.ContainsKey(e.Key)).Select(e => ", manca " + e.Key)));
        checks.That(seen.All(s => s.Count is >= 1 and <= 3) && seen.Average(s => s.Count) < 2.4, $"da uno a tre per volta, in media {seen.Average(s => s.Count):0.00}");
        var songs = seen.GroupBy(s => s.Tune.Name).Select(g => g.ToArray()).ToArray();
        checks.That(songs.All(g => g.Zip(g.Skip(1)).All(p => p.First.Back != p.Second.Back)), "lo stesso brano, riascoltato, non ritrova mai lo sfondo della volta prima");
        checks.That(songs.Min(g => g.Select(s => s.Back).Distinct().Count()) >= 3 && songs.Average(g => g.Select(s => s.Back + s.Kinds).Distinct().Count()) > 7, $"in 8 ascolti ha in media {songs.Average(g => g.Select(s => s.Back).Distinct().Count()):0.0} sfondi e {songs.Average(g => g.Select(s => s.Back + s.Kinds).Distinct().Count()):0.0} scene diverse");
    }

    // ------------------------------------------------------------ coerenza con il brano

    static void Fitting(Checks checks)
    {
        var seen = Listen(new Settings(), 24);
        double Backs(string[] tunes, params int[] those) => 100.0 * seen.Count(s => tunes.Contains(s.Tune.Name) && those.Contains(s.Back)) / seen.Count(s => tunes.Contains(s.Tune.Name));
        double Airs(string[] tunes, params string[] those) => 100.0 * seen.Count(s => tunes.Contains(s.Tune.Name) && s.Kinds.Split('+').Any(those.Contains)) / seen.Count(s => tunes.Contains(s.Tune.Name));
        var all = Tunes.Select(t => t.Name).ToArray();
        void More(string what, double here, double usual, double times) => checks.That(here > usual * times, $"{what}: {here:0}% contro {usual:0}% di tutti i brani");
        string[] sad = ["Vetri", "Stanze", "Tuono"], love = ["Carezza", "Velours", "Ballata"], wild = ["Sirene", "Ferro", "Garage"], calm = ["Risacca", "Halo", "Nevaio"], machine = ["Griglia", "Voltaggio", "Pulsar"], past = ["Cortile", "Highway", "Gettone"];
        foreach (var name in sad.Concat(love).Concat(wild).Concat(calm).Concat(machine).Concat(past)) if (!all.Contains(name)) checks.That(false, "brano di prova sconosciuto: " + name);
        string[] wet = ["rain", "drizzle", "glass", "window", "fog", "storm"], soft = ["lights", "petals", "leaks", "dust"], quick = ["sparks", "shafts", "storm", "neon", "lights"], cold = ["neon", "refractions", "ribbons"];
        More("Malinconici: pioggia, vetro bagnato e nebbia", Airs(sad, wet), Airs(all, wet), 1.5);
        More("Romantici: luci sfocate, petali, bagliori caldi", Airs(love, soft), Airs(all, soft), 1.15);
        More("Energici: fuoco e raggi", Backs(wild, 3, 13), Backs(all, 3, 13), 2);
        More("Energici: scintille e luci forti", Airs(wild, quick), Airs(all, quick), 1.25);
        More("Rilassanti: mare, nuvole, cieli e paesaggi", Backs(calm, 10, 12, 14, 15, 16, 18, 19), Backs(all, 10, 12, 14, 15, 16, 18, 19), 1.4);
        More("Elettronici: sfondi astratti, città e spazio", Backs(machine, 0, 3, 4, 5, 6, Params.BackFluid, Params.BackCity, 17), Backs(all, 0, 3, 4, 5, 6, Params.BackFluid, Params.BackCity, 17), 1.35);
        More("Elettronici: neon e riflessi", Airs(machine, cold), Airs(all, cold), 1.8);
        string[] old = ["leaks", "dust"];
        More("Nostalgici: bagliori di pellicola e polvere", Airs(past, old), Airs(all, old), 1.15);
        More("Nostalgici: grana e alone della pellicola, o righe del nastro", 100.0 * seen.Count(s => s.Film && past.Contains(s.Tune.Name)) / seen.Count(s => past.Contains(s.Tune.Name)), 100.0 * seen.Count(s => s.Film) / seen.Count, 1.3);
        checks.That(Backs(wild, 10, 15, 16, 20) < 6 && Airs(wild, "petals", "fireflies", "bubbles") < 4, $"Metal, punk e rock da garage non finiscono su mari calmi, cieli stellati o petali ({Backs(wild, 10, 15, 16, 20):0}%, {Airs(wild, "petals", "fireflies", "bubbles"):0}%)");
        checks.That(Airs(sad, "sparks") < 4 && Backs(sad, 13, 6) < 8, $"Le canzoni tristi non hanno scintille, fuoco o puntini allegri ({Airs(sad, "sparks"):0}%, {Backs(sad, 13, 6):0}%)");
        checks.That(Backs(machine, 18, 19) < 6, $"L'elettronica non finisce in un bosco o tra le montagne ({Backs(machine, 18, 19):0}%)");

        // Le parole contano anche da sole: stesso genere, stessa copertina, altro testo.
        int Named(string[] lines, params int[] those)
        {
            var traits = Traits.Of(new Features(.5f, null, "", null, Mood.Of(Sheet(new("x", [], 0, Night, lines)), ""), false, Imagery.Of(Sheet(new("x", [], 0, Night, lines)), "")), [], 0, .5f);
            var weights = Scenario.Weigh(traits, Look.Default, null, 0, [], "");
            return (int)(100 * those.Sum(i => weights[i]) / weights.Sum());
        }
        int sea = Named(["il mare e le onde", "la spiaggia di notte", "acqua chiara", "onde sulla sabbia"], 10), plain = Named(["una riga qualunque", "un'altra riga", "la terza"], 10);
        checks.That(sea > plain * 2, $"Un testo che parla di mare lo trova nel {sea}% dei casi, uno qualunque nel {plain}%");
    }

    /// <summary>Quando non si sa niente si sceglie a caso, senza preferenze forti e senza escludere nulla.</summary>
    static void Unknown(Checks checks)
    {
        var tune = new Tune("Ignoto", [], 0, Violet, []);
        var often = new int[Params.Backdrops.Length];
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-u" + Environment.ProcessId);
        try
        {
            var (store, settings) = (new Store(folder), new Settings());
            for (int i = 0; i < 1200; i++) { var song = Open(store, settings, tune with { Name = "Ignoto " + i }); song.Hear(); often[song.Show.Base.Pick(P.Backdrop)]++; }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        var drawn = often.Where((_, i) => i != Params.BackImage).ToArray();
        checks.That(drawn.Min() >= 6 && drawn.Max() < 1200 * .14, $"Senza testo, genere o anno escono tutti: dal {drawn.Min() / 12.0:0.0}% al {drawn.Max() / 12.0:0.0}%");
    }

    /// <summary>Ogni scena rispetta le sue regole: effetti adatti allo sfondo e tra loro, niente eccessi, movimento ridotto rispettato.</summary>
    static void Tidy(Checks checks)
    {
        int crowded = 0, odd = 0, foreign = 0, wild = 0, total = 0;
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-t" + Environment.ProcessId);
        try
        {
            foreach (bool still in new[] { false, true })
            {
                var (store, settings) = (new Store(folder), new Settings { ReducedMotion = still });
                for (int i = 0; i < 12; i++) foreach (var tune in Tunes)
                {
                    var song = Open(store, settings, tune); song.Hear();
                    var look = song.Show.Base; total++;
                    foreach (var e in look.Effects)
                    {
                        if (!Scenario.Admits(look.Pick(P.Backdrop), e.Kind)) foreign++;
                        if (still && (e.Front || e.Kind is "storm" or "shooting" or "wind" or "sparks" or "rain")) wild++;
                        if (look.Effects.Any(o => o.Kind != e.Kind && !Atmosphere.Match(o.Kind, e.Kind))) odd++;
                    }
                    if (look.Effects.Length > 3 || look.Effects.Count(e => e.Front) > 1 || look.Effects.GroupBy(e => Effects.Find(e.Kind)!.Pass).Any(g => g.Count() > 2)) crowded++;
                }
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        checks.That(foreign == 0 && odd == 0, $"In {total} scene nessun effetto stona con lo sfondo o con un altro effetto ({foreign}, {odd})");
        checks.That(crowded == 0, "Nessuna è affollata: tre effetti al massimo, uno solo davanti al testo");
        checks.That(wild == 0, "Con il movimento ridotto niente scie, vento, pioggia battente o scintille");
    }

    // ------------------------------------------------------------ dati in momenti diversi

    static string Scene(SongSession song) => song.Show.Base.Pick(P.Backdrop) + "|" + string.Join(";", song.Show.Base.Effects.Select(e => $"{e.Kind} {e.Amount:R} {e.Density:R} {e.Size:R} {e.Front}")) + "|" + string.Join(",", new[] { P.BackLight, P.BackScale, P.BackSpeed, P.BackMix, P.Grain, P.MotesAmount }.Select(p => song.Show.Base[p].ToString("R")));

    static void Timing(Checks checks, string folder)
    {
        var tunes = Tunes.Where(t => t.Lines.Length > 0 && t.Genres.Length > 0).Take(24).ToArray();
        foreach (var looks in new[] { LookChoice.Identity, LookChoice.Fresh })
        {
            var settings = Laid(looks);
            var store = new Store(Path.Combine(folder, looks.ToString()));
            int dark = 0, moved = 0, early = 0, again = 0, kept = 0, language = 0, coloured = 0;
            foreach (var tune in tunes)
            {
                // Il titolo arriva per primo, da solo: si aspetta, al buio.
                var track = Of(tune);
                var song = new SongSession(store, settings, track, store.LoadSong(track, settings), new LyricSheet(), null);
                song.Hear(false);
                if (song.Waiting && song.Show.Base.Effects.Length == 0 && !Cover(song.Show.Base.Pick(P.Backdrop))) dark++;
                song.UseLyrics(Sheet(tune), edited: false);
                song.SetFacts(new() { Genres = [.. tune.Genres], Year = tune.Year }, true);
                if (!song.Waiting) early++;
                song.Revise(0);
                song.Decide();
                var scene = Scene(song); var style = song.Show.StyleName; var tones = string.Join(",", song.Show.Base.Colors);
                if (song.Waiting || Cover(song.Show.Base.Pick(P.Backdrop)) && scene.Contains("7|")) again++;
                // La copertina arriva dopo che si è già scelto: cambia i colori, non lo sfondo. Nemmeno energia, testo corretto e altre notizie.
                song.SetCover(Paint(tune.Colors));
                if (string.Join(",", song.Show.Base.Colors) != tones) coloured++;
                song.Revise(.2);
                song.SetLoudness(.9f); song.UseLyrics(Sheet(tune), edited: false); song.SetFacts(new() { Genres = ["ambient"], Year = 2020 }, true); song.Revise(.4); song.Decide();
                if (Scene(song) != scene) moved++;
                if (looks == LookChoice.Fresh && song.Show.StyleName != style) language++;
                if (song.UnsavedSince == 0 && !song.CanUndo) kept++;
            }
            string mode = looks == LookChoice.Identity ? "Per artista" : "Sempre nuovo";
            checks.That(dark == tunes.Length && early == 0, $"{mode}: finché mancano testo e copertina lo sfondo resta scuro, senza una scelta affrettata ({dark} su {tunes.Length})");
            checks.That(moved == 0 && again == 0, $"{mode}: copertina, energia, testo e generi arrivati dopo la scelta non cambiano sfondo né effetti ({moved} cambi su {tunes.Length})");
            checks.That(coloured == tunes.Length && language == 0, $"{mode}: la copertina in ritardo porta però i suoi colori ({coloured} su {tunes.Length})");
            checks.That(kept == tunes.Length, $"{mode}: scegliere non conta come una modifica");
        }
        // Chi modifica, salva o esporta nei primi istanti non deve fissare il buio dell'attesa.
        SongSession Fresh(string name) { var track = Of(Tunes[1]); var where = new Store(Path.Combine(folder, name)); var own = new Settings(); var song = new SongSession(where, own, track, where.LoadSong(track, own), Sheet(Tunes[1]), null); song.Hear(false); return song; }
        var (changed, saved, sent) = (Fresh("m"), Fresh("s"), Fresh("e"));
        bool dim = changed.Waiting && saved.Waiting && sent.Waiting;
        changed.Change(() => changed.Active.Look.Set(P.Size, 1.3f)); saved.Keep(null); var shipped = sent.ToExport();
        var chosen = Scene(changed); changed.Decide(); changed.Undo();
        checks.That(dim && !changed.Waiting && Scene(changed) == chosen, "Una modifica durante l'attesa fa scegliere subito lo sfondo, e annullarla non lo riporta al buio");
        checks.That(saved.Active.Kept!.Effects is { Count: > 0 } && saved.Show.Base[P.BackLight] > 0 && shipped.Active.Kept!.Effects is { Count: > 0 }, "Salvare o esportare in quel momento fissa una scena vera, non il fondo vuoto");
        // Un nuovo ascolto è l'unica cosa che cambia la scena da sola.
        var steady = Open(new Store(Path.Combine(folder, "fermo")), new Settings(), Tunes[0]); steady.Hear();
        var first = Scene(steady);
        steady.Renew(); steady.Renew(); steady.Decide(); steady.Save();
        checks.That(Scene(steady) == first, "Ricalcolare l'aspetto, come succede passando da una finestra all'altra, non ne sceglie un altro");
        steady.Hear();
        checks.That(Scene(steady) != first, "Un nuovo ascolto sì");
    }

    // ------------------------------------------------------------ chi decide

    static void Manual(Checks checks, string folder)
    {
        int Back(SongSession song) => song.Show.Base.Pick(P.Backdrop);
        HashSet<int> Hear(Settings settings, Store store, Tune tune, int times = 12) { var set = new HashSet<int>(); for (int i = 0; i < times; i++) { var song = Open(store, settings, tune); song.Hear(); set.Add(Back(song)); } return set; }
        var tune = Tunes[2];

        var (store, settings) = (new Store(Path.Combine(folder, "a")), new Settings());
        var one = Open(store, settings, tune); one.Hear();
        one.Change(() => { one.Active.Look.Set(P.Backdrop, 13); one.Active.Look.Names[Templates.Mark] = Templates.Mine; }); one.Save();
        checks.That(Hear(settings, store, tune).SetEquals([13]), "Uno sfondo scelto per un brano resta quello a ogni ascolto");
        checks.That(Hear(settings, store, Tunes[3]).Count > 4, "e gli altri brani continuano a cambiare");
        one = Open(store, settings, tune); one.Hear(); one.Roam(false); one.Save();
        checks.That(one.Roams(false) && Hear(settings, store, tune).Count > 4, "Rimesso su «Automatico» torna a cambiare");
        one.Undo();
        checks.That(Back(one) == 13 && !one.Roams(false), "e si può annullare");

        (store, settings) = (new Store(Path.Combine(folder, "b")), new Settings());
        settings.Global.Set(P.Backdrop, 10);
        checks.That(Hear(settings, store, tune).SetEquals([10]) && Hear(settings, store, Tunes[5]).SetEquals([10]), "Uno sfondo scelto per tutti i brani vale per tutti, anche se l'aspetto era già salvato così prima di questa versione");
        var other = Open(store, settings, tune); other.Hear(); other.Roam(false); other.Save();
        checks.That(Hear(settings, store, tune).Count > 4 && Hear(settings, store, Tunes[5]).SetEquals([10]), "«Automatico» per un brano solo vince sulla scelta per tutti");

        // La disposizione «Foto e brano» porta con sé la copertina, ma nessuno l'ha chiesta come sfondo.
        (store, settings) = (new Store(Path.Combine(folder, "c")), Laid());
        checks.That(Hear(settings, store, tune).Count > 4, "«Foto e brano» per tutti non impone più la copertina dietro al testo");
        var draft = Open(store, settings, Tunes[4]); draft.Hear(); draft.UseTemplate(false, Templates.Photo); draft.Change(() => draft.Active.Look.Set(P.Size, 1.2f)); draft.Save();
        checks.That(Hear(settings, store, Tunes[4]).Count > 4 && Open(store, settings, Tunes[4]).Show.Base[P.Size] == 1.2f, "Nemmeno nella bozza di un brano, che per il resto rimane com'era");
        draft.UsePhoto(false, null); draft.Save();
        checks.That(Hear(settings, store, Tunes[4]).SetEquals([Params.BackImage]), "Chi preme «La copertina» la vuole, e la ritrova a ogni ascolto");
        var photo = Path.Combine(folder, "foto.png"); File.WriteAllBytes(photo, [1]);
        draft.UsePhoto(false, photo); draft.Save();
        checks.That(Hear(settings, store, Tunes[4]).SetEquals([Params.BackImage]) && Open(store, settings, Tunes[4]).Show.Base.Picture == photo, "Una foto scelta resta, a ogni ascolto");
        settings.Global.Names["picture"] = photo;
        checks.That(Hear(settings, store, Tunes[6]).SetEquals([Params.BackImage]), "Anche quella scelta per tutti i brani");

        // Lucchetto, stile dell'utente e «Sempre uguale».
        (store, settings) = (new Store(Path.Combine(folder, "d")), new Settings());
        var held = Open(store, settings, tune); held.Hear(); held.ToggleLock(Params.Backdrop); int locked = Back(held); held.Save();
        checks.That(Hear(settings, store, tune).SetEquals([locked]), "Uno sfondo bloccato non cambia");
        var fixing = new Settings { Looks = LookChoice.Fixed };
        checks.That(Hear(fixing, new Store(Path.Combine(folder, "e")), tune).Count == 1, "Con «Sempre uguale» lo sfondo è sempre lo stesso");
        // Effetti voluti a mano: lo sfondo si sceglie tra quelli a cui stanno bene.
        (store, settings) = (new Store(Path.Combine(folder, "g")), new Settings());
        var snowy = Open(store, settings, tune); snowy.Hear(); snowy.Change(() => snowy.Active.Look.Effects = [new() { Kind = "snow" }]);
        var hosts = new HashSet<int>(); for (int i = 0; i < 20; i++) { snowy.Regenerate(Params.Backdrop); hosts.Add(Back(snowy)); }
        checks.That(hosts.Count > 4 && hosts.All(h => Scenario.Admits(h, "snow")) && snowy.Show.Base.Effects is [{ Kind: "snow" }], $"Con la neve scelta a mano «Un altro sfondo» propone {hosts.Count} sfondi, tutti adatti, e la neve resta");
    }

    // ------------------------------------------------------------ aspetti salvati

    static void Saved(Checks checks, string folder)
    {
        foreach (var settings in new[] { new Settings(), Laid(), Laid(LookChoice.Fresh) })
        {
            string mode = settings.Looks == LookChoice.Fresh ? "«Sempre nuovo»" : settings.Global.Empty ? "impostazioni nuove" : "«Foto e brano»";
            var store = new Store(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
            int same = 0, copied = 0, back = 0, handed = 0;
            for (int i = 0; i < 12; i++)
            {
                var tune = Tunes[i];
                var song = Open(store, settings, tune); song.Hear();
                var scene = Scene(song); var colors = string.Join(",", song.Show.Base.Colors);
                song.Keep(null);
                bool still = Scene(song) == scene && string.Join(",", song.Show.Base.Colors) == colors;
                for (int k = 0; k < 4; k++) { var next = Open(store, settings, tune); next.Hear(); next.Decide(); still &= Scene(next) == scene && string.Join(",", next.Show.Base.Colors) == colors && !next.Waiting; }
                if (still) same++;
                // Copiato su un altro brano, o esportato, porta con sé lo sfondo che si vedeva.
                var from = Open(store, settings, Tunes[i + 12]); from.Hear();
                var seen = Scene(from);
                var target = Tunes[i + 24];
                from.CopyTo(Of(target).Key, store.LoadSong(Of(target), settings));
                var to = Open(store, settings, target); to.Hear();
                if (Scene(to) == seen) copied++;
                var file = Path.Combine(folder, "scambio.strofa.json");
                Store.WriteSong(file, from.Key, from.ToExport());
                var taker = Open(new Store(Path.Combine(folder, "altrove" + i + mode.Length)), new Settings(), Tunes[40 - i]); taker.Hear(); taker.Merge(Store.ReadSong(file)!); taker.Hear();
                if (Scene(taker) == seen) handed++;
                from.Regenerate(Params.Backdrop);
                bool changed = from.Show.Base.Pick(P.Backdrop).ToString() != seen[..seen.IndexOf('|')];
                from.Undo();
                if (changed && Scene(from) == seen) back++;
            }
            checks.That(same == 12, $"Con {mode}: un aspetto salvato ritrova lo stesso sfondo, gli stessi effetti e gli stessi colori ({same} su 12)");
            checks.That(copied == 12 && handed == 12, $"copiato su un altro brano o esportato porta ciò che si vedeva ({copied} e {handed} su 12)");
            checks.That(back == 12, $"«Un altro sfondo» lo cambia davvero, e annullando torna quello di prima ({back} su 12)");
        }
        // L'elenco degli ultimi aspetti scritto da una versione precedente si legge ancora.
        var old = new Settings(); old.RecentLooks.Add("Cinematic|10|fog 0.5"); old.RecentLooks.Add("rotto");
        var read = Open(new Store(Path.Combine(folder, "vecchio")), old, Tunes[0]); read.Hear();
        checks.That(read.Show.Base.Effects.Length > 0, "Le impostazioni di una versione precedente si leggono senza intoppi");
        checks.That(JsonSerializer.Serialize(old, StoreJson.Default.Settings).Length < 60000, "e restano piccole");
    }

    // ------------------------------------------------------------ colori

    static void Colours(Checks checks)
    {
        // Anche senza mostrarla, è la copertina a dare le tinte.
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-c" + Environment.ProcessId);
        try
        {
            var (store, settings) = (new Store(folder), new Settings());
            int far = 0, dim = 0, total = 0, words = 0;
            foreach (var tune in Tunes)
            {
                string? before = null;
                for (int i = 0; i < 6; i++)
                {
                    var song = Open(store, settings, tune); song.Hear();
                    var look = song.Show.Base;
                    if (look.Pick(P.Palette) != 1) continue;
                    total++;
                    var hues = tune.Colors.Select(c => Oklch.Of((int)c)).Where(c => c.C > .03f).ToArray();
                    var light = Oklch.Of(look.Pick(P.LightA));
                    // Il giallo scuro vira all'ambra: si ammette quello scarto.
                    if (hues.Length > 0 && light.C > .03f && hues.Min(h => MathF.Abs(MathF.IEEERemainder(h.H - light.H, MathF.Tau))) > .62f) far++;
                    if (Look.Luma(look.Color(P.Text)) < Look.Luma(look.Color(P.LightA)) * 1.2f && Look.Luma(look.Color(P.Base)) < .5f) dim++;
                    // Le scritte hanno gli stessi colori qualunque sia lo sfondo.
                    var own = $"{look.Pick(P.Text)} {look.Pick(P.Accent)} {look.Pick(P.Fade)}";
                    if (before != null && own != before) words++;
                    before = own;
                }
            }
            checks.That(total > 200 && far == 0, $"In {total} ascolti le luci dello sfondo hanno sempre una tinta della copertina ({far} fuori)");
            checks.That(dim == 0 && words == 0, "Le scritte restano più chiare dello sfondo, e hanno gli stessi colori qualunque sfondo esca");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
