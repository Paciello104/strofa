using System.Net.NetworkInformation;
using System.Security.Cryptography.X509Certificates;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Sync;

namespace Strofa.Remote;

/// <summary>
/// Schermi in rete locale: tiene insieme server, dispositivi e sorgente. Spenta, non ha thread né porte aperte.
/// Accesa, un solo thread legge la posizione e la pubblica: le finestre del programma possono dormire, essere chiuse o mostrare una domanda.
/// </summary>
sealed class LocalScreens(AudioPlayer player, Action changed) : IDisposable
{
    readonly AutoResetEvent _wake = new(false);
    readonly StayAwake _awake = new();
    Thread? _thread;
    volatile bool _stop;
    Server? _server;

    // Che cosa si sta ascoltando, deciso dal ciclo principale quando cambia: brano, testo e correzione. La posizione la chiede il thread al lettore.
    sealed record Song(Track Track, LyricSheet Lyrics, Piece? Piece, double Offset, bool Calm);
    volatile Song? _song;
    volatile Simulation? _simulation;

    public Hub? Hub { get; private set; }
    public Server? Server => _server;
    public Network? Network { get; private set; }
    public bool On => Hub != null;
    public string? Problem { get; private set; }
    /// <summary>Falso se la rete scelta in questo momento non c'è: cavo staccato, Wi-Fi caduto.</summary>
    public bool Reachable { get; private set; } = true;
    public Simulation? Simulation => _simulation;
    /// <summary>Vale finché la funzione è accesa: non si ricorda.</summary>
    public bool KeepAwake { get; private set; }
    public bool HoldsAwake => _awake.Held;
    /// <summary>Quante volte si è svegliato il thread: le prove controllano che senza nessuno collegato dorma.</summary>
    internal int Wakes { get; private set; }

    // ------------------------------------------------------------ accendere e spegnere

    /// <summary>Accende la funzione sull'interfaccia scelta. Solo l'utente lo può chiedere: non riparte mai da sola.</summary>
    public bool Start(Network network, X509Certificate2? certificate = null, int port = Server.FirstPort, Terms? terms = null, params string[] aliases)
    {
        Stop();
        Problem = null;
        var hub = new Hub(() => Qpc.Now, Nudge, terms ?? new());
        try { _server = new Server(hub, network, certificate, port, aliases); }
        catch (Exception error) when (error is System.Net.Sockets.SocketException or ArgumentException) { Problem = "Non riesco ad aprire la porta: " + error.Message; return false; }
        hub.Changed += changed;
        (Hub, Network, Reachable, _stop) = (hub, network, true, false);
        NetworkChange.NetworkAddressChanged += CheckNetwork;
        _thread = new Thread(() => Run(hub)) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Schermi" };
        _thread.Start();
        return true;
    }

    /// <summary>Oscura gli schermi, chiude la porta e dimentica tutte le autorizzazioni.</summary>
    public void Stop()
    {
        if (Hub is not { } hub) return;
        NetworkChange.NetworkAddressChanged -= CheckNetwork;
        _stop = true;
        _wake.Set();
        _thread?.Join(2000);
        hub.Changed -= changed;
        hub.Shut();
        _server?.Dispose();
        _awake.Hold(false);
        (Hub, Network, _server, _thread, _simulation, _song, KeepAwake) = (null, null, null, null, null, null, false);
    }

    public void Dispose() { Stop(); _awake.Dispose(); }

    void CheckNetwork(object? sender, EventArgs e)
    {
        bool there = Network is { } mine && Network.All().Any(n => n.Address.Equals(mine.Address));
        if (there == Reachable) return;
        Reachable = there;
        changed();
    }

    /// <summary>Qualcosa è cambiato: il thread guarda subito.</summary>
    public void Nudge() => _wake.Set();

    public void SetKeepAwake(bool on) { KeepAwake = on; Nudge(); }
    public void Simulate(Simulation? simulation) { _simulation = simulation; Nudge(); }

    // ------------------------------------------------------------ sorgente

    /// <summary>Dal ciclo principale, a ogni giro: costa un confronto finché non cambia nulla.</summary>
    /// <param name="offset">La correzione musicale in secondi. Si applica qui e in nessun altro punto del percorso.</param>
    public void Follow(Track? track, LyricSheet? lyrics, double offset, bool calm)
    {
        if (!On) return;
        var song = _song;
        if (track == null || lyrics == null) { if (song != null) { _song = null; Nudge(); } return; }
        if (song != null && song.Track == track && song.Lyrics == lyrics && song.Offset == offset && song.Calm == calm) return;
        bool same = song != null && song.Track == track && song.Lyrics == lyrics && song.Calm == calm;
        _song = new(track, lyrics, same ? song!.Piece : Allowed.Scene(track, lyrics, calm), offset, calm);
        Nudge();
    }

    /// <summary>Che cosa pubblicare adesso. Conta solo il lettore interno: Spotify e gli altri lettori di Windows non passano mai da qui.</summary>
    Moment Look(double now)
    {
        if (_simulation is { } simulation) return simulation.At(now);
        if (player.Track is not { } track) return new(null, null, 0, SceneState.None, now);
        // Il lettore ha già cambiato brano e il testo nuovo non è ancora arrivato: meglio niente che le parole di prima.
        if (_song is not { } song || song.Track != track) return new(null, track, 0, SceneState.None, now);
        if (song.Piece == null) return new(null, track, 0, SceneState.None, now, Blocked: true);
        double position = player.PositionAt(now) + song.Offset;
        return new(song.Piece, track, position, player.Playing ? SceneState.Playing : player.Problem != null ? SceneState.Lost : SceneState.Paused, now);
    }

    /// <summary>Quanto dormire, in millisecondi. Senza limite solo se non c'è nessuna scadenza: quelle lontane si riguardano ogni ora.</summary>
    internal static int Rest(double wait) => wait == double.MaxValue ? Timeout.Infinite : (int)Math.Ceiling(Math.Clamp(wait, 0, 3600) * 1000);

    void Run(Hub hub)
    {
        try
        {
            while (!_stop)
            {
                double now = Qpc.Now;
                if (_simulation is { } ended && ended.Over(now)) { Interlocked.CompareExchange(ref _simulation, null, ended); changed(); }
                var moment = Look(now);
                double wait = hub.Step(moment);
                if (_simulation is { } running) wait = Math.Min(wait, running.Next(now));
                _awake.Hold(KeepAwake && hub.Displaying && moment.State is SceneState.Playing or SceneState.Paused);
                _wake.WaitOne(Rest(wait));
                Wakes++;
            }
        }
        catch (Exception error)
        {
            // Senza questo thread gli schermi si oscurano da soli dopo la tolleranza; il PC deve comunque poter dormire.
            Problem = "Pubblicazione interrotta: " + error.Message;
            changed();
        }
        finally { _awake.Hold(false); }
    }
}