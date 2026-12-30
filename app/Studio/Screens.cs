using System.Security.Cryptography.X509Certificates;
using Strofa.Remote;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>Schermi in rete locale: accensione, indirizzi, richieste dei telefoni e dispositivi autorizzati.</summary>
sealed unsafe partial class StudioWindow
{
    int _net, _lock;                                      // rete e certificato scelti: l'ultimo zero è "nessuno"
    List<Network>? _nets;
    List<X509Certificate2>? _certificates;

    void ScreensPart()
    {
        var screens = _app.Screens;
        _nets ??= Network.All();
        _certificates ??= Server.Certificates();
        var net = screens.Network ?? _nets[Math.Clamp(_net, 0, _nets.Count - 1)];
        if (_ui.Toggle(Row(34, 4), "Schermi in rete locale", screens.On)) _ui.Do(() =>
        {
            if (screens.On) { screens.Stop(); _nets = null; }
            else screens.Start(net, _lock > 0 && _lock <= _certificates.Count ? _certificates[_lock - 1] : null);
            _app.Refresh();
        });
        if (screens.Problem is { } problem) Note(problem, Ink.Bad);
        if (!screens.On)
        {
            Note("Mostra il testo sul telefono e sulle TV di casa, da un browser. Si accende solo da qui, a ogni avvio, e apre una porta soltanto sulla rete scelta.");
            Head("Rete");
            string Label(Network n) => n == Network.Here ? "Solo questo PC, per provare" : $"{n.Name}  ·  {n.Address}";
            _ui.Dropdown(Ui.Id("rete"), Row(34), Label(net), () => [.. (_nets = Network.All()).Select(Label)], i => _net = i, _limits);
            if (net == Network.Here) Note("Gli altri dispositivi non possono collegarsi: serve a provare con due browser su questo PC.");
            Head("Protezione");
            string[] ways = ["HTTP, prova isolata", .. _certificates.Select(c => "HTTPS  ·  " + Server.NamesOf(c)[0])];
            _ui.Dropdown(Ui.Id("certificato"), Row(34), ways[Math.Clamp(_lock, 0, ways.Length - 1)], () => ways, i => _lock = i, _limits);
            Note(_lock > 0 ? "Il collegamento è cifrato se telefono e TV si fidano già di questo certificato." : "Il collegamento non è cifrato. Per questo escono solo il brano di prova e la simulazione, e dal telefono non si comanda il lettore."
                + (_certificates.Count == 0 ? " Per HTTPS serve un certificato installato in Windows: la guida spiega quale." : ""));
            return;
        }

        var (server, hub) = (screens.Server!, screens.Hub!);
        if (!screens.Reachable) Note("La rete scelta in questo momento non c'è. Gli schermi riprendono da soli quando torna.", Ink.Warn);
        Head("Indirizzi");
        foreach (var (who, path) in new[] { ("Telefono", "/mobile"), ("TV", "/tv") })
        {
            var row = Row(22, 4);
            _ui.Label(row, who, Ink.Dim);
            _ui.Label(row with { X = row.X + 80 * S, W = row.W - 80 * S }, server.Address + path, Ink.Text, Ui.Body, 0, true);
        }
        if (server.Named is { } named) Note($"Se il router cambia i numeri vale ancora {named}, sui dispositivi che capiscono i nomi «.local».");
        if (server.Arrivals == 0 && net != Network.Here) Note("Ancora nessun collegamento. Se la pagina non si apre, controlla che i dispositivi siano su questa rete e che Windows Firewall consenta Strofa.");
        if (server.Distrusted > 0) Note($"{server.Distrusted} collegamenti interrotti prima di cominciare: il dispositivo non si fida del certificato. Non ignorare l'avviso, usa un certificato di cui si fida.", Ink.Warn);

        var devices = hub.Devices;
        Head("Telefoni");
        foreach (var phone in devices.Where(d => d.Role == Remote.Role.Phone))
        {
            if (phone.Standing != Standing.Asking) { if (phone.Standing != Standing.Expired) Trusted(phone, phone.Standing == Standing.Closed ? "non collegato" : "collegato"); continue; }
            Named(phone, "chiede di collegarsi: vedi lo stesso simbolo?");
            var pair = Split(Row(32, 12), 2);
            if (_ui.Button(pair[0], "Autorizza", true, tip: "Solo se il telefono mostra questo simbolo")) _ui.Do(() => { if (!hub.AnswerPhone(phone.Id, true)) _app.Notify("La richiesta è scaduta: il telefono può farne un'altra"); });
            if (_ui.Button(pair[1], "Rifiuta")) _ui.Do(() => hub.AnswerPhone(phone.Id, false));
        }
        if (!devices.Any(d => d.Role == Remote.Role.Phone && d.Standing != Standing.Expired)) Note("Apri l'indirizzo sul telefono: la sua richiesta comparirà qui.");

        Head("TV");
        foreach (var screen in devices.Where(d => d.Role == Remote.Role.Screen && d.Standing is not (Standing.Asking or Standing.Expired)))
            Trusted(screen, screen.Standing switch { Standing.Closed => "associata, pagina chiusa: non disponibile", Standing.Showing => "in visualizzazione", Standing.Ready => "pronta", _ => "ricevitore aperto" });
        int asking = devices.Count(d => d.Role == Remote.Role.Screen && d.Standing == Standing.Asking);
        if (asking > 0) Note(asking == 1 ? "Una TV mostra il suo simbolo: confermala dal telefono." : $"{asking} TV mostrano il loro simbolo: confermale dal telefono.");
        else if (!devices.Any(d => d.Role == Remote.Role.Screen)) Note("Apri l'indirizzo nel browser della TV, poi confermala dal telefono.");

        Head("Sorgente");
        if (screens.Simulation is { } simulation) Note(simulation.Describe(Qpc.Now), Ink.Text);
        else Note(hub.State switch { SceneState.Playing => "Il brano di prova, in riproduzione.", SceneState.Paused => "Il brano di prova, in pausa.", SceneState.Lost => "Il lettore non risponde.", _ => _app.Source == null ? "Apri il brano di prova oppure avvia la simulazione." : "Il brano in ascolto resta su questo PC: in questa fase escono solo il brano di prova e la simulazione." }, Ink.Text);
        if (_ui.Button(Row(34), screens.Simulation == null ? "Avvia la simulazione" : "Ferma la simulazione", tip: "Sei minuti e mezzo di pause, salti e cambi di scena, senza musica"))
            _ui.Do(() => screens.Simulate(screens.Simulation == null ? new Simulation(Qpc.Now, _app.Settings.Calm) : null));

        Head("Mentre una TV mostra il testo");
        if (_ui.Toggle(Row(34, 2), "Non sospendere il PC da solo", screens.KeepAwake)) _ui.Do(() => { screens.SetKeepAwake(!screens.KeepAwake); _app.Refresh(); });
        Note("Il monitor può spegnersi, e la sospensione scelta da te vale sempre. La richiesta finisce con l'ultima TV." + (screens.HoldsAwake ? " Adesso è attiva." : ""));
        Note("Chiudendo il pannello gli schermi continuano: Strofa resta nell'icona accanto all'orologio. «Esci da Strofa» ferma tutto e dimentica le autorizzazioni.");

        void Named(DeviceView device, string state)
        {
            var row = Row(38, 6);
            _painter.Text(device.Symbol.Glyph, row with { W = 34 * S }, device.Symbol.Color, Sign, 24 * S, .5f);
            _ui.Label(row with { X = row.X + 42 * S, W = row.W - 42 * S, H = 20 * S }, device.Name, Ink.Text, Ui.Body, 0, true);
            _ui.Label(row with { X = row.X + 42 * S, Y = row.Y + 19 * S, W = row.W - 42 * S, H = 18 * S }, state, Ink.Dim, Ui.Note);
        }
        void Trusted(DeviceView device, string state)
        {
            float top = _column.Y;
            Named(device, state);
            if (_ui.IconButton(new(_column.X + _column.W - 32 * S, top + 4 * S, 30 * S, 30 * S), Icon.Delete, "Togli l'autorizzazione a " + device.Name)) _ui.Do(() => hub.Revoke(device.Id));
        }
    }
    static readonly FontSpec Sign = new("Segoe UI Symbol", 400);
}