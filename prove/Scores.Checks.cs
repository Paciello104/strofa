using System.Text.Json;
using System.Text.Json.Nodes;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

static partial class Scores
{
    /// <param name="lyrics">Il testo su cui misurare la leggibilità; senza, parole inventate.</param>
    public static int Run(int part, string? lyrics = null)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-p" + Environment.ProcessId);
        try
        {
            if (part is 0 or 1)
            {
                Written(checks);
                Whose(checks);
                Beside(checks, Path.Combine(folder, "a"));
                Handled(checks, Path.Combine(folder, "b"));
                Older(checks, Path.Combine(folder, "c"));
                Led(checks);
                Clock(checks);
            }
            if (part is 0 or 2) Seen(checks, lyrics);
            if (part is 0 or 3) Weight(checks);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return checks.Result();
    }

    static Track Heard(Score score, double duration = 0, string? title = null, string? artist = null) => new("ext-prova", title ?? score.Song.Titles[0], artist ?? score.Song.Artists[0], duration > 0 ? duration : score.Song.Duration, Album: "Prova");

    /// <summary>Parole inventate, con frasi in ogni tratto della partitura.</summary>
    public static LyricSheet Words(Score score) => Lrc.Parse(string.Join("\n", score.Lines.SelectMany(l => Enumerable.Range(0, Math.Max(1, (int)((Math.Min(l.To, score.Song.Duration) - l.From) / 4))).Select(i => l.From + .5 + i * 4)).Where(t => t < score.Song.Duration - 2).Distinct().Order()
        .Select((t, i) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[{(int)t / 60:00}:{t % 60:00.00}]") + (i % 3 == 0 ? "la pioggia sul vetro racconta tutta la città" : i % 3 == 1 ? "resta ancora" : "una finestra accesa in fondo alla strada stanotte"))));

    static Patch[] Sets(Score score) => [score.Look, .. score.Lines.Select(l => l.Look)];

    /// <summary>Ogni nome scritto nel file esiste e ogni valore sta nei suoi limiti: un errore di battitura altrimenti non si vedrebbe.</summary>
    static void Written(Checks checks)
    {
        foreach (var score in Score.All)
        {
            var wrong = new List<string>();
            void Look(string key, float value) { if (Params.Find(key) is not { } p) wrong.Add(key); else if (value < p.Min || value > p.Max) wrong.Add($"{key}={value}"); }
            foreach (var patch in Sets(score)) foreach (var (key, value) in patch.Values) Look(key, value);
            foreach (var line in score.Lines) foreach (var (key, values) in line.Turn) foreach (float v in values) Look(key, v);
            string[] fields = ["amount", "density", "opacity", "size", "depth"];
            foreach (var cue in score.Cues)
            {
                foreach (var (key, value) in cue.Set)
                    if (key.Split('.') is [var kind, var field]) { if (score.Look.Effects?.Exists(e => e.Kind == kind) != true || !fields.Contains(field)) wrong.Add(key); }
                    else if (key is not ("rate" or "pan")) { Look(key, value); if (Params.Find(key)?.Shapes == true) wrong.Add(key + " cambia la composizione"); }
                foreach (var key in cue.Colors.Keys) if (Params.Find(key)?.Kind != ParamKind.Color) wrong.Add(key);
            }
            foreach (var e in score.Look.Effects ?? []) if (Effects.Find(e.Kind) == null) wrong.Add(e.Kind);
            var bars = score.Cues.Select(c => c.At ?? score.Bar(c.Bar)).ToArray();
            checks.That(wrong.Count == 0 && bars.SequenceEqual(bars.Order()) && bars[^1] <= score.Song.Duration + .5, $"{score.Name}: {score.Cues.Length} punti e {score.Lines.Length} tratti di testo, tutti nell'ordine e nei limiti {string.Join(", ", wrong)}");
            checks.That(score.Lines.All(l => l.To > l.From) && score.Curves.All(c => c.Keys.Length > 0), $"{score.Name}: {score.Curves.Length} valori che cambiano nel tempo");
        }
        checks.That(Score.All.Select(s => s.Key).Distinct().Count() == Score.All.Length && Score.All.Length > 0, "Ogni partitura ha un nome suo");
    }

    static void Whose(Checks checks)
    {
        var score = Score.Find("neon-memories")!;
        string title = score.Song.Titles[0];
        checks.That(Score.For(Heard(score)) == score && Score.For(Heard(score, 247)) == score && Score.For(Heard(score, 246)) == score, "Il brano si riconosce, anche con la durata arrotondata");
        checks.That(Score.For(Heard(score, title: title.ToUpperInvariant())) == score && Score.For(Heard(score, title: title + " (From \"Cyberpunk 2077\")")) == score, "Si riconosce con maiuscole diverse e con la provenienza tra parentesi");
        checks.That(Score.For(Heard(score, artist: "Rosa Walton, Hallie Coggins")) == score && Score.For(Heard(score, artist: "Hallie Coggins")) == score, "Si riconosce con entrambi i nomi con cui è pubblicato");
        checks.That(Score.For(Heard(score, 201)) == null && Score.For(Heard(score, 0.5)) == null, "Con un'altra durata è un'altra registrazione: i tempi non tornerebbero, quindi niente preset");
        checks.That(new[] { " (Slowed + Reverb)", " - Remix", " (Live)", " (Instrumental)", " (Cover)" }.All(v => Score.For(Heard(score, title: title + v)) == null), "Remix, dal vivo, rallentata, strumentale e cover non lo ricevono");
        checks.That(Score.For(Heard(score, artist: "Un altro artista")) == null && Score.For(Heard(score, title: "Un altro titolo")) == null, "Un altro artista o un altro titolo non lo ricevono");
    }

    static byte[] Json(Variant variant) => JsonSerializer.SerializeToUtf8Bytes(variant, StoreJson.Default.Variant);
    static bool Same(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);

    /// <summary>Un brano già personalizzato e salvato: il preset si aggiunge, non prende il posto di nulla.</summary>
    static void Beside(Checks checks, string folder)
    {
        var score = Score.Find("neon-memories")!;
        var track = Heard(score); var settings = new Settings { Mode = GenerationMode.Adaptive };
        var store = new Store(folder);
        // Com'era un profilo prima della 0.12.0: niente partiture, aspetto fissato con il pulsante.
        var old = new SongProfile { Title = track.Title, Artist = track.Artist, Duration = track.Duration, Variants = [Store.NewVariant(track.Key, settings)] };
        old.Active.Look.Set(P.Accent, 0xFF2040);
        var before = new SongSession(store, settings, track, old, Words(score), null) { };
        (old.Key, old.Album, old.Version) = (track.Key, track.Album, 2);
        before.Keep(null);
        string file = Directory.GetFiles(Path.Combine(folder, "brani"), "*.json").Single(), kept = File.ReadAllText(Path.ChangeExtension(file, ".salvato"));
        var mine = Json(old.Active);
        checks.That(!File.ReadAllText(file).Contains("neon-memories"), "Il profilo di partenza non sa nulla delle partiture");

        var profile = store.LoadSong(track, settings);
        var song = new SongSession(store, settings, track, profile, Words(score), null);
        checks.That(profile.Variants.Count == 2 && profile.Active.Score == score.Key && Same(Json(profile.Variants[0]), mine), "Il preset si aggiunge come seconda versione e si attiva; quella dell'utente è identica, byte per byte");
        checks.That(profile.Gifted && song.Welcome() == score && song.Welcome() == null, "Lo si annuncia una volta sola");
        song.Save();
        checks.That(File.ReadAllText(Path.ChangeExtension(file, ".salvato")) == kept, "L'aspetto fissato dall'utente su disco non è stato toccato");
        checks.That(store.IsKept(track.Key), "Aggiungere il preset non conta come una modifica non salvata");
        profile = store.LoadSong(track, settings);
        checks.That(profile.Variants.Count == 2 && !profile.Gifted && profile.Active.Score == score.Key, "Al secondo ascolto resta attivo e non si aggiunge di nuovo");

        song = new SongSession(store, settings, track, profile, Words(score), null);
        song.UseWritten(false);
        checks.That(song.Active.Score == null && Same(Json(song.Active), mine), "Spento: torna la versione dell'utente");
        song.Save();
        song = new SongSession(store, settings, track, store.LoadSong(track, settings), Words(score), null);
        checks.That(song.Active.Score == null && song.Profile.Variants.Count == 2, "Resta spento anche al prossimo ascolto");
        song.UseWritten(true);
        checks.That(song.Active.Score == score.Key && song.Profile.Variants.Count == 2 && score.Intact(song.Active), "Riacceso: lo stesso di prima, senza doppioni");
        song.Delete(); song.Save();
        song = new SongSession(store, settings, track, store.LoadSong(track, settings), Words(score), null);
        checks.That(song.Profile.Variants.Count == 1 && song.Active.Score == null && song.Written == score, "Eliminato: non ricompare da solo, ma si può ancora accendere");
        song.UseWritten(true);
        checks.That(song.Active.Score == score.Key && score.Intact(song.Active), "Acceso dopo averlo eliminato: di nuovo com'era scritto");
        song.Undo();
        checks.That(song.Active.Score == null && song.Profile.Variants.Count == 1, "Accenderlo si può annullare");
        song.Redo();
        song.Change(() => song.Active.Look.Set(P.Skyline, .3f)); song.Save();
        checks.That(!store.IsKept(track.Key), "Una modifica al preset conta invece come una modifica");
        song.Revert();
        checks.That(song.Active.Score == null && Same(Json(song.Active), mine) && song.Profile.Variants.Exists(v => v.Score == score.Key) && song.Profile.Offered?.Contains(score.Key) == true, "«Torna all'aspetto fissato» riporta quello dell'utente e lascia il preset tra le versioni");

        // Un brano mai personalizzato: spegnendo il preset si trova l'aspetto generato.
        var clean = new Store(folder + "2");
        song = new SongSession(clean, settings, track, clean.LoadSong(track, settings), Words(score), null);
        checks.That(song.Active.Score == score.Key && song.Profile.Variants.Count == 2, "Un brano mai toccato riceve il preset accanto alla versione generata");
        song.Hear(); song.UseWritten(false); song.Hear();
        checks.That(song.Active.Score == null && song.Active.Kept == null, "Spento, l'aspetto torna quello generato");
        Directory.Delete(folder + "2", true);

        // Gli altri brani.
        var other = Heard(score, 200, "Un altro brano", "Un altro artista") with { Key = "ext-altro" };
        var plain = store.LoadSong(other, settings);
        checks.That(plain.Variants.Count == 1 && plain.Offered == null && !plain.Gifted && !JsonSerializer.Serialize(plain, StoreJson.Default.SongProfile).Contains(score.Key), "Un altro brano resta com'era, anche nel file");
    }

    /// <summary>Un profilo vero, in una copia della cartella dei dati: che cosa succede quando il brano torna in ascolto.</summary>
    public static int Real(string folder)
    {
        var checks = new Checks(); var store = new Store(folder); var settings = store.LoadSettings();
        foreach (var file in Directory.GetFiles(Path.Combine(folder, "brani"), "*.json"))
        {
            var old = JsonSerializer.Deserialize(File.ReadAllText(file), StoreJson.Default.SongProfile)!;
            string kept = Path.ChangeExtension(file, ".salvato"), before = File.Exists(kept) ? File.ReadAllText(kept) : "";
            var track = new Track(Path.GetFileNameWithoutExtension(file), old.Title, old.Artist, old.Duration, Album: old.Album);
            var score = Score.For(track);
            var mine = old.Variants.ConvertAll(Json);
            var song = new SongSession(store, settings, track, store.LoadSong(track, settings), new LyricSheet(), null);
            checks.That(mine.Select((m, i) => Kept(JsonNode.Parse(m), JsonNode.Parse(Json(song.Profile.Variants[i])))).All(same => same) && song.Profile.Variants.Count == mine.Count + (score == null ? 0 : 1), $"{mine.Count} versioni dell'utente identiche{(score == null ? ", nessun preset aggiunto" : $"; accanto c'è {score.Name}, attivo: {song.Active.Score == score.Key}")}");
            if (score == null) continue;
            bool was = store.IsKept(track.Key);
            song.Hear(); song.Save();
            checks.That((File.Exists(kept) ? File.ReadAllText(kept) : "") == before && store.IsKept(track.Key) == was, $"L'aspetto fissato resta sul disco com'era ({(before.Length > 0 ? "c'è" : "non c'è")})");
            song.UseWritten(false);
            checks.That(Kept(JsonNode.Parse(mine[old.Current]), JsonNode.Parse(Json(song.Active))), $"Spento il preset torna «{song.Active.Name}», identica");
        }
        return checks.Result();

        // Un file nato prima della 0.9.1 riceve due colori che allora erano impliciti, per tornare identico: è l'unica aggiunta ammessa.
        static bool Kept(JsonNode? was, JsonNode? now) => (was, now) switch
        {
            (JsonObject a, JsonObject b) => a.All(p => b.ContainsKey(p.Key) && Kept(p.Value, b[p.Key])) && b.All(p => a.ContainsKey(p.Key) || p.Key is "fade" or "spark"),
            (JsonArray a, JsonArray b) => a.Count == b.Count && a.Zip(b).All(p => Kept(p.First, p.Second)),
            _ => JsonNode.DeepEquals(was, now),
        };
    }

    /// <summary>Ciò che si può fare a un preset: cambiarlo, ripristinarlo, partire da lì per altro, fissarlo.</summary>
    static void Handled(Checks checks, string folder)
    {
        var score = Score.Find("neon-memories")!;
        var track = Heard(score); var settings = new Settings { Mode = GenerationMode.Adaptive };
        var store = new Store(folder);
        SongSession Open() => new(store, settings, track, store.LoadSong(track, settings), Words(score), null);
        var song = Open();
        var made = song.Show.LookAt(66).ToPatch();
        song.Change(() => { song.Active.Look.Set(P.Skyline, .3f); song.Active.Look.Set(P.LightA, 0x208040); });
        checks.That(!score.Intact(song.Active) && song.Show.LookAt(66).Pick(P.LightA) == 0x208040, "Una modifica dell'utente si vede");
        song.Reset();
        checks.That(score.Intact(song.Active) && Same(JsonSerializer.SerializeToUtf8Bytes(song.Show.LookAt(66).ToPatch(), StoreJson.Default.Patch), JsonSerializer.SerializeToUtf8Bytes(made, StoreJson.Default.Patch)), "«Ripristina il preset» lo riporta identico a com'è stato scritto");
        song.Undo();
        checks.That(!score.Intact(song.Active), "Ripristinarlo si può annullare");
        song.Reset();

        foreach (var (name, act) in new (string, Action)[] { ("Un altro stile", () => song.UseStyle("Minimal")), ("Un altro aspetto", () => song.Regenerate()), ("Un altro modo", () => song.UseMode(GenerationMode.Random)), ("Rigenerare una parte", () => song.Regenerate(Params.Backdrop)) })
        {
            int count = song.Profile.Variants.Count;
            act();
            checks.That(song.Profile.Variants.Count == count + 1 && song.Active.Score == null && song.Profile.Variants.Exists(v => v.Score == score.Key && score.Intact(v)), name + ": nasce una versione nuova e il preset resta intatto");
            song.Undo();
            checks.That(song.Profile.Variants.Count == count && song.Active.Score == score.Key, name + ": annullando si torna al preset");
        }

        song.Keep(null);
        checks.That(score.Intact(song.Active) && store.IsKept(track.Key), "Fissare l'aspetto lascia il preset intatto");
        song = Open();
        checks.That(song.Active.Score == score.Key && Same(JsonSerializer.SerializeToUtf8Bytes(song.Show.LookAt(66).ToPatch(), StoreJson.Default.Patch), JsonSerializer.SerializeToUtf8Bytes(made, StoreJson.Default.Patch)), "Riaperto, si vede la stessa identica scena");
        for (int i = 0; i < 3; i++) song.Hear();
        checks.That(Same(JsonSerializer.SerializeToUtf8Bytes(song.Show.LookAt(66).ToPatch(), StoreJson.Default.Patch), JsonSerializer.SerializeToUtf8Bytes(made, StoreJson.Default.Patch)), "Anche dopo altri ascolti");

        settings.Global.Set(P.Backdrop, 7); settings.Global.Set(P.OverSize, 1.3f);
        song = Open();
        checks.That(song.Show.Base.Pick(P.Backdrop) == Params.BackCity && Math.Abs(song.Show.Base[P.OverSize] - 1.3f) < 1e-4, "Le scelte per tutti i brani non lo cambiano; quelle dell'overlay valgono anche qui");
    }

    /// <summary>Un file scritto dalla 0.12.0 e riaperto da una versione che non conosce le partiture, e viceversa.</summary>
    static void Older(Checks checks, string folder)
    {
        var score = Score.Find("neon-memories")!;
        var track = Heard(score); var settings = new Settings();
        var store = new Store(folder);
        var profile = store.LoadSong(track, settings); store.Save(track.Key, profile);
        string file = Directory.GetFiles(Path.Combine(folder, "brani"), "*.json").Single();
        var node = JsonNode.Parse(File.ReadAllText(file))!;
        // La versione vecchia legge ciò che conosce e riscrive il resto senza queste due voci.
        node.AsObject().Remove("offered"); foreach (var v in node["variants"]!.AsArray()) v!.AsObject().Remove("score");
        var known = JsonSerializer.Deserialize(node.ToJsonString(), StoreJson.Default.SongProfile)!;
        var show = new Show(track, Words(score), known.Active);
        checks.That(known.Active.Kept != null && show.Score == null && show.Base.Pick(P.Backdrop) == Params.BackCity && show.Base.Pick(P.LightA) == score.Look.Values["lightA"], "Una versione precedente apre il profilo e mostra il preset fermo, senza regia");
        File.WriteAllText(file, node.ToJsonString());
        var again = store.LoadSong(track, settings);
        checks.That(again.Variants.Count == 2 && again.Active.Score == score.Key, "Tornando alla versione nuova la regia riprende, senza una seconda copia");
    }

    /// <summary>Chi vince: la regia, le modifiche dell'utente, il movimento ridotto.</summary>
    static void Led(Checks checks)
    {
        var score = Score.Find("neon-memories")!;
        var track = Heard(score); var words = Words(score);
        Show Make(Action<Variant>? edit = null, Patch? limits = null) { var v = score.NewVariant(); edit?.Invoke(v); return new(track, words, v, null, limits); }
        double[] times = [.. Enumerable.Range(0, 124).Select(i => i * 2.0)];
        var plain = Make();
        var moving = Params.All.Where(p => plain.Leads(p.Id)).ToArray();
        checks.That(moving.All(p => times.Select(t => plain.LookAt(t)[p.Id]).Distinct().Count() > 3), $"I {moving.Length} valori della regia cambiano davvero nel brano");
        checks.That(moving.Where(p => p.Kind == ParamKind.Slider).All(p => Enumerable.Range(0, 2470).All(i => Math.Abs(plain.LookAt(i * .1 + .1)[p.Id] - plain.LookAt(i * .1)[p.Id]) <= (p.Max - p.Min) * .09f)), "Nessun valore salta: in un decimo di secondo cambia al massimo del 9% della sua corsa");
        var half = Make(v => v.Look.Set(P.Skyline, score.Look.Values["skyline"] / 2));
        checks.That(times.All(t => Math.Abs(half.LookAt(t)[P.Skyline] - plain.LookAt(t)[P.Skyline] / 2) < .002f), "Un cursore dimezzato dimezza tutta la curva, e la regia resta");
        var painted = Make(v => v.Look.Set(P.LightA, 0x208040));
        checks.That(times.All(t => painted.LookAt(t).Pick(P.LightA) == 0x208040), "Un colore scelto a mano resta quello per tutto il brano");
        var keyed = Make(v => v.Keys.AddRange([new() { Param = "skyline", Time = 0, Value = .5f }, new() { Param = "skyline", Time = 200, Value = .5f }]));
        checks.That(times.All(t => Math.Abs(keyed.LookAt(t)[P.Skyline] - .5f) < 1e-4), "I punti chiave dell'utente prendono il posto della curva");
        var layer = Make(v => { var own = score.Look.Copy().Effects!; own.Find(e => e.Kind == "drizzle")!.Density /= 2; v.Look.Effects = own; });
        checks.That(times.All(t => Math.Abs(Rain(layer, t) - Rain(plain, t) / 2) < .002f), "La pioggia dimezzata segue la stessa curva, più in basso");
        checks.That(times.All(t => Make(v => v.Look.Effects = []).LookAt(t).Effects.Length == 0), "Gli effetti tolti restano tolti");
        var one = Make(v => (v.Lines[3] = new()).Set(P.Accent, 0x00FF80));
        checks.That(one.LineLook(3, 60).Pick(P.Accent) == 0x00FF80 && one.LineLook(4, 60).Pick(P.Accent) != 0x00FF80, "Il colore dato a una frase vale per lei sola");
        var calm = Make(null, SongSession.Limits(new Settings { ReducedMotion = true }));
        checks.That(times.All(t => calm.LookAt(t) is var l && l[P.Camera] == 0 && l[P.Rhythm] == 0 && calm.Lost(t) == 0) && Enumerable.Range(0, words.Lines.Length).All(i => calm.EntranceOf(i) == 1), "Con il movimento ridotto: camera ferma, finestre senza battito, ingressi in dissolvenza");
        var cover = Make(v => v.Look.Set(P.Palette, 1));
        checks.That(!cover.Leads(P.LightA) && cover.Leads(P.Skyline), "Chi vuole i colori della copertina li ottiene, e la regia della luce resta");
        var free = new Show(track, words, new Variant { Seed = 3, Mode = GenerationMode.Hybrid, Style = "Cinematic" });
        checks.That(free.Score == null && free.Lost(50) == 0 && free.RateAt(50) == 1 && !free.Leads(P.Skyline) && times.All(t => free.LookAt(t)[P.Skyline] == 0), "Senza partitura non cambia nulla");
        // Lo sfondo del desktop usa copie senza testo.
        var twin = plain.Twin(new(), false, true);
        checks.That(twin.Score == score && times.All(t => Math.Abs(twin.LookAt(t)[P.BackLight] - plain.LookAt(t)[P.BackLight]) < 1e-5 && twin.Lost(t) == plain.Lost(t)), "Nello sfondo del desktop la regia è la stessa");
        var rest = Show.Rested(track, Look.Default.With(plain.LookAt(246.6).ToPatch()), 1, true, score.Key);
        checks.That(rest.Score == score && rest.LookAt(246.6)[P.Skyline] == plain.LookAt(246.6)[P.Skyline] && Math.Abs(Rain(rest, 246.6) - Rain(plain, 246.6)) < 1e-5, "Finito il brano, e anche al riavvio, resta l'ultima scena");

        static float Rain(Show show, double time) => show.LookAt(time).Effects.First(e => e.Kind == "drizzle").Density;
    }

    /// <summary>Il tempo della scena: dipende solo dal punto del brano, non torna mai indietro e segue le velocità scritte.</summary>
    static void Clock(Checks checks)
    {
        var score = Score.Find("neon-memories")!;
        double worst = 0, sum = 0, slowest = 9; bool forward = true;
        for (double t = 0; t < 260; t += .01)
        {
            if (t > 0) { double gone = .01 - (score.Lost(t) - score.Lost(t - .01)); if (gone <= 0) forward = false; slowest = Math.Min(slowest, gone / .01); }
            worst = Math.Max(worst, Math.Abs(score.Lost(t) - sum)); sum += (1 - score.RateAt(t + .005)) * .01;
        }
        checks.That(forward && worst < .01, $"Il tempo della scena va sempre avanti ed è la somma esatta delle velocità (scarto massimo {worst * 1000:0.0} ms; nel punto più lento scorre a {slowest:0.00})");
        checks.That(score.Pulse(0).X == 0 && score.Pulse(-3) == default && Math.Abs(score.Pulse(score.Tempo!.First + 4 * score.Tempo.Beat).Y - 1) < 1e-4, "La griglia comincia dal primo battito e una battuta dura quattro movimenti");
        double most = 0; for (double t = 10; t < 20; t += 1 / 60.0) most = Math.Max(most, Math.Abs(score.Pulse(t).X - score.Pulse(t - 1 / 60.0).X));
        checks.That(most < .5, $"Il battito sale in più di un fotogramma (al massimo {most:0.00} in un sessantesimo)");
    }
}
