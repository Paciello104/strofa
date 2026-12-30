using System.Text;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Identità di artista, album e brano: che cosa resta a ogni ascolto, che cosa può cambiare, e chi vince quando l'utente ha scelto altro.</summary>
static class Identity
{
    public static int Run()
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-i" + Environment.ProcessId);
        try
        {
            Steady(checks, Path.Combine(folder, "a"));
            Albums(checks, Path.Combine(folder, "b"));
            Artists(checks, Path.Combine(folder, "c"));
            Choices(checks, Path.Combine(folder, "d"));
            Learning(checks, Path.Combine(folder, "e"));
            Languages(checks, Path.Combine(folder, "f"));
            Files(checks, Path.Combine(folder, "g"));
            Moods(checks, Path.Combine(folder, "h"));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return checks.Result();
    }

    static LyricSheet Words(params string[] lines) => Lrc.Parse(string.Join("\n", Enumerable.Range(0, 24).Select(i => $"[{(i * 4 + 6) / 60:00}:{(i * 4 + 6) % 60:00}.00]{lines[i % lines.Length]} {(i < lines.Length ? "" : i.ToString())}")));
    static LyricSheet Plain => Words("una riga qualunque del brano", "un'altra riga di prova", "la terza riga del testo");

    static PixelImage Paint(params uint[] colors)
    {
        const int Side = 64;
        var pixels = new byte[Side * Side * 4];
        for (int i = 0; i < Side * Side; i++) { uint c = colors[i / Side * colors.Length / Side]; (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)c, (byte)(c >> 8), (byte)(c >> 16), 255); }
        return new(pixels, Side, Side);
    }
    static readonly PixelImage Warm = Paint(0x201010, 0xC04030, 0xF0C080), Cold = Paint(0x0A1428, 0x2060A0, 0xD0E8F8), Grey = Paint(0x101010, 0x808080, 0xF0F0F0);

    static Track Song(string title, string artist, string album = "", double length = 200) => new(Track.ExternalKey(title, artist, album, length), title, artist, length, Album: album);

    static SongSession Open(string folder, Settings settings, Track track, LyricSheet? words = null, PixelImage? cover = null, CatalogNote? facts = null, bool looked = true, bool hear = true)
    {
        var store = new Store(folder);
        var song = new SongSession(store, settings, track, store.LoadSong(track, settings), words ?? Plain, null);
        song.SetFacts(facts, looked);
        if (cover != null) song.SetCover(cover);
        if (hear) song.Hear();
        return song;
    }

    static CatalogNote Known(int year, params string[] genres) => new() { Genres = [.. genres], Year = year };

    /// <summary>Ciò per cui un artista si riconosce.</summary>
    static string Language(Look look) => $"{look.TextFont.Format()}|{look.DisplayFont.Format()}|{look.VoiceFont.Format()}|{look[P.Case]}|{look[P.Tracking]:R}";
    /// <summary>Ciò per cui si riconosce un album.</summary>
    static string Dress(Look look) => $"{look[P.Print]}|{look[P.PrintMix]:R}|{look[P.Prop]}";
    static string Colors(Look look) => string.Join(",", look.Colors);
    static string Kinds(Look look) => string.Join("+", look.Effects.Select(e => e.Kind).Order());
    static string Layers(Look look) => string.Join(";", look.Effects.Select(e => $"{e.Kind} {e.Amount:R} {e.Density:R} {e.Speed:R} {e.Angle:R} {e.Size:R} {e.Opacity:R} {e.Depth:R}"));
    static string Staging(Show show) => string.Join("", Enumerable.Range(0, show.Lyrics.Lines.Length).Select(i => $"{show.KindOf(i)}{show.EntranceOf(i)} "));
    /// <summary>Ciò che può cambiare da un ascolto all'altro, cioè lo sfondo con le sue luci. Tutto il resto, colori delle scritte compresi, deve restare identico.</summary>
    static readonly P[] Free = [P.Backdrop, P.BackLight, P.BackScale, P.BackMix, P.BackSpeed, P.BackBlur, P.MotesAmount, P.Skyline, P.Lamp, P.Rhythm, P.Phantom, P.Dusk, P.Duo, P.LightA, P.LightB, P.Spark, P.Grain, P.Halation, P.Scanlines, P.Aberration, P.Glitch, P.Liquid, P.Bloom, P.EdgeBlur];
    static string Fixed(Show show) => $"{show.StyleName}|{Language(show.Base)}|{Staging(show)}|" + string.Join(",", Params.All.Where(p => !Free.Contains(p.Id)).Select(p => $"{p.Key}={show.Base[p.Id]:R}"));
    /// <summary>Tutto ciò che si vede, sfondo ed effetti compresi.</summary>
    static string Whole(Show show) => Fixed(show) + "|" + string.Join(",", Free.Select(p => $"{show.Base[p]:R}")) + "|" + Layers(show.Base);

    // ------------------------------------------------------------ lo stesso brano, tante volte

    static void Steady(Checks checks, string folder)
    {
        checks.That(new Settings().Looks == LookChoice.Identity, "In un'installazione nuova l'aspetto viene da artista e album");
        var settings = new Settings();
        var track = Song("Titolo", "Artista", "Disco");
        var (seen, atmospheres, seeds, grounds) = (new HashSet<string>(), new HashSet<string>(), new HashSet<ulong>(), new List<int>());
        SongSession? song = null;
        for (int i = 0; i < 16; i++)
        {
            // Metà delle volte si riapre tutto dal disco, metà il brano ricomincia restando aperto.
            if (i % 2 == 0) song = Open(folder, settings, track, cover: Warm); else song!.Hear();
            seen.Add(Fixed(song.Show)); atmospheres.Add(Layers(song.Show.Base)); seeds.Add(song.Show.Seed); grounds.Add(song.Show.Base.Pick(P.Backdrop));
        }
        checks.That(seen.Count == 1, "Lo stesso brano ascoltato 16 volte, metà riaperto dal disco: stile, caratteri, colori delle scritte, stampa, composizioni e ingressi sono sempre gli stessi");
        checks.That(atmospheres.Count == 16 && seeds.Count == 16, "Gli effetti sono nuovi ogni volta");
        checks.That(grounds.Distinct().Count() >= 8 && grounds.Zip(grounds.Skip(1)).All(g => g.First != g.Second), $"Anche lo sfondo: {grounds.Distinct().Count()} diversi, mai lo stesso due volte di seguito");
        checks.That(grounds.Count(g => g is Params.BackImage or Params.BackCover) <= 3, $"La copertina fa da sfondo {grounds.Count(g => g is Params.BackImage or Params.BackCover)} volte su 16");
        checks.That(song!.UnsavedSince == 0 && !song.CanUndo && !new Store(folder).HasSong(track.Key), "Ascoltare non conta come una modifica e non scrive nulla nel profilo del brano");
        int moved = 0;
        var (shape, drift) = (Fixed(song.Show), "");
        for (int i = 0; i < 200; i++)
        {
            var before = song.Show.Base;
            song.Hear();
            if (before.Pick(P.Backdrop) != song.Show.Base.Pick(P.Backdrop) && Layers(before) != Layers(song.Show.Base)) moved++;
            if (Fixed(song.Show) != shape) drift = string.Join(" ", shape.Split('|', ',').Except(Fixed(song.Show).Split('|', ',')));
        }
        checks.That(moved == 200 && drift.Length == 0, $"Altri 200 ascolti: ogni volta un altro sfondo con altri effetti, e il linguaggio non si muove {drift}");
        foreach (var (title, artist) in new[] { ("Titolo", "ARTISTA"), ("Titolo", "Artista feat. Ospite"), ("Titolo", "Ártista, Ospite") })
            checks.That(Language(Open(folder, settings, Song(title, artist, "Disco"), cover: Warm).Show.Base) == Language(song.Show.Base), $"«{artist}» è lo stesso artista");
        var nobody = Enumerable.Range(0, 6).Select(_ => Fixed(Open(folder, settings, Song("Senza nome", ""), cover: Cold).Show)).Distinct().Count();
        checks.That(nobody == 1, "Un brano senza artista ha comunque un aspetto che resta");
        var odd = Enumerable.Range(0, 6).Select(_ => Fixed(Open(folder, new Settings { Mode = GenerationMode.Random }, Song("Titolo", "Un altro"), cover: Cold).Show)).Distinct().Count();
        checks.That(odd == 1, "Anche scelto a caso, il linguaggio di un artista è sempre quello");
    }

    // ------------------------------------------------------------ album

    static void Albums(Checks checks, string folder)
    {
        var settings = new Settings();
        string[][] texts = [["solo e triste piango ancora", "lacrime e addio nella pioggia"], ["balliamo insieme sotto il sole", "festa e luce tutta estate"], ["una riga qualunque", "un'altra riga ancora"], ["fuoco e rabbia senza paura", "combatto e grido forte"]];
        var songs = texts.Select((t, i) => Open(folder, settings, Song("Brano " + i, "Banda", "Primo disco"), Words(t), Warm).Show).ToArray();
        checks.That(songs.Select(s => Language(s.Base)).Distinct().Count() == 1 && songs.Select(s => s.StyleName).Distinct().Count() == 1, "I brani di un album hanno gli stessi caratteri e lo stesso linguaggio");
        checks.That(songs.Select(s => Dress(s.Base)).Distinct().Count() == 1, "e la stessa stampa della foto");
        // Lo sfondo cambia a ogni brano, ma ogni album ne preferisce alcuni: due metà dello stesso disco si somigliano più di due dischi diversi.
        double[] Taste(int disc, int half)
        {
            var often = new double[Params.Backdrops.Length];
            for (int i = 0; i < 90; i++) often[Open(folder, settings, Song($"Brano {half}-{i % 30}", "Banda", "Disco scelto " + disc), Plain, Warm).Show.Base.Pick(P.Backdrop)]++;
            return often;
        }
        var tastes = Enumerable.Range(0, 10).Select(d => (Taste(d, 0), Taste(d, 1))).ToArray();
        // Conta lo scarto dalla media di tutti: ciò che piace all'artista è comune a ogni suo album.
        var usual = Enumerable.Range(0, tastes[0].Item1.Length).Select(i => tastes.Average(t => (t.Item1[i] + t.Item2[i]) / 2)).ToArray();
        double Alike(double[] a, double[] b)
        {
            var (x, y) = (a.Zip(usual, (o, u) => o - u).ToArray(), b.Zip(usual, (o, u) => o - u).ToArray());
            return x.Zip(y).Sum(p => p.First * p.Second) / Math.Sqrt(x.Sum(o => o * o) * y.Sum(o => o * o));
        }
        double within = tastes.Average(t => Alike(t.Item1, t.Item2)), across = Enumerable.Range(0, 10).SelectMany(a => Enumerable.Range(0, 10).Where(b => b != a).Select(b => Alike(tastes[a].Item1, tastes[b].Item2))).Average();
        checks.That(within > across + .2, $"Ogni album ha sfondi che preferisce: due metà dello stesso si somigliano {within:0.00}, due album diversi {across:0.00}");
        checks.That(songs.Select(s => s.Base[P.Speed]).Distinct().Count() > 2 && songs.Select(Staging).Distinct().Count() == songs.Length, "Ogni brano ha però il suo passo e le sue composizioni");

        var others = Enumerable.Range(0, 10).Select(i => Open(folder, settings, Song("Brano", "Banda", "Disco " + i), Plain, i % 2 == 0 ? Cold : Warm).Show).ToArray();
        checks.That(others.All(o => Language(o.Base) == Language(songs[0].Base)), "Dieci album dello stesso artista: il linguaggio resta quello");
        checks.That(others.Zip(others.Skip(1)).All(p => Colors(p.First.Base) != Colors(p.Second.Base)), "e i colori della sua copertina");
        // Una riedizione è lo stesso album.
        string Of(string album) => Dress(Open(folder, settings, Song("Brano", "Banda", album), Plain, Warm).Show.Base);
        checks.That(Of("Primo disco (Deluxe Edition)") == Of("Primo disco"), "L'edizione estesa di un album ha la veste dell'originale");
    }

    // ------------------------------------------------------------ artisti

    static void Artists(Checks checks, string folder)
    {
        var settings = new Settings();
        (string Genre, int Year, PixelImage Cover)[] kinds = [("rock", 1994, Warm), ("pop", 2015, Cold), ("hip hop", 2004, Grey), ("ambient", 2009, Cold), ("metal", 1988, Grey), ("jazz", 1961, Warm), ("electronic", 2012, Cold), ("folk", 2008, Warm), ("phonk", 2022, Warm), ("synthwave", 2018, Cold), ("r&b", 2001, Warm), ("punk", 1979, Grey)];
        var found = new Dictionary<string, int>();
        for (int i = 0; i < 48; i++)
        {
            var (genre, year, cover) = kinds[i % kinds.Length];
            var show = Open(folder, settings, Song("Brano", "Artista numero " + i, "Disco"), Plain, cover, Known(year, genre)).Show;
            found[show.StyleName] = found.GetValueOrDefault(show.StyleName) + 1;
        }
        Console.WriteLine("       " + string.Join(", ", found.OrderByDescending(f => f.Value).Select(f => $"{f.Key} {f.Value}")));
        checks.That(found.Count >= 9, $"48 artisti di 12 generi: {found.Count} linguaggi diversi");
        checks.That(found.Values.Max() <= 12, $"nessuno domina: il più frequente ne ha {found.Values.Max()}");

        string Of(string artist, PixelImage cover, LyricSheet words, int year, params string[] genres) => Open(folder, settings, Song("Brano", artist, "Disco"), words, cover, Known(year, genres)).Show.StyleName;
        float Energy(string style) => StyleLibrary.Find(style)!.Energy;
        var calm = Enumerable.Range(0, 8).Select(i => Of("Quieto " + i, Cold, Plain, 2010, "ambient", "drone")).ToArray();
        var wild = Enumerable.Range(0, 8).Select(i => Of("Furioso " + i, Warm, Words("fuoco e rabbia", "combatto e grido", "corri e distruggi"), 2020, "phonk", "trap")).ToArray();
        checks.That(calm.Average(Energy) < wild.Average(Energy) - .25, $"La musica d'ambiente ha linguaggi più calmi del phonk: {string.Join(", ", calm.Distinct())} contro {string.Join(", ", wild.Distinct())}");
        var words = Words("夜の駅で君を待つ", "雨の音だけが響く", "窓の外は青い");
        var east = Enumerable.Range(0, 8).Select(i => Of("日本 " + i, Cold, words, 2021, "j-pop")).ToArray();
        checks.That(east.Count(s => StyleLibrary.Find(s)!.World!.Eastern) >= 5, $"I testi giapponesi trovano un linguaggio pensato per loro: {string.Join(", ", east.Distinct())}");
        var west = Enumerable.Range(0, 24).Select(i => Of("Occidente " + i, Cold, Plain, 2021, "pop")).ToArray();
        checks.That(west.All(s => !StyleLibrary.Find(s)!.World!.Eastern), "che non va mai a un testo occidentale");
    }

    // ------------------------------------------------------------ le scelte dell'utente vincono

    static void Choices(Checks checks, string folder)
    {
        var settings = new Settings();
        var track = Song("Scelto", "Artista scelto", "Disco");
        var song = Open(folder, settings, track, cover: Warm);
        song.Change(() => { song.Active.Look.Set(P.Print, 3); song.Active.Look.Names["text"] = "Georgia 700"; song.Active.Look.Set(P.Entrance, 4); });
        song.Save();
        var again = Open(folder, settings, track, cover: Warm).Show;
        checks.That(again.Base.Pick(P.Print) == 3 && again.Base.TextFont.Format() == "Georgia 700" && Enumerable.Range(0, 24).All(i => again.EntranceOf(i) == 4), "Stampa, caratteri e ingresso scelti a mano restano, sopra all'identità");
        song.Keep(null);
        var kept = Whole(song.Show);
        var seen = new HashSet<string>();
        for (int i = 0; i < 6; i++) { var other = Open(folder, settings, track, cover: Warm); seen.Add(Whole(other.Show)); }
        song.UseWorld(Direction.Worlds.First(w => w.Name != song.Show.StyleName).Name);
        seen.Add(Whole(Open(folder, settings, track, cover: Warm).Show));
        checks.That(seen.Count == 1 && seen.First() == kept, "Un aspetto salvato resta identico, sfondo ed effetti compresi, anche se dell'artista si cambia il linguaggio");

        var styled = Open(folder, settings, Song("Con stile", "Artista scelto", "Disco"), cover: Warm);
        styled.UseStyle("Neon");
        var name = styled.Show.StyleName; styled.Hear();
        checks.That(name == "Neon" && styled.Show.StyleName == "Neon", "Lo stile scelto per un brano resta agli ascolti successivi");
        checks.That(Open(folder, settings, Song("Senza stile", "Artista scelto", "Disco"), cover: Warm).Show.StyleName != "Neon", "e non passa agli altri brani dell'artista");

        settings.Global.Set(P.Print, 2); settings.Global.Set(P.Size, 1.3f);
        var all = Open(folder, settings, Song("Per tutti", "Artista scelto", "Disco"), cover: Warm).Show.Base;
        checks.That(all.Pick(P.Print) == 2 && all[P.Size] == 1.3f, "Le scelte «per tutti i brani» vincono sull'identità");

        var free = new Settings();
        var one = Open(folder, free, Song("Uno", "Con un altro aspetto", "Disco"), cover: Warm);
        var (first, whole) = (Fixed(one.Show), Whole(one.Show)); var world = one.Artist!.World;
        one.Regenerate();
        bool changed = Fixed(one.Show) != first && one.Show.StyleName != world;
        checks.That(changed && one.Artist!.World == world, "«Prova un altro aspetto» cambia questo ascolto, non l'identità dell'artista");
        one.Undo();
        checks.That(Whole(one.Show) == whole, "e si può annullare: torna anche lo stesso sfondo");
        checks.That(Fixed(Open(folder, free, Song("Uno", "Con un altro aspetto", "Disco"), cover: Warm).Show) == first, "Al prossimo ascolto, se non lo si salva, torna l'identità");
    }

    // ------------------------------------------------------------ ciò che arriva dopo

    static void Learning(Checks checks, string folder)
    {
        var settings = new Settings();
        int moved = 0, settled = 0, same = 0;
        for (int i = 0; i < 12; i++)
        {
            var track = Song("Brano", "In arrivo " + i, "Disco");
            var song = Open(folder, settings, track, looked: false);
            var (before, seed) = (song.Show.StyleName, song.Show.Seed);
            bool wondered = song.Wonders && !song.Artist!.Settled;
            song.SetCover(Grey); song.SetFacts(Known(1985, "synthwave", "new wave"), true);
            if (song.Revise(.8) && song.Show.StyleName != before) moved++;
            if (wondered && song.Artist!.Settled && !song.Wonders && song.Show.Seed == seed) settled++;
            // Da qui in poi l'archivio può dire quello che vuole.
            var decided = song.Show.StyleName;
            song.SetFacts(Known(2020, "ambient"), true); song.Hear();
            var later = Open(folder, settings, Song("Un altro brano", "In arrivo " + i, "Altro disco"), Words("fuoco rabbia", "grido e combatto"), Warm, Known(2020, "metal"));
            if (song.Show.StyleName == decided && later.Show.StyleName == decided) same++;
        }
        checks.That(settled == 12, "Quando arrivano copertina e genere l'identità provvisoria diventa definitiva, senza far ripartire le particelle");
        checks.That(moved > 0, $"e tiene conto di ciò che ha saputo: {moved} volte su 12 il linguaggio è cambiato, prima che comparisse una parola");
        checks.That(same == 12, "Da allora non cambia più, qualunque cosa si venga a sapere dopo e qualunque brano si ascolti");

        var slow = Open(folder, settings, Song("Tardi", "Lento", "Disco"), looked: false);
        var shape = Fixed(slow.Show);
        slow.SetFacts(Known(1970, "metal"), true);
        checks.That(!slow.Revise(9) && Fixed(slow.Show) == shape, "Se le parole sono già comparse non cambia nulla: se ne terrà conto la prossima volta");
        slow.Hear();
        checks.That(!slow.Artist!.Settled, "Senza copertina resta provvisoria");
        slow.SetCover(Grey);
        slow.Revise(0);
        checks.That(slow.Artist!.Settled, "e si decide quando la copertina c'è");

        var touched = Open(folder, settings, Song("Toccato", "Impaziente", "Disco"), looked: false);
        touched.Change(() => touched.Active.Look.Set(P.Size, 1.4f));
        shape = Fixed(touched.Show);
        touched.SetFacts(Known(1970, "metal"), true);
        checks.That(!touched.Revise(.5) && Fixed(touched.Show) == shape, "Dopo una modifica dell'utente la composizione non si muove più da sola");
        var kept = Open(folder, new Settings { RandomLooks = false }, Song("Fisso", "Fermo", "Disco"), looked: false);
        checks.That(!kept.Wonders && !kept.Revise(0) && kept.Active.Take == null, "Con «Sempre uguale» la direzione artistica non interviene e non chiede nulla");
        var fresh = Open(folder, new Settings { FreshLooks = true }, Song("Nuovo", "Mutevole", "Disco"), looked: false);
        fresh.SetFacts(Known(1970, "metal"), true);
        checks.That(!fresh.Wonders && !fresh.Revise(0) && fresh.Artist is null or { Settled: false }, "Con «Sempre nuovo» dell'artista si tengono solo i generi, che servono a scegliere lo sfondo: nessun linguaggio fissato");
    }

    // ------------------------------------------------------------ cambiare linguaggio

    static void Languages(Checks checks, string folder)
    {
        var settings = new Settings();
        var worlds = Direction.Worlds;
        checks.That(worlds.Length >= 14 && worlds.All(w => w.World!.Prints.Length > 0 && w.World.Moods.Length == 6 && w.World.Cover.Length == 3 && w.Fonts.Length > 0 && w.Note.Length > 0), $"{worlds.Length} linguaggi, tutti completi");
        var stray = worlds.SelectMany(w => w.World!.Air.Where(a => Effects.Find(a) == null).Select(a => $"{w.Name}: {a}")
            .Concat(w.Entrances.Concat(w.World.CalmEntrances).Concat(w.World.LivelyEntrances).Where(e => e < 0 || e >= Params.Entrances.Length).Select(e => $"{w.Name}: ingresso {e}"))
            .Concat(w.World.Prints.Where(p => p < 0 || p >= Params.Prints.Length).Select(p => $"{w.Name}: stampa {p}"))
            .Concat(w.Look.Values.Keys.Where(k => Params.Find(k) == null).Select(k => $"{w.Name}: {k}"))).ToArray();
        checks.That(stray.Length == 0, "Nessun linguaggio usa effetti, ingressi, stampe o parametri che non esistono " + string.Join("; ", stray));
        using (var text = new TextEngine())
        {
            var missing = worlds.SelectMany(w => w.Fonts.SelectMany(f => f)).Select(f => FontSpec.Parse(f).Family).Distinct().Where(f => !text.Has(f)).ToArray();
            checks.That(missing.Length == 0, "Tutti i caratteri dei linguaggi ci sono in Windows " + string.Join(", ", missing));
        }
        var song = Open(folder, settings, Song("Uno", "Cambiato", "Disco"), cover: Cold);
        var chosen = worlds.First(w => w.Name != song.Show.StyleName).Name;
        song.UseWorld(chosen);
        var other = Open(folder, settings, Song("Due", "Cambiato", "Altro"), cover: Warm, facts: Known(1999, "metal"));
        checks.That(song.Show.StyleName == chosen && other.Show.StyleName == chosen && other.Artist!.Chosen, "Il linguaggio scelto a mano vale subito e per tutti i brani dell'artista, anche dopo aver riaperto");
        other.FreeWorld();
        checks.That(other.Artist is { Chosen: false } && Open(folder, settings, Song("Tre", "Cambiato", "Disco"), cover: Cold).Artist is { Chosen: false }, "Si può tornare a lasciar scegliere Strofa");
        song.UseWorld("Uno stile che non esiste");
        checks.That(song.Artist!.World != "Uno stile che non esiste", "Un linguaggio che non esiste non si può scegliere");
        foreach (var world in worlds)
        {
            song.UseWorld(world.Name);
            var told = Direction.Tell(song.Active.Take!);
            if (song.Show.StyleName != world.Name || told.Length < 12) checks.That(false, $"{world.Name}: {song.Show.StyleName}, «{told}»");
        }
        checks.That(true, "Ogni linguaggio si può scegliere e si racconta: «" + Direction.Tell(song.Active.Take!) + "»");
    }

    // ------------------------------------------------------------ file e impostazioni

    static void Files(Checks checks, string folder)
    {
        Directory.CreateDirectory(folder);
        Settings Read(string json) { File.WriteAllText(Path.Combine(folder, "impostazioni.json"), json); return new Store(folder).LoadSettings(); }
        checks.That(Read("""{"version":2,"randomLooks":true}""").Looks == LookChoice.Identity, "Dalla 0.10.0, con gli effetti nuovi a ogni ascolto: ora l'aspetto viene da artista e album");
        checks.That(Read("""{"version":2,"randomLooks":false}""").Looks == LookChoice.Fixed, "Chi aveva scelto un aspetto sempre uguale lo ritrova");
        var settings = new Settings { Looks = LookChoice.Fresh };
        checks.That(JsonSerializer.Deserialize(JsonSerializer.Serialize(settings, StoreJson.Default.Settings), StoreJson.Default.Settings)!.Looks == LookChoice.Fresh, "La scelta «Sempre nuovo» si conserva");

        settings = new Settings();
        var track = Song("Brano", "Conservato", "Disco");
        var before = Fixed(Open(folder, settings, track, cover: Cold).Show);
        Open(folder, settings, Song("Altro", "Conservato", "Altro disco"), cover: Warm);
        var file = Path.Combine(folder, "identita.json");
        checks.That(File.Exists(file) && new FileInfo(file).Length < 4000, "Le identità stanno in un file loro, piccolo");
        File.WriteAllText(file, "{ rotto");
        checks.That(Fixed(Open(folder, settings, track, cover: Cold).Show) == before, "Se il file si rovina si usa la copia precedente");
        File.WriteAllText(file, "{ rotto"); File.WriteAllText(file + ".bak", "");
        checks.That(Fixed(Open(folder, settings, track, cover: Cold).Show) == before, "Senza nemmeno la copia si decide di nuovo, e dalle stesse notizie nasce la stessa identità");
        var gallery = new Gallery(file);
        var artist = gallery.All.First(); artist.World = "Uno stile tolto"; gallery.Put(Direction.KeyOf("Conservato"), artist); gallery.Save();
        checks.That(Open(folder, settings, track, cover: Cold).Show.StyleName is { Length: > 0 } now && now != "Uno stile tolto", "Se uno stile non c'è più, l'artista ne riceve un altro");
        File.Delete(file); File.Delete(file + ".bak"); Directory.CreateDirectory(file);
        var song = Open(folder, settings, track, cover: Cold);
        var held = Fixed(song.Show); song.Hear();
        checks.That(Fixed(song.Show) == held && song.Artist != null, "Se il file non si può scrivere l'identità resta comunque per tutta la sessione");
        Directory.Delete(file);
    }

    // ------------------------------------------------------------ stato d'animo

    static void Moods(Checks checks, string folder)
    {
        (string Name, Feeling Wanted, string[] Lines)[] cases =
        [
            ("italiano, malinconico", Feeling.Sad, ["piango ancora per il nostro addio", "la solitudine mi fa soffrire", "quante lacrime e quanti rimpianti"]),
            ("inglese, allegro", Feeling.Bright, ["we are dancing in the sunshine", "happy and free this summer", "everybody smile tonight"]),
            ("inglese, aggressivo", Feeling.Fierce, ["burning in the fire", "fight the war and scream", "blood and rage"]),
            ("spagnolo, malinconico", Feeling.Sad, ["lloro por tu adios", "tanta tristeza y soledad", "me duele el dolor"]),
            ("giapponese, malinconico", Feeling.Sad, ["涙が止まらない", "さよならを言えない", "寂しい夜に泣く"]),
            ("francese, intimo", Feeling.Tender, ["mon amour dans mes bras", "un baiser tendre", "ton coeur et le mien"]),
        ];
        foreach (var (name, wanted, lines) in cases) checks.That(Mood.Of(Words(lines), "").Main == wanted, $"Testo {name}: {Mood.Name(Mood.Of(Words(lines), "").Main)}");
        checks.That(Mood.Of(Plain, "").Main == Feeling.Plain, "Un testo che non dice niente resta neutro");
        checks.That(Mood.Of(Words("una riga qualunque con amore", "e altre parole ancora", "senza alcun segno"), "").Main == Feeling.Plain, "Una parola sola non basta a decidere");
        checks.That(Mood.Of(new LyricSheet(), "").Main == Feeling.Plain, "Senza testo non si inventa uno stato d'animo");

        var settings = new Settings();
        // La luce si legge nella direzione artistica: quella che si vede dipende anche dallo sfondo uscito.
        var lit = new List<float>();
        Look Of(string title, params string[] lines) { var song = Open(folder, settings, Song(title, "Cantautore", "Disco"), Words(lines), Cold); lit.Add(song.Active.Take!.Look.Values["backLight"]); return song.Show.Base; }
        var (sad, bright, fierce) = (Of("Uno", cases[0].Lines), Of("Due", cases[1].Lines), Of("Tre", cases[2].Lines));
        checks.That(sad[P.Speed] < bright[P.Speed] && sad[P.Motion] < fierce[P.Motion] && lit[0] < lit[1] && sad[P.Vignette] > bright[P.Vignette],
            $"Lo stesso artista: il brano malinconico è più lento ({sad[P.Speed]:0.00} contro {bright[P.Speed]:0.00}), più fermo e più buio di quello allegro");
        checks.That(new[] { sad, bright, fierce }.All(l => l.Effects.Length is >= 1 and <= 3), "Mai più di tre effetti insieme: " + string.Join(" | ", new[] { sad, bright, fierce }.Select(Kinds)));
        var calm = Open(folder, new Settings { ReducedMotion = true }, Song("Tre", "Cantautore", "Disco"), Words(cases[2].Lines), Cold).Show.Base;
        checks.That(calm.Effects.All(e => e.Kind is not ("rain" or "sparks")), "Con «Movimento ridotto» niente pioggia né scintille");
    }
}
