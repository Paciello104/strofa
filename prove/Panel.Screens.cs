using Strofa.Remote;

namespace Strofa.Prove;

/// <summary>La parte «Rete locale» del pannello, usata come farebbe una persona. Resta sempre su questo PC.</summary>
sealed unsafe partial class Panel
{
    void Net(string audio)
    {
        var screens = _app.Screens;
        Section("Rete locale");
        _checks.That(!screens.On && Has("Schermi in rete locale") && !Has("Telefoni"), "Rete locale: all'avvio è spenta, e finché è spenta non mostra indirizzi");
        Shot("p90-rete-spenta");

        // La rete si sceglie dall'elenco. «Solo questo PC» è l'ultima voce.
        var menu = _studio.Ui.Seen!.Where(s => s.Key.StartsWith("menu ")).OrderBy(s => s.Value.Y).First().Value;
        Press(new(menu.X + menu.W / 2, menu.Y + menu.H / 2));
        var names = _studio.Ui.Popup is { } open ? Inside(open) : [];
        _checks.That(Network.All().All(n => names.Any(x => n == Network.Here ? x.StartsWith("Solo questo PC") : x.Contains(n.Address.ToString()))), $"Rete: l'elenco mostra le {names.Length} reti private di questo PC");
        FromList("Solo questo PC, per provare");
        Click("Schermi in rete locale"); Step(.2);
        _checks.That(screens.On && screens.Network == Network.Here && screens.Server!.Port > 0, "Accesa dal pannello, sulla rete scelta");
        if (!screens.On) return;
        var hub = screens.Hub!;
        string address = screens.Server!.Address;
        _checks.That(Has(address + "/mobile") && Has(address + "/tv"), "I due indirizzi sono scritti per intero");

        // Due telefoni e una TV chiedono di entrare.
        var (mine, stranger, tv) = (new Remote.Fake(hub, Role.Phone, "a"), new Remote.Fake(hub, Role.Phone, "b"), new Remote.Fake(hub, Role.Screen, "c"));
        mine.Enter(); Step(.1);
        string sign = hub.Devices.Single().Name;
        _checks.That(Has(sign) && Has("Autorizza") && Has("Rifiuta"), $"La richiesta compare da sola nel pannello, con il suo simbolo: {sign}");
        Shot("p91-rete-richiesta");
        Click("Autorizza");
        _checks.That(hub.Devices.Single().Standing == Standing.Open && Has("collegato") && !Has("Autorizza"), "«Autorizza» autorizza quel telefono");
        stranger.Enter(); Step(.1);
        Click("Rifiuta");
        _checks.That(stranger.Closed && !mine.Closed && hub.Devices.Length == 1, "«Rifiuta» chiude solo l'altro");
        tv.Enter(); Step(.1);
        _checks.That(!Has("Autorizza"), "Una TV non si autorizza dal PC: solo dal telefono");
        var screen = hub.Devices.Single(d => d.Role == Role.Screen);
        mine.Say("answer", $"\"target\":\"{screen.Id}\",\"ok\":true");
        tv.Say("able", "\"ok\":true,\"w\":1920,\"h\":1080,\"screenW\":1920,\"screenH\":1080");
        mine.Say("show", $"\"target\":\"{screen.Id}\"");
        Step(.1);
        _checks.That(Has("pronta"), "Associata dal telefono, nel pannello risulta «pronta»");

        Click("Avvia la simulazione"); Step(.3);
        _checks.That(screens.Simulation != null && hub.State == SceneState.Playing && Look("Ferma la simulazione") != null, "La simulazione parte dal pannello e si può fermare");
        tv.Say("loaded", "\"revision\":" + Remote.Of(tv.Last("scene"), "revision") + ",\"ok\":true"); Step(.3);
        _checks.That(hub.Displaying && Has("in visualizzazione"), "La TV risulta «in visualizzazione»");
        Wheel(200); Shot("p92-rete-in-uso"); Wheel(-60); Shot("p93-rete-in-fondo");

        // Sospensione.
        _checks.That(!screens.HoldsAwake, "Tenere acceso il PC è una scelta: da solo non lo fa");
        Click("Non sospendere il PC da solo"); Step(.3);
        _checks.That(screens.HoldsAwake, "Acceso l'interruttore mentre una TV mostra il testo, la richiesta è attiva");
        Click("Non sospendere il PC da solo"); Step(.2);
        _checks.That(!screens.HoldsAwake, "Spento, è rilasciata subito");
        Click("Ferma la simulazione"); Step(.2);
        _checks.That(screens.Simulation == null && hub.State == SceneState.None, "Ferma la simulazione: nessuna scena");

        // Un brano della libreria resta sul PC, e il pannello lo dice. Quello di prova, invece, esce.
        _app.OpenAudio(audio); Step(1);
        _checks.That(hub.State == SceneState.Playing, "Aperto il brano di prova, è lui la sorgente");

        Click("Togli l'autorizzazione a " + screen.Name); Step(.1);
        _checks.That(tv.Closed && !mine.Closed && hub.Devices.Length == 1, "Tolta l'autorizzazione alla TV, il telefono resta");
        Click("Schermi in rete locale"); Step(.2);
        _checks.That(!screens.On && mine.Closed && Has("Schermi in rete locale") && !Has("Indirizzi"), "Spenta dal pannello: saluta tutti e chiude");
    }
}