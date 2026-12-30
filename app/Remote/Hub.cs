using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Strofa.Remote;

enum Role { Phone, Screen }

/// <summary>A che punto è un dispositivo.</summary>
/// <remarks>Associata ma con la pagina chiusa è <see cref="Closed"/>: non è disponibile.</remarks>
enum Standing { Asking, Expired, Closed, Open, Ready, Showing }

/// <summary>Un collegamento aperto. Nessuno dei due metodi aspetta: chi è lento non rallenta gli altri.</summary>
interface ILink
{
    void Send(byte[] message);
    void Close();
}

/// <summary>Ciò che il pannello mostra di un dispositivo.</summary>
readonly record struct DeviceView(string Id, Role Role, string Name, Symbol Symbol, Standing Standing);

/// <param name="Request">Secondi di validità di una richiesta di associazione.</param>
/// <param name="Rounds">Quante richieste mostra una TV, una dopo l'altra, prima di smettere.</param>
/// <param name="Trust">Secondi di validità di un'autorizzazione.</param>
sealed record Terms(double Request = 120, int Rounds = 5, double Trust = 12 * 3600);

/// <summary>
/// Chi è collegato, che cosa può fare e che cosa riceve. Non conosce la rete né l'audio, quindi si prova con un orologio finto.
/// Tutto resta in memoria: spenta la funzione, non rimane nessuna autorizzazione.
/// </summary>
sealed class Hub(Func<double> now, Action nudge, Terms terms)
{
    const int MostAsking = 8, MostTrusted = 16;
    /// <summary>Secondi di scarto oltre i quali la posizione non è quella prevista: qualcuno l'ha spostata.</summary>
    const double Jump = .03, Nudge = .004;
    const double Smallest = .6, Largest = 1.8, MostTrim = 500;

    sealed class Device
    {
        public required Role Role;
        public required string Secret, Kind;
        public string Id = NewId();
        public Symbol Symbol;
        public bool Trusted, Expired, Ready, Chosen, Loaded, Stale, Preview;
        public double Until, Trim;
        public int Round, W, H, ScreenW, ScreenH;
        public ILink? Link;

        public string Name => $"{Kind} · {Symbol.Name}";
        public Standing Standing => !Trusted ? Expired ? Standing.Expired : Standing.Asking : Link == null ? Standing.Closed : Role == Role.Screen && Chosen && Loaded ? Standing.Showing : Ready ? Standing.Ready : Standing.Open;
        /// <summary>Vero se deve ricevere la scena. Prima deve averlo chiesto, cioè avere già confrontato il proprio orologio con quello del PC.</summary>
        public bool Watching => Trusted && Link != null && (Role == Role.Phone ? Preview : Chosen && Ready);
    }

    readonly Lock _gate = new();
    readonly List<Device> _devices = [];
    readonly double _started = now();
    long _seq, _revision, _occurrence;
    double _size = 1;
    Moment _moment;                                       // l'ultimo riferimento: da qui le pagine calcolano la posizione
    double _beatAt, _checkAt;
    int _checks;
    bool _look, _news;                                    // dimensione cambiata; elenco o stato cambiati

    public string Session { get; } = NewId();
    public double Size { get { lock (_gate) return _size; } }
    public SceneState State { get { lock (_gate) return _moment.State; } }
    /// <summary>Vero se almeno una TV sta mostrando la scena adesso.</summary>
    public bool Displaying { get { lock (_gate) return _devices.Exists(d => d.Standing == Standing.Showing); } }
    public DeviceView[] Devices { get { lock (_gate) return [.. _devices.Select(d => new DeviceView(d.Id, d.Role, d.Name, d.Symbol, d.Standing))]; } }

    static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
    /// <summary>Di una credenziale si conserva solo l'impronta.</summary>
    static string Print(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret)));
    double Ms(double at) => Math.Round((at - _started) * 1000, 1);

    // ------------------------------------------------------------ collegamenti

    /// <summary>Una pagina si collega. Falso se ci sono già troppe richieste in attesa.</summary>
    public bool Enter(Role role, string secret, string kind, ILink link)
    {
        lock (_gate)
        {
            Expire(now());                                   // chi è scaduto non rientra, anche se il thread che pubblica dorme
            var print = Print(secret);
            var device = _devices.Find(d => d.Role == role && d.Secret == print);
            if (device == null)
            {
                if (_devices.Count(d => !d.Trusted) >= MostAsking) return false;
                device = new() { Role = role, Secret = print, Kind = kind };
                _devices.Add(device);
                Ask(device);
            }
            else if (device.Link != null) Finish(device.Link, "replaced");
            (device.Link, device.Ready, device.Loaded, device.Preview, device.Stale) = (link, false, false, false, true);
            Greet(device);
            News();
        }
        return true;
    }

    public void Leave(ILink link)
    {
        lock (_gate)
        {
            if (Of(link) is not { } device) return;
            (device.Link, device.Ready, device.Loaded) = (null, false, false);
            if (!device.Trusted) _devices.Remove(device);    // il suo simbolo non è più su nessuno schermo
            News();
        }
    }

    Device? Of(ILink link) => _devices.Find(d => d.Link == link);

    /// <summary>Una richiesta nuova, con un simbolo che in questo momento non ha nessun altro. Quella di prima non vale più.</summary>
    void Ask(Device device)
    {
        int first = RandomNumberGenerator.GetInt32(Symbol.Count);
        var symbol = Enumerable.Range(0, Symbol.Count).Select(i => Symbol.At(first + i)).First(s => !_devices.Exists(d => d.Symbol == s));
        (device.Id, device.Symbol, device.Until, device.Expired) = (NewId(), symbol, now() + terms.Request, false);
        device.Round++;
    }

    void Greet(Device device) => device.Link?.Send(JsonSerializer.SerializeToUtf8Bytes(new WireHello(Protocol.Version, "hello", Session, ++_seq,
        device.Trusted ? "trusted" : device.Expired ? "expired" : "asking", device.Trusted || !device.Expired ? device.Symbol.Wire : null), WireJson.Default.WireHello));

    static void Finish(ILink link, string why)
    {
        link.Send(JsonSerializer.SerializeToUtf8Bytes(new WireEnd(Protocol.Version, "end", why), WireJson.Default.WireEnd));
        link.Close();
    }

    void Remove(Device device, string why)
    {
        _devices.Remove(device);
        if (device.Link != null) Finish(device.Link, why);
        News();
    }

    void Trust(Device device)
    {
        (device.Trusted, device.Until, device.Stale) = (true, now() + terms.Trust, true);
        Greet(device);
        News();
    }

    /// <summary>C'è qualcosa da dire: lo dice il prossimo <see cref="Step"/>, che parte subito.</summary>
    void News() { _news = true; nudge(); }

    /// <summary>Chi spegne la funzione avvisa tutti, così gli schermi si oscurano subito.</summary>
    public void Shut() { lock (_gate) { foreach (var device in _devices.ToArray()) Remove(device, "off"); } }

    // ------------------------------------------------------------ comandi

    /// <summary>La risposta data sul PC alla richiesta di un telefono. Una TV si autorizza solo da un telefono.</summary>
    /// <param name="id">Vale per una sola richiesta: dopo una risposta o la scadenza non corrisponde più a nulla.</param>
    public bool AnswerPhone(string id, bool ok) { lock (_gate) return Answer(Role.Phone, id, ok); }

    bool Answer(Role role, string? id, bool ok)
    {
        if (_devices.Find(d => d.Role == role && d.Id == id) is not { Trusted: false, Expired: false } device || now() >= device.Until) return false;
        if (ok && _devices.Count(d => d.Trusted) >= MostTrusted) return false;
        if (ok) Trust(device); else Remove(device, "refused");
        return true;
    }

    /// <summary>Toglie l'autorizzazione a un dispositivo, dal PC.</summary>
    public void Revoke(string id) { lock (_gate) if (_devices.Find(d => d.Id == id) is { } device) Remove(device, "revoked"); }

    /// <summary>Un messaggio da una pagina. Falso se non è valido o non è permesso: chi l'ha mandato va scollegato.</summary>
    public bool Receive(ILink link, ReadOnlySpan<byte> message)
    {
        double at = now();
        Request? request;
        try { request = JsonSerializer.Deserialize(message, WireJson.Default.Request); }
        catch (JsonException) { return false; }
        if (request?.V != Protocol.Version) return false;
        lock (_gate)
        {
            Expire(at);
            if (Of(link) is not { } device) return true;     // sostituito o revocato un attimo fa: non è colpa sua, e non ha più effetto
            // Chiunque può chiedere se il PC c'è ancora: la risposta è solo l'ora del programma.
            if (request.Type == "ping")
            {
                link.Send(JsonSerializer.SerializeToUtf8Bytes(new WirePong(Protocol.Version, "pong", request.Id, Ms(at)), WireJson.Default.WirePong));
                return true;
            }
            if (!device.Trusted) return request.Type == "again" && Again(device);
            if (!(device.Role == Role.Screen ? FromScreen(device, request) : FromPhone(device, request))) return false;
            News();
            return true;
        }
    }

    /// <summary>Un telefono la cui richiesta è scaduta ne chiede un'altra.</summary>
    bool Again(Device device)
    {
        if (device.Role != Role.Phone || !device.Expired) return false;
        Ask(device);
        Greet(device);
        News();
        return true;
    }

    /// <summary>Uno schermo può dire soltanto che cosa sa fare e se ha caricato la scena.</summary>
    static bool FromScreen(Device device, Request r)
    {
        switch (r.Type)
        {
            case "able":
                static int Pixels(int value) => Math.Clamp(value, 0, 16384);
                (device.W, device.H, device.ScreenW, device.ScreenH) = (Pixels(r.W), Pixels(r.H), Pixels(r.ScreenW), Pixels(r.ScreenH));
                if (r.Ok && !device.Ready) device.Stale = true;
                device.Ready = r.Ok;
                return true;
            case "loaded": device.Loaded = r.Ok && device.Chosen; return true;
            default: return false;
        }
    }

    bool FromPhone(Device device, Request r)
    {
        switch (r.Type)
        {
            case "answer": Answer(Role.Screen, r.Target, r.Ok); return true;         // se nel frattempo è scaduta non succede nulla
            case "preview": (device.Preview, device.Stale) = (r.Ok, true); return true;
            case "size" when double.IsFinite(r.Value):
                double size = Math.Round(Math.Clamp(r.Value, Smallest, Largest), 2);
                if (size != _size) (_size, _look, _revision) = (size, true, _revision + 1);
                return true;
            case "show" or "stop" or "trim" or "revoke": break;
            default: return false;
        }
        if (_devices.Find(d => d is { Role: Role.Screen, Trusted: true } && d.Id == r.Target) is not { } screen) return true;    // appena revocato da un altro
        switch (r.Type)
        {
            case "show": (screen.Chosen, screen.Stale) = (true, true); break;
            case "stop":
                (screen.Chosen, screen.Loaded) = (false, false);
                screen.Link?.Send(JsonSerializer.SerializeToUtf8Bytes(new WireDark(Protocol.Version, "dark", Session, ++_seq), WireJson.Default.WireDark));
                break;
            case "trim" when double.IsFinite(r.Value): (screen.Trim, screen.Stale) = (Math.Round(Math.Clamp(r.Value, -MostTrim, MostTrim)), true); break;
            case "trim": return false;
            default: Remove(screen, "revoked"); break;
        }
        return true;
    }

    // ------------------------------------------------------------ pubblicazione

    /// <summary>Manda a ciascuno ciò che gli manca e dice tra quanti secondi va richiamato; <see cref="double.MaxValue"/> se non serve.</summary>
    /// <param name="moment">Letto un attimo fa: contiene il proprio istante, quindi un ritardo qui non sposta il testo.</param>
    public double Step(Moment moment)
    {
        lock (_gate)
        {
            double t = now();
            Expire(t);
            var last = _moment;
            bool fresh = !ReferenceEquals(moment.Listen, last.Listen) || !ReferenceEquals(moment.Piece, last.Piece);
            if (!ReferenceEquals(moment.Listen, last.Listen)) _occurrence++;
            if (fresh) _revision++;
            bool stated = moment.State != last.State || moment.Blocked != last.Blocked;
            if (fresh || stated) _news = true;

            double off = moment.Position - (last.State == SceneState.Playing ? last.Position + moment.At - last.At : last.Position);
            bool changed = fresh || stated || _look || Math.Abs(off) > Jump;
            // Il clock di un'uscita audio appena aperta impiega qualche decimo ad assestarsi: si ricontrolla poco dopo.
            if (changed) (_checks, _checkAt) = (3, t + .1);
            bool check = _checks > 0 && t >= _checkAt;
            if (check) (_checks, _checkAt) = (_checks - 1, t + .3);

            var watching = _devices.FindAll(d => d.Watching);
            bool send = changed || t >= _beatAt || check && Math.Abs(off) > Nudge || watching.Exists(d => d.Stale);
            if (send)
            {
                (_moment, _beatAt, _look) = (moment, t + Protocol.Beat, false);
                foreach (var device in watching)
                {
                    device.Link!.Send(Scene(device, fresh || device.Stale));
                    device.Stale = false;
                }
            }
            if (_news)
            {
                _news = false;
                foreach (var phone in _devices) if (phone is { Role: Role.Phone, Trusted: true, Link: { } link }) link.Send(Status(phone));
                Changed?.Invoke();
            }
            double next = watching.Count == 0 ? double.MaxValue : _checks > 0 ? Math.Min(_checkAt, _beatAt) : _beatAt;
            foreach (var device in _devices) if (!device.Expired) next = Math.Min(next, device.Until);
            return next == double.MaxValue ? next : Math.Max(.001, next - t);
        }
    }

    /// <summary>L'elenco dei dispositivi o lo stato sono cambiati. Arriva da un altro thread.</summary>
    public event Action? Changed;

    byte[] Scene(Device device, bool full)
    {
        var (m, piece) = (_moment, full ? _moment.Piece : null);
        return JsonSerializer.SerializeToUtf8Bytes(new WireScene(Protocol.Version, full ? "scene" : "tick", Session, ++_seq, _revision, _occurrence, m.State, Math.Round(m.Position * 1000, 1), Ms(m.At), 1, _size, device.Trim,
            piece?.Title, piece?.Artist, piece?.Label, piece?.Calm, piece?.Wire), WireJson.Default.WireScene);
    }

    byte[] Status(Device phone) => JsonSerializer.SerializeToUtf8Bytes(new WireStatus(Protocol.Version, "status", Session, ++_seq, _moment.State, _moment.Piece?.Title, _moment.Piece?.Artist, _moment.Piece?.Label, _moment.Blocked, _size, phone.Preview,
        [.. _devices.Where(d => d is { Role: Role.Screen, Trusted: true }).Select(d => new WireScreen(d.Id, d.Name, d.Symbol.Wire, d.Standing.ToString().ToLowerInvariant(), d.Chosen, d.W, d.H, d.ScreenW, d.ScreenH, d.Trim))],
        [.. _devices.Where(d => d is { Role: Role.Screen, Trusted: false, Expired: false }).Select(d => new WireAsk(d.Id, d.Name, d.Symbol.Wire))]), WireJson.Default.WireStatus);

    void Expire(double t)
    {
        foreach (var device in _devices.ToArray())
        {
            if (device.Expired || t < device.Until) continue;
            if (device.Trusted) { Remove(device, "expired"); continue; }
            // La TV non ha pulsanti: mostra da sola un simbolo nuovo, ma non per sempre. Il telefono aspetta che lo si chieda.
            if (device.Role == Role.Screen && device.Round < terms.Rounds) Ask(device); else device.Expired = true;
            Greet(device);
            _news = true;
        }
    }
}