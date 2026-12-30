using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;

namespace Strofa.Prove;

/// <summary>Blocco 2: i tempi di un testo restano gli stessi dopo averlo scritto e riletto, e non passano da un brano all'altro.</summary>
static partial class Regressions
{
    /// <summary>La prima differenza oltre un millisecondo tra due testi, oppure nulla.</summary>
    static string? Differs(LyricSheet a, LyricSheet b, double within = .001)
    {
        bool Off(double x, double y) => Math.Abs(x - y) > within + 1e-9;
        string? Lines(string voice, LyricLine[] x, LyricLine[] y)
        {
            if (x.Length != y.Length) return $"{voice}: {x.Length} frasi, rilette {y.Length}";
            for (int l = 0; l < x.Length; l++)
            {
                string at = $"{voice} {l + 1}";
                if (x[l].Text != y[l].Text) return $"{at}: «{x[l].Text}» riletto «{y[l].Text}»";
                if (Off(x[l].Start, y[l].Start)) return $"{at}: inizio {x[l].Start:0.000}, riletto {y[l].Start:0.000}";
                if (Off(x[l].End, y[l].End)) return $"{at}: fine {x[l].End:0.000}, riletta {y[l].End:0.000}";
                if (x[l].WordTiming != y[l].WordTiming) return $"{at}: tempi {x[l].WordTiming}, riletti {y[l].WordTiming}";
                if (x[l].Words.Length != y[l].Words.Length) return $"{at}: {x[l].Words.Length} parole, rilette {y[l].Words.Length}";
                for (int w = 0; w < x[l].Words.Length; w++)
                {
                    var (p, q) = (x[l].Words[w], y[l].Words[w]);
                    if (p.Text != q.Text || Off(p.Start, q.Start) || Off(p.End, q.End) || p.Guess != q.Guess) return $"{at}, parola {w + 1}: «{p.Text}» {p.Start:0.000}-{p.End:0.000}, riletta «{q.Text}» {q.Start:0.000}-{q.End:0.000}";
                    var (s, t) = (p.Parts ?? [], q.Parts ?? []);
                    if (s.Length != t.Length) return $"{at}, parola {w + 1}: {s.Length} sillabe, rilette {t.Length}";
                    for (int i = 0; i < s.Length; i++) if (Off(s[i].Time, t[i].Time) || Math.Abs(s[i].Share - t[i].Share) > 1e-4) return $"{at}, parola {w + 1}: sillaba {i + 1} a {s[i].Time:0.000}, riletta a {t[i].Time:0.000}";
                }
            }
            return null;
        }
        return Lines("frase", a.Lines, b.Lines) ?? Lines("seconda voce", a.Second, b.Second) ?? (a.Pending.SequenceEqual(b.Pending) ? null : "frasi in attesa diverse");
    }

    /// <summary>Scritto e riletto, e poi attraverso il salvataggio vero: correzione, disco, riavvio. L'originale resta intatto.</summary>
    static string? Trip(string content, string name = "originale.lrc")
    {
        var sheet = LyricFile.Parse(content);
        if (sheet.Lines.Length == 0) return "nessuna frase letta";
        if (Differs(sheet, LyricFile.Parse(Lrc.Write(sheet))) is { } first) return first;
        var desk = new Desk(content, name);
        var song = desk.Open();
        song.Begin();
        song.UseLyrics(song.Lyrics.With((LyricLine[])song.Lyrics.Lines.Clone()), true);
        song.Save();
        if (File.ReadAllText(desk.Hint!) != content) return "il file originale è cambiato";
        return Differs(sheet, desk.Restart().Lyrics);
    }

    static void Same(Checks checks, string what, string content, string name = "originale.lrc", Func<LyricSheet, bool>? read = null)
    {
        string? wrong = null;
        Case(checks, what, () => (wrong = read?.Invoke(LyricFile.Parse(content)) == false ? "letto male già la prima volta" : Trip(content, name)) == null);
        if (wrong != null) Console.WriteLine("       " + wrong);
    }

    const string Voices = """
        <tt xmlns="http://www.w3.org/ns/ttml" xmlns:ttm="http://www.w3.org/ns/ttml#metadata" xmlns:itunes="http://example.org/interno" itunes:timing="Word" xml:lang="it">
          <head><metadata><ttm:agent type="person" xml:id="v1"/></metadata></head>
          <body dur="00:30.000">
            <div begin="10.500" end="19.250" itunes:song-part="Verse">
              <p begin="10.500" end="14.250" ttm:agent="v1"><span begin="10.500" end="10.750">Lu</span><span begin="10.750" end="11.125">na</span> <span begin="11.500" end="12.875">chiara</span> <span ttm:role="x-bg"><span begin="12.000" end="12.400">(chia</span><span begin="12.400" end="13.100">ra)</span></span></p>
              <p begin='15.000' end='19.250' ttm:agent='v1'><span begin='15.000' end='15.400'>Sale</span> <span begin='15.400' end='15.900'>&amp;</span> <span begin='15.900' end='18.000'>vento</span><span ttm:role='x-bg' begin='16.000' end='19.000'>resta qui</span></p>
            </div>
          </body>
        </tt>
        """;

    static void Timings(Checks checks)
    {
        Same(checks, "2 SRT: «Lu» da 1 a 7 secondi finisce ancora a 7 dopo il salvataggio", "1\n00:00:01,000 --> 00:00:07,000\nLu\n", "originale.srt", s => s.Lines is [{ Start: 1, End: 7 }]);
        Same(checks, "2 LRC: la riga vuota a 2 s che spegne «Luna» resta", "[00:01]Luna\n[00:02]\n[00:09]Sulla via", read: s => s.Lines is [{ End: 2 }, { Start: 9 }]);
        Same(checks, "2 TTML: la seconda voce resta una seconda voce", "<tt><body><p begin=\"1s\" end=\"4s\">Una<span ttm:role=\"x-bg\"><span begin=\"2s\" end=\"3s\">eco</span></span></p></body></tt>", "originale.ttml",
            s => s.Lines is [{ Text: "Una", Start: 1, End: 4 }] && s.Second is [{ Text: "eco", Start: 2, End: 3 }]);
        Same(checks, "2 TTML completo: spazi dei nomi, sillabe, due voci, entità e virgolette semplici", Voices, "originale.ttml",
            s => s.Lines is [{ Text: "Luna chiara", End: 14.25, Words: [{ Parts: [{ Time: 10.75 }, ..] }, _] }, { Text: "Sale & vento", Start: 15, End: 19.25, Words: [_, { Start: 15.4 }, { End: 18 }] }]
                && s.Second is [{ Text: "(chiara)", Start: 12, End: 13.1 }, { Text: "resta qui", Start: 16, End: 19 }]);
        Same(checks, "2 LRC con la stessa riga a due tempi: le marche interne si spostano con la ripetizione", "[00:01][00:10]<00:01>Alfa <00:02>Beta<00:03>",
            read: s => s.Lines is [{ Start: 1, Words: [{ Start: 1, End: 2 }, { Start: 2, End: 3 }] }, { Start: 10, Words: [{ Start: 10, End: 11 }, { Start: 11, End: 12 }] }]);
        Same(checks, "2 LRC con i tempi ripetuti in disordine: le marche valgono per la riga a cui sono vicine", "[00:20.00][00:05.50]<00:05.50>Alfa <00:06.25>Beta<00:07.00>",
            read: s => s.Lines is [{ Start: 5.5, Words: [{ Start: 5.5 }, { Start: 6.25, End: 7 }] }, { Start: 20, Words: [{ Start: 20 }, { Start: 20.75, End: 21.5 }] }]);
        Same(checks, "2 LRC con «&amp;»: le marche delle parole restano al loro posto", "[00:01]<00:01>A &amp; <00:02>B<00:03>",
            read: s => s.Lines is [{ Text: "A & B", WordTiming: Timing.Exact, Words: [{ Start: 1 }, _, { Text: "B", Start: 2, End: 3 }] }]);
        Same(checks, "2 WebVTT: tempi delle parole, fine della didascalia, entità", "WEBVTT\n\n00:01.000 --> 00:06.000\n<00:01.000>Uno <00:02.000>&lt;due&gt; <00:03.000>tre\n\n00:08.000 --> 00:15.500\n&amp;amp; basta\n", "originale.vtt",
            s => s.Lines is [{ End: 6, Text: "Uno <due> tre" }, { End: 15.5, Text: "&amp; basta" }]);
        Same(checks, "2 Lyricsfile: parole con inizio e fine, pause comprese", "version: '1.0'\nmetadata:\n  title: Prova\nlines:\n  - text: uno due\n    start_ms: 1000\n    end_ms: 6000\n    words:\n      - text: 'uno '\n        start_ms: 1000\n        end_ms: 1400\n      - text: due\n        start_ms: 3000\n        end_ms: 3300\n", "originale.yaml",
            s => s.Lines is [{ End: 6, Words: [{ End: 1.4 }, { Start: 3, End: 3.3 }] }]);
        Same(checks, "2 LRC: parole brevissime, durate di pochi millesimi e note tenute oltre la riga dopo", "[00:01.000]<00:01.000>a<00:01.004> <00:01.004>e<00:01.010> <00:01.010>lunghissima<00:03.500>\n[00:03.000]poi\n[00:03.010]subito\n[00:03.020]");
        Same(checks, "2 LRC: seconde voci sopra e tra le righe principali, con silenzi in mezzo", "[00:01.00]prima riga\n[00:02.00](risposta uno)\n[00:03.50]\n[00:08.00](sola)\n[00:09.00]\n[00:20.00]ultima riga\n[00:31.00]");
        Same(checks, "2 Cinese e giapponese con marche per carattere, sillabe con accenti", "[00:01.000]<00:01.000>月<00:01.300>が<00:01.600> <00:01.600>città<00:02.000>\n[00:04.000]月光 è così");
        Same(checks, "2 SRT: un testo che comincia come un tempo LRC non viene scambiato per un tempo", "1\n00:00:01,000 --> 00:00:03,000\n[12:30] treno\n", "originale.srt", s => s.Lines is [{ Text: "[12:30] treno" }]);
        Same(checks, "2 LRC: due righe allo stesso istante restano due, con durate positive", "[00:01.000]testo\n[00:01.000]traduzione\n[00:04.000]fine");

        Case(checks, "2 Le correzioni salvate dalla 0.6.1 si leggono come prima", () => LyricFile.Parse("[ti:Prova]\n[00:01.000]<00:01.000>Uno<00:01.500> <00:01.500>due<00:02.000>\n[00:05.000]tre quattro\n[00:09.000]\n") is
            { Title: "Prova", Lines: [{ WordTiming: Timing.Exact, Words: [{ End: 1.5 }, { End: 2 }] }, { WordTiming: Timing.Estimated }] });
        Case(checks, "2 Il file nuovo si legge anche con la 0.6.1: stesse frasi, stessi inizi, nessuna riga in più", () =>
            LyricFile.Parse("[00:01.000]Lu\n[strofa:fine 00:03.000 voce 1]\n[00:03.000]\n[00:09.000]<00:09.000>Sulla<00:09.500> <00:09.500>via<00:10.000>\n[strofa:fine 00:12.000 voce 1 stime 1]\n[00:12.000]\n[strofa:resta ancora qui]\n")
                is { Lines: [{ Text: "Lu", Start: 1, End: 3 }, { Text: "Sulla via", Start: 9, End: 12, Words.Length: 2 }], Second.Length: 0, IgnoredLines: 0 });
        Case(checks, "2 Un testo senza tempi, scritto, non diventa mai un file vuoto", () => LyricFile.Parse(Lrc.Write(LyricFile.Parse("uno due\ntre"))) is { Unsynced: true, Plain: "uno due\ntre" });

        Case(checks, "2 Corretta una parola, le altre restano stimate, anche dopo il riavvio", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            new TimingDrag(song).Move(sheet => Retiming.MoveWord(sheet, 0, 1, sheet.Lines[0].Words[1].Start + .1, false));
            string Print() => string.Concat(song.Lyrics.Lines[0].Words.Select(w => w.Guess ? 's' : 'i')) + song.Lyrics.Lines[0].WordTiming + song.Lyrics.Lines[1].WordTiming;
            bool now = Print() == "sissMixedEstimated";
            var before = song.Lyrics;
            song.Save(); song = desk.Restart();
            return now && Print() == "sissMixedEstimated" && Differs(before, song.Lyrics) == null;
        });
        Case(checks, "2 Spostata una frase, le sue parole restano dichiarate stimate", () =>
        {
            var desk = new Desk(Two);
            var song = desk.Open();
            Drag(song, 0, 2.2); song.Save();
            var before = song.Lyrics;
            return before.Lines[0].WordTiming == Timing.Estimated && Differs(before, desk.Restart().Lyrics) == null;
        });

        string? wrong = null; int trips = 0;
        Case(checks, "2 Gesti a caso su ogni formato: riletto sempre uguale", () =>
        {
            var random = new Rng(62);
            foreach (var text in new[] { Two, Voices, "[00:01.000]A B C D\n[00:01.100]X\n[00:04.000](eco lontana)\n[00:05.000]", "[00:01][00:10]<00:01>Alfa &amp; <00:02>Be<00:02.4>ta<00:03>", "1\n00:00:01,000 --> 00:00:07,000\nLu na\n\n2\n00:00:07,100 --> 00:00:30,000\ncittà lontana\n" })
                for (int round = 0; round < 12 && wrong == null; round++)
                {
                    var sheet = LyricFile.Parse(text);
                    for (int step = 0; step < 30 && wrong == null; step++, trips++)
                    {
                        int line = (int)(random.Range(0, .9999f) * sheet.Lines.Length), word = (int)(random.Range(0, .9999f) * sheet.Lines[line].Words.Length);
                        double to = sheet.Lines[line].Start + random.Range(-1, 3);
                        sheet = random.Range(0, 1) < .4f ? Retiming.MoveLine(sheet, line, to) : Retiming.MoveWord(sheet, line, word, to, random.Range(0, 1) < .5f);
                        // Una parola schiacciata sotto il millesimo ne occupa comunque uno: solo qui, dove i tempi non vengono da un file.
                        wrong = Differs(sheet, LyricFile.Parse(Lrc.Write(sheet)), .0015);
                    }
                }
            return wrong == null;
        });
        Console.WriteLine($"       {trips} testi scritti e riletti{(wrong != null ? ". Prima differenza: " + wrong : "")}");
    }

    // ------------------------------------------------------------ battere il tempo

    static void Taps(Checks checks)
    {
        const string Plain = "uno due\ntre quattro\ncinque sei\nsette otto\n";
        (Desk Desk, SongSession Song) Start(string text = Plain) { var desk = new Desk(text, "testo.txt"); return (desk, desk.Open()); }

        Case(checks, "2 Cambio da A a B mentre si batte il tempo: nulla di A finisce in B, e ad A restano i suoi", () =>
        {
            var (deskA, a) = Start();
            var (deskB, b) = Start("altro testo\nsenza tempi\n");
            var tap = new Tapping(a);
            tap.Add(3); tap.Add(6);
            bool mine = tap.Holds(b);
            tap.Apply();
            a.Save(); b.Save();
            var (sheetA, sheetB) = (deskA.Restart().Lyrics, deskB.Restart().Lyrics);
            return !mine && sheetB is { Unsynced: true, Plain: "altro testo\nsenza tempi" } && sheetA.Lines is [{ Text: "uno due", Start: 3 }, { Text: "tre quattro", Start: 6 }];
        });
        Case(checks, "2 Battute due frasi su quattro: le altre due aspettano, anche dopo il riavvio, e si possono riprendere", () =>
        {
            var (desk, song) = Start();
            var tap = new Tapping(song); tap.Holds(song);
            tap.Add(3); tap.Add(6); tap.Apply(); song.Save();
            song = desk.Restart();
            bool waiting = song.Lyrics.Pending is ["cinque sei", "sette otto"] && song.Lyrics.Lines.Length == 2;
            tap = new Tapping(song, true); tap.Holds(song);
            tap.Add(9.5); tap.Add(12);
            bool done = tap.Done && tap.Apply() == 2;
            song.Save(); song = desk.Restart();
            return waiting && done && song.Lyrics.Pending.Length == 0 && song.Lyrics.Lines.Select(l => l.Start).SequenceEqual([3, 6, 9.5, 12]) && Wrong(song.Lyrics) == null;
        });
        Case(checks, "2 Rifatti solo i primi tempi, più tardi di prima: le frasi scavalcate restano in attesa, non spariscono", () =>
        {
            var (_, song) = Start("[00:01.00]uno\n[00:02.00]due\n[00:03.00]tre\n[00:20.00]quattro\n");
            var tap = new Tapping(song); tap.Holds(song);
            tap.Add(2.5); tap.Add(5); tap.Apply();
            return song.Lyrics.Lines.Select(l => l.Text).SequenceEqual(["uno", "due", "quattro"]) && song.Lyrics.Pending is ["tre"] && Wrong(song.Lyrics) == null;
        });
        Case(checks, "2 Testo sostituito mentre si batte: i tempi battuti sull'altro non lo toccano", () =>
        {
            var (desk, song) = Start();
            var tap = new Tapping(song); tap.Holds(song);
            tap.Add(3); tap.Add(6);
            var path = desk.File("nuovo.lrc", Two);
            song.AssignLyrics(path, LyricFile.Load(path));
            return !tap.Holds(song) && tap.Apply() == 0 && song.Lyrics.Lines is [{ Text: "prima riga di prova", Start: 1 }, { Start: 5 }] && !song.LyricsEdited;
        });
        Case(checks, "2 Battere tutto è un passo solo da annullare", () =>
        {
            var (_, song) = Start();
            var tap = new Tapping(song); tap.Holds(song);
            foreach (double t in new[] { 3.0, 5, 7, 9 }) tap.Add(t);
            tap.Apply(); song.Undo();
            return song.Lyrics is { Unsynced: true } && !song.CanUndo && !song.LyricsEdited;
        });
    }
}
