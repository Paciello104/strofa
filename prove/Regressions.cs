using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Un controllo per ogni difetto corretto dalla 0.6.2 in poi: ognuno fallisce sul codice di prima e passa su quello corretto.
/// Dati sintetici e cartelle temporanee: niente finestre, scheda video, DirectWrite, account, rete o audio.
/// </summary>
static partial class Regressions
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "strofa-regressioni" + Environment.ProcessId);

    /// <param name="block">Uno dei cinque blocchi delle revisioni, che si possono provare insieme; 0 li fa tutti.</param>
    public static int Run(int block)
    {
        var checks = new Checks();
        try
        {
            if (block is 0 or 1) { Texts(checks); Kept(checks); Failures(checks); Edges(checks); }
            if (block is 0 or 2) { Timings(checks); Taps(checks); }
            if (block is 0 or 3) { Players(checks); Searching(checks); }
            if (block is 0 or 4) Resting(checks);
            if (block is 0 or 5) Faults(checks);
            if (block is 0 or 6) Finding(checks);
        }
        finally { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
        return checks.Result();
    }

    /// <summary>Un errore non previsto è un controllo fallito, non la fine delle prove.</summary>
    static void Case(Checks checks, string what, Func<bool> test)
    {
        try { checks.That(test(), what); }
        catch (Exception error) { checks.That(false, $"{what}  [{error.GetType().Name}: {error.Message.Split('\n')[0].Trim()}]"); }
    }

    static int _folders;

    /// <summary>Un archivio isolato con un brano e il suo testo.</summary>
    sealed class Desk
    {
        public readonly string Folder = Path.Combine(Root, "a" + ++_folders);
        public readonly Settings Settings = new() { Mode = GenerationMode.Hybrid, Style = "Neon" };
        public readonly Track Track = new("brano", "Titolo", "Artista", 200);
        public Store Store;
        public SongKeeper Keeper;
        public string? Hint;

        public Desk(string? lyrics = null, string name = "originale.lrc")
        {
            Directory.CreateDirectory(Folder);
            if (lyrics != null) Hint = File(name, lyrics);
            (Store, Keeper) = (new(Folder), null!);
            Keeper = new(Store, Settings);
        }

        public string File(string name, string content) { var path = Path.Combine(Folder, name); System.IO.File.WriteAllText(path, content); return path; }
        public SongSession Open() => Keeper.Open(Track, [Hint]);
        /// <summary>Come dopo una chiusura e un nuovo avvio: nulla in memoria.</summary>
        public SongSession Restart() { Store = new(Folder); Keeper = new(Store, Settings); return Open(); }
        public string Profile => Path.Combine(Folder, "brani", Track.Key + ".json");
        public string Edited => Path.Combine(Folder, "testi", Track.Key + ".modificato.lrc");
        /// <summary>Rende impossibile scrivere il profilo, senza toccare quello che c'è: il file provvisorio è occupato da una cartella.</summary>
        public void Block() => Directory.CreateDirectory(Profile + ".tmp");
        public void Unblock() => Directory.Delete(Profile + ".tmp");
    }

    static void Drag(SongSession song, int line, double to) => new TimingDrag(song).Move(sheet => Retiming.MoveLine(sheet, line, to));
    static bool Near(double a, double b) => Math.Abs(a - b) <= .001;
    static double First(SongSession song) => song.Lyrics.Lines[0].Start;

    const string Two = "[00:01.000]prima riga di prova\n[00:05.000]seconda riga di prova\n";

    // ------------------------------------------------------------ 1A. Sostituire il testo dopo una correzione

    static void Texts(Checks checks)
    {
        foreach (var (kind, name, content) in new[] { ("TXT", "nuovo.txt", "uno due tre\nquattro cinque\n"), ("LRC", "nuovo.lrc", "[00:02.000]uno due tre\n[00:07.000]quattro cinque\n") })
        {
            bool Is(SongSession song) => kind == "TXT" ? song.Lyrics.Unsynced && song.Lyrics.Plain == "uno due tre\nquattro cinque" : song.Lyrics.Lines is [{ Start: 2, Text: "uno due tre" }, { Start: 7 }];

            Case(checks, $"1A {kind}: assegnato dopo una correzione dei tempi, salvato e riaperto si legge ancora", () =>
            {
                var desk = new Desk(Two);
                var song = desk.Open();
                Drag(song, 0, 1.5);
                var path = desk.File(name, content);
                song.AssignLyrics(path, LyricFile.Load(path));
                song.Save();
                bool now = Is(song) && !song.LyricsEdited && song.LyricsFile == path;
                return now && Is(desk.Restart()) && desk.Store.LoadSong(desk.Track, desk.Settings).LyricsPath == path && File.ReadAllText(path) == content;
            });
            Case(checks, $"1A {kind}: annulla e ripeti riportano insieme contenuto, file e stato delle correzioni", () =>
            {
                var desk = new Desk(Two);
                var song = desk.Open();
                Drag(song, 0, 1.5);
                var path = desk.File(name, content);
                song.AssignLyrics(path, LyricFile.Load(path));
                song.Undo();
                bool undone = Near(First(song), 1.5) && song.LyricsEdited && song.LyricsFile == desk.Hint && song.Profile.LyricsPath == null;
                song.Undo();
                bool start = Near(First(song), 1) && !song.LyricsEdited && song.LyricsFile == desk.Hint && !song.CanUndo;
                song.Redo(); song.Redo();
                return undone && start && Is(song) && !song.LyricsEdited && song.LyricsFile == path && song.Profile.LyricsPath == path;
            });
            Case(checks, $"1A {kind}: annullata la sostituzione dopo averla salvata, al riavvio ci sono i tempi corretti", () =>
            {
                var desk = new Desk(Two);
                var song = desk.Open();
                Drag(song, 0, 1.5); song.Save();
                var path = desk.File(name, content);
                song.AssignLyrics(path, LyricFile.Load(path)); song.Save();
                song.Undo(); song.Save();
                bool corrected = Near(First(desk.Restart()), 1.5);
                song.Redo(); song.Save();
                return corrected && Is(desk.Restart());
            });
        }

        Case(checks, "1A Annullata una seconda correzione già salvata, al riavvio c'è la prima", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            Drag(song, 0, 1.5); song.Save();
            Drag(song, 0, 2.5); song.Save();
            song.Undo(); song.Save();
            return Near(First(song), 1.5) && Near(First(desk.Restart()), 1.5);
        });
        Case(checks, "1A Annullata l'unica correzione già salvata, al riavvio torna l'originale, intatto", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            Drag(song, 0, 1.5); song.Save();
            song.Undo(); song.Save();
            return Near(First(desk.Restart()), 1) && File.ReadAllText(desk.Hint!) == Two;
        });
        Case(checks, "1A Il testo di un profilo rovinato dalla 0.6.1, con le correzioni ridotte a 0 byte, si ritrova accanto all'audio", () =>
        {
            var desk = new Desk(Two);
            Directory.CreateDirectory(Path.GetDirectoryName(desk.Edited)!);
            File.WriteAllText(desk.Edited, "");
            var profile = desk.Store.LoadSong(desk.Track, desk.Settings);
            profile.LyricsPath = desk.Edited;
            desk.Store.Save(desk.Track.Key, profile);
            var song = desk.Restart();
            return song.Lyrics.Lines.Length == 2 && song.LyricsFile == desk.Hint;
        });
        Case(checks, "1A Le correzioni in uso si riconoscono e si conservano a parte prima di sostituirle; poi si riprendono", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            bool before = song.HandMade;
            Drag(song, 0, 1.5);
            bool draft = song.HandMade;
            song.Save();
            bool saved = song.HandMade;
            var safe = desk.Store.Conserve(song.Key, song.Lyrics);
            var path = desk.File("nuovo.txt", "uno\ndue\n");
            song.AssignLyrics(path, LyricFile.Load(path)); song.Save();
            Drag(song, 0, 9);                             // nessuna frase con i tempi: non deve succedere nulla
            bool listed = desk.Store.Conserved(song.Key) is [var one] && one.Path == safe && !song.HandMade;
            song.AssignLyrics(safe, LyricFile.Load(safe)); song.Save();
            return !before && draft && saved && listed && Near(First(desk.Restart()), 1.5);
        });
    }

    // ------------------------------------------------------------ 1B. Tornare alla configurazione salvata

    static void Kept(Checks checks)
    {
        foreach (bool chosen in new[] { true, false })
        Case(checks, $"1B Torna a quella salvata, testo {(chosen ? "scelto a mano" : "trovato accanto all'audio")}: i tempi corretti dopo restano, sullo schermo, nel profilo e dopo il riavvio", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            if (chosen) { var path = desk.File("altro.lrc", Two); song.AssignLyrics(path, LyricFile.Load(path)); }
            song.Keep(null);
            Drag(song, 0, 3); song.Save();
            song.Change(() => song.Profile.OffsetMs = 70); song.Save();
            song.Revert();
            bool aligned = Near(First(song), 3) && song.LyricsFile == desk.Edited && song.Profile.LyricsPath == desk.Edited && song.Profile.OffsetMs == 0;
            song.Save();
            var again = desk.Restart();
            return aligned && Near(First(again), 3) && again.LyricsFile == desk.Edited && again.Profile.LyricsPath == desk.Edited;
        });
        Case(checks, "1B Dopo quel ritorno, al riavvio la configurazione risulta quella salvata, senza modifiche in più", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            song.Keep(null);
            Drag(song, 0, 3); song.Change(() => song.Profile.OffsetMs = 70); song.Save();
            song.Revert(); song.Save();
            return !song.Drifted && !desk.Restart().Drifted;
        });

        SongSession Make(Desk desk, int kept, int draft)
        {
            var song = desk.Restart();
            song.Change(() => song.Profile.OffsetMs = kept); song.Keep(null);
            song.Change(() => song.Profile.OffsetMs = draft); song.Save();
            return song;
        }
        (int? Draft, int? Kept) State(Desk desk) => (desk.Store.LoadSong(desk.Track, desk.Settings).OffsetMs, desk.Store.Kept(desk.Track.Key)?.OffsetMs);

        Case(checks, "1B Eliminata e ripristinata: bozza a +250 ms e configurazione salvata a +50 ms restano due", () =>
        {
            var desk = new Desk(Two);
            Make(desk, 50, 250);
            desk.Store.DeleteSong("brano"); desk.Store.RestoreSong("brano");
            var song = desk.Restart();
            bool both = State(desk) == (250, 50) && song.CanRevert;
            song.Revert();
            return both && song.Profile.OffsetMs == 50;
        });
        Case(checks, "1B Ripristino con una configurazione più nuova: si scambiano intere, bozza e salvata, avanti e indietro", () =>
        {
            var desk = new Desk(Two);
            Make(desk, 50, 250); desk.Store.DeleteSong("brano");
            Make(desk, 20, 10);
            desk.Store.RestoreSong("brano");
            bool old = State(desk) == (250, 50);
            desk.Store.RestoreSong("brano");
            bool newer = State(desk) == (10, 20);
            desk.Store.RestoreSong("brano");
            return old && newer && State(desk) == (250, 50) && desk.Store.DeletedSongs().Count == 1;
        });
        Case(checks, "1B Ripristino con una configurazione più nuova mai fissata: la vecchia non le presta la sua", () =>
        {
            var desk = new Desk(Two);
            Make(desk, 50, 250); desk.Store.DeleteSong("brano");
            var song = desk.Restart(); song.Change(() => song.Profile.OffsetMs = 7); song.Save();
            desk.Store.RestoreSong("brano"); desk.Store.RestoreSong("brano");
            return State(desk) == (7, null);
        });
        Case(checks, "1B Una configurazione eliminata con la 0.6.1, che ne conservava una copia sola, si ripristina", () =>
        {
            var desk = new Desk(Two);
            Make(desk, 50, 250);
            // Così la lasciava la 0.6.1: solo il profilo tra gli eliminati.
            var deleted = Path.Combine(desk.Folder, "brani", "eliminati");
            Directory.CreateDirectory(deleted);
            File.Move(desk.Profile, Path.Combine(deleted, "brano.json"));
            File.Delete(Path.Combine(desk.Folder, "brani", "brano.salvato")); File.Delete(desk.Profile + ".bak");
            desk.Store.RestoreSong("brano");
            return State(desk) == (250, 250) && desk.Restart().Profile.Saved != null;
        });
        Case(checks, "1B Le correzioni di una configurazione nuova non sovrascrivono quelle della configurazione eliminata", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open(); Drag(song, 0, 3); song.Keep(null);
            desk.Store.DeleteSong("brano");
            song = desk.Restart(); Drag(song, 0, 2); song.Save();
            bool newer = Near(First(desk.Restart()), 2);
            desk.Store.RestoreSong("brano");
            bool old = Near(First(desk.Restart()), 3);
            desk.Store.RestoreSong("brano");
            return newer && old && Near(First(desk.Restart()), 2);
        });
    }

    // ------------------------------------------------------------ 1C. La scrittura non riesce

    static void Failures(Checks checks)
    {
        Case(checks, "1C Profilo non scrivibile: l'esito è negativo e la bozza resta tutta da salvare", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open(); song.Save();
            Drag(song, 0, 3); desk.Block();
            bool saved = desk.Keeper.Save(song);
            bool waiting = song.LyricsEdited && song.UnsavedSince > 0 && song.Profile.LyricsPath == null && song.LyricsFile == desk.Hint && desk.Keeper.Problem != null;
            desk.Unblock();
            return !saved && waiting && desk.Keeper.Save(song) && desk.Keeper.Problem == null && !song.LyricsEdited && song.UnsavedSince == 0 && Near(First(desk.Restart()), 3);
        });
        Case(checks, "1C Se l'errore arriva a metà, sul disco resta leggibile la versione precedente", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open(); song.Change(() => song.Profile.OffsetMs = 40); Drag(song, 0, 2); song.Save();
            song.Change(() => song.Profile.OffsetMs = 90); Drag(song, 0, 3); desk.Block();
            desk.Keeper.Save(song);
            desk.Unblock();
            bool profile = desk.Store.LoadSong(desk.Track, desk.Settings).OffsetMs == 40;
            // Anche il testo di prima è ancora lì, nella copia di riserva.
            return profile && Near(LyricFile.Load(desk.Edited + ".bak").Lines[0].Start, 2);
        });
        Case(checks, "1C Dopo un errore non si riprova a ogni fotogramma, ma sempre più di rado", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open(); song.Save();
            song.Change(() => song.Profile.OffsetMs = 90); desk.Block();
            double now = Qpc.Now + 1;
            desk.Keeper.Attend(now, song, null);
            double first = desk.Keeper.Due(song) - Qpc.Now;
            desk.Keeper.Attend(now, song, null);          // troppo presto: non deve ritentare
            bool idle = desk.Keeper.Due(song) - Qpc.Now <= first;
            desk.Keeper.Attend(now + 6, song, null);
            double second = desk.Keeper.Due(song) - Qpc.Now;
            desk.Unblock();
            bool done = desk.Keeper.Retry(song);
            return idle && first > 3 && second > first * 1.5 && done && desk.Keeper.Attend(now, song, null) == double.MaxValue;
        });
        Case(checks, "1C Cambio brano con il disco che non risponde: la modifica si ritrova tornando, e arriva su disco appena si può", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open(); song.Save();
            Drag(song, 0, 3); desk.Block();
            desk.Keeper.Leave(song);
            var back = desk.Open();
            bool there = Near(First(back), 3) && back.LyricsEdited && back.UnsavedSince > 0;
            desk.Keeper.Leave(back);
            desk.Unblock();
            desk.Keeper.Attend(Qpc.Now + 60, null, null);  // il brano non è più aperto da nessuna parte
            return there && Near(First(desk.Restart()), 3);
        });
        foreach (bool auto in new[] { true, false })
        {
            string with = auto ? "salvataggio automatico" : "salvataggio a mano";
            Case(checks, $"1C Uscita con {with}, scrittura impossibile: annullare tiene aperto e non perde nulla", () =>
            {
                var desk = new Desk(Two); desk.Settings.AutoSave = auto;
                var song = desk.Open(); song.Save();
                Drag(song, 0, 3); desk.Block();
                int asked = 0;
                bool closed = desk.Keeper.Close([song, null], _ => Answer.Save, _ => ++asked < 3 ? Answer.Save : Answer.Cancel);
                desk.Unblock();
                return !closed && asked == 3 && song.LyricsEdited && song.UnsavedSince > 0;
            });
            Case(checks, $"1C Uscita con {with}, scrittura di nuovo possibile al secondo tentativo: si chiude con tutto su disco", () =>
            {
                var desk = new Desk(Two); desk.Settings.AutoSave = auto;
                var song = desk.Open(); song.Save();
                Drag(song, 0, 3); desk.Block();
                bool closed = desk.Keeper.Close([song], _ => Answer.Save, _ => { desk.Unblock(); return Answer.Save; });
                return closed && Near(First(desk.Restart()), 3);
            });
            Case(checks, $"1C Uscita con {with}: scartare è una scelta esplicita, e dopo non si scrive più nulla", () =>
            {
                var desk = new Desk(Two); desk.Settings.AutoSave = auto;
                var song = desk.Open(); song.Save();
                Drag(song, 0, 3); desk.Block();
                bool closed = desk.Keeper.Close([song], _ => auto ? throw new InvalidOperationException("domanda di troppo") : Answer.Discard, _ => Answer.Discard);
                desk.Unblock();
                desk.Keeper.Leave(song);                  // la chiusura delle finestre passa ancora da qui
                return closed && Near(First(desk.Restart()), 1);
            });
        }
        Case(checks, "1C Senza salvataggio automatico: cambiando brano la bozza resta in memoria e all'uscita si può annullare", () =>
        {
            var desk = new Desk(Two); desk.Settings.AutoSave = false;
            var song = desk.Open(); song.Save();
            Drag(song, 0, 3); song.Change(() => song.Profile.OffsetMs = 30);
            desk.Keeper.Leave(song);
            bool untouched = desk.Store.LoadSong(desk.Track, desk.Settings).OffsetMs == 0;
            bool stay = !desk.Keeper.Close([null], count => count == 1 ? Answer.Cancel : Answer.Discard, _ => Answer.Discard);
            var back = desk.Open();
            return untouched && stay && Near(First(back), 3) && back.Profile.OffsetMs == 30 && back.LyricsEdited;
        });
        Case(checks, "1C Salva configurazione non riuscita: non risulta salvata, e il tentativo successivo la completa", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open(); song.Save();
            song.Change(() => song.Profile.OffsetMs = 60); desk.Block();
            bool kept = desk.Keeper.Keep(song, null);
            bool honest = song.Profile.Saved == null && song.UnsavedSince > 0;
            desk.Unblock();
            bool later = desk.Keeper.Save(song);
            return !kept && honest && later && song.Profile.Saved != null && !song.Drifted && desk.Store.Kept("brano")?.OffsetMs == 60;
        });
        Case(checks, "1C Eliminare un brano con modifiche appena fatte: ripristinandolo ci sono anche quelle", () =>
        {
            var desk = new Desk(Two); desk.Settings.AutoSave = false;
            var song = desk.Open(); song.Save();
            song.Change(() => song.Profile.OffsetMs = 30);
            if (!desk.Keeper.Release("brano", song)) return false;
            desk.Store.DeleteSong("brano"); desk.Store.RestoreSong("brano");
            return desk.Restart().Profile.OffsetMs == 30;
        });
    }

    // ------------------------------------------------------------ 1D. Bordi senza spazio

    /// <summary>Tempi finiti, in ordine, dentro la frase, durate positive; sillabe dentro la loro parola.</summary>
    static string? Wrong(LyricSheet sheet)
    {
        for (int l = 0; l < sheet.Lines.Length; l++)
        {
            var line = sheet.Lines[l];
            if (!double.IsFinite(line.Start) || !double.IsFinite(line.End) || line.Start < 0) return $"frase {l + 1}: tempi non validi";
            if (line.End <= line.Start) return $"frase {l + 1}: durata {line.End - line.Start:0.0000}";
            if (l > 0 && line.Start <= sheet.Lines[l - 1].Start) return $"frase {l + 1}: comincia prima della precedente";
            if (l > 0 && line.Start < sheet.Lines[l - 1].End - 1e-9) return $"frase {l + 1}: comincia dentro la precedente";
            for (int i = 0; i < line.Words.Length; i++)
            {
                var word = line.Words[i];
                if (!double.IsFinite(word.Start) || !double.IsFinite(word.End) || word.End <= word.Start) return $"frase {l + 1}, parola {i + 1}: da {word.Start:0.0000} a {word.End:0.0000}";
                if (word.Start < line.Start - 1e-9 || word.End > line.End + 1e-9) return $"frase {l + 1}, parola {i + 1}: fuori dalla frase";
                if (i > 0 && word.Start < line.Words[i - 1].End - 1e-9) return $"frase {l + 1}, parola {i + 1}: prima della precedente";
                double last = word.Start;
                foreach (var (_, time) in word.Parts ?? []) { if (time < last - 1e-9 || time > word.End + 1e-9) return $"frase {l + 1}, parola {i + 1}: sillaba fuori posto"; last = time; }
            }
        }
        return null;
    }

    static void Edges(Checks checks)
    {
        const string Tight = "[00:01.000]A B C D\n[00:01.100]X\n";
        Case(checks, "1D «A B C D» in un decimo di secondo: l'inizio della prima parola si sposta a 1,005 s", () =>
        {
            var sheet = Lrc.Parse(Tight);
            var made = Retiming.MoveWord(sheet, 0, 0, 1.005, false);
            return Near(made.Lines[0].Words[0].Start, 1.005) && made.Lines[0].Words[0].End == sheet.Lines[0].Words[0].End && Wrong(made) == null;
        });

        string[] sheets =
        [
            Tight, "[00:01.000]A B C D\n[00:01.020]X\n[00:01.030]Y Z\n[00:01.033]W\n", "[00:00.000]uno due\n[00:00.050]tre\n[00:09.000]quattro cinque sei",
            "[00:01.000]<00:01.000>Vo<00:01.010>ce<00:01.020> <00:01.020>so<00:01.024>la<00:01.030>\n[00:01.030]<00:01.030>e<00:01.031> <00:01.031>poi<00:01.200>",
            "[00:10.00]una frase normale con sei parole\n[00:14.00]un'altra frase\n[00:18.00]ultima",
        ];
        var random = new Rng(20261226);
        int cases = 0, blocked = 0; string? wrong = null;
        Case(checks, "1D Ventimila gesti a caso su frasi e parole anche brevissime", () =>
        {
            foreach (var text in sheets)
                for (int round = 0; round < 40; round++)
                {
                    var sheet = Lrc.Parse(text);
                    if (Wrong(sheet) is { } born) { wrong ??= "già alla lettura: " + born; break; }
                    for (int step = 0; step < 100; step++, cases++)
                    {
                        int line = (int)(random.Range(0, .9999f) * sheet.Lines.Length), word = (int)(random.Range(0, .9999f) * sheet.Lines[line].Words.Length);
                        double near = random.Range(0, 1) < .5f ? sheet.Lines[line].Start + random.Range(-.06f, .06f) : random.Range(-5, 25);
                        if (step % 37 == 36) near = step % 2 == 0 ? double.NaN : double.PositiveInfinity;
                        int kind = (int)random.Range(0, 2.9999f);
                        var made = kind == 0 ? Retiming.MoveLine(sheet, line, near) : Retiming.MoveWord(sheet, line, word, near, kind == 1);
                        if (made == sheet) blocked++;
                        if (Wrong(made) is { } bad) { wrong ??= $"{bad}, dopo {(kind == 0 ? "frase" : "parola")} {line + 1}:{word + 1} a {near:0.0000}"; break; }
                        sheet = made;
                    }
                }
            return wrong == null;
        });
        Console.WriteLine($"       {cases} gesti, {blocked} senza spazio{(wrong != null ? ". Primo errore: " + wrong : "")}");

        Case(checks, "1D Le sillabe restano quando si sposta un bordo della loro parola", () =>
        {
            var sheet = Lrc.Parse("[00:10.00]<00:10.00>Cit<00:10.40>tà<00:11.00> <00:11.00>viva<00:12.00>");
            var made = Retiming.MoveWord(sheet, 0, 0, 10.2, false);
            return made.Lines[0].Words[0] is { Parts: [{ } part] } && Near(part.Time, 10.2 + .4 * .8) && Wrong(made) == null;
        });
        Case(checks, "1D Un trascinamento intero è una voce sola nella cronologia, e annullarlo riporta tutto com'era", () =>
        {
            var desk = new Desk(Tight);
            var song = desk.Open();
            var before = song.Lyrics;
            var drag = new TimingDrag(song);
            for (int i = 0; i <= 20; i++) { double to = 1 + i * .0008; drag.Move(sheet => Retiming.MoveWord(sheet, 0, 0, to, false)); }
            bool moved = song.Lyrics != before && song.LyricsEdited;
            song.Undo();
            return moved && song.Lyrics == before && !song.CanUndo && !song.LyricsEdited;
        });
        Case(checks, "1D Premere su un bordo senza muoversi non cambia nulla e non lascia tracce nella cronologia", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            var before = song.Lyrics;
            new TimingDrag(song).Move(sheet => Retiming.MoveWord(sheet, 0, 1, before.Lines[0].Words[1].Start, false));
            return song.Lyrics == before && !song.CanUndo && !song.LyricsEdited;
        });
        Case(checks, "1D Un trascinamento cominciato su un testo non continua su un altro", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            var drag = new TimingDrag(song);
            drag.Move(sheet => Retiming.MoveLine(sheet, 0, 2));
            bool mine = drag.Holds(song);
            song.Undo();
            var other = new Desk(Two).Open();
            return mine && !drag.Holds(song) && !drag.Holds(other);
        });
    }
}
