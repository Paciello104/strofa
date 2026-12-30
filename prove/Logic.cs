using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Controlli che non hanno bisogno di audio né di finestre.</summary>
static class Logic
{
    public static int Run()
    {
        var checks = new Checks();
        ReadLyrics(checks);
        Clock(checks);
        Identity(checks);
        Profiles(checks);
        Compositions(checks);
        checks.That(Styles.Params.All.Select((p, i) => (int)p.Id == i).All(ok => ok) && Styles.Params.All.Length == Enum.GetValues<Styles.P>().Length, "Le regolazioni sono in ordine: ognuna legge il valore suo");
        checks.That(Render.Gpu.ReadyShaders() != null, "Shader già compilati e aggiornati al sorgente: l'avvio non li ricompila");
        return checks.Result();
    }

    static void ReadLyrics(Checks checks)
    {
        var plain = Lrc.Parse("[ti:Prova]\r\n[ar:Nessuno]\r\n[00:01.50]Prima riga di prova\r\n[00:05.00][00:15.00]Ritornello\r\n[00:09.00]\r\n");
        checks.That(plain is { Title: "Prova", Artist: "Nessuno" }, "LRC: titolo e artista");
        checks.That(plain.Lines.Length == 3 && plain.Lines[1].Start == 5 && plain.Lines[2].Start == 15, "LRC: più tempi sulla stessa riga");
        checks.That(plain.Lines[0].WordTiming == Timing.Estimated, "LRC per riga: parole dichiarate stimate");
        checks.That(plain.Lines[1].End <= 9, "LRC: una riga vuota chiude la precedente");
        checks.That(plain.Lines[0].Words.Zip(plain.Lines[0].Words.Skip(1)).All(p => p.First.End <= p.Second.Start + 1e-9), "LRC: parole stimate in ordine");

        var words = Lrc.Parse("[00:10.00]<00:10.00>Cit<00:10.40>tà <00:11.00>viva<00:12.00>");
        checks.That(words.Lines[0] is { WordTiming: Timing.Exact, Words: [{ Text: "Città", Start: 10, End: 11 }, { Text: "viva", Start: 11, End: 12 }] }, "LRC esteso: tempi per parola, sillabe riunite");
        checks.That(Lrc.Parse("[offset:500]\n[00:10.00]Riga").Lines[0].Start == 9.5, "LRC: offset positivo anticipa");
        checks.That(Lrc.Parse("Solo testo\nsenza tempi") is { Unsynced: true, Lines.Length: 0 }, "Testo senza tempi: dichiarato non sincronizzato");
        checks.That(Lrc.Parse("[00:xx]rotta\n[00:02.00]buona\n[99]\n<<<").Lines.Length == 1, "LRC: righe rovinate ignorate senza errori");
        checks.That(Lrc.Parse("").Lines.Length == 0 && !Lrc.Parse("").Unsynced, "File vuoto");
        checks.That(Lrc.Parse("[00:01.00]夜空に光る。").Lines[0].Words is { Length: > 3 } w && !w[0].SpaceAfter, "Giapponese: un carattere alla volta, senza spazi");
        checks.That(plain.IndexAt(0) == -1 && plain.IndexAt(6) == 1 && plain.IndexAt(999) == 2, "Ricerca della riga corrente");
    }

    static void Clock(Checks checks)
    {
        var clock = new PlaybackClock();
        clock.Report(10, 100, true, 100);
        checks.That(Near(clock.PositionAt(103.25), 13.25), "Orologio: avanza tra un aggiornamento e l'altro");

        clock.Report(14.08, 104, true, 104);                 // il lettore dice 80 ms in più
        checks.That(Near(clock.PositionAt(104), 14.0), "Orologio: un errore piccolo non provoca salti");
        checks.That(Near(clock.PositionAt(104.41), 14.49), "Orologio: errore di 80 ms riassorbito in quattro decimi");
        clock.Report(15.90, 106, true, 106);                 // e ora 180 ms in meno
        double previous = clock.PositionAt(106), slowest = 1;
        for (double t = 106.01; t < 109; t += .01) { double p = clock.PositionAt(t); slowest = Math.Min(slowest, (p - previous) / .01); previous = p; }
        checks.That(slowest > .5 && Near(clock.PositionAt(106.41), 16.31), "Orologio: anche 180 ms spariscono in quattro decimi, senza fermare il testo");
        var edge = new PlaybackClock();
        edge.Report(50, 0, true, 0, true);
        edge.Report(50 + 1 - .299, 1, true, 1);              // l'errore più grande che non conta come spostamento
        previous = edge.PositionAt(1); slowest = 1;
        for (double t = 1.005; t < 2; t += .005) { double p = edge.PositionAt(t); slowest = Math.Min(slowest, (p - previous) / .005); previous = p; }
        checks.That(slowest > .2 && edge.Seeks == 0, "Orologio: correggendo non torna mai indietro, neppure al limite");

        int seeks = clock.Seeks;
        clock.Report(60, 110, true, 110.02);
        checks.That(Near(clock.PositionAt(110.02), 60.02) && clock.Seeks == seeks + 1, "Orologio: uno spostamento è immediato");
        clock.Report(60.5, 110.5, false, 110.5);
        checks.That(Near(clock.PositionAt(500), 60.5), "Orologio: in pausa resta fermo");
        clock.Report(60.5, 600, true, 600);
        checks.That(Near(clock.PositionAt(601), 61.5), "Orologio: riprende dal punto giusto");

        // Un'ora con aggiornamenti imprecisi di ±50 ms ogni 4 secondi.
        var random = new Rng(7);
        clock.Report(0, 1000, true, 1000);
        double worst = 0;
        for (double t = 1004; t < 4600; t += 4)
        {
            clock.Report(t - 1000 + random.Range(-.05f, .05f), t, true, t);
            worst = Math.Max(worst, Math.Abs(clock.PositionAt(t + 2) - (t + 2 - 1000)));
        }
        checks.That(worst < .06, $"Orologio: nessuna deriva in un'ora con lettore impreciso (massimo {worst * 1000:0} ms)");
    }

    static void Identity(Checks checks)
    {
        string Key(string title, double duration = 200, string album = "Album") => Track.ExternalKey(title, "Artista", album, duration);
        checks.That(Key("Una Canzone!") == Key("una canzone"), "Identità: maiuscole e punteggiatura non contano");
        checks.That(Key("Una canzone") != Key("Una canzone (Live)") && Key("Una canzone") != Key("Una canzone - Remix"), "Identità: live e remix sono brani diversi");
        checks.That(Key("Una canzone") != Key("Una canzone", 176), "Identità: durata diversa, brano diverso");
    }

    static void Profiles(Checks checks)
    {
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-" + Environment.ProcessId);
        try
        {
            var store = new Store(folder);
            var track = new Track("prova", "Titolo", "Artista", 100);
            var settings = new Settings();
            store.Save(track.Key, new SongProfile { Title = "Titolo", OffsetMs = 120, Layout = SceneKind.Block });
            store.Save(track.Key, new SongProfile { Title = "Titolo", OffsetMs = -40, Layout = SceneKind.Drift });
            checks.That(store.LoadSong(track, settings) is { OffsetMs: -40, Layout: null } old && old.Active.Look.Values["layout"] == (int)SceneKind.Drift + 1, "Profilo della versione precedente: scelte conservate");
            var path = Path.Combine(folder, "brani", "prova.json");
            File.WriteAllText(path, "{ rotto");
            checks.That(store.LoadSong(track, settings) is { OffsetMs: 120 }, "Profilo rovinato: si usa la copia precedente");
            settings.Quality = QualityProfile.Auto; store.Save(settings);
            string written = File.ReadAllText(Path.Combine(folder, "impostazioni.json"));
            checks.That(!written.Contains("\"quality\": \"Auto\"") && written.Contains("\"quality\": \"High\""), "«Automatico» nel file: le versioni precedenti lo leggono come «Alta», senza perdere le impostazioni");
            QualityProfile Told(string json) { File.WriteAllText(Path.Combine(folder, "impostazioni.json"), json); return new Store(folder).LoadSettings().Quality; }
            checks.That(Told("{\"quality\":\"Ultra\"}") == QualityProfile.Ultra && Told("{\"autoQuality\":true,\"quality\":\"High\"}") == QualityProfile.Auto && Told("{\"quality\":\"Auto\"}") == QualityProfile.Auto && Told("{\"quality\":\"Low\",\"autoQuality\":false}") == QualityProfile.Low
                && Told("{}") == QualityProfile.Auto && new Settings { Quality = QualityProfile.Medium }.Quality == QualityProfile.Medium, "Qualità: letta da un file di prima, nuovo o senza la voce");
            store.Save(settings);
            var was = Quality.Automatic; Quality.Automatic = QualityProfile.Medium; var frugal = Quality.Of(settings); Quality.Automatic = QualityProfile.Ultra; var ample = Quality.Of(settings); Quality.Automatic = was;
            checks.That(new[] { 50.0, 59.94, 60, 75, 100, 119.88, 120, 144, 164, 165, 240 }.All(hz => App.Paced(hz, 60) is var fps && fps >= Math.Min(hz, 59.9) - .01 && fps <= 101 && Math.Abs(hz / fps - Math.Round(hz / fps)) < 1e-9) && Math.Abs(App.Paced(164, 60) - 82) < .01, "Ritmo: sempre un sottomultiplo dello schermo, mai meno dei 60 chiesti");
            checks.That(new Store(folder).LoadSettings().Quality == QualityProfile.Auto && frugal == Quality.Of(new Settings { Quality = QualityProfile.Medium }) && ample == Quality.Of(new Settings { Quality = QualityProfile.Ultra }) with { FrameRate = 60 }, "Qualità automatica: si conserva, e vale come il profilo scelto dal programma");
            checks.That(store.LoadSong(new Track("altro", "Altro", "", 1), settings) is { OffsetMs: 0, Variants: [{ Mode: GenerationMode.Adaptive }], Title: "Altro" }, "Brano mai visto: una versione generata");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    static void Compositions(Checks checks)
    {
        string[] texts =
        [
            "Resta", "La città respira piano", "conto i passi tra le luci", "e non torno più indietro", "ogni strada che non so chiamare",
            "È così", "oh", "precipitevolissimevolmente", "a b c d e f g", "io e te", "Perché?!",
            "questa è una frase molto lunga scritta apposta per controllare che nessuna parola esca dallo schermo anche quando il testo supera i centoventi caratteri",
            "夜空に光る星を数えて", "أغنية المطر في المساء", "Đêm nay thành phố ngủ yên", "Straßenlärm über Öfen", "Пустой город спит",
        ];
        ViewSpec[] views = [new(2560, 1440, false), new(1080, 1920, false), new(1080, 1080, false), new(1178, 230, true), new(420, 90, true)];
        SceneKind[] kinds = [SceneKind.Threshold, SceneKind.Drift, SceneKind.Block, SceneKind.Column, SceneKind.Editorial, SceneKind.Karaoke, SceneKind.Echo];
        using var measure = new TextEngine();
        int scenes = 0, outside = 0, overlapping = 0, unequal = 0, tiny = 0;
        string worst = "";
        var bad = new List<string>();
        foreach (var style in StyleLibrary.All.Where((_, i) => i % 3 == 0))
        {
            var (look, _, _) = StyleLibrary.Generate(new Variant { Mode = GenerationMode.Hybrid, Style = style.Name, Seed = 11 }, default, null);
            foreach (var text in texts)
            {
                var line = Lrc.Parse("[00:01.00]" + text + "\n[00:05.00]").Lines[0];
                foreach (var view in views)
                    foreach (var kind in kinds)
                    {
                        scenes++;
                        var brief = new Brief(line, kind, 0, look, 11) { Before = [line], After = [line] };
                        var plan = Composer.Compose(brief, view, measure);
                        var again = Composer.Compose(brief, view, measure);
                        var main = plan.Items.Where(i => i.Context == 0).ToArray();
                        if (!plan.Items.Zip(again.Items).All(p => p.First.X == p.Second.X && p.First.Y == p.Second.Y && p.First.Size == p.Second.Size)) unequal++;
                        worst = $"{kind} {view.Width}x{view.Height} {style.Name} \"{(text.Length > 30 ? text[..30] : text)}\"";
                        if (main.Any(i => i.Left < -1 || i.Top < -1 || i.Right > view.Width + 1 || i.Bottom > view.Height + 1)) { outside++; bad.Add("fuori: " + worst); }
                        if (Overlap(main)) { overlapping++; bad.Add("sovrapposte: " + worst); }
                        if (main.Any(i => i.Size < Math.Min(view.Width, view.Height) * .018f)) { tiny++; bad.Add("piccole: " + worst); }
                    }
            }
        }
        checks.That(outside == 0, $"Composizioni: niente fuori dallo schermo ({outside} su {scenes})");
        checks.That(overlapping == 0, $"Composizioni: nessuna sovrapposizione tra righe ({overlapping} su {scenes})");
        checks.That(unequal == 0, "Composizioni: stesso brano e testo, stesso risultato");
        checks.That(tiny == 0, $"Composizioni: nessun testo sotto l'1,8% del lato corto ({tiny})");
        foreach (var b in bad.Take(12)) Console.WriteLine("       " + b);
        Lists(checks, texts, measure);

        var lines = Enumerable.Range(0, 200).Select(i => Lrc.Parse($"[00:01.00]frase numero {i} di prova").Lines[0]).ToArray();
        var chosen = Composer.Direct(lines, 99, [0, 1, 2]);
        checks.That(!chosen.Zip(chosen.Skip(1)).Any(p => p.First == p.Second), "Regia: mai la stessa composizione due volte di fila");
        checks.That(kinds.Take(3).All(k => chosen.Count(c => c == k) > 40), $"Regia: le composizioni si alternano ({string.Join(", ", kinds.Take(3).Select(k => chosen.Count(c => c == k)))})");
    }

    /// <summary>L'elenco che scorre: ogni frase nel suo spazio, e nessun salto quando una composizione cede il posto alla successiva.</summary>
    static unsafe void Lists(Checks checks, string[] texts, TextEngine measure)
    {
        // Tre secondi per frase, con una pausa lunga ogni cinque: lì compaiono i puntini.
        var lrc = new System.Text.StringBuilder();
        double at = 8;
        for (int i = 0; i < texts.Length; i++) { lrc.Append($"[{(int)at / 60:00}:{at % 60:00}.00]{texts[i]}\n[{(int)(at + 2.6) / 60:00}:{(at + 2.6) % 60:00.0}0]\n".Replace(',', '.')); at += i % 5 == 4 ? 12 : 3; }
        var sheet = Lrc.Parse(lrc.ToString());
        Show Make(string style)
        {
            var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = 4 };
            Templates.Put(variant.Look, Templates.List);
            foreach (var (id, value) in new[] { (P.Backdrop, 2f), (P.BackLight, 0), (P.Motes, 0), (P.Grain, 0), (P.Vignette, 0), (P.Camera, 0), (P.PropSpin, 0), (P.Glitch, 0) }) variant.Look.Set(id, value);
            return new Show(new Track("elenco", "Titolo", "Artista", 200), sheet, variant);
        }

        int outside = 0, crossing = 0, pauses = 0, plans = 0, covered = 0;
        ViewSpec[] views = [new(1920, 1080, false), new(1080, 1920, false), new(1080, 1080, false), new(3440, 1440, false)];
        foreach (var style in StyleLibrary.All.Where((_, i) => i % 3 == 1))
        {
            var show = Make(style.Name);
            foreach (var view in views)
                for (int line = 0; line < sheet.Lines.Length; line++)
                {
                    var plan = show.Compose(line, view, measure);
                    var (roll, stage) = (plan.Roll!, Stage.Of(show.Base, view.Width, view.Height));
                    plans++;
                    if (roll.Dots >= 0) pauses++;
                    if (plan.Items.Any(i => i.Left < 0 || i.Right > view.Width)) outside++;
                    if (!stage.Stacked && plan.Items.Any(i => i.Left < stage.Prop.X + stage.Half)) covered++;
                    if (plan.Items.Where(i => i.Slot != roll.Dots).Any(i => i.Top < roll.Origin[i.Slot] - roll.Gap / 2 || i.Bottom > roll.Origin[i.Slot] + roll.Height[i.Slot] + roll.Gap / 2)) crossing++;
                }
        }
        checks.That(outside == 0 && covered == 0, $"Elenco: nessuna frase esce dallo schermo o finisce sulla copertina ({outside} e {covered} su {plans})");
        checks.That(crossing == 0, $"Elenco: nessuna frase invade lo spazio delle vicine ({crossing} su {plans})");
        checks.That(pauses > 0, "Elenco: le pause lunghe hanno i puntini");

        // Un decimo di millisecondo prima e dopo ogni cambio le due immagini devono essere uguali. Effetti sull'immagine spenti: i disturbi cambiano col tempo, non con la frase.
        using var gpu = new Gpu();
        using var target = gpu.CreateTexture(960, 540, Format.Bgra8);
        int worst = 0; string where = "";
        foreach (var style in new[] { "Cinematic", "Neon", "Cyberpunk" })
        {
            var show = Make(style);
            using var renderer = new SceneRenderer(gpu, measure);
            byte[] Draw(double time) { renderer.Render(new FrameInput(show, time, null, null, .5f, new(60, 1, false, 4)), target.Target, 960, 540, new(true, false, true)); return gpu.Read(target); }
            for (int line = 1; line < sheet.Lines.Length; line++)
            {
                double change = show.Window(line, 0).From;
                byte[] before = Draw(change - 1e-4), after = Draw(change + 1e-4);
                int jump = 0;
                for (int i = 0; i < before.Length; i++) jump = Math.Max(jump, Math.Abs(before[i] - after[i]));
                if (jump > worst) (worst, where) = (jump, $"{style}, frase {line + 1}");
            }
        }
        checks.That(worst <= 12, $"Elenco: nessun salto nel passaggio da una frase all'altra (differenza massima {worst} su 255{(worst > 0 ? ": " + where : "")})");
    }

    static bool Overlap(PlanItem[] items)
    {
        for (int i = 0; i < items.Length; i++)
            for (int j = i + 1; j < items.Length; j++)
            {
                var (a, b) = (items[i], items[j]);
                if (a.Row != b.Row && Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > 1 && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > 1) return true;
            }
        return false;
    }

    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
}
