using System.Text;
using System.Text.Json;
using Strofa.Media;
using Strofa.Native;

namespace Strofa.Lyrics;

/// <summary>
/// Com'è andata la ricerca di un testo. NoLength: il lettore non comunica la durata, e senza si rischierebbe la versione sbagliata.
/// Ambiguous: c'è qualcosa, ma non abbastanza sicuro da mostrarlo. Failed: la rete non ha risposto, quindi del brano non si sa nulla.
/// </summary>
enum SearchState { Off, Searching, Found, PlainOnly, Instrumental, NotFound, Failed, NoLength, Ambiguous }

/// <summary>L'esito di una ricerca, conservato accanto al testo: dice perché, e quando ha senso riprovare.</summary>
sealed class SearchNote
{
    /// <summary>Cambia quando la ricerca migliora: gli esiti di una versione precedente si rifanno.</summary>
    public const int Current = 2;
    public int Engine { get; set; }
    public SearchState State { get; set; }
    public DateTime At { get; set; }
    /// <summary>Quante volte di seguito non si è trovato nulla: ogni volta si aspetta di più.</summary>
    public int Tries { get; set; }
    /// <summary>Vero se le parole hanno tempi propri: meglio di così non c'è.</summary>
    public bool Words { get; set; }
    public List<string> Notes { get; set; } = [];

    /// <summary>Per quanto l'esito vale senza chiedere di nuovo.</summary>
    TimeSpan Life => State switch
    {
        SearchState.Found => Words ? TimeSpan.MaxValue : TimeSpan.FromDays(30),
        SearchState.PlainOnly => TimeSpan.FromDays(7),
        SearchState.Instrumental => TimeSpan.FromDays(60),
        SearchState.Ambiguous => TimeSpan.FromDays(3),
        _ => TimeSpan.FromHours(Math.Min(24 * 14, 12 * Math.Pow(2, Math.Max(0, Tries - 1)))),
    };
    public bool Fresh => Engine == Current && (Life == TimeSpan.MaxValue || DateTime.UtcNow - At < Life);
}

/// <summary>Altri nomi verificati di un artista e di un brano, chiesti a un archivio aperto quando quelli del lettore non bastano.</summary>
interface IOtherNames { Task<(string[] Artists, string[] Titles)> Names(Track track, CancellationToken stop); }

/// <summary>
/// Cerca il testo su LRCLIB (lrclib.net) con la sua API pubblica. Invia soltanto titolo, artista, album e durata. Comincia dai dati esatti del lettore
/// e allarga la ricerca solo se serve; poi confronta tutte le schede insieme. L'esito resta in una cartella locale.
/// </summary>
/// <param name="allowed">La preferenza dell'utente, ricontrollata prima di ogni richiesta. Nulla: sempre.</param>
/// <param name="get">Chi esegue le richieste. Nullo: la rete vera.</param>
sealed class OnlineLyrics(string cacheFolder, Func<bool>? allowed = null, Func<string, string, (int Status, byte[] Body, int RetryAfter)>? get = null, IOtherNames? names = null)
{
    const string Host = "lrclib.net";
    /// <summary>Quanto si aspetta tra una richiesta e l'altra: è la cortesia che il servizio chiede.</summary>
    public double Gap = .25;

    string Base(string key) => Path.Combine(cacheFolder, key);

    /// <summary>Testo già scaricato in precedenza, se c'è. Se ricerche diverse ne hanno lasciati più di uno vale l'ultimo.</summary>
    public string? Cached(string key) => new[] { ".yaml", ".lrc", ".txt" }.Select(e => Base(key) + e).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    /// <summary>Vero se il file è un testo scaricato da qui.</summary>
    public bool Owns(string path) => path.StartsWith(cacheFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>L'esito dell'ultima ricerca di questo brano. Nullo se non si è mai cercato, o se lo si è fatto prima della 0.11.</summary>
    public SearchNote? Note(string key)
    {
        try { return File.Exists(Base(key) + ".esito") ? JsonSerializer.Deserialize(File.ReadAllBytes(Base(key) + ".esito"), Profiles.StoreJson.Default.SearchNote) : null; }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    void Remember(string key, SearchNote note)
    {
        try
        {
            Directory.CreateDirectory(cacheFolder);
            File.WriteAllBytes(Base(key) + ".esito.tmp", JsonSerializer.SerializeToUtf8Bytes(note, Profiles.StoreJson.Default.SearchNote));
            File.Move(Base(key) + ".esito.tmp", Base(key) + ".esito", true);
            File.Delete(Base(key) + ".vuoto");            // fino alla 0.10 l'esito negativo era un file vuoto
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Cerca e salva. Va chiamato fuori dal ciclo principale. Se viene annullato non scrive nulla.</summary>
    public async Task<(SearchState State, string? Path, string? Problem, SearchNote Note)> Find(Track track, bool again = false, CancellationToken stop = default)
    {
        var before = Note(track.Key);
        if (!again && before is { Fresh: true }) return (before.State, before.State is SearchState.Found or SearchState.PlainOnly ? Cached(track.Key) : null, null, before);
        var note = new SearchNote { Engine = SearchNote.Current, At = DateTime.UtcNow, Tries = (before?.Engine == SearchNote.Current ? before.Tries : 0) + 1 };
        try
        {
            var choice = await Search(track, note.Notes, stop);
            stop.ThrowIfCancellationRequested();
            note.State = choice.State;
            note.Notes.AddRange(choice.Notes);
            string? path = null;
            if (choice is { State: SearchState.Found or SearchState.PlainOnly, Best: { } best })
            {
                (string extension, string text) = best.File;
                (note.Words, note.Tries) = (best.Tier == Tier.Words, 0);
                // La stessa ricerca, ripetuta dopo giorni, non può peggiorare ciò che c'è già: può essere solo mancata una scheda.
                if (!again && before?.Engine == SearchNote.Current && Cached(track.Key) is { } kept && Rank(kept) > Rank(extension))
                {
                    note.Words = before.Words;
                    Remember(track.Key, note);
                    return (SearchState.Found, kept, null, note);
                }
                Directory.CreateDirectory(cacheFolder);
                path = Base(track.Key) + extension;
                File.WriteAllText(path + ".tmp", text, new UTF8Encoding(false));
                File.Move(path + ".tmp", path, true);
            }
            Remember(track.Key, note);
            return (choice.State, path, null, note);
        }
        catch (Exception error) when (error is NativeException or IOException or JsonException or UnauthorizedAccessException)
        {
            // La mancata risposta non dice nulla del brano: non si ricorda come un esito, si riproverà.
            (note.State, note.Tries) = (SearchState.Failed, before?.Tries ?? 0);
            note.Notes.Add("Il servizio non ha risposto: " + error.Message);
            return (SearchState.Failed, null, error.Message, note);
        }
    }

    static int Rank(string path) => Path.GetExtension(path) switch { ".yaml" => 2, ".lrc" => 1, _ => 0 };

    // ------------------------------------------------------------ la ricerca, un passo alla volta

    async Task<Choice> Search(Track track, List<string> steps, CancellationToken stop)
    {
        var pool = new Dictionary<(long, string?), OnlineRecord>();
        var asked = new HashSet<string>();
        Exception? failure = null;
        int silent = 0;
        string[] artists = [];
        SongTitle[] titles = [];
        var wanted = SongNames.Read(track.Title, track.Artist);
        var artist = SongNames.First(track.Artist);

        // 1. Titolo, artista, album e durata esatti.
        if (artist.Length > 0)
            await Ask($"/api/get?track_name={Escape(track.Title)}&artist_name={Escape(artist)}" + (track.Album.Length > 0 ? $"&album_name={Escape(track.Album)}" : "")
                + (track.Duration is >= 1 and <= 3600 ? $"&duration={Math.Round(track.Duration)}" : ""), "Dati esatti del lettore", single: true);
        // 2. Lo stesso titolo con l'artista principale: arrivano fino a venti schede da confrontare.
        await Ask(By(track.Title, artist), "Titolo e artista");
        if (Enough()) return Now();
        // 3. Il titolo senza ospiti, edizioni e rimasterizzazioni.
        await Ask(By(Clean(track.Title, wanted), artist), "Titolo essenziale e artista");
        if (Enough()) return Now();
        // 4. Parole libere: trova le schede con artista e titolo scritti in un campo solo o in ordine diverso.
        await Ask($"/api/search?q={Escape(wanted.Main + " " + artist)}", "Parole libere");
        if (Enough(Tier.Lines)) return Now();
        // 5. Gli altri nomi contenuti nel titolo, e la lettura in caratteri latini di quelli in kana.
        foreach (var other in wanted.Others.Append(SongNames.Romaji(wanted.Main)).Where(o => o.Length > 1).Take(3)) await Ask(By(other, artist), "Titolo alternativo «" + other + "»");
        if (SongNames.Romaji(artist) is { Length: > 2 } sound) await Ask(By(wanted.Main, sound), "Artista in caratteri latini");
        if (Enough(Tier.Lines)) return Now();
        // 6. Solo il titolo: l'artista può essere scritto in un altro alfabeto.
        await Ask($"/api/search?track_name={Escape(wanted.Main)}", "Solo il titolo");
        if (Enough(Tier.Lines)) return Now();
        // 7. I nomi con cui artista e brano sono conosciuti altrove, da un archivio aperto.
        if (names != null && Now().State is not (SearchState.Instrumental or SearchState.PlainOnly))
        {
            try
            {
                var (people, songs) = await names.Names(track, stop);
                (artists, titles) = (people, [.. songs.Select(s => SongNames.Read(s))]);
                if (people.Length + songs.Length > 0) steps.Add($"Altri nomi trovati su MusicBrainz: {string.Join(", ", people.Concat(songs).Take(4))}");
                foreach (var person in people.Where(p => SongNames.Fold(p) != SongNames.Fold(artist)).Take(2)) await Ask(By(wanted.Main, person), "Artista «" + person + "»");
                if (!Enough(Tier.Lines)) foreach (var song in songs.Where(s => SongNames.Fold(s) != SongNames.Fold(wanted.Main)).Take(2)) await Ask(By(song, people.FirstOrDefault() ?? artist), "Titolo «" + song + "»");
            }
            catch (Exception error) when (error is NativeException or IOException or JsonException) { steps.Add("MusicBrainz non ha risposto"); }
        }
        var last = Now();
        // Senza tutte le risposte «non trovato» o «strumentale» sarebbe un'affermazione che non si può fare.
        if (failure != null && last.State is not (SearchState.Found or SearchState.PlainOnly)) throw failure;
        return last;

        Choice Now() => Jury.Decide(pool.Values, track, artists, titles);
        // Si smette quando c'è già il meglio possibile, sostenuto da più di una scheda; altrimenti può esserci di meglio.
        bool Enough(Tier tier = Tier.Words) => Now() is { State: SearchState.Found, Best: { } best } && best.Tier >= tier && best.Identity >= 85 && (best.Agree > 0 || best.Identity >= 95);

        async Task Ask(string query, string what, bool single = false)
        {
            if (!asked.Add(query)) return;
            try
            {
                if (asked.Count > 1) await Task.Delay(TimeSpan.FromSeconds(Gap), stop);
                var (status, body) = await Get(query, stop);
                var records = status == 200 ? Read(body, single) : [];
                int fresh = 0;
                foreach (var record in records) if (pool.TryAdd((record.Id, record.Id == 0 ? record.SyncedLyrics + record.PlainLyrics + record.Duration : null), record)) fresh++;
                steps.Add($"{what}: {(records.Count == 0 ? "nessuna scheda" : $"{records.Count} schede, {fresh} nuove")}");
            }
            // Un passo che non riesce non ferma gli altri.
            catch (Exception error) when (error is NativeException or IOException or JsonException)
            {
                failure ??= error;
                steps.Add($"{what}: nessuna risposta");
                if (++silent > 1 && pool.Count == 0) throw;      // la rete non c'è: insistere farebbe solo aspettare
            }
        }
    }

    static string By(string title, string artist) => $"/api/search?track_name={Escape(title)}" + (artist.Length > 0 ? $"&artist_name={Escape(artist)}" : "");
    static string Escape(string text) => Uri.EscapeDataString(text);

    /// <summary>Il titolo da cercare: senza ospiti ed edizioni, ma con la versione, che distingue le registrazioni.</summary>
    static string Clean(string title, SongTitle read) => read.Version == Version.None ? read.Main : Simple(title);

    /// <summary>Toglie solo ciò che non cambia l'esecuzione: ospiti e rimasterizzazioni. Live e remix restano.</summary>
    internal static string Simple(string title)
    {
        foreach (var mark in new[] { "(feat", "[feat", "(ft", "(with ", " - remaster", "(remaster", " - 20", " - 19" })
        {
            int at = title.IndexOf(mark, StringComparison.OrdinalIgnoreCase);
            if (at <= 0) continue;
            var rest = title[at..];
            if (mark is " - 20" or " - 19" && !rest.Contains("remaster", StringComparison.OrdinalIgnoreCase)) continue;
            title = title[..at];
        }
        return title.Trim();
    }

    /// <summary>Le schede di una risposta. Una illeggibile si salta: non deve far perdere le altre.</summary>
    static List<OnlineRecord> Read(byte[] body, bool single)
    {
        var records = new List<OnlineRecord>();
        using var document = JsonDocument.Parse(body);
        foreach (var item in document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray().ToArray() : [document.RootElement])
            try { if (item.Deserialize(Profiles.StoreJson.Default.OnlineRecord) is { TrackName: not null } record) records.Add(record); }
            catch (JsonException) { }
        return single && records.Count > 1 ? records[..1] : records;
    }

    async Task<(int Status, byte[] Body)> Get(string path, CancellationToken stop)
    {
        for (int turn = 0; ; turn++)
        {
            // Tra una richiesta e l'altra il brano può essere cambiato, e la ricerca in rete spenta.
            stop.ThrowIfCancellationRequested();
            if (allowed?.Invoke() == false) throw new OperationCanceledException();
            var (status, body, wait) = (get ?? Http.Get)(Host, path);
            if (status is 200 or 404 or 400) return (status, body);
            if (turn > 0 || status is not (429 or 500 or 502 or 503 or 504) || wait > 10) throw new IOException($"LRCLIB ha risposto {status}");
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, wait) * 1.2), stop);      // il servizio chiede di attendere: un solo nuovo tentativo
        }
    }

    internal static OnlineRecord? Choose(OnlineRecord[] found, Track track) => Jury.Decide(found, track) is { State: SearchState.Found or SearchState.PlainOnly, Best: { } best } ? best.Record : null;
}
