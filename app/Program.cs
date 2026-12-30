using Strofa.Profiles;

namespace Strofa;

static class Program
{
    /// <summary>
    /// Strofa.exe [file audio] [--dati cartella] [--ammetti nome-app] [--soltanto nome-app] [--rete indirizzo] [--visualizzatore] [--area-notifica] [--misura secondi file]
    /// "--dati" usa un'altra cartella per impostazioni e profili; "--ammetti" aggiunge un lettore a quelli letti tramite Windows;
    /// "--soltanto" segue quel lettore e nessun altro, nemmeno Spotify;
    /// "--rete" accende gli schermi in rete locale sull'interfaccia di questo PC che ha quell'indirizzo privato, come l'interruttore nel pannello;
    /// "--visualizzatore" apre subito anche il visualizzatore, dove e come lo si era lasciato;
    /// "--area-notifica" parte solo accanto all'orologio, senza aprire il pannello: è così che lo avvia Windows, se glielo si è chiesto;
    /// "--misura" registra fluidità e consumi per il tempo indicato, li scrive nel file ed esce.
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        string? audio = null, data = null, net = null;
        bool visualizer = false, quiet = false;
        Sync.FrameLog? log = null;
        List<string> allowed = ["Spotify"];
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--dati" && i + 1 < args.Length) data = args[++i];
            else if (args[i] == "--ammetti" && i + 1 < args.Length) allowed.Add(args[++i]);
            else if (args[i] == "--soltanto" && i + 1 < args.Length) allowed = [args[++i]];
            else if (args[i] == "--rete" && i + 1 < args.Length) net = args[++i];
            else if (args[i] == "--visualizzatore") visualizer = true;
            else if (args[i] == Native.Autostart.Quietly) quiet = true;
            else if (args[i] == "--misura" && i + 2 < args.Length) log = new(double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture), args[++i]);
            else audio = Path.GetFullPath(args[i]);
        }
        bool own = data == null;
        data ??= Store.DefaultFolder;

        // Una sola copia per cartella dei dati: due copie si sovrascriverebbero impostazioni e scorciatoie.
        string name = "Strofa-" + Media.Track.Hash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToLowerInvariant()));
        using var single = new Mutex(true, name, out bool first);
        if (!first) { if (!quiet) App.ShowOther(name); return 1; }

        using var app = new App(new Store(data), [.. allowed], log, name);
        bool opened = audio != null && app.OpenAudio(audio);
        if (net != null) app.StartScreens(net);
        if (own) App.RenewAutostart();
        app.Start(opened, visualizer, quiet && !opened);
        app.Run();
        return 0;
    }
}
