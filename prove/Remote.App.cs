using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Remote;
using Strofa.Sync;

namespace Strofa.Prove;

static partial class Remote
{
    /// <summary>Lo stesso suono con qualche campione diverso: per il programma è un altro brano.</summary>
    static string Another(string example, string folder, string name, string lyrics)
    {
        var sound = File.ReadAllBytes(example);
        for (int i = 4000; i < 4400; i++) sound[i] ^= 3;
        string path = Path.Combine(folder, name + ".wav");
        File.WriteAllBytes(path, sound);
        File.WriteAllText(Path.ChangeExtension(path, ".lrc"), lyrics);
        return path;
    }

    static App Launch(string folder)
    {
        var store = new Store(folder);
        store.Save(new Settings { Spotify = false, OnlineLyrics = false, Studio = new() { Visible = false }, Overlay = new() { Visible = false } });
        var app = new App(store, []);
        app.Player.Silent = true;
        app.SetStudio(true, hidden: true);
        return app;
    }

    /// <summary>
    /// Il programma intero con il suo ciclo principale, il lettore vero (muto) e due pagine collegate. Chi guida sta in un altro thread,
    /// come il telefono e le TV veri.
    /// </summary>
    static void Program(Checks c, string example)
    {
        var (print, _) = AudioFile.Fingerprint(example);
        string words = Allowed.Print(Lrc.Parse(File.ReadAllText(Path.ChangeExtension(example, ".lrc"))));
        c.That(Allowed.Is(print, words), $"il brano di prova si riconosce dal suono e dalle parole: {print} {words}");
        string folder = Path.Combine(Path.GetTempPath(), "strofa-prove-r" + Environment.ProcessId);
        try
        {
            // Spenta: tutto come prima.
            using (var app = Launch(Path.Combine(folder, "spenta")))
            {
                Win32.PostMessageW(app.Studio!.Handle, Win32.WM_CLOSE, 0, 0);
                var guard = new Timer(_ => app.Post(app.Quit), null, 4000, Timeout.Infinite);
                double from = Qpc.Now;
                app.Run();
                c.That(Qpc.Now - from < 3 && !app.Screens.On, "con la funzione spenta chiudere il pannello chiude il programma, come prima");
                guard.Dispose();
            }

            Exception? broken = null;
            Task driver;
            using (var app = Launch(Path.Combine(folder, "accesa")))
            {
                driver = Task.Run(async () => { try { await Drive(app, c, example, folder); } catch (Exception e) { broken = e; app.Post(app.Quit); } });
                app.Run();
            }
            driver.Wait(5000);
            if (broken != null) c.That(false, "guida interrotta: " + broken);
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    static async Task Drive(App app, Checks c, string example, string folder)
    {
        Task On(Action action) { var done = new TaskCompletionSource(); app.Post(() => { try { action(); done.SetResult(); } catch (Exception e) { done.SetException(e); } }); return done.Task; }
        async Task<T> Ask<T>(Func<T> read) { T value = default!; await On(() => value = read()); return value; }

        await On(() => app.Screens.Start(Network.Here, port: 0));
        var (screens, hub, origin) = (app.Screens, app.Screens.Hub!, app.Screens.Server!.Address);
        using var phone = new Page(origin, "mobile"); using var tv = new Page(origin, "tv");
        await phone.Load(); await phone.Open(); await phone.Until("hello");
        hub.AnswerPhone(hub.Devices.Single().Id, true);
        await tv.Load(); await tv.Open(); await tv.Until("hello");
        string id = hub.Devices.First(d => d.Role == Role.Screen).Id;
        await phone.Say("answer", $"\"target\":\"{id}\",\"ok\":true");
        await Wait(() => hub.Devices.Any(d => d is { Role: Role.Screen, Standing: Standing.Open }));
        await tv.Say("able", "\"ok\":true,\"w\":1920,\"h\":1080");
        await phone.Say("show", $"\"target\":\"{id}\"");
        await tv.Until("scene");
        c.That(Of(tv.Last("scene"), "state") == "None", "senza brano la TV scelta resta neutra");

        // Che cosa dice il PC adesso, confrontato con il lettore vero.
        async Task<double> Off(double extra = 0)
        {
            int Pongs() { lock (tv.Got) return tv.Got.Count(m => Type(m) == "pong"); }
            int had = Pongs();
            await tv.Say("ping", "\"id\":1");
            double now = Qpc.Now, truth = app.Player.PositionAt(now);
            await Wait(() => Pongs() > had);
            System.Text.Json.JsonElement? last; lock (tv.Got) last = tv.Got.FindLast(m => Type(m) is "scene" or "tick");
            double anchor = Num(last, "position") / 1000, moving = Of(last, "state") == "Playing" ? (Num(tv.Last("pong"), "at") - Num(last, "at")) / 1000 : 0;
            return Math.Abs(anchor + moving - truth - extra);
        }
        string State() { lock (tv.Got) return Of(tv.Got.FindLast(m => Type(m) is "scene" or "tick"), "state"); }
        double Occurrence() => Num(tv.Last("scene"), "occurrence");

        // Il brano di prova con il lettore vero.
        await On(() => app.OpenAudio(example));
        c.That(await Wait(() => State() == "Playing"), "il brano di prova arriva alla TV");
        var scene = tv.Last("scene");
        c.That(Of(scene, "title") == "Quasi mattina" && scene!.Value.GetProperty("lines").EnumerateArray().All(l => l.TryGetProperty("words", out _)), "con le parole a tempo");
        c.That(!scene!.Value.ToString().Contains(":\\") && !scene.Value.ToString().Contains("wav"), "e senza percorsi del PC");
        await Task.Delay(1500);
        double off = await Off();
        c.That(off < .04, $"la posizione pubblicata è quella del lettore: scarto {off * 1000:0.0} ms");
        double first = Occurrence();

        // La correzione musicale, una volta sola.
        await On(() => app.ShiftLyrics(150, app.Song));
        await Task.Delay(300);
        c.That(await Off(.150) < .04, "la correzione del brano si applica una volta sola");
        await On(() => app.ShiftLyrics(0, app.Song));

        // Il pannello si chiude, la funzione no.
        await On(() => Win32.PostMessageW(app.Studio!.Handle, Win32.WM_CLOSE, 0, 0));
        await Task.Delay(300);
        c.That(await Ask(() => app.Studio is not { Hidden: false }) && screens.On && !tv.Closed, "chiuso il pannello, la funzione resta accesa nell'icona");
        app.Player.SetPlaying(false);
        c.That(await Wait(() => State() == "Paused"), "a pannello chiuso la pausa arriva alla TV");
        app.Player.Seek(60);
        c.That(await Wait(() => Num(tv.Last("tick"), "position") is > 59900 and < 60100), "e così un salto");
        app.Player.SetPlaying(true);
        c.That(await Wait(() => State() == "Playing"), "e la ripresa");
        await Task.Delay(1200);
        off = await Off();
        c.That(off < .04, $"dopo la ripresa scarto {off * 1000:0.0} ms");

        // Il telefono se ne va: alla TV non cambia nulla.
        phone.Dispose();
        int turns = app.Turns, ticks = tv.Got.Count;
        await Task.Delay(5000);
        c.That(tv.Got.Count - ticks is >= 4 and <= 6 && app.Turns - turns <= 2, $"senza telefono e senza finestre: in 5 s {tv.Got.Count - ticks} correzioni alla TV e {app.Turns - turns} giri del ciclo principale");
        // Il ciclo principale occupato, come con una finestra di dialogo aperta.
        ticks = tv.Got.Count;
        var blocked = On(() => Thread.Sleep(4500));
        await Task.Delay(300);
        app.Player.Seek(20);
        c.That(await Wait(() => Num(tv.Last("tick"), "position") is > 19900 and < 20500, 1), "un salto arriva anche mentre il ciclo principale è fermo");
        await Task.Delay(3500);
        c.That(!blocked.IsCompleted && tv.Got.Count - ticks >= 2, "e le correzioni continuano");
        await blocked;

        // A, B, A. B è un brano qualsiasi della libreria: non esce.
        string b = Another(example, folder, "Autore privato - Titolo privato", "[00:01.00]parole riservate\n[00:09.00]altre parole riservate");
        await On(() => app.OpenAudio(b));
        c.That(await Wait(() => State() == "None") && Occurrence() > first, "un brano della libreria oscura la TV");
        await On(() => app.AssignLyrics(Path.ChangeExtension(b, ".lrc")));
        await Task.Delay(300);
        await On(() => app.OpenAudio(example));
        c.That(await Wait(() => State() == "Playing") && Occurrence() > first + 1 && Num(tv.Last("scene"), "position") < 3000, $"tornati al brano di prova è un ascolto nuovo, dall'inizio: ascolti {first:0} e {Occurrence():0}, posizione {Num(tv.Last("scene"), "position"):0}");
        string foreign = Path.Combine(folder, "altro.lrc");
        File.WriteAllText(foreign, "[00:01.00]parole riservate\n[00:09.00]altre parole riservate");
        await On(() => app.AssignLyrics(foreign));
        c.That(await Wait(() => State() == "None"), "con un altro testo neppure il suono del brano di prova basta a farlo uscire");
        await On(() => app.AssignLyrics(Path.Combine(Path.GetDirectoryName(example)!, "solo righe", Path.GetFileNameWithoutExtension(example) + ".lrc")));
        c.That(await Wait(() => State() == "Playing") && tv.Last("scene")!.Value.GetProperty("lines").EnumerateArray().All(l => !l.TryGetProperty("words", out _)), "con il testo a sole righe passa, senza inventare i tempi delle parole");
        lock (tv.Got) c.That(tv.Got.All(m => !m.ToString().Contains("riservate") && !m.ToString().Contains("privato", StringComparison.OrdinalIgnoreCase)), "di tutto il resto la TV non ha ricevuto una parola, neppure il titolo");
        await On(() => app.Player.Close());
        c.That(await Wait(() => State() == "None"), "chiuso il file la TV si oscura");

        // Impedire la sospensione.
        await On(() => screens.SetKeepAwake(true));
        await Task.Delay(200);
        c.That(!screens.HoldsAwake, "senza nulla da mostrare il PC può sospendersi, anche con l'opzione accesa");
        await On(() => screens.Simulate(new Simulation(Qpc.Now)));
        await Wait(() => State() == "Playing");
        await tv.Say("loaded", "\"ok\":true");
        c.That(await Wait(() => screens.HoldsAwake) && (Awake() & 1) != 0, "con una TV che mostra la scena la richiesta è attiva, e Windows la vede");
        tv.Dispose();
        c.That(await Wait(() => !screens.HoldsAwake, 5), "sparita l'ultima TV la richiesta finisce");

        // Nessuno collegato e niente finestre: tutto fermo.
        await On(() => screens.Simulate(null));
        await Task.Delay(700);
        (turns, int wakes) = (app.Turns, screens.Wakes);
        await Task.Delay(4000);
        c.That(app.Turns == turns && screens.Wakes == wakes, $"accesa ma senza nessuno: in 4 s {app.Turns - turns} giri del ciclo e {screens.Wakes - wakes} risvegli della pubblicazione");

        using var last = new Page(origin, "tv");
        await last.Load(); await last.Open(); await last.Until("hello");
        int port = screens.Server!.Port;
        await On(app.Quit);
        c.That(await Wait(() => last.Closed) && Of(last.Last("end"), "why") == "off", "«Esci» saluta gli schermi");
        bool closed = false;
        await Task.Delay(300);
        try { using var client = new System.Net.Sockets.TcpClient(); await client.ConnectAsync(System.Net.IPAddress.Loopback, port); } catch (System.Net.Sockets.SocketException) { closed = true; }
        c.That(closed && !screens.On && !screens.HoldsAwake, "e chiude davvero la porta");
    }

    [System.Runtime.InteropServices.DllImport("powrprof.dll")]
    static extern unsafe int CallNtPowerInformation(int level, void* input, int inputSize, void* output, int outputSize);
    /// <summary>Che cosa impedisce adesso al PC di sospendersi, per tutto Windows: 1 sistema, 2 schermo.</summary>
    static unsafe uint Awake() { uint state = 0; return CallNtPowerInformation(16, null, 0, &state, 4) == 0 ? state : 0; }
}