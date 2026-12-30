using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Native;

namespace Strofa.Media;

/// <summary>Un album come lo conosce l'archivio: serve a chiederne la copertina.</summary>
sealed class CatalogAlbum { public string Group { get; set; } = ""; public string Title { get; set; } = ""; public int Year { get; set; } }

/// <summary>Che cosa dice l'archivio di un brano. Si conserva: la stessa domanda non si fa due volte.</summary>
sealed class CatalogNote
{
    public const int Current = 1;
    public int Engine { get; set; }
    public DateTime At { get; set; }
    public string ArtistId { get; set; } = "";
    public List<string> Artists { get; set; } = [];
    public List<string> Titles { get; set; } = [];
    /// <summary>Dal più probabile: quello con lo stesso nome dell'album in ascolto viene prima.</summary>
    public List<CatalogAlbum> Albums { get; set; } = [];
    /// <summary>Anno della prima pubblicazione. Zero se non si sa.</summary>
    public int Year { get; set; }
    /// <summary>Generi dell'artista secondo chi compila l'archivio, dal più votato.</summary>
    public List<string> Genres { get; set; } = [];
    public string Country { get; set; } = "";
    public bool Found => ArtistId.Length > 0;
}

/// <summary>
/// MusicBrainz e Cover Art Archive: archivi aperti, senza account né chiavi. Ne arrivano gli altri nomi di artisti e brani, l'anno, i generi e le
/// copertine a piena risoluzione. Riceve solo titolo, artista e album. Una domanda alla volta, a più di un secondo dall'altra, come chiede il servizio.
/// </summary>
/// <param name="allowed">La preferenza dell'utente, ricontrollata prima di ogni richiesta.</param>
sealed class OpenCatalog(string folder, Func<bool> allowed, Func<string, string, (int Status, byte[] Body, int RetryAfter)>? get = null) : IOtherNames
{
    const string Host = "musicbrainz.org", Covers = "coverartarchive.org";
    /// <summary>Secondi tra una richiesta e l'altra, e dopo un rifiuto per troppo traffico, che lì è frequente e passeggero.</summary>
    public double Gap = 1.1, Busy = 1.6;
    public int Patience = 8;

    /// <summary>Solo per le prove: risponde al posto della rete.</summary>
    internal static Func<string, string, (int Status, byte[] Body, int RetryAfter)>? Pretend { get; set; }

    readonly SemaphoreSlim _line = new(1, 1);
    double _last = double.MinValue;

    string NotePath(Track track) => Path.Combine(folder, track.Key + ".scheda");

    public CatalogNote? Known(Track track)
    {
        try
        {
            return File.Exists(NotePath(track)) && JsonSerializer.Deserialize(File.ReadAllBytes(NotePath(track)), Profiles.StoreJson.Default.CatalogNote) is { Engine: CatalogNote.Current } note
                && DateTime.UtcNow - note.At < TimeSpan.FromDays(note.Found ? 180 : 7) ? note : null;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    async Task<(string[] Artists, string[] Titles)> IOtherNames.Names(Track track, CancellationToken stop) => await Look(track, stop) is { } note ? ([.. note.Artists], [.. note.Titles]) : ([], []);

    /// <summary>Riconosce il brano nell'archivio. Nullo se la ricerca è spenta; una scheda vuota se non c'è.</summary>
    public async Task<CatalogNote?> Look(Track track, CancellationToken stop = default)
    {
        if (Known(track) is { } known) return known;
        if (!allowed()) return null;
        var note = new CatalogNote { Engine = CatalogNote.Current, At = DateTime.UtcNow };
        var title = SongNames.Read(track.Title, track.Artist);
        var artist = SongNames.First(track.Artist);
        if (artist.Length == 0) return note;
        var clean = title.Main;
        using (var direct = await Ask($"/ws/2/recording?fmt=json&limit=25&query={Escape($"recording:{Quote(clean)} AND artist:{Quote(artist)}")}", stop)) Gather(direct, track, title, note, []);
        if (!note.Found)
        {
            // L'artista può essere registrato con un altro nome: lo si cerca tra gli alias, poi si cerca il brano tra i suoi.
            using var people = await Ask($"/ws/2/artist?fmt=json&limit=5&query={Escape($"artist:{Quote(artist)} OR alias:{Quote(artist)}")}", stop);
            foreach (var person in Items(people, "artists"))
            {
                var names = Names(person);
                if (SongNames.SameArtist(artist, names[0], names) < .9 && !names.Exists(n => SongNames.SameArtist(artist, n) >= .9)) continue;
                var id = Text(person, "id");
                (note.ArtistId, note.Artists) = (id, names);
                using var songs = await Ask($"/ws/2/recording?fmt=json&limit=25&query={Escape($"recording:{Quote(clean)} AND arid:{id}")}", stop);
                Gather(songs, track, title, note, names);
                break;
            }
        }
        if (note.Found)
        {
            using var person = await Ask($"/ws/2/artist/{note.ArtistId}?fmt=json&inc=genres+aliases", stop);
            if (person != null)
            {
                note.Country = Text(person.RootElement, "country");
                note.Genres = [.. Items(person, "genres").OrderByDescending(g => Number(g, "count")).Select(g => Text(g, "name")).Where(g => g.Length > 0).Take(8)];
                foreach (var name in Names(person.RootElement)) if (!note.Artists.Contains(name)) note.Artists.Add(name);
            }
        }
        Keep(NotePath(track), JsonSerializer.SerializeToUtf8Bytes(note, Profiles.StoreJson.Default.CatalogNote));
        return note;
    }

    /// <summary>Come <see cref="Look"/>, ma con calma: chi salta da un brano all'altro non deve far partire una domanda per ognuno. Falso se l'archivio non ha risposto.</summary>
    public async Task<(bool Answered, CatalogNote? Note)> Later(Track track, CancellationToken stop)
    {
        await Task.Delay(1500, stop);
        try { return (true, await Look(track, stop)); }
        catch (Exception error) when (error is IOException or JsonException or NativeException) { return (false, null); }
    }

    /// <summary>Raccoglie da un elenco di registrazioni ciò che riguarda davvero questo brano.</summary>
    static void Gather(JsonDocument? found, Track track, SongTitle wanted, CatalogNote note, List<string> known)
    {
        var albums = new Dictionary<string, (double Score, CatalogAlbum Album)>();
        var album = SongNames.Album(track.Album);
        int year = 0;
        foreach (var recording in Items(found, "recordings"))
        {
            double length = Number(recording, "length") / 1000;
            if (track.Duration > 1 && length > 1 && Math.Abs(length - track.Duration) > 6) continue;
            var title = Text(recording, "title");
            var people = Items(recording, "artist-credit").ToArray();
            if (people.Length == 0) continue;
            var person = people[0].TryGetProperty("artist", out var inner) ? inner : default;
            var names = person.ValueKind == JsonValueKind.Object ? Names(person) : [];
            names.Insert(0, Text(people[0], "name"));
            if (known.Count == 0 && !names.Exists(n => SongNames.SameArtist(track.Artist, n) >= .9)) continue;
            // Il nome trovato può essere quello di una traccia: vale come altro titolo solo con la stessa durata.
            bool same = SongNames.Match(wanted, SongNames.Read(title)) > 0;
            if (!same && (length < 1 || Math.Abs(length - track.Duration) > 2)) continue;
            if (note.ArtistId.Length == 0) note.ArtistId = Text(person, "id");
            foreach (var name in names) if (name.Length > 0 && !note.Artists.Contains(name)) note.Artists.Add(name);
            if (!same && !note.Titles.Contains(title) && note.Titles.Count < 4) note.Titles.Add(title);
            if (int.TryParse(Text(recording, "first-release-date").Split('-')[0], out int first) && first > 1900 && (year == 0 || first < year)) year = first;
            foreach (var release in Items(recording, "releases"))
            {
                if (!release.TryGetProperty("release-group", out var group) || Text(group, "id") is not { Length: > 0 } id) continue;
                var name = Text(release, "title");
                double score = (album.Length > 0 && SongNames.Album(name) == album ? 6 : 0) + (Text(release, "status") == "Official" ? 2 : 0) + (Text(group, "primary-type") is "Album" or "Single" or "EP" ? 1 : 0) - 2 * Items(group, "secondary-types").Count();
                int.TryParse(Text(release, "date").Split('-')[0], out int when);
                if (!albums.TryGetValue(id, out var before) || score > before.Score) albums[id] = (score, new() { Group = id, Title = name, Year = when });
            }
        }
        if (year > 0) note.Year = year;
        note.Albums = [.. albums.Values.OrderByDescending(a => a.Score).Take(4).Select(a => a.Album)];
    }

    // ------------------------------------------------------------ copertine

    /// <summary>Gli album di quell'artista con quel nome. Una domanda sola: per la copertina non serve riconoscere il brano.</summary>
    public async Task<List<CatalogAlbum>> Albums(Track track, CancellationToken stop)
    {
        string wanted = SongNames.Album(track.Album), artist = SongNames.First(track.Artist);
        if (!allowed() || wanted.Length == 0) return [];
        using var found = await Ask($"/ws/2/release-group?fmt=json&limit=10&query={Escape($"releasegroup:{Quote(SongNames.Read(track.Album).Main)} AND artist:{Quote(artist)}")}", stop);
        var albums = new List<(double Score, CatalogAlbum Album)>();
        foreach (var group in Items(found, "release-groups"))
        {
            string title = Text(group, "title");
            if (SongNames.Album(title) != wanted || Text(group, "id") is not { Length: > 0 } id) continue;
            var people = Items(group, "artist-credit").SelectMany(c => c.TryGetProperty("artist", out var person) ? [Text(c, "name"), .. Names(person)] : new List<string> { Text(c, "name") }).ToList();
            if (!people.Exists(name => SongNames.SameArtist(artist, name) >= .9)) continue;
            int.TryParse(Text(group, "first-release-date").Split('-')[0], out int year);
            albums.Add(((Text(group, "primary-type") is "Album" or "Single" or "EP" ? 1 : 0) - 2 * Items(group, "secondary-types").Count(), new() { Group = id, Title = title, Year = year }));
        }
        return [.. albums.OrderByDescending(a => a.Score).Take(3).Select(a => a.Album)];
    }

    /// <summary>La copertina di un album. Nulla se l'archivio non ce l'ha.</summary>
    /// <param name="whole">L'originale com'è stato consegnato, invece della riduzione a 1200 punti per lato.</param>
    public async Task<byte[]?> Cover(CatalogAlbum album, bool whole, CancellationToken stop)
    {
        for (int turn = 0; turn < 3; turn++)
        {
            stop.ThrowIfCancellationRequested();
            if (!allowed()) return null;
            var (status, body, _) = await Task.Run(() => (get ?? Pretend ?? Http.Get)(Covers, $"/release-group/{album.Group}/front{(whole ? "" : "-1200")}"), stop);
            if (status == 200) return body;
            if (status is 404 or 400 or Http.TooLong) return null;
            await Task.Delay(TimeSpan.FromSeconds(Busy * (turn + 1)), stop);
        }
        throw new IOException("Cover Art Archive non risponde");
    }

    // ------------------------------------------------------------ richieste

    async Task<JsonDocument?> Ask(string path, CancellationToken stop)
    {
        await _line.WaitAsync(stop);
        try
        {
            for (int turn = 0; ; turn++)
            {
                double wait = _last + Gap - Sync.Qpc.Now;
                if (wait > 0) await Task.Delay(TimeSpan.FromSeconds(wait), stop);
                stop.ThrowIfCancellationRequested();
                if (!allowed()) throw new OperationCanceledException();
                var (status, body, after) = await Task.Run(() => (get ?? Pretend ?? Http.Get)(Host, path), stop);
                _last = Sync.Qpc.Now;
                if (status == 200) return JsonDocument.Parse(body);
                if (status is 404 or 400) return null;
                if (status is not (429 or 502 or 503 or 504) || turn >= Patience) throw new IOException($"MusicBrainz ha risposto {status}");
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(after, 0, 10) + Busy), stop);
            }
        }
        finally { _line.Release(); }
    }

    static void Keep(string path, byte[] content)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path + ".tmp", content); File.Move(path + ".tmp", path, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    static string Escape(string text) => Uri.EscapeDataString(text);
    static string Quote(string text) => "\"" + text.Replace("\\", " ").Replace("\"", " ") + "\"";
    static List<string> Names(JsonElement artist) => [Text(artist, "name"), .. Items(artist, "aliases").Where(a => Text(a, "type") is not "Legal name").Select(a => Text(a, "name")).Where(n => n.Length > 0).Distinct().Take(12)];
    static IEnumerable<JsonElement> Items(JsonDocument? document, string name) => document == null ? [] : Items(document.RootElement, name);
    static IEnumerable<JsonElement> Items(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : Array.Empty<JsonElement>();
    static string Text(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
    static double Number(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;
}
