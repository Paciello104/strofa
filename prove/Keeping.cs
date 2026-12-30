using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Controlli sulle configurazioni salvate per brano, sulla copertina come elemento a sé e sui livelli di atmosfera.</summary>
static class Keeping
{
    public static int Run()
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-c" + Environment.ProcessId);
        try
        {
            Kept(checks, Path.Combine(folder, "a"));
            Identity(checks, Path.Combine(folder, "b"));
            Library(checks, Path.Combine(folder, "c"));
            Exchange(checks, Path.Combine(folder, "d"));
            Layers(checks, Path.Combine(folder, "e"));
            Cover(checks, Path.Combine(folder, "f"));
            Older(checks, Path.Combine(folder, "g"));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return checks.Result();
    }

    static LyricSheet Song() => Lrc.Parse(string.Join("\n", Enumerable.Range(0, 40).Select(i => $"[{i / 12:00}:{i % 12 * 5:00}.00]" + (i % 10 >= 7 ? "questo ritornello torna sempre" : $"riga numero {i} del brano di prova"))));

    /// <summary>Tutto ciò che si vede: valori, caratteri, livelli, foto, composizioni e ingressi di ogni frase.</summary>
    static string Print(Show show) => show.StyleName + string.Join(",", Params.All.Select(p => $"{p.Key}={show.Base[p.Id]:R}")) + $"|{show.Base.TextFont}|{show.Base.DisplayFont}|{show.Base.VoiceFont}|{show.Base.Picture}|"
        + string.Join(";", show.Base.Effects.Select(e => $"{e.Kind} {e.On} {e.Front} {e.Amount} {e.Density} {e.Speed} {e.Angle} {e.Size} {e.Opacity} {e.Depth} {e.Color}")) + "|" + string.Join("", Enumerable.Range(0, show.Lyrics.Lines.Length).Select(i => $"{show.KindOf(i)}{show.EntranceOf(i)}"));

    static SongSession Open(string folder, Settings settings, Track track) { var store = new Store(folder); return new(store, settings, track, store.LoadSong(track, settings), Song(), null); }

    static PixelImage Paint(uint color)
    {
        var pixels = new byte[64 * 64 * 4];
        for (int i = 0; i < 64 * 64; i++) (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16), 255);
        return new(pixels, 64, 64);
    }

    /// <summary>
    /// File scritti dalla 0.9.0, quando l'accento tingeva anche riflessi ed effetti e la luce principale anche la sfumatura del testo. Ciò che è stato salvato
    /// deve tornare con gli stessi colori di allora; in una bozza l'accento scelto a mano resta alle scritte, ed è il difetto corretto.
    /// </summary>
    static void Older(Checks checks, string folder)
    {
        var settings = new Settings { Mode = GenerationMode.Hybrid, Style = "Cinematic" };
        foreach (bool keep in new[] { true, false })
        {
            var track = new Track(keep ? "vecchio" : "bozza", keep ? "Vecchio" : "Bozza", "Artista", 200);
            var song = Open(folder, settings, track);
            song.Change(() => { song.Active.Look.Set(P.Accent, 0xFF2040); song.Active.Look.Set(P.LightA, 0x204080); song.Active.Look.Set(P.Base, 0x080808); song.Active.Look.Set(P.Gradient, .6f); song.PatchOf(EditLevel.Scene, 0, 0).Set(P.Accent, 0x20FF40); }, true);
            if (keep) song.Keep(null); else song.Save();
            // Com'era quel file: senza le voci nate dopo.
            string file = Directory.GetFiles(Path.Combine(folder, "brani"), "*.json").First(f => File.ReadAllText(f).Contains(track.Title));
            string text = File.ReadAllText(file), old = text;
            foreach (var id in new[] { P.Spark, P.Fade, P.WavePlace, P.WaveMove, P.WaveX, P.WaveWide, P.WaveLight })
                old = System.Text.RegularExpressions.Regex.Replace(old, "\"" + Params.Of(id).Key + "\"\\s*:\\s*-?[0-9.E+-]+\\s*,?", "");
            old = System.Text.RegularExpressions.Regex.Replace(old, ",(\\s*})", "$1");
            File.WriteAllText(file, old);
            song = Open(folder, settings, track);
            var look = song.Show.Base; var scene = song.Show.SceneLook(0);
            if (keep) checks.That(old != text && look.Pick(P.Accent) == 0xFF2040 && look.Pick(P.Spark) == 0xFF2040 && look.Pick(P.Fade) == Params.Blend(0x080808, 0x204080, 0xFF2040) && scene.Pick(P.Spark) == 0x20FF40 && look.Pick(P.WavePlace) == 0 && look[P.WaveWide] == 1 && look[P.WaveLight] == 1,
                $"Aspetto salvato con la 0.9.0: riflessi {look.Pick(P.Spark):X6} e sfumatura {look.Pick(P.Fade):X6} come allora, anche nella scena, barra audio al posto di prima");
            else checks.That(look.Pick(P.Accent) == 0xFF2040 && look.Pick(P.Spark) != 0xFF2040, $"Bozza con un accento scelto a mano: colora le scritte, i riflessi della scena tornano i suoi ({look.Pick(P.Spark):X6})");
        }
    }

    static void Kept(Checks checks, string folder)
    {
        var settings = new Settings { Mode = GenerationMode.Adaptive };
        var first = new Track("primo", "Primo", "Artista", 200);
        var second = new Track("secondo", "Secondo", "Artista", 180);
        var song = Open(folder, settings, first);
        song.SetCover(Paint(0xE07820));
        song.UseTemplate(false, Templates.Photo);
        song.Change(() =>
        {
            song.OwnLayers(EditLevel.Song, 0).AddRange([Effects.New("rain"), Effects.New("fog")]);
            song.Active.Look.Set(P.Size, 1.3f); song.Active.Look.Set(P.Prop, 4); song.Active.Look.Set(P.PropTurn, 12);
            song.Active.Look.Names["text"] = "Georgia"; song.Active.Look.Names["picture"] = @"C:\foto\mia.jpg";
            song.Profile.OffsetMs = 120;
            song.PatchOf(EditLevel.Line, 3, 0).Set(P.Scale, 1.5f);
            song.Active.Keys.Add(new() { Param = "glow", Time = 10, Value = 1 });
        }, true);
        song.Duplicate();
        song.UseStyle("Neon");
        song.Keep(new WindowPlace { X = 10, Y = 20, Width = 800, Height = 200 });
        var kept = Print(song.Show);
        checks.That(song.Profile.Saved != null && !song.Drifted && song.UnsavedSince == 0, "Salva configurazione: scritta su disco, nessuna modifica in sospeso");

        // Tutto ciò che di solito cambia l'aspetto: scelte per tutti, modo e stile predefiniti, energia dell'audio, riavvio.
        var later = new Settings { Mode = GenerationMode.Random, Style = "Ambient" };
        later.Global.Set(P.Glow, 1.9f); later.Global.Set(P.Backdrop, 9); later.Global.Names["text"] = "Impact"; later.Global.Effects = [Effects.New("snow")];
        song = Open(folder, later, first);
        song.SetLoudness(.95f);
        bool alone = Print(song.Show) == kept;
        song.SetCover(Paint(0xE07820));
        checks.That(alone && Print(song.Show) == kept, "Dopo il riavvio l'aspetto è identico, prima e dopo l'arrivo della copertina, anche con altre scelte per tutti i brani e altra energia");
        song.SetCover(Paint(0x2050D0));
        checks.That(Print(song.Show) != kept && Print(song.Show).Split('|', 2)[1] == kept.Split('|', 2)[1], "Con un'altra copertina cambiano soltanto i colori: caratteri, livelli, composizioni e ingressi restano");
        song.SetCover(Paint(0xE07820));
        checks.That(song.Profile.OffsetMs == 120 && song.Profile.Overlay is { X: 10, Y: 20, Width: 800, Height: 200 }, "Tornano correzione dei tempi e posto dell'overlay");
        checks.That(song.Active.Lines.Count == 1 && song.Active.Keys.Count == 1 && song.Profile.Variants.Count == 2, "Tornano modifiche alle frasi, punti chiave e versioni");
        song.Select(0);
        checks.That(song.Show.Base.Pick(P.Template) == Templates.Photo && song.Show.Base.Effects is [{ Kind: "rain" }, { Kind: "fog" }] && song.Show.Base.Picture == @"C:\foto\mia.jpg" && song.Show.Base[P.PropTurn] == 12, "L'altra versione conserva scena, foto, livelli e copertina suoi");
        song.Undo();

        // Un brano senza configurazione continua a seguire la generazione e le scelte per tutti.
        var free = Open(folder, later, second);
        checks.That(free.Show.Base[P.Glow] == 1.9f && free.Show.Base.Effects is [{ Kind: "snow" }] && free.Active.Kept == null, "Un brano senza configurazione segue la generazione e le scelte per tutti");
        var plain = new Show(second, Song(), Store.NewVariant("secondo", later), later.Global, SongSession.Limits(later), Features.Of(Song(), null));
        checks.That(Print(free.Show) == Print(plain), "Il suo aspetto è quello del sistema generativo, a parità di seed");

        // Modifiche dopo il salvataggio, ritorno, salvataggio di nuovo.
        song.Change(() => song.Active.Look.Set(P.Glow, .05f));
        checks.That(song.Drifted && song.CanRevert && song.Show.Base[P.Glow] == .05f, "Una modifica dopo il salvataggio si vede e viene segnalata");
        song.Save();
        song = Open(folder, later, first);
        checks.That(song.Drifted && song.Show.Base[P.Glow] == .05f, "Con il salvataggio automatico resta anche dopo il riavvio, distinta da quella salvata");
        song.Revert();
        checks.That(Print(song.Show) == kept && !song.Drifted, "Torna a quella salvata: identica");
        song.Undo();
        checks.That(song.Show.Base[P.Glow] == .05f, "Anche questo ritorno si annulla");
        song.Keep(null);
        checks.That(Open(folder, later, first).Show.Base[P.Glow] == .05f && song.Profile.Overlay?.X == 10, "Salvata di nuovo: vale l'ultima, il posto dell'overlay resta");

        float[] Of(string group) => [.. Params.In(group).Select(p => song.Show.Base[p.Id])];
        song.Change(() => song.Active.Look.Clear(P.Glow));
        var before = Params.Generated.ToDictionary(g => g, Of);
        for (int i = 0; i < 6; i++) song.Regenerate(Params.Motes);
        checks.That(Params.Generated.Where(g => g != Params.Motes).All(g => Of(g).SequenceEqual(before[g])) && !Of(Params.Motes).SequenceEqual(before[Params.Motes]), "Rigenerare un gruppo di una configurazione salvata cambia solo quel gruppo");
        song.UseTemplate(false, 0);
        song.Regenerate();
        checks.That(song.Active.Kept == null, "Rigenerare tutto torna al sistema generativo");
    }

    static void Identity(Checks checks, string folder)
    {
        var settings = new Settings();
        static Track Heard(string title, double duration, string album = "Album", string artist = "Artista") => new(Track.ExternalKey(title, artist, album, duration), title, artist, duration, Album: album);
        var store = new Store(folder);
        var song = Open(folder, settings, Heard("Canzone", 201.02));
        song.Keep(null);
        int found = Enumerable.Range(-14, 29).Count(i => store.KeyOf(Heard("Canzone", 201.02 + i / 10.0)) == song.Key);
        checks.That(found == 29, $"La stessa registrazione dichiarata fino a 1,4 s più lunga o corta ritrova la sua configurazione ({found} su 29)");
        var others = new (string Name, Track Track)[]
        {
            ("dal vivo", Heard("Canzone - Live", 201.02)), ("remix", Heard("Canzone (Remix)", 201.02)), ("altra durata", Heard("Canzone", 214)),
            ("altro album", Heard("Canzone", 201.02, "Raccolta")), ("altro artista", Heard("Canzone", 201.02, artist: "Altri")), ("poco più lunga", Heard("Canzone", 204.5)),
        };
        foreach (var (name, track) in others) checks.That(store.KeyOf(track) != song.Key, $"Registrazione diversa, configurazione diversa: {name}");
    }

    static void Library(Checks checks, string folder)
    {
        var settings = new Settings();
        var store = new Store(folder);
        Track a = new("a", "Alfa", "Uno", 100, Album: "Disco"), b = new("b", "Beta", "Due", 120);
        var song = Open(folder, settings, a);
        song.UseStyle("Neon"); song.Change(() => song.Active.Look.Set(P.Size, 1.7f)); song.Keep(null);
        var kept = Print(song.Show);
        var other = Open(folder, settings, b);
        var own = Print(other.Show);
        other.TakeFrom(song.Profile); other.Save();
        checks.That(other.Show.StyleName == "Neon" && other.Show.Base[P.Size] == 1.7f && other.Profile.Variants.Count == 2, "Copia dell'aspetto da un brano a un altro");
        other.Select(0);
        checks.That(Print(other.Show) == own, "L'aspetto che c'era prima resta nella sua versione");
        var songs = store.Songs();
        checks.That(songs.Count == 2 && songs.Exists(s => s.Profile is { Title: "Alfa", Artist: "Uno", Album: "Disco", Duration: 100, Saved: not null }), "Libreria: due brani con titolo, artista, album e durata");

        int version = store.Version;
        store.DeleteSong("a");
        checks.That(store.Songs().Count == 1 && store.DeletedSongs() is [{ Key: "a" }] && store.Version > version, "Eliminazione: il brano passa tra gli eliminati");
        var again = Open(folder, settings, a);
        checks.That(again.Active.Kept == null && again.Profile.Saved == null, "Dopo l'eliminazione il brano riparte dalla generazione, senza copie di riserva che tornano");
        store.RestoreSong("a");
        again = Open(folder, settings, a);
        checks.That(Print(again.Show) == kept && !again.Drifted && again.Profile.Saved != null, "Ripristino: identica a prima");
        store.DeleteSong("a");
        again = Open(folder, settings, a); again.Change(() => again.Active.Look.Set(P.Size, .8f)); again.Save();
        store.RestoreSong("a");
        checks.That(Print(Open(folder, settings, a).Show) == kept && store.DeletedSongs() is [{ Profile: { } swapped }] && swapped.Active.Look.Values.ContainsValue(.8f), "Ripristino con una configurazione più nuova: le due si scambiano, nessuna si perde");
    }

    static void Exchange(Checks checks, string folder)
    {
        var settings = new Settings();
        var track = new Track("esporta-1", "Titolo", "Artista", 100, Path: @"C:\musica\brano.mp3");
        var song = Open(folder, settings, track);
        song.UseLyrics(Lrc.Parse("[00:01.00]parola segretissima\n[00:05.00]altra riga"), true);
        song.Change(() => { song.Profile.CoverPath = @"C:\foto\copertina.png"; song.Active.Look.Names["picture"] = @"C:\foto\sfondo.png"; song.OwnLayers(EditLevel.Song, 0).Add(Effects.New("storm")); });
        song.Keep(new WindowPlace { X = 1, Width = 5, Height = 5 });
        var file = Path.Combine(folder, "esportata.json");
        Store.WriteSong(file, song.Key, song.Profile);
        var text = File.ReadAllText(file);
        checks.That(!text.Contains("segretissima") && !text.Contains("C:\\\\") && !text.Contains("musica") && !text.Contains(".png") && !text.Contains("overlay"), "Esportazione: niente testo, musica, immagini, percorsi o posizioni dello schermo");
        checks.That(song.Profile.CoverPath != null && song.Active.Look.Names.ContainsKey("picture"), "Esportare non tocca la configurazione di partenza");

        var read = Store.ReadSong(file);
        checks.That(read is { Key: "esporta-1", Title: "Titolo" }, "Importazione: riconosciuta");
        var elsewhere = Path.Combine(folder, "altro-pc");
        new Store(elsewhere).Save(read!.Key!, read);
        song.Change(() => song.Active.Look.Names.Remove("picture"));
        song.UseLyrics(Song(), false);
        checks.That(Print(Open(elsewhere, settings, track).Show) == Print(song.Show), "Importata altrove dà lo stesso aspetto");
        checks.That(Store.ReadStyle(file) == null, "Una configurazione non viene scambiata per uno stile");

        string Broken(Func<string, string> change) { var path = Path.Combine(folder, "rotta.json"); File.WriteAllText(path, change(text)); return path; }
        string outside = string.Join("/", "..", "..", "fuori");
        checks.That(Store.ReadSong(Broken(t => t.Replace("esporta-1", outside))) == null, "Una chiave che uscirebbe dalla cartella viene rifiutata");
        checks.That(Store.ReadSong(Broken(t => t[..(t.Length / 2)])) == null && Store.ReadSong(Broken(_ => "{\"variants\":[null],\"key\":\"x\"}")) == null && Store.ReadSong(Broken(_ => "[]")) == null, "File troncati o vuoti: rifiutati senza errori");
        checks.That(Store.ReadSong(Broken(t => t.Replace("\"storm\"", "\"sconosciuto\""))) is { } odd && new Show(track, Song(), odd.Active).Base.Effects.Length == 0, "Un effetto sconosciuto si ignora");
        var stylePath = Path.Combine(folder, "stile.json");
        Store.WriteStyle(stylePath, song.ToStyle("Con temporale"));
        checks.That(Store.ReadSong(stylePath) == null && Store.ReadStyle(stylePath) is { Look.Effects.Count: 1 }, "Un preset porta con sé i suoi effetti e non viene scambiato per un brano");
    }

    static void Layers(Checks checks, string folder)
    {
        var settings = new Settings { Mode = GenerationMode.Hybrid, Style = "Cinematic" };
        var song = Open(folder, settings, new Track("livelli", "Titolo", "", 200));
        var text = Text(song);
        void Add(EditLevel level, string kind, int line = 0) => song.Change(() => song.OwnLayers(level, line).Add(Effects.New(kind)));
        foreach (var kind in Effects.All.Take(Effects.Most + 2)) Add(EditLevel.Song, kind.Key);
        checks.That(song.Show.Base.Effects.Length == Effects.Most, $"Livelli: al massimo {Effects.Most} insieme, anche se il file ne contiene di più");
        for (int i = 0; i < Effects.Most + 2; i++) song.Undo();
        checks.That(song.Show.Base.Effects.Length == 0 && song.Active.Look.Effects == null, "Livelli: annullati uno per volta");

        Add(EditLevel.Song, "rain"); Add(EditLevel.Song, "snow");
        song.Change(() => { var layers = song.OwnLayers(EditLevel.Song, 0); layers[0].On = false; layers[1].Angle = 40; layers[1].Color = 0xFF0000; layers[1].Front = true; });
        checks.That(song.Show.Base.Effects is [{ Kind: "snow", Angle: 40, Color: 0xFF0000, Front: true }], "Livelli: quelli spenti non arrivano al disegno, gli altri tengono i loro valori");
        checks.That(Text(song) == text, "Livelli: aggiungerne non cambia lo stile del testo");
        song.Save();
        song = Open(folder, settings, song.Track);
        checks.That(song.Active.Look.Effects is [{ Kind: "rain", On: false }, { Kind: "snow", Color: 0xFF0000 }], "Livelli: riletti dal disco, compresi quelli spenti");

        int line = song.Show.SceneStart[1];
        Add(EditLevel.Scene, "storm", line);
        checks.That(song.Show.LineLook(line).Effects.Select(e => e.Kind).SequenceEqual(["snow", "storm"]) && song.Show.LineLook(0).Effects.Select(e => e.Kind).SequenceEqual(["snow"]), "Livelli: una scena aggiunge i suoi a quelli del brano, le altre non cambiano");
        song.Change(() => song.Active.Hidden.Add(Params.Atmosphere));
        checks.That(song.Show.Base.Effects.Length == 0 && song.Show.LineLook(line).Effects.Length == 0, "Livelli: nascosti tutti insieme");
        song.Undo();
        settings.Global.Effects = [Effects.New("dust")];
        var other = Open(folder, settings, new Track("altro", "Altro", "", 100));
        song.Renew();
        checks.That(other.Show.Base.Effects is [{ Kind: "dust" }] && song.Show.Base.Effects is [{ Kind: "snow" }], "Livelli per tutti i brani: valgono dove un brano non ha i suoi");

        // Luce dei fulmini: quanto spesso e quanto a lungo, con e senza protezione dai lampi.
        var storm = Effects.New("storm");
        int bolts = 0, lit = 0, last = 0; float slow = 0, jump = 0, previous = 0;
        for (int i = 0; i < 60 * 180; i++)
        {
            float real = Effects.Bolt(storm, i / 60.0, 5, true), soft = Effects.Bolt(storm, i / 60.0, 5, false) % 1;
            if (real < 0 && -real % 1 > .05f) { lit++; if ((int)-real != last) { bolts++; last = (int)-real; } }
            slow = Math.Max(slow, soft); jump = Math.Max(jump, Math.Abs(soft - previous)); previous = soft;
        }
        checks.That(bolts is > 10 and < 30 && lit / 60f / bolts is > .3f and < 1.2f, $"Temporale: {bolts} fulmini in tre minuti, ognuno visibile {lit / 60f / bolts:0.00} s");
        checks.That(slow is > .3f and < .5f && jump < .02f, $"Temporale con protezione: chiarore fino a {slow:0.00}, mai più di {jump:0.000} per fotogramma");
    }

    /// <summary>Tutto ciò che riguarda il testo: ogni parametro fuori dai gruppi della scena, più caratteri, composizioni e ingressi.</summary>
    static string Text(SongSession song) => string.Join(",", Params.All.Where(p => p.Group is not (Params.Prop or Params.Backdrop or Params.Motes or Params.Atmosphere)).Select(p => song.Show.Base[p.Id])) + song.Show.Base.TextFont + song.Show.Base.DisplayFont + song.Show.Base.VoiceFont
        + string.Join("", Enumerable.Range(0, song.Show.Lyrics.Lines.Length).Select(i => $"{song.Show.KindOf(i)}{song.Show.EntranceOf(i)}"));

    static void Cover(Checks checks, string folder)
    {
        int same = 0, shown = 0, back = 0, cases = 0;
        foreach (var style in StyleLibrary.All)
        {
            var song = Open(folder, new Settings { Mode = GenerationMode.Hybrid, Style = style.Name }, new Track("copertina-" + cases++, "Titolo", "", 200));
            string text = Text(song), start = Print(song.Show);
            bool had = song.Show.Base.Pick(P.Prop) > 0;
            song.UseCover(!had);
            if (song.Show.Base.Pick(P.Prop) > 0 != had) shown++;
            if (Text(song) == text) same++;
            song.UseCover(had);
            if (had ? Print(song.Show) == start : song.Show.Base.Pick(P.Prop) == 0) back++;
        }
        checks.That(shown == cases, $"Copertina: si accende e si spegne con tutti i {cases} stili");
        checks.That(same == cases, "Copertina: accenderla o spegnerla non cambia lo stile del testo");
        checks.That(back == cases, "Copertina: riaccesa torna com'era, nello stesso formato");

        var neon = new Settings { Mode = GenerationMode.Hybrid, Style = "Neon" };
        var one = Open(folder, neon, new Track("copertina-x", "Titolo", "", 200));
        one.UseCover(true);
        checks.That(one.Show.Base.Pick(P.Prop) == Params.Sleeve && one.Show.Base.Pick(P.PropBeside) == 1, "Copertina: la prima volta è quella classica, accanto al testo");
        one.Change(() => one.Active.Look.Set(P.Prop, 2));
        one.UseCover(false); one.Save();
        one = Open(folder, neon, one.Track);
        one.UseCover(true);
        checks.That(one.Show.Base.Pick(P.Prop) == 2, "Copertina: anche dopo il riavvio riappare nel formato scelto");
        one.Change(() => one.Active.Hidden.Add(Params.Prop));
        one.UseCover(true);
        checks.That(one.Show.Base.Pick(P.Prop) == 2 && !one.Active.Hidden.Contains(Params.Prop), "Copertina: se era solo nascosta, accenderla la mostra");
    }
}
