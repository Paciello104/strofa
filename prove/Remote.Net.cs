using System.Threading.Channels;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Strofa.Media;
using Strofa.Remote;
using Strofa.Sync;

namespace Strofa.Prove;

static partial class Remote
{
    /// <summary>Un filo tra i dispositivi e il PC che si può staccare, congelare o rallentare: fa la parte del Wi-Fi.</summary>
    sealed class Cable : IDisposable
    {
        readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        readonly ConcurrentDictionary<TcpClient, byte> _open = [];
        readonly Func<int> _to;
        volatile bool _off, _frozen;

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        /// <summary>Ritardo aggiunto a tutto ciò che va dal PC al dispositivo, in millisecondi. L'ordine resta quello.</summary>
        public int Delay;

        public Cable(Func<int> to) { _to = to; _listener.Start(); _ = Accept(); }

        /// <summary>Come staccare il cavo: i collegamenti cadono e i nuovi falliscono.</summary>
        public void Cut() { _off = true; foreach (var c in _open.Keys) c.Dispose(); _open.Clear(); }
        /// <summary>Come uscire dalla portata del Wi-Fi: nessuno saluta, semplicemente non passa più nulla.</summary>
        public void Freeze() => _frozen = true;
        public void Mend() => _off = _frozen = false;

        async Task Accept()
        {
            while (true)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(); } catch (Exception e) when (e is SocketException or ObjectDisposedException) { return; }
                if (_off) { client.Dispose(); continue; }
                _ = Join(client);
            }
        }

        async Task Join(TcpClient near)
        {
            _open[near] = 0;
            if (_frozen) return;                          // il filo c'è, ma nessuno risponde
            using var far = new TcpClient { NoDelay = true };
            near.NoDelay = true;
            try
            {
                await far.ConnectAsync(IPAddress.Loopback, _to());
                _open[far] = 0;
                await Task.WhenAny(Copy(near, far, false), Copy(far, near, true));
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
            near.Dispose();
            _open.TryRemove(near, out _); _open.TryRemove(far, out _);
        }

        async Task Copy(TcpClient from, TcpClient to, bool slow)
        {
            // Ogni pezzo parte dopo lo stesso ritardo dal proprio arrivo: due pezzi vicini non si fanno aspettare a vicenda.
            var road = Channel.CreateUnbounded<(double Due, byte[] Data)>();
            var arriving = Task.Run(async () =>
            {
                var buffer = new byte[16384];
                try { var input = from.GetStream(); for (int n; (n = await input.ReadAsync(buffer)) > 0;) road.Writer.TryWrite((Qpc.Now + (slow ? Delay / 1000.0 : 0), buffer[..n])); }
                catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
                road.Writer.Complete();
            });
            try
            {
                var output = to.GetStream();
                await foreach (var (due, data) in road.Reader.ReadAllAsync())
                {
                    if (due - Qpc.Now is > .001 and var wait) await Task.Delay((int)Math.Ceiling(wait * 1000));
                    if (_frozen) await Task.Delay(Timeout.Infinite);        // ciò che era in viaggio si perde, e questo collegamento non torna più
                    await output.WriteAsync(data);
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        }

        public void Dispose() { Cut(); _listener.Dispose(); }
    }

    /// <summary>Una pagina senza browser: stesse richieste e stesso protocollo, ma si può farle dire anche ciò che una pagina non direbbe.</summary>
    sealed class Page(string origin, string area) : IDisposable
    {
        readonly HttpClient _http = new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false });
        ClientWebSocket? _socket;
        public readonly List<JsonElement> Got = [];
        public string? Cookie;
        public bool Closed => _socket is not { State: WebSocketState.Open };

        public async Task<HttpResponseMessage> Get(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, origin + path);
            if (Cookie != null) request.Headers.Add("Cookie", Cookie);
            return await _http.SendAsync(request);
        }

        public async Task Load()
        {
            using var answer = await Get("/" + area);
            if (answer.Headers.TryGetValues("Set-Cookie", out var set)) Cookie = set.First().Split(';')[0];
        }

        /// <returns>Il codice HTTP, 101 se il collegamento è riuscito.</returns>
        public async Task<int> Open(string? from = null, Action<ClientWebSocketOptions>? options = null)
        {
            _socket?.Dispose();
            _socket = new ClientWebSocket();
            _socket.Options.CollectHttpResponseDetails = true;
            _socket.Options.SetRequestHeader("Origin", from ?? origin);
            if (Cookie != null) _socket.Options.SetRequestHeader("Cookie", Cookie);
            options?.Invoke(_socket.Options);
            try { await _socket.ConnectAsync(new Uri(origin.Replace("http", "ws") + $"/{area}/ws"), default); }
            catch (WebSocketException) { return (int)_socket.HttpStatusCode; }
            _ = Listen(_socket);
            return 101;
        }

        async Task Listen(ClientWebSocket socket)
        {
            var buffer = new byte[1 << 20];
            try
            {
                while (true)
                {
                    int length = 0;
                    ValueWebSocketReceiveResult part;
                    do { part = await socket.ReceiveAsync(buffer.AsMemory(length), default); length += part.Count; } while (!part.EndOfMessage);
                    if (part.MessageType == WebSocketMessageType.Close) { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, default); return; }
                    using var d = JsonDocument.Parse(buffer.AsMemory(0, length));
                    lock (Got) Got.Add(d.RootElement.Clone());
                }
            }
            catch (Exception e) when (e is WebSocketException or ObjectDisposedException or OperationCanceledException) { }
        }

        public async Task Say(string text) { try { await _socket!.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, default); } catch (Exception e) when (e is WebSocketException or ObjectDisposedException or OperationCanceledException or IOException) { } }
        public Task Say(string type, string rest) => Say($"{{\"v\":1,\"type\":\"{type}\"{(rest.Length > 0 ? "," + rest : "")}}}");
        public JsonElement? Last(string type) { lock (Got) return Got.FindLast(m => Type(m) == type) is { ValueKind: not JsonValueKind.Undefined } m ? m : null; }
        public Task<bool> Until(string type, double seconds = 3) => Wait(() => Last(type) != null, seconds);
        public void Dispose() { _socket?.Abort(); _socket?.Dispose(); _http.Dispose(); }
    }

    static async Task<bool> Wait(Func<bool> done, double seconds = 3)
    {
        for (double end = Qpc.Now + seconds; Qpc.Now < end;) { if (done()) return true; await Task.Delay(5); }
        return done();
    }

    /// <summary>Manda byte qualsiasi e restituisce la prima riga della risposta, vuota se il server chiude senza rispondere.</summary>
    static async Task<string> Raw(int port, string text)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        await client.GetStream().WriteAsync(Encoding.Latin1.GetBytes(text));
        using var reader = new StreamReader(client.GetStream(), Encoding.Latin1);
        try { return await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)) ?? ""; } catch (IOException) { return ""; }
    }

    static async Task Wire(Checks c)
    {
        using var player = new AudioPlayer(() => { });
        using var screens = new LocalScreens(player, () => { });
        c.That(!screens.On && screens.Start(Network.Here, port: 0), "si accende sul solo indirizzo di questo PC");
        var (server, hub) = (screens.Server!, screens.Hub!);
        string origin = $"http://127.0.0.1:{server.Port}", host = $"127.0.0.1:{server.Port}";

        // Pagine.
        using var web = new Page(origin, "mobile");
        foreach (var (path, type) in new[] { ("/mobile", "text/html"), ("/tv", "text/html"), ("/comune/strofa.js", "text/javascript"), ("/comune/strofa.css", "text/css"), ("/mobile/pagina.js", "text/javascript"), ("/tv/pagina.js", "text/javascript"), ("/comune/icona.png", "image/png"), ("/mobile/app.webmanifest", "application/manifest+json") })
        {
            using var answer = await web.Get(path);
            var body = await answer.Content.ReadAsByteArrayAsync();
            c.That(answer.StatusCode == HttpStatusCode.OK && answer.Content.Headers.ContentType!.MediaType == type && body.Length > 100 && (type != "image/png" || body[1] == 'P'), $"{path}: {body.Length} byte");
        }
        using (var page = await web.Get("/tv"))
        {
            var cookie = page.Headers.GetValues("Set-Cookie").Single();
            var policy = page.Headers.GetValues("Content-Security-Policy").Single();
            c.That(cookie.Contains("HttpOnly") && cookie.Contains("SameSite=Strict") && cookie.Contains("Path=/tv") && cookie.Split(';')[0].Length == "strofa-tv=".Length + 64, "la credenziale è un cookie che la pagina non può leggere, valido solo per la sua parte");
            c.That(policy.Contains("default-src 'none'") && policy.Contains($"ws://{host}") && page.Headers.GetValues("Referrer-Policy").Single() == "no-referrer", "la pagina può parlare solo con questo PC");
        }
        using (var top = await web.Get("/")) c.That(top.StatusCode == HttpStatusCode.Found && top.Headers.Location!.ToString() == "/mobile", "l'indirizzo senza altro porta al telefono");

        // Richieste che un browser non farebbe.
        string Head(string request, string h, string more = "") => $"{request} HTTP/1.1\r\nHost: {h}\r\n{more}\r\n";
        c.That((await Raw(server.Port, Head("GET /../impostazioni.json", host))).Contains("404") && (await Raw(server.Port, Head("GET /comune/%2e%2e/App.cs", host))).Contains("404") && (await Raw(server.Port, Head("GET C:/Windows/win.ini", host))).Contains("404"), "nessun file del PC è raggiungibile");
        c.That((await Raw(server.Port, Head("GET /tv", "esempio.it"))).Contains("421"), "un altro nome che porta qui è rifiutato");
        c.That((await Raw(server.Port, Head("POST /tv", host))).Contains("405"), "solo lettura: POST rifiutato");
        c.That(await Raw(server.Port, Head("GET /tv", host, $"Host: {host}\r\n")) == "" && await Raw(server.Port, "ciao\r\n\r\n") == "" && await Raw(server.Port, "GET /" + new string('a', 9000) + " HTTP/1.1\r\n") == "", "campi doppi, righe senza senso e richieste enormi chiudono il collegamento");
        double asked = Qpc.Now;
        c.That(await Raw(server.Port, "GET /tv HTTP/1.1\r\n") == "" && Qpc.Now - asked is > 4 and < 7, "una richiesta lasciata a metà si chiude dopo cinque secondi");

        // Collegamenti.
        using var phone = new Page(origin, "mobile");
        c.That(await phone.Open() == 401, "senza credenziale non ci si collega");
        await phone.Load();
        c.That(await phone.Open("http://esempio.it") == 403 && await phone.Open("null") == 403, "una pagina di un altro sito non può collegarsi");
        c.That(hub.Devices.Length == 0, "e nessuno di questi tentativi lascia una richiesta");
        c.That(await phone.Open() == 101 && await phone.Until("hello"), "la pagina vera si collega");
        hub.AnswerPhone(hub.Devices.Single().Id, true);
        c.That(await phone.Until("status"), "autorizzato dal PC, riceve l'elenco");

        using var tvA = new Page(origin, "tv"); using var tvB = new Page(origin, "tv");
        await tvA.Load(); await tvB.Load();
        c.That(tvA.Cookie != tvB.Cookie, "due TV hanno due identità");
        await tvA.Open(); await tvB.Open();
        c.That(await Wait(() => phone.Last("status")!.Value.GetProperty("asks").GetArrayLength() == 2), "il telefono vede le due richieste senza cercarle");
        using (var fake = new Page(origin, "mobile") { Cookie = tvA.Cookie }) c.That(await fake.Open() == 401, "la credenziale di una TV non apre il telecomando");
        using (var fake = new Page(origin, "mobile") { Cookie = "strofa-telefono=" + new string('g', 64) }) c.That(await fake.Open() == 401, "una credenziale di forma sbagliata è rifiutata");

        var asks = phone.Last("status")!.Value.GetProperty("asks").EnumerateArray().Select(a => Of(a, "id")).ToArray();
        foreach (var id in asks) await phone.Say("answer", $"\"target\":\"{id}\",\"ok\":true");
        await Wait(() => hub.Devices.Count(d => d.Standing == Standing.Open) == 2);
        await tvA.Say("able", "\"ok\":true,\"w\":1920,\"h\":1080"); await tvB.Say("able", "\"ok\":true,\"w\":1280,\"h\":720");
        await Wait(() => hub.Devices.Count(d => d.Standing == Standing.Ready) == 2);

        // La scena, i tempi e gli errori.
        var sim = new Simulation(Qpc.Now - 30);
        screens.Simulate(sim);
        await Task.Delay(100);
        c.That(tvA.Last("scene") == null && tvB.Last("scene") == null, "nessuna TV riceve la scena prima di essere scelta");
        foreach (var id in asks) await phone.Say("show", $"\"target\":\"{id}\"");
        c.That(await tvA.Until("scene") && await tvB.Until("scene"), "scelte dal telefono, la ricevono");
        await tvA.Say("ping", "\"id\":7");
        double before = Qpc.Now;
        await tvA.Until("pong");
        var scene = tvA.Last("scene");
        // "at" e "pong.at" sono sullo stesso orologio: la posizione adesso si ricava da lì, senza sapere nulla di quello del PC.
        double shown = Num(scene, "position") + (Num(tvA.Last("pong"), "at") - Num(scene, "at")) * Num(scene, "rate"), off = Math.Abs(shown / 1000 - sim.At(before).Position) * 1000;
        c.That(off < 50, $"posizione ricavata dai messaggi: scarto {off:0.0} ms");
        c.That(await Wait(() => tvA.Last("tick") != null, 3), "poi arrivano le correzioni");

        // Una TV che manda un comando si ritrova scollegata; l'altra non se ne accorge.
        await tvA.Say("size", "\"value\":1.5");
        c.That(await Wait(() => tvA.Closed) && hub.Size == 1 && !tvB.Closed, "un comando dalla TV la scollega, senza effetti");
        c.That(await tvA.Open() == 101 && await Wait(() => Of(tvA.Last("hello"), "standing") == "trusted"), "la sua pagina può rientrare: l'associazione è ancora sua");
        await tvA.Say(new string('x', 600));
        c.That(await Wait(() => tvA.Closed), "un messaggio troppo lungo chiude il collegamento");
        await tvA.Open();
        for (int i = 0; i < 200 && !tvA.Closed; i++) await tvA.Say("ping", "\"id\":1");
        c.That(await Wait(() => tvA.Closed), "troppi messaggi insieme chiudono il collegamento");
        c.That(await Wait(() => hub.Devices.Any(d => d.Standing == Standing.Closed)) && !tvB.Closed, "la TV scollegata risulta non disponibile, l'altra continua");

        // Dati della TV cancellati: niente cookie, quindi una richiesta nuova.
        using var wiped = new Page(origin, "tv");
        using (var present = await wiped.Get("/tv/presente")) wiped.Cookie = present.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        await wiped.Open(); await wiped.Until("hello");
        c.That(Of(wiped.Last("hello"), "standing") == "asking" && wiped.Last("scene") == null, "cancellati i dati della TV si riparte da un simbolo, senza nessun contenuto");

        // Un dispositivo che sparisce senza salutare.
        using var other = new LocalScreens(player, () => { });
        using var cable = new Cable(() => other.Server!.Port);
        other.Start(Network.Here, null, 0, null, $"127.0.0.1:{cable.Port}");
        using var lost = new Page($"http://127.0.0.1:{cable.Port}", "tv");
        await lost.Load(); await lost.Open();
        c.That(await Wait(() => other.Hub!.Devices.Length == 1), "una TV collegata attraverso il filo di prova");
        cable.Freeze();
        double gone = Qpc.Now;
        c.That(await Wait(() => other.Hub!.Devices.Length == 0, 20), $"Wi-Fi caduto senza un saluto: il PC se ne accorge dopo {Qpc.Now - gone:0.0} s");

        // Il PC si spegne e riparte.
        string session = hub.Session;
        int port = server.Port;
        screens.Stop();
        c.That(await Wait(() => tvB.Closed) && Of(tvB.Last("end"), "why") == "off", "spento sul PC: gli schermi ricevono il saluto");
        bool refused = false;
        try { using var client = new TcpClient(); await client.ConnectAsync(IPAddress.Loopback, port); } catch (SocketException) { refused = true; }
        c.That(refused, "la porta è chiusa davvero");
        c.That(screens.Start(Network.Here, port: port) && screens.Hub!.Session != session && screens.Hub.Devices.Length == 0, "riacceso: un'altra sessione, nessuno è più autorizzato");
        await tvB.Open(); await Wait(() => Of(tvB.Last("hello"), "session") != session);
        c.That(Of(tvB.Last("hello"), "standing") == "asking", "la TV di prima deve essere associata di nuovo");
        c.That(Network.All().Where(n => n != Network.Here).All(n => Network.IsPrivate(n.Address)) && !Network.IsPrivate(IPAddress.Parse("8.8.8.8")) && !new Network("", IPAddress.Parse("192.168.1.20"), IPAddress.Parse("255.255.255.0")).Has(IPAddress.Parse("192.168.2.9")), "si offrono solo reti private, e chi è fuori dalla rete scelta non passa");

        await Secure(c, player);
    }

    /// <summary>HTTPS con un certificato di prova. Chi non si fida dell'autorità che l'ha firmato non si collega: nessun avviso viene ignorato.</summary>
    static async Task Secure(Checks c, AudioPlayer player)
    {
        using var key = RSA.Create(2048);
        var root = new CertificateRequest("CN=Autorita di prova di Strofa", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        root.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        root.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(root.PublicKey, false));
        using var authority = root.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(2));
        using var own = RSA.Create(2048);
        var leaf = new CertificateRequest("CN=localhost", own, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder(); names.AddDnsName("localhost");
        leaf.CertificateExtensions.Add(names.Build());
        leaf.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new("1.3.6.1.5.5.7.3.1")], false));
        using var signed = leaf.Create(authority, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1), [1, 2, 3, 4]);
        using var joined = signed.CopyWithPrivateKey(own);
        // La chiave resta in un file temporaneo che Windows elimina con l'oggetto: non viene installato nulla.
        using var certificate = X509CertificateLoader.LoadPkcs12(joined.Export(X509ContentType.Pkcs12), null);

        using var screens = new LocalScreens(player, () => { });
        screens.Start(Network.Here, certificate, 0);
        string origin = screens.Server!.Address;
        c.That(origin.StartsWith("https://localhost:", StringComparison.Ordinal), "con un certificato l'indirizzo usa il nome scritto nel certificato");
        void Trusting(ClientWebSocketOptions o) => o.RemoteCertificateValidationCallback = (_, given, _, problems) =>
        {
            using var chain = new X509Chain { ChainPolicy = { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck } };
            chain.ChainPolicy.CustomTrustStore.Add(authority);
            return (problems & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0 && chain.Build((X509Certificate2)given!);
        };
        using var tv = new Page(origin, "tv") { Cookie = "strofa-tv=" + new string('a', 64) };
        c.That(await tv.Open(null, Trusting) == 101 && await tv.Until("hello"), "WebSocket sicuro con un certificato di cui il dispositivo si fida");
        using var stranger = new Page(origin, "tv") { Cookie = "strofa-tv=" + new string('b', 64) };
        c.That(await stranger.Open() != 101 && await Wait(() => screens.Server.Distrusted > 0), "chi non si fida del certificato non si collega, e il pannello può dirlo");
    }
}
