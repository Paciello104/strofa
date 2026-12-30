using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;

namespace Strofa.Styles;

/// <summary>
/// La direzione artistica automatica, dal generale al particolare. L'artista dà il linguaggio: caratteri, ingressi, famiglia di effetti. L'album lo veste: come è
/// stampata la foto, quale effetto torna più spesso, quanta grana. Il brano lo recita: ritmo, luce, spazio, a seconda di energia e stato d'animo. L'ascolto sceglie
/// dove si svolge: sfondo, effetti e ultima mano, che decide <see cref="Scenario"/>.
/// Le scelte dell'utente stanno sopra a tutto questo e non passano mai di qui.
/// </summary>
static class Direction
{
    /// <summary>Quanto è energico di solito un genere. Serve quando il ritmo delle parole non basta a dirlo, o le parole non ci sono.</summary>
    static readonly (string Genre, float Energy)[] Paces =
    [
        ("phonk", .95f), ("hardstyle", .97f), ("hardcore", .95f), ("metal", .92f), ("breakcore", .97f), ("drum and bass", .92f), ("punk", .9f), ("dubstep", .88f), ("industrial", .85f), ("techno", .82f), ("trance", .82f),
        ("hyperpop", .88f), ("electroclash", .82f), ("house", .78f), ("edm", .82f), ("drill", .78f), ("trap", .72f), ("hip hop", .66f), ("rap", .68f), ("funk", .72f), ("disco", .74f), ("dance", .76f), ("k-pop", .74f), ("j-rock", .8f),
        ("hard rock", .82f), ("reggaeton", .74f), ("ska", .78f), ("synth-pop", .62f), ("synthwave", .6f), ("j-pop", .62f), ("anime", .7f), ("new wave", .6f), ("rock", .64f), ("pop", .54f), ("city pop", .5f), ("reggae", .46f), ("country", .48f),
        ("r&b", .42f), ("soul", .42f), ("blues", .42f), ("folk", .34f), ("singer-songwriter", .32f), ("trip hop", .36f), ("dream pop", .32f), ("shoegaze", .42f), ("lo-fi", .28f), ("jazz", .38f), ("bossa", .3f), ("downtempo", .28f),
        ("ballad", .2f), ("classical", .28f), ("piano", .2f), ("ambient", .1f), ("drone", .08f), ("new age", .1f), ("soundtrack", .4f), ("score", .38f), ("video game", .5f), ("chiptune", .7f), ("opera", .42f),
    ];

    public static Style[] Worlds => _worlds ??= [.. StyleLibrary.All.Where(s => s.World != null)];
    static Style[]? _worlds;

    /// <summary>Come si riconosce un artista: senza ospiti, articoli, accenti e maiuscole. Vuoto se il lettore non dice chi è.</summary>
    public static string KeyOf(string artist) => SongNames.Key(artist);

    // ------------------------------------------------------------ energia

    /// <summary>Generi e anno di un brano. Dove l'archivio non dice nulla di lui valgono i generi del suo artista, che si chiedono una volta sola.</summary>
    public static (IReadOnlyList<string> Genres, int Year) About(Gallery gallery, Track track, CatalogNote? facts)
    {
        var artist = gallery.Find(KeyOf(track.Artist));
        return (facts is { Genres.Count: > 0 } ? facts.Genres : artist?.Genres ?? [], facts is { Year: > 0 } ? facts.Year : artist?.Albums.GetValueOrDefault(SongNames.Album(track.Album))?.Year ?? 0);
    }

    /// <summary>Tiene da parte che musica fa un artista: vale per tutti i suoi brani, e non lo si chiede più.</summary>
    public static void Learn(Gallery gallery, Track track, CatalogNote facts)
    {
        if (KeyOf(track.Artist) is not { Length: > 0 } key || gallery.Find(key) is { Genres: not null }) return;
        var artist = gallery.Find(key) ?? new() { Name = SongNames.First(track.Artist) };
        artist.Genres = [.. facts.Genres];
        gallery.Put(key, artist);
    }

    /// <summary>Quanto è energico il brano, con tutto ciò che se ne sa. Un testo fitto cantato piano resta calmo se lo dicono il genere e le parole.</summary>
    public static float Energy(Features features, IReadOnlyList<string> genres)
    {
        var (sum, weight) = (features.Energy * (features.Loudness != null ? 1.6f : 1f), features.Loudness != null ? 1.6f : 1f);
        if (Pace(genres) is { } pace) (sum, weight) = (sum + pace * 1.1f, weight + 1.1f);
        if (features.Mood is { Main: not Feeling.Plain } mood) (sum, weight) = (sum + mood.Main switch { Feeling.Fierce => .92f, Feeling.Bright => .72f, Feeling.Dark => .5f, Feeling.Tender => .3f, Feeling.Dreamy => .24f, _ => .2f } * .7f, weight + .7f);
        return Math.Clamp(sum / weight, 0, 1);
    }

    static float? Pace(IReadOnlyList<string> genres)
    {
        float sum = 0, weight = 0;
        for (int i = 0; i < genres.Count; i++)
            foreach (var (genre, energy) in Paces)
                if (genres[i].Contains(genre, StringComparison.OrdinalIgnoreCase)) { float w = 1f / (1 + i * .6f); (sum, weight) = (sum + energy * w, weight + w); break; }
        return weight > 0 ? sum / weight : null;
    }

    // ------------------------------------------------------------ artista

    /// <summary>Quanto un linguaggio si addice a un artista. A parità decide il nome, sempre allo stesso modo: due artisti simili non devono per forza somigliarsi.</summary>
    static float Fit(Style style, string key, Features features, IReadOnlyList<string> genres, int year, float energy)
    {
        var world = style.World!;
        float score = .55f * Share(key + "|" + style.Name);
        float genre = 0;
        for (int i = 0; i < genres.Count; i++)
            foreach (var wanted in world.Genres)
                if (genres[i].Equals(wanted, StringComparison.OrdinalIgnoreCase)) genre += 1f / (1 + i * .5f);
                else if (genres[i].Contains(wanted, StringComparison.OrdinalIgnoreCase)) genre += .55f / (1 + i * .5f);
        score += 1.5f * genre / (.8f + genre);
        if (features.Mood is { Main: not Feeling.Plain } mood) for (int f = 1; f <= 6; f++) score += .9f * mood.Weights[f] * (world.Moods.ElementAtOrDefault(f - 1) - .3f);
        score += .9f * (1 - Math.Min(1, 1.7f * Math.Abs(energy - style.Energy)));
        if (features.Cover is { } cover && world.Cover is [var level, var color, var contrast])
        {
            static float Near(float wanted, float got) => wanted < 0 ? .5f : 1 - Math.Min(1, 1.6f * Math.Abs(wanted - got));
            score += .35f * Near(level, cover.Level) + .45f * Near(color, cover.Presence) + .30f * Near(contrast, cover.Contrast);
            // Un artista che si presenta in bianco e nero, o uno che si presenta a colori accesi, lo dice già da sé.
            if (color == 0) score += cover.Presence < .12f ? .55f : -.35f;
        }
        if (world.Years is [var from, var to] && year > 0) score += year >= from && year <= to ? .45f : -.25f;
        score += world.Eastern ? features.Eastern ? 1.5f : genre > 0 ? .1f : -2 : features.Eastern ? -.15f : 0;
        return score;
    }

    static float Share(string text) => Rng.Hash(text) % 100003 / 100003f;

    /// <summary>I linguaggi dal più adatto al meno adatto.</summary>
    static IEnumerable<Style> Ranked(string key, Features features, IReadOnlyList<string> genres, int year, bool blind)
    {
        float energy = Energy(features, genres);
        // «A caso»: decide solo il nome, ma sempre nello stesso modo.
        return Worlds.OrderByDescending(s => blind ? Share(key + "|" + s.Name) - (s.World!.Eastern && !features.Eastern ? 9 : 0) : Fit(s, key, features, genres, year, energy));
    }

    /// <summary>L'identità di un artista: quella già decisa, oppure una nuova. Finché mancano i generi o la copertina resta provvisoria: si decide una volta sola, quando ci sono.</summary>
    /// <param name="looked">Vero se dall'archivio non arriverà altro: ha risposto, oppure è spento.</param>
    static ArtistIdentity Artist(Gallery gallery, string key, Track track, Features features, IReadOnlyList<string> genres, int year, bool looked, bool blind)
    {
        var artist = gallery.Find(key);
        bool ready = (looked || genres.Count > 0) && features.Cover != null;
        if (artist != null && StyleLibrary.Find(artist.World)?.World != null && (artist.Settled || artist.Chosen || !ready)) return artist;
        string name = key.Length > 0 ? key : track.Key;
        var world = Ranked(name, features, genres, year, blind).First();
        var made = new ArtistIdentity { Name = SongNames.First(track.Artist), World = world.Name, Seed = Rng.Hash("artista|" + name), Fonts = (int)(Rng.Hash("caratteri|" + name) % (ulong)Math.Max(1, world.Fonts.Length)), Settled = ready, Genres = artist?.Genres };
        if (artist?.World == made.World) made.Albums = artist.Albums;
        gallery.Put(key, made);
        return made;
    }

    /// <summary>L'utente sceglie un altro linguaggio per un artista. Gli album si rivestono di conseguenza.</summary>
    public static void Choose(Gallery gallery, string artist, string world)
    {
        if (KeyOf(artist) is not { Length: > 0 } key || StyleLibrary.Find(world) is not { World: not null } style) return;
        gallery.Put(key, new() { Name = SongNames.First(artist), World = world, Seed = Rng.Hash("artista|" + key), Fonts = (int)(Rng.Hash("caratteri|" + key) % (ulong)Math.Max(1, style.Fonts.Length)), Settled = true, Chosen = true, Genres = gallery.Find(key)?.Genres });
        gallery.Save();
    }

    public static void Forget(Gallery gallery, string artist) { gallery.Remove(KeyOf(artist)); gallery.Save(); }

    // ------------------------------------------------------------ album

    static AlbumIdentity Album(Gallery gallery, string key, ArtistIdentity artist, World world, Track track, Features features, int year)
    {
        var album = SongNames.Album(track.Album) is { Length: > 0 } known ? known : "singolo " + SongNames.Fold(track.Title);
        if (artist.Albums.TryGetValue(album, out var before)) return before;
        var made = Dress(Rng.Hash("album|" + key + "|" + album), track.Album, world, features.Cover, year);
        // Senza copertina è una veste provvisoria: si decide davvero la prima volta che la si vede.
        if (features.Cover != null) { artist.Albums[album] = made; gallery.Put(key, artist); }
        return made;
    }

    static AlbumIdentity Dress(ulong seed, string title, World world, CoverColors? cover, int year)
    {
        var rng = new Rng(seed);
        var made = new AlbumIdentity { Title = title, Seed = seed, Year = year };
        float presence = cover?.Presence ?? .5f, contrast = cover?.Contrast ?? .5f;
        float best = float.MinValue;
        for (int i = 0; i < world.Prints.Length; i++)
        {
            int print = world.Prints[i];
            float score = -.22f * i + rng.Range(0, .4f) + print switch
            {
                1 => presence < .15f ? -1 : .25f * contrast,                                   // due tinte: servono due tinte
                2 => presence < .15f ? .5f : 0,
                3 => contrast > .55f ? .2f : -.25f,                                            // il retino vuole forme nette
                6 => contrast > .6f ? .25f : -.1f,
                5 => year is > 0 and < 2000 ? .25f : 0,
                _ => 0,
            };
            if (score > best) (best, made.Print) = (score, print);
        }
        made.PrintMix = made.Print == 0 ? 1 : MathF.Round(rng.Range(.72f, .95f), 2);
        // La firma: di solito la più tipica della famiglia, qualche volta la seconda o la terza.
        if (world.Air.Length > 0) made.Sign = world.Air[Math.Min(world.Air.Length - 1, rng.Range(0, 1) is var pick && pick < .55f ? 0 : pick < .85f ? 1 : 2)];
        made.Zoom = MathF.Round(rng.Range(1, 1.22f), 2);
        made.Blur = MathF.Round(rng.Range(0, .08f), 3);
        // Una pellicola del 1970 e un file del 2020 non hanno la stessa grana.
        made.Grain = MathF.Round(year switch { 0 => 1, < 1975 => 1.35f, < 1996 => 1.18f, < 2012 => 1, _ => .88f } * rng.Range(.9f, 1.1f), 2);
        return made;
    }

    // ------------------------------------------------------------ brano e ascolto

    /// <summary>Il linguaggio di un ascolto dentro l'identità del brano: tutto, tranne ciò che sceglie <see cref="Scenario"/>.</summary>
    /// <param name="facts">Ciò che l'archivio aperto dice del brano, se ha già risposto.</param>
    /// <param name="looked">Vero se non c'è altro da aspettare.</param>
    /// <param name="other">Vero se l'utente ha chiesto un altro aspetto: un linguaggio diverso da quello di adesso, senza cambiare l'identità dell'artista.</param>
    /// <returns>La composizione e l'effetto che torna più spesso nell'album.</returns>
    public static (Take Take, string Sign) Compose(Track track, CatalogNote? facts, bool looked, Variant variant, Features features, Gallery gallery, bool other = false)
    {
        ulong listening = Atmosphere.NewSeed();
        var key = KeyOf(track.Artist);
        var (genres, year) = About(gallery, track, facts);
        var artist = Artist(gallery, key, track, features, genres, year, looked, variant.Mode == GenerationMode.Random);
        var style = (variant.Mode == GenerationMode.Hybrid ? StyleLibrary.Find(variant.Style) : null) ?? StyleLibrary.Find(artist.World)!;
        if (other && variant.Mode != GenerationMode.Hybrid)
        {
            var now = variant.Take?.Style ?? style.Name;
            var near = Ranked(key + listening, features, genres, year, false).Where(s => s.Name != now).Take(5).ToArray();
            style = near[(int)(listening % (ulong)near.Length)];
            artist = new() { World = style.Name, Seed = listening, Fonts = (int)(listening / 7 % (ulong)Math.Max(1, style.Fonts.Length)) };
        }
        float energy = Energy(features, genres);
        var mood = features.Mood ?? Mood.None;
        var world = style.World ?? new World { Air = ["dust", "fog"], Prints = [0] };
        var album = other ? Dress(listening, track.Album, world, features.Cover, year)
            : style.Name == artist.World ? Album(gallery, key, artist, world, track, features, year) : Dress(Rng.Hash("album|" + key + "|" + SongNames.Album(track.Album) + "|" + style.Name), track.Album, world, features.Cover, year);
        gallery.Save();

        ulong song = other ? listening : Rng.Hash("brano|" + key + "|" + SongNames.Fold(track.Title));
        var take = new Take { Seed = listening, Style = style.Name, Energy = MathF.Round(energy, 3), Theme = features.Theme, Feeling = mood.Main };
        foreach (var (group, seed) in new[] { (Params.Type, artist.Seed), (Params.Colors, album.Seed), (Params.Layout, song), (Params.Motion, song), (Params.Light, song), (Params.Backdrop, album.Seed), (Params.Motes, album.Seed), (Params.Effects, album.Seed), (Params.Prop, album.Seed) }) take.Roots[group] = seed;
        // Uno stile creato dall'utente si applica com'è: da qui prende soltanto semi che non cambiano.
        if (!style.Custom) Play(take.Look, style, world, artist, album, mood, energy);
        return (take, album.Sign);
    }

    static void Play(Patch patch, Style style, World world, ArtistIdentity artist, AlbumIdentity album, Mood mood, float energy)
    {
        var look = Look.Default.With(style.Look);
        if (style.Fonts.Length > 0 && style.Fonts[artist.Fonts % style.Fonts.Length] is [var text, var display, var voice]) (patch.Names["text"], patch.Names["display"], patch.Names["voice"]) = (text, display, voice);
        void Names(string name, int[] calmly, int[] lively, int[] usual) => patch.Names[name] = string.Join(',', energy < .32f && calmly.Length > 0 ? calmly : energy > .7f && lively.Length > 0 ? lively : usual);
        Names("layouts", world.CalmLayouts, world.LivelyLayouts, style.Layouts);
        Names("entrances", world.CalmEntrances, world.LivelyEntrances, style.Entrances);

        // Lo stato d'animo sposta le stesse poche leve, di poco: è la stessa mano che suona più piano o più forte.
        var (speed, light, dark, space, accent, glow) = mood.Main switch
        {
            Feeling.Sad => (.84f, .88f, 1.18f, .94f, .92f, .9f), Feeling.Tender => (.86f, 1.02f, 1.05f, .96f, .95f, 1.15f), Feeling.Fierce => (1.14f, 1.02f, 1.08f, 1.06f, 1.12f, 1),
            Feeling.Bright => (1.06f, 1.12f, .85f, 1.02f, 1.05f, 1.1f), Feeling.Dark => (.94f, .82f, 1.25f, 1, 1.05f, .85f), Feeling.Dreamy => (.82f, 1.03f, .95f, .97f, .94f, 1.2f), _ => (1f, 1f, 1f, 1f, 1f, 1f),
        };
        void Scale(P id, float factor) => patch.Set(id, Math.Clamp(look[id] * factor, Params.Of(id).Min, Params.Of(id).Max));
        Scale(P.Speed, speed * (.82f + .36f * energy)); Scale(P.Motion, .74f + .5f * energy); Scale(P.Pulse, .55f + .8f * energy); Scale(P.Camera, .7f + .6f * energy);
        Scale(P.BackLight, light); Scale(P.Vignette, dark); Scale(P.Size, space); Scale(P.KeyScale, accent); Scale(P.Glow, glow);
        Scale(P.Grain, album.Grain); Scale(P.BackScale, album.Zoom); patch.Set(P.BackBlur, look[P.BackBlur] + album.Blur);
        patch.Set(P.Print, album.Print); patch.Set(P.PrintMix, album.PrintMix); patch.Set(P.Relief, 1);
        // Un brano sereno respira di più, uno feroce serra le righe e riempie lo schermo.
        Scale(P.Fill, .72f + .5f * energy); patch.Set(P.Leading, Math.Clamp(look[P.Leading] + (energy > .7f ? -.03f : energy < .32f ? .05f : 0), .7f, 1.4f));
        patch.Set(P.Arc, look[P.Arc] > 0 ? look[P.Arc] : .85f);
        if (mood.Main is Feeling.Tender or Feeling.Dreamy) patch.Set(P.Bloom, Math.Max(look[P.Bloom], .18f));
    }

    // ------------------------------------------------------------ a parole

    /// <summary>Che cosa ha deciso la direzione per il brano, da leggere nel pannello.</summary>
    /// <param name="ground">Lo sfondo che si vede, se l'ha scelto Strofa; altrimenti negativo.</param>
    /// <param name="because">Che cosa del testo quello sfondo fa vedere; vuoto se non c'entra.</param>
    public static string Tell(Take take, int ground = -1, string because = "")
    {
        if (take.Waiting) return "Strofa aspetta copertina e testo per scegliere sfondo ed effetti";
        var parts = new List<string>();
        if (ground >= 0) parts.Add("sfondo «" + Params.Backdrops[ground] + "»" + (because.Length > 0 ? ", perché il testo nomina " + because : ""));
        if (ground is Params.BackImage or Params.BackCover && take.Look.Values.TryGetValue("print", out float print) && print > 0) parts.Add("foto in stampa «" + Params.Prints[(int)print].ToLowerInvariant() + "»");
        if (take.Look.Effects is { Count: > 0 } layers) parts.Add(string.Join(", ", layers.Select(l => Effects.Find(l.Kind)!.Name.ToLowerInvariant())));
        return $"Brano {(take.Feeling == Feeling.Plain ? "" : Mood.Name(take.Feeling) + ", ")}{(take.Energy < .32f ? "calmo" : take.Energy > .7f ? "energico" : "di energia media")}" + (parts.Count > 0 ? "; " + string.Join("; ", parts) : "");
    }
}
