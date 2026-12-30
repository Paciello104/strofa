using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Blocco 3: un lettore finto che risponde tardi e in disordine, e un LRCLIB finto che risponde da qui. Nessuna richiesta esce dal PC.</summary>
static partial class Regressions
{
    // ------------------------------------------------------------ lettore finto

    internal sealed class FakeSession(string app) : IPlayer
    {
        public PlayerMedia? Now;
        public PlayerTimeline Times;
        /// <summary>Le risposte aspettano che la prova le liberi, nell'ordine che vuole.</summary>
        public bool Slow;
        public int Listeners, Reads;
        public readonly List<(PlayerMedia? Media, TaskCompletionSource<PlayerMedia?> Task)> Asked = [];
        public readonly Dictionary<string, TaskCompletionSource<PixelImage?>> Covers = [];
        Action? _media, _timeline;

        public string App => app;
        public bool Is(IPlayer other) => other == this;
        public void Listen(Action media, Action timeline) { (_media, _timeline) = (media, timeline); Listeners++; }
        public void Unlisten() { Listeners--; }        // gli avvisi già partiti possono arrivare lo stesso
        public PlayerTimeline Timeline() => Times;

        public Task<PlayerMedia?> Media()
        {
            Reads++;
            if (!Slow) return Task.FromResult(Now);
            var task = new TaskCompletionSource<PlayerMedia?>();
            Asked.Add((Now, task));
            return task.Task;
        }
        public void Release(int read) => Asked[read].Task.SetResult(Asked[read].Media);

        public static PixelImage Picture(string title) => new([(byte)title[^1], 0, 0, 255], 1, 1);
        public void Title(string title, string album = "Album", bool slowCover = false)
        {
            var cover = new TaskCompletionSource<PixelImage?>();
            Covers[title] = cover;
            if (!slowCover) cover.SetResult(Picture(title));
            Now = new(title, "Artista", album, () => cover.Task);
        }
        public void At(double position, double duration, bool playing = true, bool repeats = false) => Times = new(position, duration, DateTimeOffset.UtcNow, playing, repeats);
        public void SayMedia() => _media?.Invoke();
        public void SayTimeline() => _timeline?.Invoke();
    }

    internal sealed class FakePlayers(params IPlayer[] sessions) : IPlayers
    {
        public IPlayer[] Open = sessions;
        public int Listeners;
        Action? _changed;
        public IEnumerable<IPlayer> Sessions() => Open;
        public void Listen(Action changed) { _changed = changed; Listeners++; }
        public void Unlisten() => Listeners--;
        public void Say() => _changed?.Invoke();
    }

    /// <summary>Il lettore del programma collegato a quello finto, con tutto ciò che ha mostrato strada facendo.</summary>
    internal static PlayerReader Follow(FakePlayers players, HashSet<string>? seen = null)
    {
        PlayerReader? reader = null;
        reader = new PlayerReader(["Prove"], () => { if (reader?.Track is { } track) seen?.Add($"{track.Title} {track.Album} {track.Duration:0}"); }, () => Task.FromResult<IPlayers>(players));
        reader.Start();
        return reader;
    }

    static bool At(PlayerReader reader, double position, double within = .08) => Math.Abs(reader.PositionAt(Qpc.Now) - position) < within;
    static bool Shows(PlayerReader reader, string title) => reader.Track?.Title == title && reader.Cover is { } cover && cover.Bgra[0] == (byte)title[^1];

    static void Players(Checks checks)
    {
        Case(checks, "3A A, B, C di seguito con le risposte in ordine C, A, B: restano solo i dati di C, poi pausa, ripresa e salto", () =>
        {
            var player = new FakeSession("Prove.Uno") { Slow = true };
            player.Title("A", slowCover: true); player.At(50, 200);
            using var reader = Follow(new(player));
            player.Title("B", slowCover: true); player.At(0, 210); player.SayMedia();
            player.Title("C", slowCover: true); player.At(3, 220); player.SayMedia();
            player.Release(2); player.Release(0); player.Release(1);
            foreach (var title in new[] { "C", "A", "B" }) player.Covers[title].TrySetResult(FakeSession.Picture(title));
            bool right = Shows(reader, "C") && reader.Track!.Duration == 220 && At(reader, 3) && reader.Playing;
            player.At(3.1, 220, false); player.SayTimeline(); Thread.Sleep(150);
            bool paused = !reader.Playing && At(reader, 3.1, .001);
            player.At(3.1, 220); player.SayTimeline(); Thread.Sleep(100);
            bool resumed = reader.Playing && At(reader, 3.2);
            player.At(120, 220); player.SayTimeline();
            return right && paused && resumed && At(reader, 120) && Shows(reader, "C");
        });
        Case(checks, "3A Copertina di A arrivata dopo il titolo di B: non diventa la copertina di B", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A", slowCover: true); player.At(50, 200);
            using var reader = Follow(new(player));
            player.Title("B", slowCover: true); player.At(0, 210); player.SayMedia();
            player.Covers["A"].SetResult(FakeSession.Picture("A"));
            bool nothing = !reader.CoverReady && reader.Cover == null;
            player.Covers["B"].SetResult(FakeSession.Picture("B"));
            return nothing && reader.CoverReady && Shows(reader, "B");
        });
        Case(checks, "3A Lo stesso programma riavviato ha una sessione nuova: si segue quella, e la vecchia non conta più", () =>
        {
            var (old, fresh) = (new FakeSession("Prove.Uno"), new FakeSession("Prove.Uno"));
            old.Title("A"); old.At(50, 200);
            var players = new FakePlayers(old);
            using var reader = Follow(players);
            fresh.Title("B"); fresh.At(7, 210);
            players.Open = [fresh]; players.Say();
            bool moved = Shows(reader, "B") && At(reader, 7) && old.Listeners == 0 && fresh.Listeners == 1;
            old.Title("Z"); old.At(99, 300); old.SayMedia(); old.SayTimeline();
            return moved && Shows(reader, "B") && At(reader, 7, .3);
        });
        Case(checks, "3A Un avviso sulle sessioni quando la nostra non è cambiata non fa rileggere nulla", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(50, 200);
            var players = new FakePlayers(player);
            using var reader = Follow(players);
            int reads = player.Reads;
            players.Open = [new FakeSession("Altro"), player]; players.Say();
            return player.Reads == reads && player.Listeners == 1 && Shows(reader, "A") && At(reader, 50, .3);
        });
        Case(checks, "3A Un lettore riavviato e fermo, senza titolo, non lascia in mostra il brano di prima", () =>
        {
            var (old, fresh) = (new FakeSession("Prove.Uno"), new FakeSession("Prove.Uno"));
            old.Title("A"); old.At(50, 200);
            var players = new FakePlayers(old);
            using var reader = Follow(players);
            players.Open = [fresh]; players.Say();
            return reader.Track == null && !reader.Playing;
        });
        Case(checks, "3A Lettura spenta mentre il lettore risponde: non compare nulla e nessuno viene più avvisato", () =>
        {
            var player = new FakeSession("Prove.Uno") { Slow = true };
            player.Title("A"); player.At(50, 200);
            var players = new FakePlayers(player);
            int calls = 0;
            var reader = new PlayerReader(["Prove"], () => calls++, () => Task.FromResult<IPlayers>(players));
            reader.Start(); reader.Dispose();
            int before = calls;
            player.Release(0); player.SayMedia(); player.SayTimeline(); players.Say();
            return reader.Track == null && reader.Cover == null && !reader.Playing && calls == before && player.Listeners == 0 && players.Listeners == 0;
        });
        Case(checks, "3A Lettura spenta mentre Windows sta ancora aprendo le sessioni: non ci si collega più", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(50, 200);
            var players = new FakePlayers(player);
            var opening = new TaskCompletionSource<IPlayers>();
            var reader = new PlayerReader(["Prove"], () => { }, () => opening.Task);
            reader.Start(); reader.Dispose();
            opening.SetResult(players); players.Say();
            return reader.Track == null && players.Listeners == 0 && player.Listeners == 0;
        });
        Case(checks, "3A Durata arrivata in ritardo: è lo stesso ascolto, la posizione non torna mai a zero", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(30, 0);
            using var reader = Follow(new(player));
            bool unknown = reader.Track is { Duration: < 1 };
            double lowest = double.MaxValue;
            player.Slow = true;
            Thread.Sleep(100);
            player.At(30.1, 200); player.SayTimeline();
            for (int i = 0; i < 45; i++) { Thread.Sleep(10); lowest = Math.Min(lowest, reader.PositionAt(Qpc.Now)); }
            for (int i = 0; i < player.Asked.Count; i++) player.Release(i);
            for (int i = 0; i < 10; i++) { Thread.Sleep(5); lowest = Math.Min(lowest, reader.PositionAt(Qpc.Now)); }
            return unknown && reader.Track is { Duration: 200, Title: "A" } && reader.Track.Key == Track.ExternalKey("A", "Artista", "Album", 200) && lowest > 29.9;
        });
        Case(checks, "3A I tempi di B arrivano mezzo secondo prima del titolo: mai un «A» con la durata di B, e la posizione è quella giusta", () =>
        {
            var seen = new HashSet<string>();
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(50, 200);
            using var reader = Follow(new(player), seen);
            player.At(0, 240); player.SayTimeline();
            Thread.Sleep(450);
            player.Title("B"); player.SayMedia();
            Thread.Sleep(50);
            return seen.SetEquals(["A Album 200", "B Album 240"]) && At(reader, .5);
        });
        Case(checks, "3A Il titolo di B arriva prima dei suoi tempi: mai un «B» con la durata di A", () =>
        {
            var seen = new HashSet<string>();
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(50, 200);
            using var reader = Follow(new(player), seen);
            Thread.Sleep(350);
            player.Title("B"); player.SayMedia();
            Thread.Sleep(150);
            player.At(.15, 240); player.SayTimeline();
            return !seen.Contains("B Album 200") && reader.Track is { Title: "B", Duration: 240 } && At(reader, .15);
        });
        Case(checks, "3A Stesso titolo e stessa durata su un altro album: è un altro brano, con la sua chiave", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A", "Primo"); player.At(50, 200);
            using var reader = Follow(new(player));
            player.Title("A", "Secondo"); player.At(0, 200); player.SayMedia();
            return reader.Track?.Album == "Secondo" && reader.Track.Key == Track.ExternalKey("A", "Artista", "Secondo", 200) && At(reader, 0);
        });
        Case(checks, "3A Stesso titolo, altra registrazione: si riconosce, e la posizione resta quella del lettore", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(50, 200);
            using var reader = Follow(new(player));
            player.At(0, 260); player.SayTimeline();
            Thread.Sleep(900);
            return reader.Track is { Title: "A", Duration: 260 } && At(reader, .9, .12);
        });
        Case(checks, "3A Modifica fatta prima di sapere la durata: un profilo solo, con la modifica, già salvata oppure no", () =>
        {
            bool right = true;
            foreach (bool saved in new[] { true, false })
            {
                var desk = new Desk(Two);
                Track early = new(Track.ExternalKey("T", "A", "", 0), "T", "A", 0), late = new(Track.ExternalKey("T", "A", "", 200), "T", "A", 200);
                var song = desk.Keeper.Open(early, [desk.Hint]);
                song.Change(() => song.Profile.OffsetMs = 80);
                if (saved) song.Save();
                desk.Keeper.Complete(song, late);
                song = desk.Keeper.Open(late, [desk.Hint]);
                bool kept = song.Profile.OffsetMs == 80;
                desk.Keeper.Save(song);
                right &= kept && desk.Store.Songs() is [{ Key: var key, Profile.OffsetMs: 80 }] && key == late.Key;
            }
            return right;
        });
        Case(checks, "3A Trovare un brano già a metà non è uno spostamento, un salto vero sì", () =>
        {
            var clock = new PlaybackClock();
            clock.Report(135, 0, true, 0, true);
            bool none = clock.Seeks == 0;
            clock.Report(60, 1, true, 1);
            bool one = clock.Seeks == 1;
            clock.Reset();
            return none && one && clock.Seeks == 0;
        });
    }

    // ------------------------------------------------------------ ricerca del testo

    static byte[] Reply(params OnlineRecord[] records) => records.Length == 1 ? JsonSerializer.SerializeToUtf8Bytes(records[0], StoreJson.Default.OnlineRecord) : JsonSerializer.SerializeToUtf8Bytes(records, StoreJson.Default.OnlineRecordArray);
    static OnlineRecord Synced(string text = "[00:01.00]trovato in rete") => new() { TrackName = "Titolo", ArtistName = "Artista", Duration = 200, SyncedLyrics = text, PlainLyrics = "trovato in rete" };

    /// <summary>Il ciclo principale in piccolo: riceve gli esiti e li applica come fa il programma.</summary>
    sealed class Search
    {
        readonly System.Collections.Concurrent.ConcurrentQueue<Action> _posted = new();
        public readonly LyricsSearch Engine;
        public readonly OnlineLyrics Online;
        public bool Allowed = true;
        public int Requests;
        public readonly List<string> Paths = [];
        public readonly List<Arrival> Arrivals = [];
        public SongSession? Song;

        public Search(Desk desk, Func<Search, int, (int, byte[], int)> answer)
        {
            Online = new(desk.Store.LyricsCache, () => Allowed, (_, path) => { lock (Paths) Paths.Add(path); return answer(this, Interlocked.Increment(ref Requests)); }) { Gap = 0 };
            Engine = new(Online, () => Allowed, _posted.Enqueue, (song, path, why) =>
            {
                Arrivals.Add(why);
                var lyrics = LyricFile.Load(path);
                if (why == Arrival.Asked) song.AssignLyrics(path, lyrics); else { song.UseLyrics(lyrics, false); song.LyricsFile = path; }
            }) { Pause = .05, LengthWait = .3, Longest = .5, Retries = [] };
        }

        public void Turn(double seconds) { for (double end = Qpc.Now + seconds; Qpc.Now < end;) { while (_posted.TryDequeue(out var action)) action(); Engine.Check(Song); Thread.Sleep(5); } }
        public bool Done(double within = 3) { for (double end = Qpc.Now + within; Qpc.Now < end && Engine.State == SearchState.Searching;) Turn(.01); return Engine.State != SearchState.Searching; }
    }

    static void Searching(Checks checks)
    {
        static OnlineRecord By(string artist) => new() { TrackName = "Titolo", ArtistName = artist, Duration = 200, SyncedLyrics = "[00:01]a" };
        static bool Finds(string wanted, string got) => OnlineLyrics.Choose([By(got)], new("x", "Titolo", wanted, 200)) != null;
        Case(checks, "3B Artista: per «Mario» non valgono «Mariolina», «Mario Bianchi» e un risultato senza artista", () => !Finds("Mario", "Mariolina") && !Finds("Mario", "Mario Bianchi") && !Finds("Mario", "") && !Finds("Mariolina", "Mario"));
        Case(checks, "3B Artista: nome intero e collaborazioni sì, in entrambi i versi", () => Finds("Mario", "mario") && Finds("Mario, Luigi", "Mario") && Finds("Mario", "Mario & Luigi") && Finds("Luigi", "Mario feat. Luigi") && Finds("Mario & Luigi", "Mario and Luigi")
            && Finds("The Prova", "Prova") && Finds("AC/DC", "AC/DC") && Finds("Mario (feat. Luigi)", "Mario") && Finds("", "Chiunque"));
        Case(checks, "3B Cartella dei testi: artista e titolo vincono sul solo titolo, in qualunque ordine siano i file", () =>
        {
            foreach (var artist in new[] { "Abete", "Zorro" })
            {
                var desk = new Desk();
                var track = new Track("x", "Titolo", artist, 200);
                var alone = desk.File("Titolo.lrc", Two);
                bool fallback = Store.FindLyrics(desk.Folder, track) == alone;
                desk.File("Titolo (di un altro).lrc", Two);
                var right = desk.File($"{artist} - Titolo.lrc", Two);
                if (!fallback || Store.FindLyrics(desk.Folder, track) != right) return false;
            }
            return true;
        });

        Case(checks, "3B Senza durata si aspetta, poi si smette; se arriva dopo, la ricerca riparte e trova", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (_, _) => (200, Reply(Synced()), 0));
            search.Song = desk.Keeper.Open(desk.Track with { Duration = 0 }, []);
            search.Engine.Start(search.Song, false);
            bool waiting = search.Engine.State == SearchState.Searching;
            bool left = search.Done(1) && search.Engine.State.ToString() == "NoLength" && search.Requests == 0;
            search.Song = desk.Open(); search.Engine.Start(search.Song, false);
            return waiting && left && search.Done() && search.Engine.State == SearchState.Found && search.Song.Lyrics.Lines.Length == 1;
        });
        Case(checks, "3B LRCLIB non risponde: dopo il tempo massimo si smette di aspettare, e la risposta tardiva non conta", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (_, _) => { Thread.Sleep(900); return (200, Reply(Synced()), 0); });
            search.Song = desk.Open(); search.Engine.Start(search.Song, false);
            bool left = search.Done(.8) && search.Engine.State == SearchState.Failed;
            search.Turn(.6);
            return left && search.Song.Lyrics.Lines.Length == 0 && search.Engine.State == SearchState.Failed;
        });
        Case(checks, "3B Cambio brano: la risposta per quello di prima non tocca nessuno dei due", () =>
        {
            var (desk, other) = (new Desk(), new Desk());
            var search = new Search(desk, (_, _) => { Thread.Sleep(200); return (200, Reply(Synced()), 0); });
            var first = search.Song = desk.Open(); search.Engine.Start(first, true);
            search.Turn(.05);
            search.Song = other.Open(); search.Turn(.4);
            return first.Lyrics.Lines.Length == 0 && search.Song.Lyrics.Lines.Length == 0 && search.Engine.State == SearchState.Off;
        });
        foreach (bool asked in new[] { false, true })
            Case(checks, $"3B Un TXT senza tempi scelto durante la ricerca {(asked ? "chiesta a mano" : "automatica")} non viene sostituito dalla risposta", () =>
            {
                var desk = new Desk();
                var search = new Search(desk, (_, _) => { Thread.Sleep(200); return (200, Reply(Synced()), 0); });
                var song = search.Song = desk.Open(); search.Engine.Start(song, asked);
                search.Turn(.1);
                var path = desk.File("mio.txt", "parole mie\nsenza tempi\n");
                song.AssignLyrics(path, LyricFile.Load(path));
                search.Turn(.4);
                return song.Lyrics.Unsynced && song.LyricsFile == path && song.Profile.LyricsPath == path;
            });
        Case(checks, "3B Tempi corretti a mano durante una ricerca chiesta a mano: restano", () =>
        {
            var desk = new Desk(Two);
            var search = new Search(desk, (_, _) => { Thread.Sleep(200); return (200, Reply(Synced()), 0); });
            var song = search.Song = desk.Open(); search.Engine.Start(song, true);
            search.Turn(.05); Drag(song, 0, 1.5); search.Turn(.4);
            return Near(First(song), 1.5) && song.LyricsEdited;
        });
        Case(checks, "3B Ricerca in rete spenta: non parte nessuna richiesta, nemmeno a mano, e chi l'ha chiesta lo sa", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (_, _) => (200, Reply(Synced()), 0)) { Allowed = false };
            search.Song = desk.Open();
            bool told = !search.Engine.Start(search.Song, true);
            search.Turn(.2);
            return told && search.Requests == 0 && search.Engine.State == SearchState.Off && search.Song.Lyrics.Lines.Length == 0;
        });
        Case(checks, "3B Rete spenta tra una richiesta e il nuovo tentativo: il nuovo tentativo non parte", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (s, n) => { s.Allowed = false; return n == 1 ? (429, [], 1) : (200, Reply(Synced()), 0); });
            search.Engine.Longest = 5;
            search.Song = desk.Open(); search.Engine.Start(search.Song, true);
            search.Turn(1.6);
            return search.Requests == 1 && search.Song.Lyrics.Lines.Length == 0 && search.Engine.State != SearchState.Searching;
        });
        Case(checks, "3B Rete spenta mentre arriva la risposta: il risultato non si usa", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (s, _) => { s.Allowed = false; return (200, Reply(Synced()), 0); });
            search.Song = desk.Open(); search.Engine.Start(search.Song, true);
            search.Turn(.2);
            return search.Song.Lyrics.Lines.Length == 0;
        });
        Case(checks, "3B L'attesa chiesta da LRCLIB si interrompe cambiando brano: nessun altro tentativo", () =>
        {
            var desk = new Desk();
            var search = new Search(desk, (_, n) => n == 1 ? (429, [], 1) : (200, Reply(Synced()), 0));
            search.Song = desk.Open(); search.Engine.Start(search.Song, true);
            search.Turn(.2);
            search.Song = new Desk().Open();
            search.Turn(1.3);
            return search.Requests == 1;
        });

        Case(checks, "3B Copie locali discordanti: dopo una ricerca riuscita, al riavvio torna il testo trovato; file corretti intatti", () =>
        {
            var desk = new Desk();
            string Cache(string extension, string content, int daysAgo) { var path = Path.Combine(desk.Store.LyricsCache, "brano" + extension); Directory.CreateDirectory(desk.Store.LyricsCache); File.WriteAllText(path, content); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo)); return path; }
            Cache(".yaml", "version: '1.0'\nlines:\n  - text: vecchio yaml\n    start_ms: 1000\n    end_ms: 2000\n", 9);
            Cache(".txt", "vecchio testo\n", 5); Cache(".vuoto", "", 1);
            string edited = Cache(".modificato.lrc", "[00:03.00]mio\n", 8), conserved = Cache(".conservato-20260101-101010.lrc", "[00:04.00]mio\n", 7);
            var search = new Search(desk, (_, _) => (200, Reply(Synced()), 0));
            search.Song = desk.Keeper.Open(desk.Track, [search.Online.Cached("brano")]);
            search.Engine.Start(search.Song, true);
            bool found = search.Done() && search.Song.Lyrics.Lines is [{ Text: "trovato in rete" }];
            bool next = LyricFile.Load(new OnlineLyrics(desk.Store.LyricsCache).Cached("brano")!).Lines is [{ Text: "trovato in rete" }];
            search.Song.Save();
            return found && next && desk.Restart().Lyrics.Lines is [{ Text: "trovato in rete" }] && File.ReadAllText(edited) == "[00:03.00]mio\n" && File.ReadAllText(conserved) == "[00:04.00]mio\n" && !File.Exists(Path.Combine(desk.Store.LyricsCache, "brano.vuoto"));
        });
        Case(checks, "3B Testo cercato di nuovo e poi annullato: al riavvio c'è quello di prima, anche se il file è stato riscritto", () =>
        {
            var desk = new Desk();
            string text = "[00:01.00]prima versione";
            var search = new Search(desk, (_, _) => (200, Reply(Synced(text)), 0));
            search.Song = desk.Open(); search.Engine.Start(search.Song, true); search.Done(); search.Song.Save();
            text = "[00:02.00]seconda versione";
            search.Engine.Start(search.Song, true); search.Done(); search.Song.Save();
            bool second = search.Song.Lyrics.Lines is [{ Text: "seconda versione" }];
            search.Song.Undo(); search.Song.Save();
            return second && desk.Restart().Lyrics.Lines is [{ Text: "prima versione", Start: 1 }];
        });

        foreach (bool first in new[] { true, false })
            Case(checks, $"3B Musica e testo trascinati insieme, {(first ? "prima la musica" : "prima il testo")}: il testo va al brano nuovo", () =>
            {
                string current = "vecchio", owner = "";
                Dropped.Open(first ? ["C:\\a\\nuovo.mp3", "C:\\a\\parole.txt"] : ["C:\\a\\parole.txt", "C:\\a\\nuovo.mp3"], _ => { current = "nuovo"; return true; }, _ => owner = current);
                return owner == "nuovo";
            });
        Case(checks, "3B Se la musica trascinata non si apre, il suo testo non finisce sul brano di prima", () =>
        {
            int assigned = 0;
            Dropped.Open(["C:\\a\\parole.txt", "C:\\a\\rovinato.mp3"], _ => false, _ => assigned++);
            Dropped.Open(["C:\\a\\parole.txt"], _ => false, _ => assigned += 10);
            return assigned == 10;
        });
    }
}