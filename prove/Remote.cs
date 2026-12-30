using System.Text;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Remote;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Schermi in rete locale: regole, server e programma. Tutto passa dal solo indirizzo di questo PC.</summary>
static partial class Remote
{
    public static int Run(int part, string example)
    {
        var parts = new Func<Checks, Task>[] { c => { Rules(c); Timeline(c); return Task.CompletedTask; }, Wire, c => { Program(c, example); return Task.CompletedTask; } };
        int failed = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            if (part != 0 && part != i + 1) continue;
            var checks = new Checks();
            parts[i](checks).GetAwaiter().GetResult();
            failed += checks.Result();
        }
        return failed;
    }

    // ------------------------------------------------------------ un dispositivo finto

    /// <summary>Conserva ciò che riceve, come farebbe una pagina.</summary>
    internal sealed class Fake(Hub hub, Role role, string secret) : ILink
    {
        public readonly List<JsonElement> Got = [];
        public bool Closed;
        public void Send(byte[] message) { using var d = JsonDocument.Parse(message); Got.Add(d.RootElement.Clone()); }
        public void Close() => Closed = true;

        public bool Enter() => hub.Enter(role, secret, role == Role.Phone ? "iPhone" : "TV", this);
        public bool Say(string json) => hub.Receive(this, Encoding.UTF8.GetBytes(json));
        public bool Say(string type, string rest) => Say($"{{\"v\":1,\"type\":\"{type}\"{(rest.Length > 0 ? "," + rest : "")}}}");
        public JsonElement? Last(string type) => Got.FindLast(m => Type(m) == type) is { ValueKind: not JsonValueKind.Undefined } m ? m : null;
        public int Count(string type) => Got.Count(m => Type(m) == type);
    }
    static string Type(JsonElement m) => m.GetProperty("type").GetString()!;
    internal static string Of(JsonElement? m, string name) => m?.GetProperty(name).ToString() ?? "";
    static double Num(JsonElement? m, string name) => m?.GetProperty(name).GetDouble() ?? double.NaN;

    static double _time;

    /// <summary>Un telefono già autorizzato e pronto.</summary>
    static Fake Phone(Hub hub, string secret = "telefono")
    {
        var phone = new Fake(hub, Role.Phone, secret);
        phone.Enter();
        hub.AnswerPhone(hub.Devices.First(d => d.Role == Role.Phone && d.Standing == Standing.Asking).Id, true);
        return phone;
    }

    /// <summary>Una TV associata dal telefono e pronta. Restituisce anche il suo nome pubblico.</summary>
    static (Fake Tv, string Id) Screen(Hub hub, Fake phone, string secret)
    {
        var tv = new Fake(hub, Role.Screen, secret);
        tv.Enter();
        string id = hub.Devices.First(d => d.Role == Role.Screen && d.Standing == Standing.Asking).Id;
        phone.Say("answer", $"\"target\":\"{id}\",\"ok\":true");
        tv.Say("able", "\"ok\":true,\"w\":1920,\"h\":1080");
        return (tv, id);
    }

    static Piece Piece(string word) => new(word, "Prova", null, Lrc.Parse($"[00:01.00]{word} uno\n[00:05.00]{word} due").Lines, false);

    // ------------------------------------------------------------ chi può fare che cosa

    static void Rules(Checks c)
    {
        _time = 100;
        int nudges = 0;
        var hub = new Hub(() => _time, () => nudges++, new(60, 3, 3600));
        var piece = Piece("Canto");
        object listen = new();
        Moment Playing() => new(piece, listen, _time - 100, SceneState.Playing, _time);
        Standing Where(string id) => hub.Devices.First(d => d.Id == id).Standing;

        // Il telefono si autorizza dal PC.
        var phone = new Fake(hub, Role.Phone, "telefono");
        phone.Enter();
        hub.Step(Playing());
        c.That(Of(phone.Last("hello"), "standing") == "asking" && phone.Got.Count == 1, "un telefono nuovo riceve solo il suo simbolo: nessun elenco e nessun brano");
        c.That(!phone.Say("show", "\"target\":\"x\"") && !phone.Say("size", "\"value\":1.5") && !phone.Say("preview", "\"ok\":true") && hub.Size == 1, "prima dell'autorizzazione ogni comando è rifiutato");
        c.That(phone.Say("ping", "\"id\":1") && phone.Got.Count == 2 && phone.Last("pong")!.Value.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(["at", "id", "type", "v"]), "può solo chiedere se il PC c'è: la risposta contiene un orario e nient'altro");
        string ask = hub.Devices[0].Id;
        c.That(phone.Last("hello")!.Value.GetProperty("symbol").GetProperty("name").GetString() == hub.Devices[0].Symbol.Name, "telefono e PC mostrano lo stesso simbolo");
        c.That(hub.AnswerPhone(ask, true) && Of(phone.Last("hello"), "standing") == "trusted", "il PC autorizza il telefono");
        c.That(!hub.AnswerPhone(ask, true) && !hub.AnswerPhone(ask, false), "la stessa richiesta non vale due volte");
        hub.Step(Playing());
        c.That(phone.Count("status") == 1 && phone.Count("scene") == 0, "l'anteprima parte solo quando il telefono la chiede");

        // Le TV si associano dal telefono.
        var (a, b) = (new Fake(hub, Role.Screen, "tv-a"), new Fake(hub, Role.Screen, "tv-b"));
        a.Enter(); b.Enter();
        hub.Step(Playing());
        var asks = phone.Last("status")!.Value.GetProperty("asks").EnumerateArray().ToArray();
        c.That(asks.Length == 2 && asks[0].GetProperty("symbol").GetProperty("name").GetString() != asks[1].GetProperty("symbol").GetProperty("name").GetString(), "due TV chiedono insieme con due simboli diversi");
        string idA = Of(asks[0], "id"), idB = Of(asks[1], "id");
        c.That(!hub.AnswerPhone(idA, true) && Where(idA) == Standing.Asking, "dal PC una TV non si può associare: serve il telefono");
        c.That(!a.Say("answer", $"\"target\":\"{idA}\",\"ok\":true") && Where(idA) == Standing.Asking, "una TV non può associarsi da sola");
        phone.Say("answer", $"\"target\":\"{idA}\",\"ok\":true");
        phone.Say("answer", $"\"target\":\"{idB}\",\"ok\":true");
        c.That(Where(idA) == Standing.Open && Of(a.Last("hello"), "standing") == "trusted", "associata: il ricevitore risulta aperto");
        a.Say("able", "\"ok\":true,\"w\":1920,\"h\":1080"); b.Say("able", "\"ok\":true,\"w\":3840,\"h\":2160");
        hub.Step(Playing());
        c.That(Where(idA) == Standing.Ready && a.Count("scene") == 0 && a.Got.All(m => !m.ToString().Contains("Canto")), "pronta ma non scelta: non riceve nulla del brano");

        // Scegliere, terminare e revocare riguardano un solo schermo.
        phone.Say("show", $"\"target\":\"{idA}\"");
        hub.Step(Playing());
        c.That(a.Count("scene") == 1 && b.Count("scene") == 0 && Where(idA) == Standing.Ready, "la scena va solo allo schermo scelto, che risulta in visualizzazione solo dopo averla caricata");
        a.Say("loaded", "\"ok\":true,\"revision\":1");
        c.That(Where(idA) == Standing.Showing && hub.Displaying, "caricata: in visualizzazione");
        phone.Say("show", $"\"target\":\"{idB}\""); hub.Step(Playing()); b.Say("loaded", "\"ok\":true");
        c.That(Where(idA) == Standing.Showing && Where(idB) == Standing.Showing && a.Count("dark") == 0, "scegliere B non tocca A");
        int before = b.Got.Count;
        phone.Say("stop", $"\"target\":\"{idA}\"");
        c.That(a.Count("dark") == 1 && Where(idA) == Standing.Ready && Where(idB) == Standing.Showing && b.Got.Count == before, "terminare su A oscura A e basta");
        phone.Say("trim", $"\"target\":\"{idB}\",\"value\":80");
        hub.Step(Playing());
        phone.Say("show", $"\"target\":\"{idA}\""); hub.Step(Playing()); a.Say("loaded", "\"ok\":true");
        c.That(Num(b.Last("scene"), "trim") == 80 && Num(a.Last("scene"), "trim") == 0 && Math.Abs(Num(b.Last("scene"), "position") - Num(a.Last("scene"), "position")) < .2, "la calibrazione di B resta di B e non entra nella posizione");
        phone.Say("trim", $"\"target\":\"{idB}\",\"value\":99999"); hub.Step(Playing());
        c.That(Num(b.Last("scene"), "trim") == 500, "la calibrazione ha un limite");

        // Comandi mandati fuori dall'interfaccia.
        foreach (var (type, rest) in new[] { ("size", "\"value\":1.4"), ("stop", $"\"target\":\"{idB}\""), ("revoke", $"\"target\":\"{idB}\""), ("show", $"\"target\":\"{idB}\""), ("trim", $"\"target\":\"{idB}\",\"value\":10"), ("preview", "\"ok\":true"), ("play", ""), ("seek", "\"value\":10") })
            c.That(!a.Say(type, rest) && hub.Size == 1 && Where(idB) == Standing.Showing, $"la TV non può mandare \"{type}\"");
        c.That(!phone.Say("seek", "\"value\":10") && !phone.Say("play", "") && !phone.Say("open", "\"target\":\"C:/x\""), "neppure il telefono può comandare il lettore");
        c.That(!phone.Say("{\"v\":1,\"type\":\"size\",\"value\":1.2,\"altro\":1}") && !phone.Say("{\"v\":2,\"type\":\"size\",\"value\":1.2}") && !phone.Say("non json") && !phone.Say("[]") && !phone.Say("null") && !phone.Say("{\"v\":1,\"type\":null}") && !phone.Say("{\"v\":1,\"type\":\"size\",\"value\":\"NaN\"}") && hub.Size == 1, "campi sconosciuti, altra versione e messaggi rotti sono rifiutati");

        // Dimensione del testo: un aggiornamento, non un riavvio.
        long scenes = a.Count("scene");
        double revision = Num(a.Last("tick") ?? a.Last("scene"), "revision");
        phone.Say("size", "\"value\":1.4"); hub.Step(Playing());
        c.That(Num(a.Last("tick"), "size") == 1.4 && Num(a.Last("tick"), "revision") > revision && a.Count("scene") == scenes, "la dimensione arriva con una revisione nuova, senza rimandare il testo");
        phone.Say("size", "\"value\":50"); c.That(hub.Size == 1.8, "e resta entro i limiti");

        // Pagina chiusa e riaperta.
        hub.Leave(a); hub.Step(Playing());
        c.That(Where(idA) == Standing.Closed && phone.Last("status")!.Value.GetProperty("screens").EnumerateArray().Any(x => Of(x, "status") == "closed" && x.GetProperty("chosen").GetBoolean()), "pagina chiusa: associata ma non disponibile");
        var again = new Fake(hub, Role.Screen, "tv-a");
        again.Enter(); hub.Step(Playing());
        c.That(Of(again.Last("hello"), "standing") == "trusted" && again.Count("scene") == 0, "riaperta: è ancora associata, e aspetta di aver regolato l'orologio");
        again.Say("able", "\"ok\":true"); hub.Step(Playing());
        c.That(again.Count("scene") == 1 && Math.Abs(Num(again.Last("scene"), "position") - (_time - 100) * 1000) < 1, "poi riceve da sola lo stato completo di adesso");
        var twin = new Fake(hub, Role.Screen, "tv-a");
        twin.Enter();
        c.That(again.Closed && Of(again.Last("end"), "why") == "replaced", "la stessa TV in due pagine: vale l'ultima");

        // Revoca.
        phone.Say("revoke", $"\"target\":\"{idA}\"");
        c.That(twin.Closed && Of(twin.Last("end"), "why") == "revoked" && hub.Devices.All(d => d.Id != idA) && Where(idB) == Standing.Showing, "revocare A la scollega subito e non tocca B");
        int late = twin.Got.Count;
        c.That(twin.Say("able", "\"ok\":true") && hub.Step(Playing()) > 0 && twin.Got.Count == late, "un messaggio in ritardo della TV revocata non ha effetto");
        var back = new Fake(hub, Role.Screen, "tv-a"); back.Enter(); hub.Step(Playing());
        c.That(Of(back.Last("hello"), "standing") == "asking" && back.Count("scene") == 0, "la credenziale revocata non riapre nulla: si ricomincia da una richiesta");
        phone.Say("answer", $"\"target\":\"{hub.Devices.First(d => d.Standing == Standing.Asking).Id}\",\"ok\":false");
        c.That(back.Closed && Of(back.Last("end"), "why") == "refused", "simbolo rifiutato: la TV resta fuori");
        hub.Revoke(hub.Devices.First(d => d.Role == Role.Phone).Id); hub.Step(Playing());
        c.That(phone.Closed && Where(idB) == Standing.Showing, "revocato il telefono, la TV continua");
        double seen = b.Got.Count; _time += 2.1; hub.Step(Playing());
        c.That(b.Got.Count == seen + 1, "e senza telefoni riceve ancora le correzioni");

        // Scadenze.
        var slow = new Fake(hub, Role.Phone, "lento"); slow.Enter();
        string old = hub.Devices.First(d => d.Role == Role.Phone).Id;
        _time += 61; hub.Step(Playing());
        c.That(Of(slow.Last("hello"), "standing") == "expired" && !hub.AnswerPhone(old, true), "una richiesta scaduta non si può più accettare");
        c.That(slow.Say("again", "") && Of(slow.Last("hello"), "standing") == "asking" && hub.Devices.First(d => d.Role == Role.Phone).Id != old, "il telefono ne chiede un'altra, con un altro numero");
        hub.AnswerPhone(hub.Devices.First(d => d.Role == Role.Phone).Id, true);
        var wait = new Fake(hub, Role.Screen, "tv-c"); wait.Enter();
        string first = hub.Devices.First(d => d.Standing == Standing.Asking).Id;
        _time += 61; hub.Step(Playing());
        c.That(wait.Count("hello") == 2 && Of(wait.Last("hello"), "standing") == "asking", "la TV, che non ha pulsanti, mostra da sola un simbolo nuovo");
        slow.Say("answer", $"\"target\":\"{first}\",\"ok\":true");
        c.That(hub.Devices.All(d => d.Symbol.Name != "" && !(d.Standing == Standing.Open && d.Id == first)), "confermare il simbolo di prima non associa niente");
        _time += 61; hub.Step(Playing()); _time += 61; hub.Step(Playing());
        c.That(Of(wait.Last("hello"), "standing") == "expired" && !wait.Last("hello")!.Value.TryGetProperty("symbol", out _), "dopo qualche tentativo smette");
        _time += 3700; hub.Step(Playing());
        c.That(b.Closed && Of(b.Last("end"), "why") == "expired" && slow.Closed, "anche le autorizzazioni scadono");

        // La scadenza vale anche se il thread che pubblica sta ancora dormendo.
        var overdue = new Fake(hub, Role.Phone, "tardi");
        overdue.Enter(); hub.AnswerPhone(hub.Devices.Single(d => d.Role == Role.Phone && d.Standing == Standing.Asking).Id, true);
        double sizeBefore = hub.Size;
        _time += 3601;
        overdue.Say("size", "\"value\":1.7");
        c.That(hub.Size == sizeBefore && overdue.Closed, "un telefono scaduto non comanda più, anche se nessuno ha ancora fatto pulizia");
        overdue = new Fake(hub, Role.Phone, "tardi bis");
        overdue.Enter(); hub.AnswerPhone(hub.Devices.Single(d => d.Role == Role.Phone && d.Standing == Standing.Asking).Id, true);
        hub.Leave(overdue);
        _time += 3601;
        overdue = new Fake(hub, Role.Phone, "tardi bis");
        overdue.Enter();
        c.That(LocalScreens.Rest(12 * 3600) is > 0 and <= 3600_000 && LocalScreens.Rest(double.MaxValue) == Timeout.Infinite && LocalScreens.Rest(.5) == 500, "una scadenza lontana non fa dormire per sempre");
        c.That(Of(overdue.Last("hello"), "standing") == "asking", "e chi rientra dopo la scadenza deve chiedere di nuovo");

        // Troppe richieste, spegnimento.
        var crowd = Enumerable.Range(0, 12).Select(i => new Fake(hub, Role.Screen, "folla" + i)).ToArray();
        c.That(crowd.Count(f => f.Enter()) <= 8, "le richieste in attesa hanno un numero massimo");
        hub.Shut();
        c.That(hub.Devices.Length == 0 && crowd.Take(3).All(f => f.Closed && Of(f.Last("end"), "why") == "off"), "spegnere scollega tutti e non lascia autorizzazioni");
        c.That(Enumerable.Range(0, Symbol.Count).Select(i => Symbol.At(i).Name).Distinct().Count() == Symbol.Count, $"i {Symbol.Count} simboli sono tutti diversi");
    }

    // ------------------------------------------------------------ tempi

    static void Timeline(Checks c)
    {
        _time = 500;
        var hub = new Hub(() => _time, () => { }, new());
        var (pieceA, pieceB) = (Piece("Alfa"), Piece("Beta"));
        object listen = new();
        c.That(hub.Step(new(pieceA, listen, 0, SceneState.Playing, _time)) == double.MaxValue, "senza nessuno collegato non c'è nulla da fare, neppure con la musica");
        var phone = Phone(hub);
        var (tv, id) = Screen(hub, phone, "tv");
        phone.Say("show", $"\"target\":\"{id}\"");
        _time = 512.345;
        double next = hub.Step(new(pieceA, listen, 12.345, SceneState.Playing, _time));
        var scene = tv.Last("scene");
        c.That(Num(scene, "position") == 12345 && Num(scene, "at") == 12345 && Num(scene, "rate") == 1 && Of(scene, "state") == "Playing" && scene!.Value.GetProperty("lines").GetArrayLength() == 2, "chi entra a metà riceve testo, posizione e istante a cui si riferisce");
        c.That(new[] { "v", "session", "occurrence", "revision", "seq", "position", "at", "rate", "state" }.All(n => scene!.Value.TryGetProperty(n, out _)), "il messaggio ha versione, sessione, ascolto, revisione, numero, posizione, istante, velocità e stato");

        // Riproduzione regolare: solo correzioni, una al secondo.
        int count = tv.Got.Count;
        double until = _time + 10, start = _time;
        while (_time < until) { _time += Math.Min(next, until - _time) + 1e-6; next = hub.Step(new(pieceA, listen, 12.345 + _time - start, SceneState.Playing, _time)); }
        c.That(tv.Got.Count - count is >= 9 and <= 11 && tv.Count("scene") == 1, $"in dieci secondi tranquilli {tv.Got.Count - count} correzioni leggere, senza rimandare il testo");
        c.That(tv.Got.Zip(tv.Got.Skip(1)).All(p => !p.Second.TryGetProperty("seq", out var n) || !p.First.TryGetProperty("seq", out var o) || n.GetInt64() > o.GetInt64()), "i numeri progressivi crescono sempre");

        double Send(Moment m) { count = tv.Got.Count; hub.Step(m); return tv.Got.Count - count; }
        double at = 12.345 + _time - start;
        c.That(Send(new(pieceA, listen, at, SceneState.Paused, _time)) == 1 && Of(tv.Last("tick"), "state") == "Paused", "la pausa parte subito");
        c.That(hub.Step(new(pieceA, listen, at, SceneState.Paused, _time)) <= .11, "poco dopo un cambiamento si ricontrolla la posizione");
        _time += 3;
        c.That(Send(new(pieceA, listen, at, SceneState.Paused, _time)) == 1 && Num(tv.Last("tick"), "position") == Math.Round(at * 1000, 1), "in pausa il PC continua a farsi sentire: non è una sorgente persa");
        c.That(Send(new(pieceA, listen, at + 30, SceneState.Paused, _time)) == 1, "un salto durante la pausa parte subito");
        c.That(Send(new(pieceA, listen, at + 30, SceneState.Playing, _time)) == 1 && Of(tv.Last("tick"), "state") == "Playing", "la ripresa parte subito");
        _time += .5;
        c.That(Send(new(pieceA, listen, 2, SceneState.Playing, _time)) == 1 && Num(tv.Last("tick"), "position") == 2000, "un salto indietro parte subito");
        c.That(Send(new(pieceA, listen, 2, SceneState.Lost, _time)) == 1 && Of(tv.Last("tick"), "state") == "Lost", "la sorgente persa ha uno stato suo, diverso dalla pausa");

        // A, poi B, poi di nuovo A.
        double first = Num(tv.Last("tick"), "occurrence");
        Send(new(pieceB, new(), 0, SceneState.Playing, _time));
        double second = Num(tv.Last("scene"), "occurrence");
        bool beta = tv.Last("scene")!.Value.GetProperty("lines")[0].GetProperty("text").GetString() == "Beta uno";
        Send(new(pieceA, new(), 0, SceneState.Playing, _time));
        double third = Num(tv.Last("scene"), "occurrence");
        c.That(beta && first < second && second < third && Num(tv.Last("scene"), "position") == 0, "A, B e di nuovo A sono tre ascolti diversi, e il terzo parte da zero");
        _time += .3;
        c.That(Send(new(null, new(), 0, SceneState.None, _time, true)) == 1 && !tv.Last("scene")!.Value.TryGetProperty("lines", out _) && phone.Last("status")!.Value.GetProperty("blocked").GetBoolean() && !phone.Last("status")!.Value.TryGetProperty("title", out _), "un brano non ammesso svuota gli schermi e non viene nominato");

        // Deriva e assestamento.
        listen = new();
        Send(new(pieceA, listen, 10, SceneState.Playing, _time));
        _time += .11;
        c.That(Send(new(pieceA, listen, 10.09, SceneState.Playing, _time)) == 1, "l'audio appena partito è in ritardo di 20 ms: si corregge subito");
        _time += .31;
        c.That(Send(new(pieceA, listen, 10.40, SceneState.Playing, _time)) == 0, "se la posizione è quella prevista non si manda nulla");

        // La simulazione.
        var sim = new Simulation(1000);
        c.That(sim.Length >= 360 && sim.Parts.Length > 20 && sim.Parts.Any(p => p.State == SceneState.Lost) && sim.Parts.All(p => p.Piece.Label == "Simulazione"), $"la simulazione dura {sim.Length:0} s, ha {sim.Parts.Length - 1} eventi ed è sempre etichettata");
        c.That(sim.Parts.All(p => p.Position < p.Piece.Lines[^1].End && p.Position >= 0) && sim.At(1000 + 22).Position == 20 && sim.At(1000 + 41).Position == 67, "pausa e salti della simulazione tornano con i conti");
        c.That(sim.Parts.Select(p => p.Listen).Distinct().Count() == 1 + sim.Parts.Count(p => p.What is "scena A" or "scena B"), "ogni cambio di scena è un ascolto nuovo");
        c.That(sim.At(1000 + 391).State == SceneState.None && sim.Over(1391) && !sim.Over(1389), "alla fine si spegne da sola");
        var (sceneA, sceneB) = (sim.Parts[0].Piece, sim.Parts.First(p => p.Piece.Title == "Scena B").Piece);
        c.That(sceneA.Wire.All(l => l.Words is { Length: > 3 }) && sceneB.Wire.All(l => l.Words == null), "parole a tempo quando ci sono, altrimenti solo le frasi: i tempi stimati non si trasmettono");
    }
}