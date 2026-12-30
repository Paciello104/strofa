using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Che cosa si vede ascoltando tanti brani diversi: quali sfondi, quali effetti, quanto spesso tornano. Titoli, artisti e testi sono inventati.</summary>
static partial class Variety
{
    public sealed record Tune(string Name, string[] Genres, int Year, uint[] Colors, string[] Lines, double Every = 4, float? Loudness = null)
    {
        public string Artist => "Gli " + Name;
        public string Album => "Disco di " + Name;
    }

    // Copertine: poche fasce di colore, abbastanza per una tavolozza.
    static readonly uint[] Night = [0x060A18, 0x122A5A, 0x3A6AB0, 0xB0C8E8], Dusk = [0x1A1040, 0x6A2A7A, 0xE0703A, 0xF8C070], Rust = [0x1A0C08, 0x7A3418, 0xC8782A, 0xE8C890], Blood = [0x080404, 0x5A0A10, 0xC01818, 0xE8D8D0],
        Wood = [0x0A120A, 0x24482A, 0x5A8A4A, 0xC8D8A8], Pink = [0x2A1020, 0xB03A7A, 0xF08AB0, 0xFFE0EC], Neon = [0x080414, 0x5A10C0, 0xF020A0, 0x20E0F0], Ink = [0x080808, 0x4A4A4A, 0x9A9A9A, 0xF0F0F0], Sea = [0x04202A, 0x0E6A80, 0x4AB8C0, 0xE8F4E8],
        Sun = [0xE84A20, 0xF8A020, 0xF8D840, 0xFFF4D0], Violet = [0x100818, 0x3A1E6A, 0x7A4AB8, 0xD0B8F0], Snow = [0x8A98A8, 0xB8C8D8, 0xE0E8F0, 0xFFFFFF];

    static readonly string[] Rain = ["piove ancora sui vetri di casa", "piango piano e tu non torni", "lacrime e solitudine nella pioggia", "un addio che fa male"], Lost = ["i miss you when the evening falls", "all the tears i cried are gone", "lonely in an empty room", "goodbye my broken year"],
        Love = ["ti amo e il cuore lo sa", "un bacio e poi un abbraccio", "resta vicino a me insieme", "dolce la tua pelle"], Kiss = ["hold me close my darling", "kiss me softly in your arms", "my heart belongs with yours", "love me tender and slow"],
        Fight = ["fuoco e rabbia nelle vene", "combatto e grido senza paura", "brucia tutto questa guerra", "sangue e potere"], Riot = ["we fight and we scream tonight", "burning rage in my blood", "smash the wall and run", "break it down with fire"],
        Party = ["balliamo insieme tutta la notte", "festa e luce sotto il sole", "ridere e cantare ancora", "estate felice con te"], Shine = ["dancing in the summer sunshine", "we are happy we are free", "smile and celebrate the light", "golden party on the floor"],
        Ghost = ["ombre e fantasmi nel buio", "la notte porta paura", "un demone nella tomba", "nero veleno e morte"], Haunt = ["shadows creeping in the dark", "ghosts are calling from the grave", "fear the night of evil", "a monster in my nightmare"],
        Dream = ["sogno le stelle e la luna", "il cielo infinito sopra il mare", "nuvole lente nel vento", "silenzio e neve"], Float = ["dreaming under silent stars", "the ocean and the moon", "floating through the endless sky", "clouds are drifting to heaven"],
        Wave = ["il mare e le onde piano", "la spiaggia calma al mattino", "acqua chiara e vento", "onde lente sulla sabbia"], Street = ["luci della città sui tetti", "la strada bagnata di notte", "finestre accese e neon", "un taxi nella metropoli"],
        Road = ["miles of road and mountains", "dust on the old highway", "the river and the hills at sunset", "home beyond the valley"], Words = ["una riga qualunque del brano", "un'altra riga di prova", "la terza riga del testo", "ancora una frase"],
        Yoru = ["夜の駅で星を見る", "月の光が静かに", "君と夢の空へ", "風が海を渡る"], None = [];

    public static readonly Tune[] Tunes =
    [
        new("Vetri", ["ballad", "pop"], 2016, Night, Rain, 6), new("Stanze", ["indie folk", "singer-songwriter"], 2012, Ink, Lost, 6), new("Carezza", ["r&b", "soul"], 2019, Pink, Love, 5), new("Velours", ["jazz", "vocal jazz"], 1961, Rust, Kiss, 7),
        new("Sirene", ["punk", "hardcore punk"], 1988, Blood, Fight, 1.6), new("Ferro", ["metal", "thrash metal"], 1991, Ink, Riot, 1.7), new("Piazza", ["dance-pop", "pop"], 2018, Sun, Party, 2.2), new("Mirrorball", ["disco", "funk"], 1978, Dusk, Shine, 2.4),
        new("Cripta", ["gothic rock", "darkwave"], 1986, Violet, Ghost, 4), new("Hollow", ["witch house", "dark ambient"], 2013, Ink, Haunt, 6), new("Lunario", ["dream pop", "shoegaze"], 2010, Violet, Dream, 6), new("Halo", ["ambient", "new age"], 2005, Sea, Float, 9),
        new("Risacca", ["bossa nova", "latin"], 1974, Sea, Wave, 5), new("Metropoli", ["hip hop", "boom bap"], 1996, Night, Street, 1.7), new("Highway", ["country", "americana"], 1983, Rust, Road, 4), new("Hoshizora", ["j-pop", "anime"], 2020, Violet, Yoru, 4),
        new("Griglia", ["synthwave", "retrowave"], 2015, Neon, Street, 4, .6f), new("Voltaggio", ["techno", "electronic"], 2017, Neon, None, 4, .85f), new("Pulsar", ["trance", "electronic"], 2001, Night, Float, 4, .8f), new("Sottobanco", ["phonk", "trap"], 2022, Blood, Fight, 1.5),
        new("Brace viva", ["flamenco", "latin"], 1999, Blood, ["fuego y sangre en la guitarra", "quemar la noche con rabia", "grito de guerra y luz", "mi corazon es fuego"], 2.4), new("Nevaio", ["post-rock", "ambient"], 2008, Snow, Dream, 8), new("Abetaia", ["folk", "celtic"], 2003, Wood, ["nel bosco verde tra gli alberi", "la nebbia sulla foresta", "foglie e vento tra i rami", "un fiore nella terra"], 5), new("Orizzonte", ["progressive rock", "rock"], 1975, Dusk, Road, 5),
        new("Lento", ["lo-fi", "downtempo"], 2021, Rust, None, 4, .2f), new("Notturna", ["piano", "modern classical"], 2011, Ink, None, 4, .12f), new("Gettone", ["chiptune", "video game"], 2014, Neon, None, 4, .7f), new("Spiaggia", ["reggae", "dub"], 1980, Sun, Party, 3.4),
        new("Città alta", ["city pop", "funk"], 1984, Dusk, Street, 3), new("Caverna", ["trip hop", "downtempo"], 1998, Violet, Ghost, 5), new("Vapore", ["vaporwave", "chillwave"], 2012, Pink, Dream, 7), new("Assalto", ["drum and bass", "electronic"], 2009, Neon, Riot, 2, .92f),
        new("Ballata", ["rock", "soft rock"], 1987, Dusk, Love, 5), new("Chiesa", ["gospel", "soul"], 1969, Rust, Shine, 4), new("Cortile", ["canzone", "cantautor"], 1971, Rust, ["una casa vecchia e il cortile", "mi manchi nelle sere d'autunno", "ricordo una foto ingiallita", "il tempo passa e tu dove sei"], 5), new("Plastica", ["hyperpop", "electropop"], 2021, Pink, Shine, 1.8, .85f),
        new("Fanfara", ["ska", "punk"], 1997, Sun, Party, 2), new("Scirocco", ["world", "folk"], 2006, Rust, Dream, 5), new("Sinfonia", ["soundtrack", "score"], 2010, Night, None, 4, .4f), new("Officina", ["industrial", "ebm"], 1993, Ink, Haunt, 3, .8f),
        new("Seta", ["house", "deep house"], 2016, Violet, Kiss, 4, .6f), new("Idolo", ["k-pop", "dance"], 2021, Pink, ["사랑해 너를 안아", "빛나는 태양 웃어", "춤춰 오늘 밤 행복", "별빛 하늘 아래"], 2.2), new("Senza nome", [], 0, Ink, None), new("Riga", [], 0, Sea, Words),
        new("Garage", ["indie rock", "garage rock"], 2004, Sun, Riot, 2.4), new("Autunno", ["indie pop", "bedroom pop"], 2019, Wood, Lost, 5), new("Tuono", ["blues rock", "blues"], 1970, Night, Rain, 4), new("Camera", ["neo soul", "r&b"], 2018, Violet, Kiss, 4),
    ];

    static LyricSheet Sheet(Tune tune) => tune.Lines.Length == 0 ? new() { Title = tune.Name }
        : Lrc.Parse(string.Join("\n", Enumerable.Range(0, 24).Select(i => (At: 6 + i * tune.Every, Line: tune.Lines[i % tune.Lines.Length])).Select(l => $"[{(int)l.At / 60:00}:{(int)l.At % 60:00}.{(int)(l.At % 1 * 100):00}]{l.Line}")));

    static PixelImage Paint(uint[] colors)
    {
        const int Side = 64;
        var pixels = new byte[Side * Side * 4];
        for (int i = 0; i < Side * Side; i++) { uint c = colors[i / Side * colors.Length / Side]; (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)c, (byte)(c >> 8), (byte)(c >> 16), 255); }
        return new(pixels, Side, Side);
    }

    static Track Of(Tune tune) => new(Track.ExternalKey(tune.Name, tune.Artist, tune.Album, 200), tune.Name, tune.Artist, 200, Album: tune.Album);

    static SongSession Open(Store store, Settings settings, Tune tune)
    {
        var track = Of(tune);
        var song = new SongSession(store, settings, track, store.LoadSong(track, settings), Sheet(tune), null);
        song.SetFacts(tune.Genres.Length > 0 ? new() { Genres = [.. tune.Genres], Year = tune.Year } : null, true);
        song.SetCover(Paint(tune.Colors));
        if (tune.Loudness is { } loud) song.SetLoudness(loud);
        return song;
    }

    sealed record Seen(Tune Tune, int Back, string Kinds, int Count, bool Film = false);

    static List<Seen> Listen(Settings settings, int times)
    {
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-v" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var store = new Store(folder);
            var seen = new List<Seen>();
            var order = new Rng(11);
            // Come una scaletta mescolata: lo stesso brano torna dopo averne sentiti altri.
            for (int turn = 0; turn < times; turn++)
                foreach (var tune in Tunes.OrderBy(_ => order.Next(1 << 20)).ToArray())
                {
                    var song = Open(store, settings, tune);
                    song.Hear();
                    var look = song.Show.Base;
                    seen.Add(new(tune, look.Pick(P.Backdrop), string.Join("+", look.Effects.Select(e => e.Kind).Order()), look.Effects.Length, look[P.Grain] >= .5f && look[P.Halation] >= .35f || look[P.Scanlines] >= .22f));
                }
            return seen;
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    static bool Cover(int back) => back is Params.BackImage or Params.BackCover;

    static void Tell(string title, List<Seen> seen)
    {
        Console.WriteLine($"{title}: {seen.Count} ascolti di {Tunes.Length} brani");
        var backs = seen.GroupBy(s => s.Back).OrderByDescending(g => g.Count()).ToArray();
        Console.WriteLine($"  copertina come sfondo: {100.0 * seen.Count(s => Cover(s.Back)) / seen.Count:0.0}%; sfondi diversi {backs.Length} su {Params.Backdrops.Length}; il più frequente {100.0 * backs[0].Count() / seen.Count:0.0}%");
        Console.WriteLine("  " + string.Join(", ", backs.Select(g => $"{Params.Backdrops[g.Key]} {g.Count()}")));
        var kinds = seen.SelectMany(s => s.Kinds.Split('+', StringSplitOptions.RemoveEmptyEntries)).GroupBy(k => k).OrderByDescending(g => g.Count()).ToArray();
        Console.WriteLine($"  effetti diversi {kinds.Length} su {Effects.All.Length}: " + string.Join(", ", kinds.Select(g => $"{g.Key} {g.Count()}")) + $"; per ascolto {seen.Average(s => s.Count):0.00}");
        Console.WriteLine($"  combinazioni di sfondo ed effetti diverse: {seen.Select(s => s.Back + "|" + s.Kinds).Distinct().Count()}");
        var songs = seen.GroupBy(s => s.Tune.Name).ToArray();
        Console.WriteLine($"  dello stesso brano, su {songs[0].Count()} ascolti: sfondi diversi {songs.Average(g => g.Select(s => s.Back).Distinct().Count()):0.0}, combinazioni diverse {songs.Average(g => g.Select(s => s.Back + "|" + s.Kinds).Distinct().Count()):0.0}");
        Console.WriteLine($"  sfondo uguale a quello del brano precedente: {100.0 * seen.Zip(seen.Skip(1)).Count(p => p.First.Back == p.Second.Back) / (seen.Count - 1):0.0}%");
    }

    /// <summary>Quanto è varia una scaletta di brani di generi diversi, con impostazioni nuove e con una copia di quelle dell'utente.</summary>
    public static int Census(string? own)
    {
        Tell("Impostazioni nuove", Listen(new Settings(), 6));
        Tell("Con «Foto e brano» per tutti", Listen(Laid(), 6));
        Tell("Con «Sempre nuovo»", Listen(new Settings { Looks = LookChoice.Fresh }, 6));
        if (own != null) Tell("Con le impostazioni dell'utente", Listen(JsonSerializer.Deserialize(File.ReadAllBytes(own), StoreJson.Default.Settings)!, 6));
        return 0;
    }

    /// <summary>Che cosa è uscito per ogni brano, per giudicare gli accostamenti uno per uno.</summary>
    public static int List(int times)
    {
        foreach (var group in Listen(Laid(), times).GroupBy(s => s.Tune.Name).OrderBy(g => Array.FindIndex(Tunes, t => t.Name == g.Key)))
        {
            Console.WriteLine($"{group.Key} [{string.Join(", ", group.First().Tune.Genres)}{(group.First().Tune.Year > 0 ? ", " + group.First().Tune.Year : "")}]: " + string.Join(", ", group.GroupBy(s => s.Back).OrderByDescending(g => g.Count()).Select(g => Params.Backdrops[g.Key] + (g.Count() > 1 ? " " + g.Count() : ""))));
            Console.WriteLine("      " + string.Join(", ", group.SelectMany(s => s.Kinds.Split('+')).GroupBy(k => k).OrderByDescending(g => g.Count()).Select(g => g.Key + (g.Count() > 1 ? " " + g.Count() : ""))));
        }
        return 0;
    }

    static Settings Laid(LookChoice looks = LookChoice.Identity) { var settings = new Settings { Looks = looks }; Templates.Put(settings.Global, Templates.Photo); return settings; }
}
