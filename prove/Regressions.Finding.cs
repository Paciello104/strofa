using System.Text;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;

namespace Strofa.Prove;

/// <summary>La ricerca progressiva dei testi, con risposte finte: nomi scritti in modi diversi, schede sbagliate, archivi che non rispondono.</summary>
static partial class Regressions
{
    // Parole inventate per le prove, non prese da nessuna canzone.
    static readonly string[] Verses = ["una finestra accesa in fondo al viale", "conto le luci e non le so chiamare", "il treno passa e porta via il rumore", "resta soltanto un filo di calore", "domani forse torno da lontano"];
    static readonly string[] Kana = ["まどのあかりがとおくみえる", "よるのえきでまっている", "ひかりのすじをかぞえてる", "あさがきたらうたおうか", "かぜのなかであるいてる"];
    static string Timed(string[] verses, double from = 10, double step = 5) => string.Join('\n', verses.Select((v, i) => $"[{(int)(from + i * step) / 60:00}:{(from + i * step) % 60:00.00}]{v}"));
    static string Rich(string[] verses, double from = 10, double step = 5) => "version: '1.0'\nlines:\n" + string.Concat(verses.Select((v, i) =>
        $"- text: {v}\n  start_ms: {(from + i * step) * 1000:0}\n  end_ms: {(from + i * step + 4) * 1000:0}\n  words:\n" + string.Concat(v.Split(' ').Select((w, k) => $"  - text: '{w} '\n    start_ms: {(from + i * step + k * .5) * 1000:0}\n"))));

    static long _id;
    static OnlineRecord Card(string title, string artist = "Artista", double duration = 200, string[]? verses = null, bool words = false, bool timed = true, bool voiceless = false, double from = 10, string album = "") => new()
    {
        Id = ++_id, TrackName = title, ArtistName = artist, AlbumName = album, Duration = duration, Instrumental = voiceless, HasWordSync = words && verses != null,
        PlainLyrics = verses == null ? null : string.Join('\n', verses), SyncedLyrics = verses != null && timed ? Timed(verses, from) : null, Lyricsfile = words && verses != null ? Rich(verses, from) : null,
    };
    static Choice Judge(string title, string artist, params OnlineRecord[] cards) => Jury.Decide(cards, new("x", title, artist, 200));

    static void Finding(Checks checks)
    {
        static bool Same(string wanted, string got) => SongNames.Match(SongNames.Read(wanted), SongNames.Read(got)) >= .7;
        Case(checks, "11A Titoli: accenti, apostrofi, larghezza intera, forme composte e scomposte sono lo stesso titolo", () =>
            Same("Dança do Créu", "Danca do Creu") && Same("Perché", "Perche\u0301") && Same("ＡＢＣ　１２３", "ABC 123") && Same("Don’t Go", "Don't Go") && Same("うっせぇわ", "うっせぇわ ")
            && Same("ｳｯｾｪﾜ", "ウッセェワ") && Same("Bling-Bang", "Bling Bang") && Same("Señorita", "SENORITA") && Same("Straße", "strasse"));
        Case(checks, "11A Titoli: ospiti, edizioni e rimasterizzazioni non contano, concerti e remix sì", () =>
        {
            SongTitle a = SongNames.Read("Titolo (feat. Altri) - 2012 Remaster"), b = SongNames.Read("Titolo - Live at Wembley Stadium"), c = SongNames.Read("Titolo (Qualcuno Remix)"), d = SongNames.Read("Titolo [Slowed + Reverb]"), e = SongNames.Read("Live Forever");
            return a is { Main: "Titolo", Version: Lyrics.Version.None } && b.Version == Lyrics.Version.Live && c.Version == Lyrics.Version.Remix && c.Mixer == "qualcuno" && d.Version == Lyrics.Version.Slow && e.Version == Lyrics.Version.None
                && SongNames.Read("Titolo (Instrumental)").Version == Lyrics.Version.Voiceless && SongNames.Read("Titolo - Sped Up").Version == Lyrics.Version.Fast && SongNames.Read("Titolo feat. Altri").Main == "Titolo";
        });
        Case(checks, "11A Titoli in due alfabeti: valgono quello originale, quello traslitterato e i due insieme", () =>
            Same("うっせぇわ (Usseewa)", "Usseewa") && Same("Usseewa", "うっせぇわ") && Same("Usseewa (うっせぇわ)", "うっせぇわ") && Same("ドラマチック", "Doramachikku") && !Same("うっせぇわ", "Gurenge") && !Same("夜", "朝"));
        Case(checks, "11A Titoli diversi restano diversi, anche se uno contiene l'altro", () => !Same("Una canzone", "Una canzone d'amore") && !Same("Bad", "Badlands") && !Same("Hello", "Hallo") && !Same("春", "春夏"));
        Case(checks, "11A Artisti: alias, alfabeti e collaborazioni; un nome simile non basta", () =>
            SongNames.SameArtist("ヨルシカ", "Yorushika") >= .9 && SongNames.SameArtist("Yorushika", "ヨルシカ") >= .9 && SongNames.SameArtist("Björk", "Bjork") == 1 && SongNames.SameArtist("The Prova", "Prova") == 1
            && SongNames.SameArtist("MC Prova, DJ Altro", "Mc Prova & Dj Altro") == 1 && SongNames.SameArtist("米津玄師", "Kenshi Yonezu") == 0 && SongNames.Unsure("米津玄師", "Kenshi Yonezu")
            && SongNames.SameArtist("米津玄師", "Kenshi Yonezu", ["Kenshi Yonezu"]) >= .9 && SongNames.SameArtist("Mario", "Maria") == 0);

        Case(checks, "11B Una scheda senza durata non fa perdere le altre", () =>
        {
            var desk = new Desk();
            var body = Encoding.UTF8.GetBytes("[" + JsonSerializer.Serialize(Card("Titolo", verses: Verses), StoreJson.Default.OnlineRecord).Replace("\"duration\": 200", "\"duration\": null") + ",{\"trackName\":7}," + JsonSerializer.Serialize(Card("Titolo", verses: Verses), StoreJson.Default.OnlineRecord) + "]");
            var online = new OnlineLyrics(desk.Store.LyricsCache, get: (_, path) => path.StartsWith("/api/get") ? (404, [], 0) : (200, body, 0)) { Gap = 0 };
            return online.Find(desk.Track).Result.State == SearchState.Found;
        });
        Case(checks, "11B Non ci si ferma alla prima scheda: vincono i tempi delle parole, se sono dello stesso ascolto", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (s, n) => n == 1 ? (200, Reply(Card("Titolo", verses: Verses)), 0) : (200, Reply(Card("Titolo", verses: Verses), Card("Titolo", verses: Verses, words: true)), 0));
            search.Song = desk.Open(); search.Engine.Start(search.Song, false);
            return search.Done() && search.Song.Lyrics.Lines is [{ WordTiming: Timing.Exact }, ..] && search.Song.LyricsFile!.EndsWith(".yaml");
        });
        Case(checks, "11B Tempi delle parole di un'altra registrazione, spostati rispetto a tutte le altre schede: vincono le frasi giuste", () =>
            Judge("Titolo", "Artista", [.. Enumerable.Range(0, 8).Select(_ => Card("Titolo", verses: Verses)), Card("Titolo", duration: 201, verses: Verses, words: true, from: 13)]).Best is { Tier: Tier.Lines });
        Case(checks, "11B Durata diversa: si tengono le parole ma non i tempi; troppo diversa, niente", () =>
            Judge("Titolo", "Artista", Card("Titolo", duration: 207, verses: Verses), Card("Titolo", duration: 207, verses: Verses)) is { State: SearchState.PlainOnly, Best.File.Extension: ".txt" }
            && Judge("Titolo", "Artista", Card("Titolo", duration: 260, verses: Verses)).State == SearchState.NotFound);
        Case(checks, "11B Concerto, remix e cover non prestano il testo all'originale", () =>
            Judge("Titolo", "Artista", Card("Titolo (Live)", verses: Verses), Card("Titolo (Altro Remix)", verses: Verses), Card("Titolo - Cover", verses: Verses)).State == SearchState.NotFound
            && Judge("Titolo - Live", "Artista", Card("Titolo (Live)", verses: Verses)).State == SearchState.Found);
        Case(checks, "11B Una traslitterazione non passa davanti al testo originale", () =>
            Judge("Titolo", "Artista", Card("Titolo", verses: Verses, words: true), Card("Titolo", verses: Kana), Card("Titolo", verses: Kana)).Best is { Eastern: > .9 });
        Case(checks, "11B Artista in un altro alfabeto: vale solo se più schede sono d'accordo su testo e durata", () =>
            Judge("すごいうた", "米津", Card("すごいうた", "Kenshi", verses: Kana), Card("すごいうた", "Kenshi", verses: Kana)).State == SearchState.Found
            && Judge("すごいうた", "米津", Card("すごいうた", "Kenshi", verses: Kana)).State == SearchState.Ambiguous);
        Case(checks, "11B Due testi diversi con le stesse ragioni: risultato ambiguo, non uno a caso", () =>
            Judge("Titolo", "Artista", Card("Titolo", verses: Verses), Card("Titolo", verses: ["tutt'altra storia raccontata piano", "qualcuno bussa e non risponde mai", "sale la nebbia sopra le colline", "chiudo gli occhi e passa la tempesta"])).State == SearchState.Ambiguous);

        Case(checks, "11C Strumentale solo se confermato: una scheda sola non basta, due sì, e un testo vince", () =>
            Judge("Titolo", "Artista", Card("Titolo", voiceless: true)).State == SearchState.NotFound
            && Judge("Titolo", "Artista", Card("Titolo", voiceless: true), Card("Titolo", voiceless: true)).State == SearchState.Instrumental
            && Judge("Titolo", "Artista", Card("Titolo", voiceless: true), Card("Titolo", voiceless: true), Card("Titolo", verses: Verses), Card("Titolo", verses: Verses)).State == SearchState.Found
            && Judge("Titolo", "Artista", [.. Enumerable.Range(0, 9).Select(_ => Card("Titolo", voiceless: true)), Card("Titolo", verses: Verses)]).State == SearchState.Ambiguous
            && Judge("Titolo (Instrumental)", "Artista").State == SearchState.Instrumental);
        Case(checks, "11C Una scheda segnata strumentale che però contiene il testo è un testo", () => Judge("Titolo", "Artista", Card("Titolo", verses: Verses, voiceless: true)).State == SearchState.Found);
        Case(checks, "11C La rete che manca a metà ricerca non fa dire «strumentale» né «non trovato», e non si ricorda", () =>
        {
            foreach (bool voiceless in new[] { true, false })
            {
                var desk = new Desk();
                var online = new OnlineLyrics(desk.Store.LyricsCache, get: (_, path) => path.StartsWith("/api/get") ? voiceless ? (200, Reply(Card("Titolo", voiceless: true)), 0) : (404, [], 0) : path.Contains("q=") ? throw new Native.NativeException("Rete non raggiungibile", 12029)
                    : (200, voiceless ? Reply(Card("Titolo", voiceless: true), Card("Titolo", voiceless: true)) : "[]"u8.ToArray(), 0)) { Gap = 0 };
                if (online.Find(desk.Track).Result.State != SearchState.Failed || online.Note(desk.Track.Key) != null) return false;
            }
            return true;
        });
        Case(checks, "11C Una richiesta che fallisce non ferma le altre: il testo si trova lo stesso", () =>
        {
            var desk = new Desk();
            var online = new OnlineLyrics(desk.Store.LyricsCache, get: (_, path) => path.StartsWith("/api/get") ? (500, [], 0) : (200, Reply(Card("Titolo", verses: Verses), Card("Titolo", verses: Verses)), 0)) { Gap = 0 };
            return online.Find(desk.Track).Result.State == SearchState.Found;
        });

        Case(checks, "11D Rete assente: riprova da sola e trova quando torna, senza toccare nulla", () =>
        {
            var desk = new Desk();
            bool back = false;
            var search = new Search(desk, (_, _) => back ? (200, Reply(Card("Titolo", verses: Verses), Card("Titolo", verses: Verses)), 0) : throw new Native.NativeException("Rete non raggiungibile", 12007));
            search.Engine.Retries = [.3, .3];
            search.Song = desk.Open(); search.Engine.Start(search.Song, false);
            bool failed = search.Done() && search.Engine is { State: SearchState.Failed, Retrying: true };
            back = true; search.Turn(.8);
            return failed && search.Song.Lyrics.Lines.Length == Verses.Length;
        });
        Case(checks, "11D Un esito negativo scade: subito non si richiede, dopo il tempo previsto sì, e ogni volta si aspetta di più", () =>
        {
            var desk = new Desk();
            int asked = 0;
            var online = new OnlineLyrics(desk.Store.LyricsCache, get: (_, _) => { asked++; return (404, [], 0); }) { Gap = 0 };
            var first = online.Find(desk.Track).Result; int once = asked;
            _ = online.Find(desk.Track).Result; bool kept = asked == once;
            void Age(double hours) { var note = online.Note(desk.Track.Key)!; note.At -= TimeSpan.FromHours(hours); File.WriteAllBytes(Path.Combine(desk.Store.LyricsCache, desk.Track.Key + ".esito"), JsonSerializer.SerializeToUtf8Bytes(note, StoreJson.Default.SearchNote)); }
            Age(13); _ = online.Find(desk.Track).Result; bool again = asked == once * 2 && online.Note(desk.Track.Key)!.Tries == 2;
            Age(13); _ = online.Find(desk.Track).Result; bool longer = asked == once * 2;
            _ = online.Find(desk.Track, again: true).Result;
            return first.State == SearchState.NotFound && once >= 3 && kept && again && longer && asked == once * 3 && first.Note.Notes.Count > 0;
        });
        Case(checks, "11D Gli esiti negativi delle versioni precedenti si rifanno una volta: anche gli «strumentali» sbagliati", () =>
        {
            var desk = new Desk();
            Directory.CreateDirectory(desk.Store.LyricsCache);
            var old = Path.Combine(desk.Store.LyricsCache, desk.Track.Key + ".vuoto");
            File.WriteAllText(old, "strumentale");
            var search = new Search(desk, (_, _) => (200, Reply(Card("Titolo", verses: Verses), Card("Titolo", verses: Verses)), 0));
            search.Song = desk.Open(); search.Engine.Start(search.Song, false);
            return search.Done() && search.Song.Lyrics.Lines.Length == Verses.Length && !File.Exists(old);
        });
        Case(checks, "11D Un testo a frasi già scaricato migliora da solo; un file dell'utente non si tocca mai", () =>
        {
            var desk = new Desk();
            Directory.CreateDirectory(desk.Store.LyricsCache);
            var cached = Path.Combine(desk.Store.LyricsCache, desk.Track.Key + ".lrc");
            File.WriteAllText(cached, Timed(Verses));
            var search = new Search(desk, (_, _) => (200, Reply(Card("Titolo", verses: Verses, words: true), Card("Titolo", verses: Verses, words: true)), 0));
            search.Song = desk.Keeper.Open(desk.Track, [cached]); search.Engine.Start(search.Song, false);
            bool quiet = search.Engine.State == SearchState.Off;
            search.Turn(.8);
            bool better = search.Arrivals is [Arrival.Better] && search.Song.Lyrics.Lines[0].WordTiming == Timing.Exact;
            var own = new Desk(Two);
            var other = new Search(own, (_, _) => (200, Reply(Card("Titolo", verses: Verses, words: true)), 0));
            other.Song = own.Open(); other.Engine.Start(other.Song, false); other.Turn(.5);
            return quiet && better && other.Requests == 0 && other.Arrivals.Count == 0;
        });
        Case(checks, "11D Dieci brani cambiati in fretta: nessun testo finisce sul brano sbagliato, e parte solo l'ultima ricerca", () =>
        {
            var desks = Enumerable.Range(0, 10).Select(_ => new Desk()).ToArray();
            var search = new Search(desks[0], (_, _) => { Thread.Sleep(30); return (200, Reply(Card("Titolo", verses: Verses), Card("Titolo", verses: Verses)), 0); });
            search.Engine.Pause = .15;
            var songs = desks.Select(d => d.Open()).ToArray();
            foreach (var song in songs) { search.Song = song; search.Engine.Start(song, false); search.Turn(.03); }
            return search.Done() && songs[..^1].All(s => s.Lyrics.Lines.Length == 0) && songs[^1].Lyrics.Lines.Length == Verses.Length && search.Arrivals.Count == 1;
        });
        Case(checks, "11D Altri nomi dall'archivio aperto: servono solo se il resto non basta, e trovano il testo", () =>
        {
            var desk = new Desk();
            int catalog = 0;
            var names = new OpenCatalog(desk.Store.CatalogCache, () => true, (_, path) =>
            {
                catalog++;
                return (200, Encoding.UTF8.GetBytes(path.Contains("/recording") ? "{\"recordings\":[{\"title\":\"Titolo\",\"length\":200000,\"first-release-date\":\"1999-01-02\",\"artist-credit\":[{\"name\":\"Artista\",\"artist\":{\"id\":\"a1\",\"name\":\"別名\",\"aliases\":[{\"name\":\"Artista\"}]}}]}]}" : "{\"country\":\"JP\",\"genres\":[{\"name\":\"j-pop\",\"count\":5}]}"), 0);
            }) { Gap = 0 };
            var online = new OnlineLyrics(desk.Store.LyricsCache, get: (_, path) => (200, Uri.UnescapeDataString(path).Contains("別名") ? Reply(Card("Titolo", "別名", verses: Verses), Card("Titolo", "別名", verses: Verses)) : "[]"u8.ToArray(), 0), names: names) { Gap = 0 };
            var found = online.Find(desk.Track).Result;
            return found.State == SearchState.Found && catalog == 2 && names.Known(desk.Track) is { Year: 1999, Country: "JP", Genres: ["j-pop"] };
        });
        Case(checks, "11E Giapponese a gruppi di caratteri: l'inizio di ogni gruppo resta esatto, i caratteri in mezzo sono dichiarati stime", () =>
        {
            var sheet = LyricFile.Parse("version: '1.0'\nlines:\n- text: まどのあかりがとおく\n  start_ms: 1000\n  end_ms: 5000\n  words:\n  - text: まどの\n    start_ms: 1000\n  - text: あかりがとおく\n    start_ms: 3000\n");
            var words = sheet.Lines[0].Words;
            return sheet.Lines[0].WordTiming == Timing.Mixed && words[0] is { Start: 1, Guess: false } && words[3] is { Start: 3, Guess: false } && words[1].Guess && words[4].Guess && words.Zip(words.Skip(1)).All(p => p.Second.Start > p.First.Start) && words[2].End <= 3.001 && words[^1].End <= 5.001;
        });
    }
}
