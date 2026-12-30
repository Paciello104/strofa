using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Strofa.Media;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Studio;
using Strofa.Styles;
using Strofa.Sync;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace Strofa.Prove;

/// <summary>I difetti trovati dalla revisione della 0.6.3 che si vedono solo con il programma aperto. Gli altri sono in Regressions.Faults.</summary>
sealed unsafe partial class Panel
{
    void Case(string what, Func<bool> test)
    {
        try { _checks.That(test(), what); }
        catch (Exception error) { _checks.That(false, $"{what}  [{error.GetType().Name}: {error.Message.Split('\n')[0].Trim()}]"); }
    }

    static FieldInfo Field(object of, string name) => of.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!;
    string File_(string name, string content) { var path = Path.Combine(_folder, name); File.WriteAllText(path, content); return path; }
    void Ticks(int count) { for (int i = 0; i < count; i++) { _app.Tick(); Thread.Sleep(15); } }

    /// <summary>Preme un cursore e lo sposta senza lasciarlo.</summary>
    (Vector2 Far, bool Ok) Hold(string label)
    {
        if (Look(label) is not { } title) return default;
        var bar = _studio.Ui.Seen!.Where(s => s.Key.StartsWith("cursore ")).Select(s => s.Value).Where(b => b.Y >= title.Y).MinBy(b => b.Y - title.Y);
        float y = bar.Y + bar.H / 2;
        var knob = Knob(bar);
        Send(0x200, knob); Send(0x201, knob); Send(0x200, new(bar.X + bar.W * .6f, y)); Step();
        return (new(bar.X + bar.W * .95f, y), true);
    }

    void Faults(string audio)
    {
        string b = Another(audio, "Brano B"), shorter = File_("corto.lrc", "[00:01.00]uno due\n[00:03.00]tre quattro\n");
        void Listen(string path) { _app.OpenAudio(path); Step(.5); }

        // ------------------------------------------------------------ testo che cambia sotto le mani
        Case("5.01 Annullata l'assegnazione di un testo con una frase scelta: il pannello resta in piedi", () =>
        {
            string bare = Another(audio, "Senza testo"); File.Delete(Path.ChangeExtension(bare, ".lrc"));
            Listen(bare);
            var song = _app.Song!;
            int none = song.Lyrics.Lines.Length;
            _app.AssignLyrics(Path.ChangeExtension(audio, ".lrc")); Step(.2);
            Section("Editor avanzato"); Click("Aspetto"); Click("Frase");
            _app.Player.Seek(song.Lyrics.Lines[3].Start + .3); Step(.4);
            bool chosen = song.Lyrics.Lines.Length > 3;
            song.Undo(); _app.Refresh();
            Ticks(8); Step(.1);
            return none == 0 && chosen && song.Lyrics.Lines.Length == 0;
        });
        Case("5.01 Un testo più corto mentre è scelta una delle ultime frasi: si sceglie una frase che c'è", () =>
        {
            Listen(audio);
            var song = _app.Song!;
            Section("Editor avanzato"); Click("Aspetto"); Click("Parola");
            int late = song.Lyrics.Lines.Length - 2;
            Field(_studio, "_line").SetValue(_studio, late); Field(_studio, "_word").SetValue(_studio, song.Lyrics.Lines[late].Words.Length - 1);
            _app.Player.Seek(song.Lyrics.Lines[late].Start + .3); Step(.3);
            _app.AssignLyrics(shorter); _app.Refresh();
            Ticks(8); Step(.1);
            int line = (int)Field(_studio, "_line").GetValue(_studio)!, word = (int)Field(_studio, "_word").GetValue(_studio)!;
            bool right = song.Lyrics.Lines.Length == 2 && line < 2 && word < song.Lyrics.Lines[line].Words.Length;
            song.Undo(); _app.Refresh(); Step(.1);
            return right && song.Lyrics.Lines.Length > 10;
        });

        // ------------------------------------------------------------ file scelti da una finestra
        Case("5.02 Un file che non si può usare è un avviso, non una chiusura", () =>
        {
            bool Said(Action act, string text) { _app.Post(act); Step(); return _app.Notice?.Text.Contains(text) == true; }
            var broken = File_("rotto.json", "{\"name\":\"Prova\",\"palettes\":null}");
            bool incomplete = Said(() => _app.Use(broken, _app.Import), "non è un preset");
            var busy = File_("occupato.json", "{}");
            bool occupied;
            using (File.Open(busy, FileMode.Open, FileAccess.Read, FileShare.None)) occupied = Said(() => _app.Use(busy, p => Store.WriteStyle(p, _studio.Song.ToStyle("Prova"))), "Non riuscito");
            return incomplete && occupied && Said(() => _app.Use(busy, _ => throw new UnauthorizedAccessException()), "quel file o quella cartella");
        });
        Case("5.06 Il file scelto per un brano non finisce a quello che è cominciato nel frattempo", () =>
        {
            Listen(audio);
            var a = _app.Song!; int before = a.Lyrics.Lines.Length;
            _app.OpenAudio(b); Step(.3);
            int other = _app.Song!.Lyrics.Lines.Length;
            _app.Post(() => _app.Use(shorter, _app.AssignLyrics, a)); Step();
            bool kept = _app.Song != a && _app.Song.Lyrics.Lines.Length == other && a.Lyrics.Lines.Length == before && _app.Notice!.Text.Contains(a.Show.Title);
            _app.Post(() => _app.Use(shorter, _app.AssignLyrics, _app.Song)); Step();
            bool used = _app.Song.Lyrics.Lines.Length == 2;
            _app.Song.Undo();
            return kept && used;
        });

        // ------------------------------------------------------------ titoli vuoti
        Case("5.03 Brano con titolo vuoto nel testo, o fatto di soli spazi: si apre e si vede", () =>
        {
            foreach (var tag in new[] { "[ti:]\n[ar:]\n", "[ti:   ]\n" })
            {
                string empty = Another(audio, "Vuoto" + tag.Length);
                File.WriteAllText(Path.ChangeExtension(empty, ".lrc"), tag + "[00:10.00]Prima frase\n[00:15.00]Seconda frase\n");
                Listen(empty);
                if (string.IsNullOrWhiteSpace(_app.Song!.Show.Title) || !Has($"{_app.Song.Show.Title}  ·  {_app.Song.Show.Artist}") && _app.Song.Lyrics.Lines.Length != 2) return false;
            }
            return true;
        });

        // ------------------------------------------------------------ uscita per OBS
        Case("5.05 Uscita per OBS: la misura scritta vale sia con «Applica» sia con Invio", () =>
        {
            Section("OBS");
            foreach (var (way, width) in new[] { ("Applica", 1600), ("Invio", 1440) })
            {
                Click(width == 1600 ? "1920" : "1600");
                for (int i = 0; i < 4; i++) _studio.Input(0x102, 8, 0);
                Type(width.ToString());
                if (way == "Applica") Click("Applica"); else Key(0x0D);
                Step();
                if (_app.Settings.Obs.Width != width || !Has(width.ToString())) { Shot("x-obs"); return false; }
            }
            return true;
        });

        // ------------------------------------------------------------ cambio di brano a metà di un gesto
        Case("5.07 Un cursore ancora premuto al cambio di brano non regola quello nuovo", () =>
        {
            Listen(audio);
            Section("Editor avanzato"); Click("Aspetto"); Click("Brano");
            var (far, ok) = Hold("Dimensione");
            float a = _app.Song!.Show.Base[P.Size];
            var first = _app.Song;
            _app.OpenAudio(b); Step(.3);
            float before = _app.Song!.Show.Base[P.Size];
            Send(0x200, far); Step(); Send(0x202, far); Step();
            return ok && first.Active.Look.Has(P.Size) && first.Show.Base[P.Size] == a && _app.Song.Show.Base[P.Size] == before && !_app.Song.CanUndo;
        });
        Case("5.07 Il nome che si stava scrivendo non diventa quello del brano nuovo, e i tasti ancora battuti non sono comandi", () =>
        {
            Listen(audio);
            Section("Stile"); Unfold("Versioni di questo brano");
            Click(_app.Song!.Active.Name); Type(" di A");
            bool writing = _studio.Ui.Focus != 0;
            _app.OpenAudio(b); Step(.3);
            var song = _app.Song!;
            string name = song.Active.Name;
            bool playing = _app.Player.Playing;
            float layout = song.Show.Base[P.Layout];
            Key('3'); Key(0x20); Key(0x0D); Step(.1);
            bool untouched = song.Active.Name == name && _app.Player.Playing == playing && song.Show.Base[P.Layout] == layout && !song.CanUndo;
            Step(1.2); Key(0x20); Step(.1);
            bool back = _app.Player.Playing != playing;                // dopo una pausa la tastiera torna quella di sempre
            if (_app.Player.Playing != playing) _app.TogglePlay();
            return writing && untouched && back;
        });

        // ------------------------------------------------------------ identità dei file
        Case("5.10 Stesso inizio e stessa durata, seconda metà diversa: sono due brani", () =>
        {
            var other = Path.Combine(_folder, "strumentale.wav");
            var bytes = File.ReadAllBytes(audio);
            for (int i = bytes.Length / 2; i < bytes.Length - 2; i += 2) bytes[i] ^= 0x15;
            File.WriteAllBytes(other, bytes);
            var renamed = Path.Combine(_folder, "rinominato.wav"); File.Copy(audio, renamed);
            var watch = Stopwatch.StartNew();
            var (print, old) = AudioFile.Fingerprint(audio);
            Console.WriteLine($"       impronta di {new FileInfo(audio).Length / 1048576.0:0} MB: {watch.ElapsedMilliseconds} ms");
            var different = AudioFile.Fingerprint(other);
            return print != different.Print && old == different.Old && old != null && AudioFile.Fingerprint(renamed) == (print, old);
        });
        Case("5.10 Un profilo della 0.6.3 si ritrova: resta al file che lo aveva, anche spostato, e non passa a quello con lo stesso inizio", () =>
        {
            var folder = Path.Combine(_folder, "vecchi"); var store = new Store(folder);
            string moved = Path.Combine(_folder, "rinominato.wav"), other = Path.Combine(_folder, "strumentale.wav");
            Track Of(string path) { var (print, old) = AudioFile.Fingerprint(path); return new(print, "Titolo", "Artista", 60, Path: path, OldKey: old); }
            var track = Of(audio);
            if (store.KeyOf(track) != track.Key) return false;
            Directory.CreateDirectory(Path.Combine(folder, "brani"));
            void Old(string heard) => File.WriteAllText(Path.Combine(folder, "brani", track.OldKey + ".json"), System.Text.Json.JsonSerializer.Serialize(new SongProfile { Title = "Titolo", AudioPath = heard, Variants = [new() { Name = "Mia" }] }, StoreJson.Default.SongProfile));
            Old(audio);
            bool mine = store.KeyOf(track) == track.OldKey && store.KeyOf(Of(moved)) == track.OldKey && store.KeyOf(Of(other)) == Of(other).Key;
            Old(Path.Combine(_folder, "non c'è più.wav"));
            return mine && store.KeyOf(Of(moved)) == track.OldKey;
        });

        foreach (var (name, profile) in new[] { ("prova.mp3", MediaEncodingProfile.CreateMp3(AudioEncodingQuality.High)), ("prova.m4a", MediaEncodingProfile.CreateM4a(AudioEncodingQuality.High)), ("prova.flac", MediaEncodingProfile.CreateFlac(AudioEncodingQuality.High)) })
            Case($"5.10 {Path.GetExtension(name)[1..].ToUpperInvariant()}: titolo e artista corretti nel file, il brano resta lo stesso", () =>
            {
                var file = StorageFolder.GetFolderFromPathAsync(_folder).AsTask().Result.CreateFileAsync(name).AsTask().Result;
                new MediaTranscoder().PrepareFileTranscodeAsync(StorageFile.GetFileFromPathAsync(audio).AsTask().Result, file, profile).AsTask().Result.TranscodeAsync().AsTask().Wait();
                var before = AudioFile.Fingerprint(file.Path).Print;
                var music = file.Properties.GetMusicPropertiesAsync().AsTask().Result;
                (music.Title, music.Artist) = ("Un titolo corretto", "Un altro artista");
                music.SavePropertiesAsync().AsTask().Wait();
                return Artwork.Tags(file.Path).Title == "Un titolo corretto" && AudioFile.Fingerprint(file.Path).Print == before;
            });

        // ------------------------------------------------------------ pausa
        Case("5.12 Spostarsi nel brano in pausa: le finestre mostrano subito il punto nuovo", () =>
        {
            Listen(audio);
            var song = _app.Song!;
            _app.SetVisible(OutputKind.Visualizer, true);
            Win32.SetWindowPos(_app.Find(OutputKind.Visualizer)!.Handle, 0, -6000, 0, 0, 0, 0x15);
            _app.Player.Seek(song.Lyrics.Lines[0].Start + .5); Step(.3);
            if (_app.Player.Playing) _app.TogglePlay();
            var last = Field(_app, "_lastFrame");
            double Drawn() => (double)last.GetValue(_app)!;
            for (int i = 0; i < 90 && _app.Notice != null; i++) { _app.Tick(); Thread.Sleep(100); }
            double still = Drawn(), until = Qpc.Now + 6;
            // Si aspetta che nulla si muova più: solo così un ridisegno viene dallo spostamento.
            for (double since = Qpc.Now; Qpc.Now - since < .5 && Qpc.Now < until;) { Ticks(2); if (Drawn() != still) (still, since) = (Drawn(), Qpc.Now); }
            bool quiet = Drawn() == still;
            _app.Skip(5); Ticks(20);
            bool shown = Drawn() > still;
            _app.SetVisible(OutputKind.Visualizer, false);
            return quiet && shown;
        });

        // ------------------------------------------------------------ file che non si possono suonare
        Case("5.15 Un video senza audio aperto come brano: avviso, e non resta aperto nulla", () =>
        {
            var film = Path.Combine(_folder, "muto.mp4"); Film.Write(film, 320, 240, sound: false);
            bool Refused(int times) => Enumerable.Range(0, times).All(_ => !_app.OpenAudio(film));
            int Handles() { using var me = Process.GetCurrentProcess(); return me.HandleCount; }
            bool refused = Refused(5);
            int before = Handles();
            refused &= Refused(30);
            int left = Handles() - before;
            File.Delete(film);
            Console.WriteLine($"       risorse di Windows rimaste aperte dopo 30 tentativi: {left}");
            return refused && left < 30 && !File.Exists(film) && _app.Notice != null;
        });
    }
}
