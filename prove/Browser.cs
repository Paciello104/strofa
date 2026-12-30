using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Un Edge vero, senza finestra e con un profilo temporaneo, comandato attraverso il suo canale di sviluppo.
/// Ogni <see cref="Tab"/> ha cookie propri, come un dispositivo diverso. Il browser può raggiungere solo questo PC.
/// </summary>
sealed class Browser : IDisposable
{
    readonly Process _process;
    readonly string _folder;
    readonly ClientWebSocket _socket = new();
    readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _waiting = [];
    readonly SemaphoreSlim _turn = new(1);
    int _next;

    public string Version { get; }

    Browser(Process process, string folder, string version) => (_process, _folder, Version) = (process, folder, version);

    public static async Task<Browser> Start()
    {
        string exe = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(f => Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Edge\Application\msedge.exe")).First(File.Exists);
        string folder = Path.Combine(Path.GetTempPath(), $"strofa-prove-edge{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--headless=new", "--remote-debugging-port=0", $"--user-data-dir={folder}", "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-extensions", "--disable-background-networking", "--disable-component-update", "--disable-default-apps", "--mute-audio",
            "--disable-background-timer-throttling", "--disable-renderer-backgrounding", "--disable-backgrounding-occluded-windows", "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1", "about:blank" }) start.ArgumentList.Add(a);
        var process = Process.Start(start)!;
        process.OutputDataReceived += (_, _) => { }; process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        string file = Path.Combine(folder, "DevToolsActivePort");
        for (int i = 0; i < 300 && !(File.Exists(file) && File.ReadAllLines(file).Length > 1); i++) await Task.Delay(50);
        var lines = File.ReadAllLines(file);
        var browser = new Browser(process, folder, FileVersionInfo.GetVersionInfo(exe).ProductVersion!);
        await browser._socket.ConnectAsync(new($"ws://127.0.0.1:{lines[0]}{lines[1]}"), default);
        _ = browser.Listen();
        return browser;
    }

    async Task Listen()
    {
        var buffer = new byte[1 << 16];
        using var message = new MemoryStream();
        try
        {
            while (true)
            {
                message.SetLength(0);
                ValueWebSocketReceiveResult part;
                do { part = await _socket.ReceiveAsync(buffer.AsMemory(), default); message.Write(buffer, 0, part.Count); } while (!part.EndOfMessage);
                using var d = JsonDocument.Parse(message.ToArray());
                if (d.RootElement.TryGetProperty("id", out var id) && _waiting.TryRemove(id.GetInt32(), out var done)) done.SetResult(d.RootElement.Clone());
            }
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or OperationCanceledException) { foreach (var w in _waiting.Values) w.TrySetException(new IOException("Edge non risponde")); }
    }

    public async Task<JsonElement> Do(string method, object? of = null, string? session = null)
    {
        int id = Interlocked.Increment(ref _next);
        var done = _waiting[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var text = JsonSerializer.Serialize(session == null ? new { id, method, @params = of ?? new { } } : (object)new { id, method, @params = of ?? new { }, sessionId = session });
        await _turn.WaitAsync();
        try { await _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, default); } finally { _turn.Release(); }
        var answer = await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return answer.TryGetProperty("result", out var result) ? result : throw new IOException($"{method}: {answer.GetProperty("error")}");
    }

    /// <summary>Una pagina con un'identità sua, o con quella di un'altra se le si passa il contesto.</summary>
    public async Task<Tab> Open(string url, int w, int h, double scale = 1, bool mobile = false, string? context = null)
    {
        context ??= (await Do("Target.createBrowserContext")).GetProperty("browserContextId").GetString()!;
        string target = (await Do("Target.createTarget", new { url = "about:blank", browserContextId = context, width = w, height = h })).GetProperty("targetId").GetString()!;
        string session = (await Do("Target.attachToTarget", new { targetId = target, flatten = true })).GetProperty("sessionId").GetString()!;
        var tab = new Tab(this, context, target, session);
        await Do("Emulation.setDeviceMetricsOverride", new { width = w, height = h, deviceScaleFactor = scale, mobile, screenWidth = w, screenHeight = h }, session);
        await Do("Page.enable", null, session);
        await tab.Go(url);
        return tab;
    }

    public void Dispose()
    {
        _socket.Abort(); _socket.Dispose();
        try { _process.Kill(true); _process.WaitForExit(5000); } catch (InvalidOperationException) { }
        for (int i = 0; i < 20; i++) { try { Directory.Delete(_folder, true); break; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); } }
    }
}

sealed class Tab(Browser browser, string context, string target, string session)
{
    public string Context => context;
    double _origin = double.NaN;

    public async Task Go(string url)
    {
        await browser.Do("Page.navigate", new { url }, session);
        for (int i = 0; i < 200 && await Eval("document.readyState + location.href") != "complete" + url; i++) await Task.Delay(25);
        _origin = double.NaN;
    }

    /// <summary>Il valore di un'espressione, come testo.</summary>
    public async Task<string> Eval(string script)
    {
        var answer = await browser.Do("Runtime.evaluate", new { expression = script, returnByValue = true, awaitPromise = true }, session);
        if (answer.TryGetProperty("exceptionDetails", out var error)) throw new IOException("Errore nella pagina: " + error);
        return answer.GetProperty("result").TryGetProperty("value", out var value) ? value.ToString() : "";
    }

    public async Task<bool> Until(string condition, double seconds = 4)
    {
        for (double end = Qpc.Now + seconds; Qpc.Now < end; await Task.Delay(20)) if (await Eval($"!!({condition})") == "True") return true;
        return false;
    }

    /// <summary>Preme il pulsante con quel testo, dentro la scheda che contiene un altro testo.</summary>
    public async Task<bool> Press(string text, string card = "")
    {
        if (await Aim(text, card) is not (>= 0, _) at) return false;
        await Mouse("mousePressed", at.X, at.Y);
        await Mouse("mouseReleased", at.X, at.Y);
        return true;
    }

    public Task Mouse(string type, double x, double y) => browser.Do("Input.dispatchMouseEvent", new { type, x, y, button = "left", clickCount = 1 }, session);

    /// <summary>Dov'è un pulsante attivo; negativo se non c'è.</summary>
    public async Task<(double X, double Y)> Aim(string text, string card = "")
    {
        string script = $"(function(){{var i,b=document.querySelectorAll('button');for(i=0;i<b.length;i++){{var s=b[i].closest('.scheda');if(b[i].textContent==={JsonSerializer.Serialize(text)}&&!b[i].disabled&&b[i].offsetWidth&&(!s||s.textContent.indexOf({JsonSerializer.Serialize(card)})>=0)){{var r=b[i].getBoundingClientRect();if(r.top<0||r.bottom>innerHeight){{b[i].scrollIntoView({{block:'center'}});r=b[i].getBoundingClientRect();}}return (r.left+r.width/2)+' '+(r.top+r.height/2);}}}}return '';}})()";
        for (int i = 0; i < 100; i++)
        {
            if ((await Eval(script)).Split(' ') is [var x, var y]) return (double.Parse(x, CultureInfo.InvariantCulture), double.Parse(y, CultureInfo.InvariantCulture));
            await Task.Delay(30);
        }
        return (-1, -1);
    }

    /// <summary>L'istante di Windows che corrisponde allo zero di performance.now(), misurato con scambi brevi e indipendente dal protocollo che si sta provando.</summary>
    public async Task<double> Origin()
    {
        if (!double.IsNaN(_origin)) return _origin;
        double best = double.MaxValue;
        for (int i = 0; i < 25; i++)
        {
            double before = Qpc.Now, there = double.Parse(await Eval("performance.now()"), CultureInfo.InvariantCulture) / 1000, after = Qpc.Now;
            if (after - before < best) (best, _origin) = (after - before, (before + after) / 2 - there);
        }
        Uncertainty = best / 2;
        return _origin;
    }
    public double Uncertainty { get; private set; }

    public async Task Shot(string file) => await File.WriteAllBytesAsync(file, Convert.FromBase64String((await browser.Do("Page.captureScreenshot", new { format = "png" }, session)).GetProperty("data").GetString()!));
    public Task Reload() => browser.Do("Page.reload", null, session);
    public Task Forget() => browser.Do("Storage.clearCookies", new { browserContextId = context });
    public Task Close() => browser.Do("Target.closeTarget", new { targetId = target });
    /// <summary>Come bloccare il telefono: la pagina smette di eseguire qualsiasi cosa.</summary>
    public Task Sleep(bool on) => browser.Do("Page.setWebLifecycleState", new { state = on ? "frozen" : "active" }, session);
}