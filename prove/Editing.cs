using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Controlli su formati dei testi, scelta dei risultati online, generazione, modifiche e salvataggio.</summary>
static class Editing
{
    public static int Run()
    {
        var checks = new Checks();
        Formats(checks);
        Online(checks);
        Styles(checks);
        Generation(checks);
        Levels(checks);
        Session(checks);
        Adaptive(checks);
        Cover(checks);
        return checks.Result();
    }

    static void Cover(Checks checks)
    {
        // Immagini sintetiche: due tinte, una sola tinta per ogni punto della ruota, bianco e nero.
        static PixelImage Paint(Func<int, uint> at)
        {
            var pixels = new byte[64 * 64 * 4];
            for (int i = 0; i < 64 * 64; i++) { uint c = at(i); (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)c, (byte)(c >> 8), (byte)(c >> 16), 255); }
            return new(pixels, 64, 64);
        }
        var two = CoverColors.From(Paint(i => i % 64 < 40 ? 0xE07820u : 0x2050D0u)).Paint(null);
        checks.That(Math.Abs(Hsv.To((uint)two[1]).H - .075f) < .05f && Math.Abs(Hsv.To((uint)two[2]).H - .62f) < .05f, $"Copertina: ritrova l'arancione e il blu ({two[1]:X6}, {two[2]:X6})");
        float darkestAccent = 1, lightestGround = 0;
        for (int h = 0; h < 24; h++)
        {
            var colors = CoverColors.From(Paint(_ => Hsv.From(h / 24f, .9f, .8f))).Paint(null);
            darkestAccent = Math.Min(darkestAccent, Look.Luma(Look.ToColor(colors[4]))); lightestGround = Math.Max(lightestGround, Look.Luma(Look.ToColor(colors[0])));
        }
        checks.That(darkestAccent > .55f && lightestGround < .08f, $"Copertina: con ogni tinta l'accento resta chiaro ({darkestAccent:0.00}) e il fondo scuro ({lightestGround:0.00})");
        var gray = CoverColors.From(Paint(i => (uint)(i % 256) * 0x010101u)).Paint(null);
        checks.That(Hsv.To((uint)gray[1]).S < .2f, "Copertina in bianco e nero: palette neutra");
    }

    static void Formats(Checks checks)
    {
        var srt = LyricFile.Parse("1\r\n00:00:01,500 --> 00:00:04,000\r\n<i>Prima riga</i>\r\nancora prima\r\n\r\n2\r\n00:00:05,000 --> 00:00:07,250\r\nSeconda\r\n");
        checks.That(srt.Lines.Length == 2 && srt.Lines[0].Start == 1.5 && srt.Lines[0].End <= 4.0001 && !srt.Lines[0].Text.Contains('<'), $"SRT: tempi e testo senza marcatori ({srt.Lines.Length} righe)");
        var vtt = LyricFile.Parse("WEBVTT\n\nNOTE commento\n\n00:01.000 --> 00:03.000 align:start\n<00:01.000>Uno <00:02.000>due\n");
        checks.That(vtt.Lines is [{ WordTiming: Timing.Exact, Words: [{ Start: 1 }, { Start: 2 }] }], "WebVTT: tempi delle singole parole");
        var ttml = LyricFile.Parse("<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttm=\"http://www.w3.org/ns/ttml#metadata\"><body><div><p begin=\"1s\" end=\"4s\"><span begin=\"1s\" end=\"2s\">Vo</span><span begin=\"2s\" end=\"2.5s\">ce</span> <span begin=\"2.5s\" end=\"4s\">sola</span><span ttm:role=\"x-bg\"><span begin=\"3s\" end=\"4s\">eco</span></span></p></div></body></tt>");
        checks.That(ttml.Lines is [{ Words.Length: 2 }] && ttml.Lines[0].Words[0].Text == "Voce" && ttml.Lines[0].Words[0].Parts is { Length: >= 1 }, "TTML: sillabe riunite in una parola, con i loro tempi");
        checks.That(ttml.Second is [{ Text: "eco" }], "TTML: seconda voce separata");
        var second = LyricFile.Parse("[00:01.00]voce principale\n[00:02.00](voce di risposta)\n[00:04.00]di nuovo (qui no)");
        checks.That(second.Lines.Length == 2 && second.Second.Length == 1, "LRC: una riga tutta tra parentesi è la seconda voce");
        checks.That(LyricFile.Parse("Solo testo\nsenza tempi") is { Unsynced: true, Lines.Length: 0, Plain.Length: > 0 }, "Testo semplice: nessun tempo inventato");

        var original = LyricFile.Parse("[ti:Prova]\n[00:10.00]<00:10.00>Uno <00:11.00>due<00:12.00>\n[00:14.00]riga senza tempi delle parole\n[00:20.00](eco)");
        var again = LyricFile.Parse(Lrc.Write(original));
        checks.That(again.Lines.Length == 2 && again.Second.Length == 1 && again.Lines[0].WordTiming == Timing.Exact && again.Lines[1].WordTiming == Timing.Estimated && Math.Abs(again.Lines[0].Words[1].Start - 11) < .006,
            "Salvataggio dei tempi: riletto uguale, ciò che era stimato resta stimato");
    }

    static void Online(Checks checks)
    {
        var track = new Track("x", "Una Canzone", "Artista, Ospite", 200);
        OnlineRecord Record(string title, double duration, string? synced, bool words = false, string artist = "Artista") => new() { TrackName = title, ArtistName = artist, Duration = duration, SyncedLyrics = synced, PlainLyrics = "a", HasWordSync = words };
        checks.That(OnlineLyrics.Choose([Record("Una canzone", 230, "[00:01]a"), Record("Una canzone", 201, "[00:01]b")], track)?.SyncedLyrics == "[00:01]b", "LRCLIB: scarta le versioni di durata diversa");
        checks.That(OnlineLyrics.Choose([Record("Una canzone (Live)", 200, "[00:01]a")], track) == null, "LRCLIB: una versione live non vale per quella in studio");
        checks.That(OnlineLyrics.Choose([Record("Una canzone", 200, null), Record("Una canzone", 201.5, "[00:01]s")], track)?.SyncedLyrics != null, "LRCLIB: preferisce il testo con i tempi");
        checks.That(OnlineLyrics.Choose([Record("Una canzone", 200, "[00:01]a", artist: "Qualcun altro")], track) == null, "LRCLIB: altro artista, altro brano");
        checks.That(OnlineLyrics.Simple("Titolo (feat. Altri)") == "Titolo" && OnlineLyrics.Simple("Titolo - Remastered 2011") == "Titolo" && OnlineLyrics.Simple("Titolo - Live") == "Titolo - Live", "LRCLIB: ospiti e rimasterizzazioni ignorati, live no");
    }

    static void Styles(Checks checks)
    {
        var styles = StyleLibrary.All.ToArray();
        checks.That(styles.Length >= 16, $"Stili inclusi: {styles.Length}");
        var bad = styles.Where(s => s.Palettes.Length == 0 || s.Palettes.Any(p => p.Length != 5) || s.Fonts.Any(f => f.Length != 3)
            || s.Look.Values.Keys.Concat(s.Vary.Keys).Any(k => Params.Find(k) == null) || s.Look.Values.Any(v => v.Value < Params.Find(v.Key)!.Min || v.Value > Params.Find(v.Key)!.Max)
            || s.Vary.Any(v => v.Value.Any(x => x < Params.Find(v.Key)!.Min || x > Params.Find(v.Key)!.Max))).Select(s => s.Name).ToArray();
        checks.That(bad.Length == 0, "Stili: tutti i valori sono noti e nei limiti " + string.Join(", ", bad));
        checks.That(styles.All(s => s.Look.Values.GetValueOrDefault("flash") == 0 && !s.Vary.ContainsKey("flash")), "Stili: nessuno accende i lampi da solo");
        checks.That(Params.All.Select((p, i) => (int)p.Id == i).All(ok => ok), "Parametri: tabella ed elenco nello stesso ordine");
    }

    static LyricSheet Song() => Lrc.Parse(string.Join("\n", Enumerable.Range(0, 40).Select(i => $"[{i / 12:00}:{i % 12 * 5:00}.00]" + (i % 10 >= 7 ? "questo ritornello torna sempre" : $"riga numero {i} del brano di prova"))));

    static void Generation(Checks checks)
    {
        var lyrics = Song();
        var track = new Track("generazione", "Titolo", "Artista", 200);
        string Print(Variant v) { var show = new Show(track, lyrics, v); return show.StyleName + string.Join(",", Params.All.Select(p => show.Base[p.Id])) + string.Join("", Enumerable.Range(0, 40).Select(i => $"{show.KindOf(i)}{show.EntranceOf(i)}")); }
        foreach (var mode in Enum.GetValues<GenerationMode>())
        {
            Variant Make(ulong seed) => new() { Mode = mode, Style = "Neon", Seed = seed };
            checks.That(Print(Make(42)) == Print(Make(42)), $"Generazione {mode}: stesso seed, stesso risultato");
            int different = Enumerable.Range(1, 40).Select(i => Print(Make((ulong)i))).Distinct().Count();
            checks.That(different >= 38, $"Generazione {mode}: {different} risultati diversi su 40 seed");
        }
        var names = Enumerable.Range(1, 60).Select(i => new Show(track, lyrics, new() { Mode = GenerationMode.Random, Seed = (ulong)i }).StyleName).Distinct().Count();
        checks.That(names >= 10, $"Modalità casuale: {names} stili diversi su 60 tentativi");

        float Energy(LyricSheet sheet, float loud) => (float)Enumerable.Range(1, 60).Average(i => StyleLibrary.Find(new Show(track, sheet, new() { Mode = GenerationMode.Adaptive, Seed = (ulong)i }, features: Features.Of(sheet, loud)).StyleName)!.Energy);
        float calm = Energy(lyrics, .05f), loud = Energy(lyrics, .95f);
        checks.That(loud > calm + .25f, $"Modalità adattiva: brano calmo energia {calm:0.00}, intenso {loud:0.00}");
        checks.That(Features.Of(Lrc.Parse("[00:01]onda del mare\n[00:05]ancora mare blu"), null).Theme == "acqua", "Modalità adattiva: tema riconosciuto da parole ricorrenti");

        var show = new Show(track, lyrics, new() { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 9 });
        checks.That(show.SceneStart.Length is > 4 and < 20 && show.Repeated.Any(r => r) && show.Repeated.Any(r => !r), $"Scene: {show.SceneStart.Length}, ritornelli riconosciuti {show.Repeated.Count(r => r)}");
        checks.That(Enumerable.Range(1, 39).All(i => show.KindOf(i) != show.KindOf(i - 1)), "Regia: mai la stessa composizione due volte di fila");
    }

    static void Levels(Checks checks)
    {
        var lyrics = Song();
        var track = new Track("livelli", "Titolo", "Artista", 200);
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 3 };
        var global = new Patch();
        var show = new Show(track, lyrics, variant, global);
        void Apply() => show.Apply(variant, global, null, Features.Of(lyrics, null));
        int line = show.SceneStart[1];

        global.Set(P.Glow, .2f); Apply();
        checks.That(show.Base[P.Glow] == .2f, "Livelli: il preset globale vince sullo stile");
        variant.Look.Set(P.Glow, .5f); Apply();
        checks.That(show.Base[P.Glow] == .5f && show.LineLook(line)[P.Glow] == .5f, "Livelli: il brano vince sul globale e vale per tutte le frasi");
        (variant.Scenes[1] = new()).Set(P.Glow, .8f); Apply();
        checks.That(show.LineLook(line)[P.Glow] == .8f && show.LineLook(0)[P.Glow] == .5f, "Livelli: la scena vince solo nella sua parte");
        (variant.Lines[line] = new()).Set(P.Glow, 1.1f); Apply();
        checks.That(show.LineLook(line)[P.Glow] == 1.1f && show.LineLook(line + 1)[P.Glow] == .8f, "Livelli: la frase vince sulla scena");
        variant.Lines[line].Clear(P.Glow); variant.Scenes[1].Clear(P.Glow); variant.Look.Clear(P.Glow); Apply();
        checks.That(show.LineLook(line)[P.Glow] == show.LineLook(line, 0)[P.Glow] && show.Base[P.Glow] == .2f, "Livelli: togliendo una modifica riappare il valore del livello superiore");

        variant.Keys.Add(new() { Param = "glow", Time = 10, Value = 0 }); variant.Keys.Add(new() { Param = "glow", Time = 20, Value = 2 }); Apply();
        checks.That(show.LookAt(5)[P.Glow] == 0 && Math.Abs(show.LookAt(15)[P.Glow] - 1) < 1e-5 && show.LookAt(25)[P.Glow] == 2, "Punti chiave: prima, a metà e dopo");
        var limits = new Patch(); limits.Set(P.Flash, 0); variant.Look.Set(P.Flash, 1);
        show.Apply(variant, global, limits, Features.Of(lyrics, null));
        checks.That(show.LookAt(30)[P.Flash] == 0, "Protezione dai lampi: vince anche su una scelta esplicita");
    }

    static void Session(Checks checks)
    {
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-m" + Environment.ProcessId);
        try
        {
            var store = new Store(folder);
            var settings = new Settings { Mode = GenerationMode.Hybrid, Style = "Neon" };
            var track = new Track("sessione", "Titolo", "Artista", 200);
            SongSession Open() => new(store, settings, track, store.LoadSong(track, settings), Song(), null);
            var song = Open();
            string Json() => JsonSerializer.Serialize(song.Profile, StoreJson.Default.SongProfile);
            var start = Json();

            song.Change(() => song.Active.Look.Set(P.Size, 1.4f));
            song.Change(() => song.PatchOf(EditLevel.Word, 2, 1).Set(P.Scale, 2), true);
            var edited = Json();
            song.Undo(); song.Undo();
            checks.That(Json() == start && !song.CanUndo && song.Show.Base[P.Size] != 1.4f, "Annulla: torna esattamente al punto di partenza");
            song.Redo(); song.Redo();
            checks.That(Json() == edited && song.Show.Base[P.Size] == 1.4f, "Ripeti: ripristina le modifiche");

            song.ToggleLock(Params.Colors);
            float[] Of(string group) => [.. Params.In(group).Select(p => song.Show.Base[p.Id])];
            var colors = Of(Params.Colors);
            for (int i = 0; i < 5; i++) song.Regenerate();
            checks.That(Of(Params.Colors).SequenceEqual(colors), "Blocco: cinque rigenerazioni non toccano il gruppo bloccato");
            checks.That(song.Active.Words.Count == 1, "Rigenerare non cancella le modifiche alle singole parole");
            var before = Params.Generated.ToDictionary(g => g, Of);
            for (int i = 0; i < 6; i++) song.Regenerate(Params.Motes);
            checks.That(Params.Generated.Where(g => g != Params.Motes).All(g => Of(g).SequenceEqual(before[g])) && !Of(Params.Motes).SequenceEqual(before[Params.Motes]), "Rigenerare un gruppo cambia solo quel gruppo");

            song.Duplicate();
            song.Change(() => song.Active.Look.Set(P.Glow, 0));
            song.Select(0);
            checks.That(song.Profile.Variants.Count == 2 && !song.Active.Look.Has(P.Glow), "Versioni: modificarne una non tocca l'altra");
            song.Save();
            var print = Params.All.Select(p => song.Show.Base[p.Id]).ToArray();
            song = Open();
            checks.That(Params.All.Select(p => song.Show.Base[p.Id]).SequenceEqual(print) && song.Profile.Variants.Count == 2, "Riaprendo il brano l'aspetto è identico");

            song.Reset();
            checks.That(JsonSerializer.Serialize(song.Active.Look, StoreJson.Default.Patch) == JsonSerializer.Serialize(new Patch(), StoreJson.Default.Patch) && song.Active.Seed == Store.NewVariant(track.Key, settings).Seed, "Ripristina: torna l'edit generato la prima volta");

            song.UseLyrics(Lrc.Parse("[00:03.00]tempo corretto a mano"), true);
            song.Save();
            checks.That(File.Exists(song.Profile.LyricsPath) && LyricFile.Load(song.Profile.LyricsPath!).Lines[0].Start == 3, "Tempi corretti: salvati in un file a parte");

            var style = song.ToStyle("Mio stile");
            store.SaveStyle(style);
            var loaded = store.LoadStyles();
            checks.That(loaded is [{ Name: "Mio stile", Palettes.Length: 1 }], "Stile personale: salvato e riletto");
            StyleLibrary.SetCustom(loaded);
            var other = new Show(new Track("altro", "Altro", "", 100), Song(), new() { Mode = GenerationMode.Hybrid, Style = "Mio stile", Seed = 77 });
            checks.That(new[] { P.Base, P.LightA, P.Text, P.Accent, P.Glow, P.Backdrop }.All(p => Math.Abs(other.Base[p] - song.Show.Base[p]) < 1e-4f), "Stile personale: applicato a un altro brano dà gli stessi valori");
            StyleLibrary.SetCustom([]);
            var file = Path.Combine(folder, "altrui.json");
            File.WriteAllText(file, "{\"name\":\"Altrui\",\"palettes\":[[\"zz\"],[\"000000\",\"111111\",\"222222\",\"FFFFFF\",\"EEEEEE\"]],\"layouts\":[99,1],\"vary\":{\"sconosciuto\":[1]}}");
            checks.That(Store.ReadStyle(file) is { Palettes.Length: 1, Layouts: [1], Vary.Count: 0 }, "Stile importato: i valori non validi vengono scartati");
            File.WriteAllText(file, "[1,2");
            checks.That(Store.ReadStyle(file) == null, "Stile importato: un file rovinato viene rifiutato senza errori");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    static void Adaptive(Checks checks)
    {
        var governor = new Governor();
        double now = 0;
        void Run(double seconds, double interval) { for (double end = now + seconds; now < end;) { now += interval; governor.Add(now, interval, 1 / 60.0); } }
        Run(10, 1 / 60.0);
        checks.That(governor.Level == 0, "Qualità adattiva: con fotogrammi puntuali non cambia nulla");
        Run(6, 1 / 25.0);
        checks.That(governor.Level == 2, "Qualità adattiva: con ritardi continui riduce gli effetti");
        Run(40, 1 / 60.0);
        checks.That(governor.Level == 0, "Qualità adattiva: tornata la calma li ripristina");
    }
}
