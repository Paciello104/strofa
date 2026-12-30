using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;

namespace Strofa.Remote;

/// <summary>Un'interfaccia di rete su cui si può accendere la funzione.</summary>
sealed record Network(string Name, IPAddress Address, IPAddress Mask)
{
    public static readonly Network Here = new("Solo questo PC", IPAddress.Loopback, new(new byte[] { 255, 0, 0, 0 }));

    /// <summary>Le reti private di questo PC, prima quelle che portano a un router. In fondo, per le prove, il PC da solo.</summary>
    public static List<Network> All()
    {
        var found = new List<(bool Routed, Network Network)>();
        foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var properties = card.GetIPProperties();
            bool routed = properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var unicast in properties.UnicastAddresses) if (IsPrivate(unicast.Address)) found.Add((routed, new(card.Name, unicast.Address, unicast.IPv4Mask)));
        }
        return [.. found.OrderByDescending(f => f.Routed).Select(f => f.Network), Here];
    }

    /// <summary>Gli indirizzi che i router non portano su Internet.</summary>
    public static bool IsPrivate(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is var b && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and < 32);

    /// <summary>Vero se l'altro dispositivo è sulla stessa rete: chi arriva da fuori non passa, neppure con una porta aperta sul router.</summary>
    public bool Has(IPAddress other)
    {
        if (other.IsIPv4MappedToIPv6) other = other.MapToIPv4();
        if (other.AddressFamily != AddressFamily.InterNetwork) return false;
        var (a, b, mask) = (Address.GetAddressBytes(), other.GetAddressBytes(), Mask.GetAddressBytes());
        for (int i = 0; i < 4; i++) if ((a[i] & mask[i]) != (b[i] & mask[i])) return false;
        return true;
    }
}

/// <summary>
/// Le pagine e i collegamenti, su una sola interfaccia scelta. Risponde solo a richieste GET e a WebSocket: abbastanza per due pagine,
/// senza portarsi dietro un server web intero. Non scrive nessun registro.
/// </summary>
sealed class Server : IDisposable
{
    public const int FirstPort = 47820;
    const int MostPorts = 5, LongestHead = 8192, MostOpen = 48, MostPerPeer = 16;
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    readonly Hub _hub;
    readonly Network _network;
    readonly X509Certificate2? _certificate;
    readonly HashSet<string> _hosts;                      // i soli nomi con cui ci si può rivolgere a questo server
    readonly TcpListener _listener;
    readonly CancellationTokenSource _stop = new();
    readonly ConcurrentDictionary<Link, byte> _links = [];
    readonly Dictionary<IPAddress, int> _peers = [];

    public int Port { get; }
    /// <summary>L'indirizzo in numeri e quello con il nome, che resta uguale se il router cambia i numeri.</summary>
    public string Address { get; }
    public string? Named { get; }
    public bool Secure => _certificate != null;
    /// <summary>Quanti collegamenti sono arrivati finora: zero vuol dire che forse il firewall li ferma.</summary>
    public int Arrivals { get; private set; }
    /// <summary>Dispositivi che hanno rifiutato il certificato.</summary>
    public int Distrusted { get; private set; }

    /// <param name="aliases">Altri nomi ammessi: servono alle prove, che passano da un filo che si può staccare.</param>
    public Server(Hub hub, Network network, X509Certificate2? certificate = null, int port = FirstPort, params string[] aliases)
    {
        (_hub, _network, _certificate) = (hub, network, certificate);
        (_listener, Port) = Listen(network.Address, port);
        var (scheme, host) = (Secure ? "https" : "http", Dns.GetHostName().ToLowerInvariant() + ".local");
        bool here = network == Network.Here;
        var names = certificate != null ? NamesOf(certificate) : here ? ["localhost"] : [host];
        // Con un certificato i numeri non bastano: il nome deve essere quello scritto nel certificato.
        Address = $"{scheme}://{(certificate != null ? names[0] : network.Address)}:{Port}";
        Named = certificate == null && !here ? $"{scheme}://{host}:{Port}" : null;
        _hosts = [.. names.Select(n => $"{n}:{Port}"), $"{network.Address}:{Port}", .. aliases];
        _ = Accept();
    }

    static (TcpListener, int) Listen(IPAddress address, int port)
    {
        for (int i = 0; ; i++)
        {
            var listener = new TcpListener(address, port == 0 ? 0 : port + i) { ExclusiveAddressUse = true };
            try { listener.Start(16); return (listener, ((IPEndPoint)listener.LocalEndpoint).Port); }
            catch (SocketException) when (port != 0 && i + 1 < MostPorts) { listener.Dispose(); }      // porta già usata: la successiva
        }
    }

    /// <summary>I nomi per cui vale un certificato, senza quelli con l'asterisco.</summary>
    public static string[] NamesOf(X509Certificate2 certificate) => [.. certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().SelectMany(e => e.EnumerateDnsNames()).Where(n => !n.Contains('*')).Select(n => n.ToLowerInvariant())];

    /// <summary>I certificati già installati in Windows da questo utente, validi e con la chiave. Strofa non ne conserva né password né copie.</summary>
    public static List<X509Certificate2> Certificates()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        try { store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly); } catch (CryptographicException) { return []; }
        return [.. store.Certificates.Where(c => c.HasPrivateKey && c.NotBefore <= DateTime.Now && c.NotAfter > DateTime.Now && NamesOf(c).Length > 0 && c.Extensions.OfType<X509EnhancedKeyUsageExtension>().All(e => e.EnhancedKeyUsages["1.3.6.1.5.5.7.3.1"] != null))];
    }

    // ------------------------------------------------------------ collegamenti

    async Task Accept()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException) { continue; }           // chi stava arrivando ha rinunciato
            _ = Serve(client);
        }
    }

    async Task Serve(TcpClient client)
    {
        IPAddress peer;
        try { peer = ((IPEndPoint)client.Client.RemoteEndPoint!).Address; } catch (Exception error) when (error is SocketException or ObjectDisposedException) { client.Dispose(); return; }
        using (client)
        {
            if (!_network.Has(peer) || !Count(peer)) return;
            try
            {
                client.NoDelay = true;                    // un evento deve partire subito, anche se è piccolo
                Stream stream = client.GetStream();
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                patience.CancelAfter(Patience);
                if (_certificate != null) stream = await Protect(stream, patience.Token);
                await using (stream)
                {
                    Head? head;
                    try { head = await Head.Read(stream, LongestHead, patience.Token); }
                    catch (IOException) when (Secure) { Distrusted++; return; }      // con TLS 1.3 chi non si fida lo dice solo dopo la stretta di mano
                    if (head != null) await Answer(stream, head, patience);
                }
            }
            catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or ObjectDisposedException or WebSocketException or AuthenticationException) { }    // l'altro se n'è andato, o non parla come dovrebbe
            finally { lock (_peers) if (--_peers[peer] == 0) _peers.Remove(peer); }
        }
    }

    bool Count(IPAddress peer)
    {
        lock (_peers)
        {
            int open = _peers.GetValueOrDefault(peer);
            if (open >= MostPerPeer || _peers.Values.Sum() >= MostOpen) return false;
            _peers[peer] = open + 1;
            Arrivals++;
            return true;
        }
    }

    async Task<Stream> Protect(Stream stream, CancellationToken stop)
    {
        var secure = new SslStream(stream);
        try { await secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, stop); return secure; }
        catch (Exception) { Distrusted++; await secure.DisposeAsync(); throw; }
    }

    // ------------------------------------------------------------ richieste

    /// <summary>La prima parte di una richiesta HTTP.</summary>
    sealed record Head(string Method, string Path, Dictionary<string, string> Fields)
    {
        public string Field(string name) => Fields.GetValueOrDefault(name, "");

        /// <summary>Nullo se non è una richiesta che questo server capisce.</summary>
        public static async Task<Head?> Read(Stream stream, int most, CancellationToken stop)
        {
            var buffer = new byte[most];
            int length = 0, end;
            while ((end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8)) < 0)
            {
                int read = length < most ? await stream.ReadAsync(buffer.AsMemory(length), stop) : 0;
                if (read == 0) return null;
                length += read;
            }
            if (length != end + 4) return null;           // nessuna richiesta ammessa ha un contenuto
            var lines = Encoding.Latin1.GetString(buffer, 0, end).Split("\r\n");
            if (lines[0].Split(' ') is not [var method, var path, "HTTP/1.1"]) return null;
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.AsSpan(1))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0 || !fields.TryAdd(line[..colon], line[(colon + 1)..].Trim())) return null;     // un campo doppio è ambiguo
            }
            return new(method, path, fields);
        }
    }

    static readonly Dictionary<string, (string File, string Type)> Files = new()
    {
        ["/mobile"] = ("mobile.html", "text/html; charset=utf-8"), ["/mobile/pagina.js"] = ("mobile.js", "text/javascript; charset=utf-8"), ["/mobile/app.webmanifest"] = ("app.webmanifest", "application/manifest+json"),
        ["/tv"] = ("tv.html", "text/html; charset=utf-8"), ["/tv/pagina.js"] = ("tv.js", "text/javascript; charset=utf-8"),
        ["/comune/strofa.js"] = ("strofa.js", "text/javascript; charset=utf-8"), ["/comune/strofa.css"] = ("strofa.css", "text/css; charset=utf-8"), ["/comune/icona.png"] = ("Strofa.ico", "image/png"),
    };

    async Task Answer(Stream stream, Head head, CancellationTokenSource patience)
    {
        var stop = patience.Token;
        var host = head.Field("Host").ToLowerInvariant();
        // Un nome sconosciuto può essere una pagina qualsiasi che ha fatto puntare il proprio dominio a questo PC.
        if (!_hosts.Contains(host)) { await Reply(stream, 421, stop); return; }
        if (head.Method != "GET") { await Reply(stream, 405, stop); return; }
        var path = head.Path.Split('?')[0];
        Role? role = path == "/mobile" || path.StartsWith("/mobile/", StringComparison.Ordinal) ? Role.Phone : path == "/tv" || path.StartsWith("/tv/", StringComparison.Ordinal) ? Role.Screen : null;
        var (area, cookie) = role == Role.Phone ? ("/mobile", "strofa-telefono") : ("/tv", "strofa-tv");
        var secret = role == null ? null : Secret(head.Field("Cookie"), cookie);

        if (path is "/mobile/ws" or "/tv/ws")
        {
            if (secret == null) { await Reply(stream, 401, stop); return; }
            // Senza questo controllo un sito aperto sul telefono potrebbe collegarsi usando le sue credenziali.
            if (head.Field("Origin").ToLowerInvariant() != $"{(Secure ? "https" : "http")}://{host}") { await Reply(stream, 403, stop); return; }
            await Upgrade(stream, head, role!.Value, secret, patience);
            return;
        }
        // La credenziale nasce qui e resta nel cookie: la pagina stessa non può leggerla e nell'indirizzo non compare mai.
        string? issue = role == null || secret != null ? null : $"{cookie}={Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}; Path={area}; Max-Age=43200; HttpOnly; SameSite=Strict{(Secure ? "; Secure" : "")}";
        if (path is "/mobile/presente" or "/tv/presente") await Reply(stream, 204, stop, cookie: issue);
        else if (path is "/" or "/mobile/" or "/tv/") await Reply(stream, 302, stop, location: path == "/tv/" ? "/tv" : "/mobile");
        else if (Files.TryGetValue(path, out var file)) await Reply(stream, 200, stop, Content(file.File), file.Type, issue, policy: $"connect-src 'self' {(Secure ? "wss" : "ws")}://{host}");
        else await Reply(stream, 404, stop);
    }

    /// <summary>La credenziale nel cookie, se ha la forma di quelle che dà questo server.</summary>
    static string? Secret(string cookies, string name) => cookies.Split(';', StringSplitOptions.TrimEntries).Select(c => c.Split('=', 2)).FirstOrDefault(c => c[0] == name) is [_, { Length: 64 } value] && value.All(char.IsAsciiHexDigitLower) ? value : null;

    static readonly ConcurrentDictionary<string, byte[]> Contents = [];
    static byte[] Content(string file) => Contents.GetOrAdd(file, name =>
    {
        using var stream = typeof(Server).Assembly.GetManifestResourceStream("rete/" + name)!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (!name.EndsWith(".ico", StringComparison.Ordinal)) return bytes;
        int last = 6 + 16 * (bytes[4] - 1);               // l'ultima immagine dell'icona è un PNG di 256 pixel
        return bytes.AsSpan(BitConverter.ToInt32(bytes, last + 12), BitConverter.ToInt32(bytes, last + 8)).ToArray();
    });

    static async Task Reply(Stream stream, int status, CancellationToken stop, byte[]? body = null, string? type = null, string? cookie = null, string? location = null, string? policy = null)
    {
        string reason = status switch { 200 => "OK", 204 => "No Content", 302 => "Found", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", 421 => "Misdirected Request", 426 => "Upgrade Required", _ => "Service Unavailable" };
        var head = new StringBuilder($"HTTP/1.1 {status} {reason}\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n");
        if (status != 204) head.Append($"Content-Length: {body?.Length ?? 0}\r\n");
        if (type != null) head.Append($"Content-Type: {type}\r\nContent-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; {policy}\r\n");
        if (cookie != null) head.Append($"Set-Cookie: {cookie}\r\n");
        if (location != null) head.Append($"Location: {location}\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.Append("\r\n").ToString()), stop);
        if (body != null) await stream.WriteAsync(body, stop);
        await stream.FlushAsync(stop);
    }

    async Task Upgrade(Stream stream, Head head, Role role, string secret, CancellationTokenSource patience)
    {
        var key = head.Field("Sec-WebSocket-Key");
        if (!head.Field("Upgrade").Equals("websocket", StringComparison.OrdinalIgnoreCase) || head.Field("Sec-WebSocket-Version") != "13" || key.Length != 24) { await Reply(stream, 426, patience.Token); return; }
        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), patience.Token);
        await stream.FlushAsync(patience.Token);
        patience.CancelAfter(Timeout.Infinite);
        // Il segnale periodico scopre una pagina sparita senza salutare, per esempio perché il Wi-Fi è caduto.
        using var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(5), KeepAliveTimeout = TimeSpan.FromSeconds(8) });
        var link = new Link(socket);
        _links[link] = 0;
        try
        {
            if (_hub.Enter(role, secret, Kind(head.Field("User-Agent"), role), link)) await link.Run(m => _hub.Receive(link, m), _stop.Token);
        }
        finally { _hub.Leave(link); _links.TryRemove(link, out _); }
    }

    /// <summary>Un nome comprensibile per il dispositivo. Ciò che dichiara il browser serve solo a scegliere tra questi.</summary>
    static string Kind(string agent, Role role)
    {
        (string Sign, string Name)[] known = [("Web0S", "TV LG"), ("webOS", "TV LG"), ("NetCast", "TV LG"), ("Tizen", "TV Samsung"), ("SMART-TV", "TV Samsung"), ("BRAVIA", "TV Sony"), ("VIDAA", "TV Hisense"), ("Hisense", "TV Hisense"), ("AFT", "Fire TV"), ("Android TV", "TV Android"), ("GoogleTV", "TV Android"), ("HbbTV", "TV"),
            ("iPhone", "iPhone"), ("iPad", "iPad"), ("Android", role == Role.Screen ? "Schermo Android" : "Telefono Android"), ("Edg", "Edge"), ("Firefox", "Firefox"), ("Chrome", "Chrome"), ("Safari", "Safari")];
        foreach (var (sign, name) in known) if (agent.Contains(sign, StringComparison.OrdinalIgnoreCase)) return name;
        return "Browser";
    }

    public void Dispose()
    {
        _listener.Stop();
        // Il saluto già in coda fa oscurare gli schermi: gli si lascia un attimo per partire.
        Task.WhenAll(_links.Keys.Select(l => l.Done)).Wait(400);
        _stop.Cancel();
        _listener.Dispose();
    }
}

/// <summary>Un WebSocket con la propria coda di uscita: uno schermo lento perde il collegamento, non rallenta gli altri.</summary>
sealed class Link(WebSocket socket) : ILink
{
    const int Longest = 32;                               // messaggi in attesa
    const double PerSecond = 20, Burst = 60;              // quanti se ne accettano

    readonly Channel<byte[]> _out = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(Longest) { SingleReader = true });
    readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly CancellationTokenSource _cut = new();

    /// <summary>Finito: tutto ciò che era in coda è partito, oppure il collegamento è caduto.</summary>
    public Task Done => _done.Task;

    public void Send(byte[] message) { if (!_out.Writer.TryWrite(message)) _cut.Cancel(); }
    public void Close() => _out.Writer.TryComplete();

    /// <param name="receive">Falso se il messaggio non è ammesso: il collegamento si chiude.</param>
    public async Task Run(Func<ReadOnlySpan<byte>, bool> receive, CancellationToken stop)
    {
        using var both = CancellationTokenSource.CreateLinkedTokenSource(stop, _cut.Token);
        var sending = Pump(both);
        try { await Listen(receive, both.Token); }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException) { }
        Close();
        both.CancelAfter(500);
        await sending;
        _done.TrySetResult();
    }

    async Task Pump(CancellationTokenSource cut)
    {
        try
        {
            await foreach (var message in _out.Reader.ReadAllAsync(cut.Token)) await socket.SendAsync(message, WebSocketMessageType.Text, true, cut.Token);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cut.Token);
            _done.TrySetResult();
            cut.CancelAfter(1000);                        // chi non saluta entro un secondo si scollega lo stesso
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException) { try { cut.Cancel(); } catch (ObjectDisposedException) { } }
    }

    async Task Listen(Func<ReadOnlySpan<byte>, bool> receive, CancellationToken stop)
    {
        var buffer = new byte[Protocol.LongestMessage + 1];
        double room = Burst, last = Sync.Qpc.Now;
        while (true)
        {
            int length = 0;
            ValueWebSocketReceiveResult part;
            do
            {
                if (length == buffer.Length) return;      // troppo lungo
                part = await socket.ReceiveAsync(buffer.AsMemory(length), stop);
                if (part.MessageType != WebSocketMessageType.Text) return;
                length += part.Count;
            } while (!part.EndOfMessage);
            double now = Sync.Qpc.Now;
            room = Math.Min(Burst, room + (now - last) * PerSecond) - 1;
            last = now;
            if (room < 0 || length > Protocol.LongestMessage || !receive(buffer.AsSpan(0, length))) return;
        }
    }
}