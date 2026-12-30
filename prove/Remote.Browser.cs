using System.Globalization;
using System.Text.Json;
using Strofa.Media;
using Strofa.Remote;
using Strofa.Sync;

namespace Strofa.Prove;

static partial class Remote
{
    /// <summary>Un PC finto con dispositivi veri: server e pubblicazione sono quelli del programma, le pagine girano in Edge, ognuna attraverso il suo filo.</summary>
    sealed class Room : IAsyncDisposable
    {
        public readonly LocalScreens Screens;
        public readonly Cable[] Cables;
        readonly AudioPlayer _player = new(() => { });
        public Browser Edge = null!;
        public Tab Phone = null!, A = null!, B = null!;
        public Hub Hub => Screens.Hub!;

        Room()
        {
            Screens = new(_player, () => { });
            Cables = [.. Enumerable.Range(0, 3).Select(_ => new Cable(() => Screens.Server?.Port ?? 1))];
        }

        public string Url(int cable) => $"http://127.0.0.1:{Cables[cable].Port}";
        public void Light(int port = 0, Terms? terms = null) => Screens.Start(Network.Here, null, port, terms, [.. Cables.Select(c => $"127.0.0.1:{c.Port}")]);

        /// <summary>Telefono autorizzato dal PC e due TV associate dal telefono, tutto premendo i pulsanti veri.</summary>
        public static async Task<Room> Open(bool show = true, Terms? terms = null)
        {
            var room = new Room();
            room.Light(0, terms);
            room.Edge = await Browser.Start();
            var opening = new[] { room.Edge.Open(room.Url(0) + "/mobile", 440, 956, 3, true), room.Edge.Open(room.Url(1) + "/tv", 1920, 1080), room.Edge.Open(room.Url(2) + "/tv", 1280, 720) };
            (room.Phone, room.A, room.B) = (await opening[0], await opening[1], await opening[2]);
            if (!show) return room;
            await room.Admit();
            foreach (var tv in new[] { room.A, room.B })
            {
                string name = await room.Pair(tv);
                await room.Phone.Press("Mostra", name);
                if (!await tv.Until("strofa.link.busy")) throw new InvalidOperationException("La TV non è stata scelta: il tocco si è perso");
            }
            return room;
        }

        public async Task Admit()
        {
            await Wait(() => Hub.Devices.Any(d => d.Role == Role.Phone && d.Standing == Standing.Asking));
            Hub.AnswerPhone(Hub.Devices.First(d => d.Role == Role.Phone && d.Standing == Standing.Asking).Id, true);
            await Phone.Until("document.getElementById('telecomando').offsetWidth>0");
        }

        public static Task<string> Sign(Tab tv) => tv.Eval("(document.querySelector('#simbolo .nome')||{}).textContent||''");
        public async Task<string> Pair(Tab tv)
        {
            await tv.Until("document.querySelector('#simbolo.visibile .nome')");
            string name = await Sign(tv);
            await Phone.Press("Associa", name);
            await Wait(() => Hub.Devices.Any(d => d.Symbol.Name == name && d.Standing is Standing.Ready));
            return name;
        }
        public Standing? Where(string name) => Hub.Devices.Where(d => d.Symbol.Name == name).Select(d => (Standing?)d.Standing).FirstOrDefault();

        public async ValueTask DisposeAsync()
        {
            Edge?.Dispose();
            Screens.Dispose();
            foreach (var cable in Cables) cable.Dispose();
            _player.Dispose();
            await Task.CompletedTask;
        }
    }

    // ------------------------------------------------------------ che cosa si vede davvero

    /// <summary>
    /// Registra a ogni fotogramma ciò che c'è nella pagina, dopo che è stato disegnato: il testo della frase in primo piano e quanto è accesa
    /// l'ultima parola. Non chiede nulla al codice della pagina, che potrebbe sbagliarsi allo stesso modo.
    /// </summary>
    const string Recorder = """
        (function(){ if(window.registro)return; var r=window.registro=[], box=document.querySelector('.scena'), after=new MessageChannel(), t=0;
          after.port1.onmessage=function(){ var f=box.querySelector('.strato.attivo .frase'), on=box.classList.contains('accesa-scena'), i, n=-1, share=0, lit=f?f.querySelectorAll('.accesa'):[];
            for(i=0;i<lit.length;i++){ var w=parseFloat(lit[i].style.width)||0; if(w>0){n=i;share=w;} }
            var text=''; if(f){ if(lit.length){ for(i=0;i<lit.length;i++) text+=(i?' ':'')+lit[i].textContent; } else text=f.textContent; }
            r.push([t,on?1:0,text,n,share]); };
          (function loop(){ t=performance.now(); after.port2.postMessage(0); requestAnimationFrame(loop); })(); })()
        """;

    /// <param name="At">Istante di Windows.</param>
    /// <param name="Position">Secondi nel brano ricavati da ciò che è acceso; NaN se da quel fotogramma non si può dire.</param>
    readonly record struct Frame(double At, bool On, string Text, double Position);

    static async Task<Frame[]> Record(Tab tab)
    {
        double origin = await tab.Origin();
        using var d = JsonDocument.Parse(await tab.Eval("JSON.stringify(window.registro.splice(0))"));
        return [.. d.RootElement.EnumerateArray().Select(f =>
        {
            string text = f[2].GetString()!;
            int word = f[3].GetInt32();
            double share = f[4].GetDouble() / 100, position = double.NaN;
            if (text.Length > 0 && word >= 0 && share < .999) position = LineStart(text) + (word + share) * .5;
            return new Frame(origin + f[0].GetDouble() / 1000, f[1].GetInt32() == 1, text, position);
        })];
    }
    /// <summary>Le frasi della simulazione dicono il proprio numero.</summary>
    static double LineStart(string text) => 2 + (int.Parse(text.Split(' ')[3], CultureInfo.InvariantCulture) - 1) * 4;

    /// <summary>Vero se il fotogramma è quello giusto per quell'istante.</summary>
    static bool Right(Simulation sim, Frame f, double tolerance = .1)
    {
        var m = sim.At(f.At);
        if (m.State is SceneState.None or SceneState.Lost) return !f.On;
        if (!f.On) return false;
        double p = m.Position;
        var line = m.Piece!.Lines.LastOrDefault(l => l.Start <= p + tolerance);
        var before = m.Piece.Lines.LastOrDefault(l => l.Start <= p - tolerance);
        if (f.Text != (line?.Text ?? "") && f.Text != (before?.Text ?? "")) return false;
        return double.IsNaN(f.Position) || Math.Abs(f.Position - p) <= tolerance;
    }

    static double Percentile(IEnumerable<double> values, double share) { var v = values.Order().ToArray(); return v.Length == 0 ? double.NaN : v[(int)Math.Min(v.Length - 1, v.Length * share)]; }

    /// <summary>Per ogni evento: quanto passa finché la pagina è giusta e lo resta fino all'evento dopo, e quanto sbaglia nel frattempo.</summary>
    static (double[] Reaction, double[] Error, string[] Bad) Judge(Simulation sim, double started, Frame[] frames, double settle = .3)
    {
        var (reaction, error, bad) = (new List<double>(), new List<double>(), new List<string>());
        for (int i = 1; i < sim.Parts.Length; i++)
        {
            double from = started + sim.Parts[i].From, to = started + (i + 1 < sim.Parts.Length ? sim.Parts[i + 1].From : sim.Length);
            var during = frames.Where(f => f.At >= from && f.At < to - .02).ToArray();
            int last = Array.FindLastIndex(during, f => !Right(sim, f));
            if (during.Length < 5 || last == during.Length - 1) { bad.Add($"{sim.Parts[i].What} a {sim.Parts[i].From:0.0} s: {(during.Length < 5 ? "nessun fotogramma" : $"«{during[^1].Text}» a {during[^1].Position:0.00} invece di {sim.At(during[^1].At).Position:0.00}")}"); continue; }
            reaction.Add(last < 0 ? 0 : during[last + 1].At - from);
            error.AddRange(during.Where(f => f.At > from + settle && !double.IsNaN(f.Position) && f.On).Select(f => Math.Abs(f.Position - sim.At(f.At).Position)));
        }
        return ([.. reaction], [.. error], [.. bad]);
    }

    static Simulation Dense(double started)
    {
        var script = new List<Simulation.Step>();
        Cue[] cues = [Cue.Seek, Cue.Pause, Cue.Resume, Cue.Seek, Cue.SceneB, Cue.Seek, Cue.SceneA, Cue.Pause, Cue.Seek, Cue.Resume, Cue.Lose, Cue.Recover];
        double[] values = [12.3, 0, 0, -7.4, 21, 9, 40.2, 0, 6.1, 0, 0, 0];
        for (int i = 0; i < 36; i++) script.Add(new(4 + i * 1.25, cues[i % 12], values[i % 12]));
        return new(started, [.. script], 4 + 36 * 1.25);
    }

    // ------------------------------------------------------------ prove

    /// <param name="folder">Dove vanno le fotografie delle pagine.</param>
    public static int Browsers(string folder, int part)
    {
        Directory.CreateDirectory(folder);
        var parts = new Func<Checks, string, Task>[] { Pages, Events, Outages, Nervous, Patience };
        int failed = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            if (part != 0 && part != i + 1) continue;
            var checks = new Checks();
            parts[i](checks, folder).GetAwaiter().GetResult();
            failed += checks.Result();
        }
        return failed;
    }

    static async Task Pages(Checks c, string folder)
    {
        await using var room = await Room.Open(false);
        var (phone, a, b, screens) = (room.Phone, room.A, room.B, room.Screens);
        string File_(string name) => Path.Combine(folder, name + ".png");
        c.That(true, $"Edge {room.Edge.Version}, tre identità separate: 440×956 a 3x, 1920×1080, 1280×720");

        await a.Until("document.querySelector('#simbolo.visibile .nome')"); await phone.Until("document.querySelector('#attesa svg')");
        await phone.Shot(File_("r01-telefono-richiesta")); await a.Shot(File_("r02-tv-simbolo"));
        string asked = room.Hub.Devices.First(d => d.Role == Role.Phone).Symbol.Name;
        c.That(await phone.Eval("document.getElementById('nome').textContent") == asked && await phone.Eval("document.getElementById('telecomando').offsetWidth") == "0", "il telefono mostra il simbolo che vede il PC, e nient'altro");
        c.That(await a.Eval("document.cookie") == "" && !(await a.Eval("location.href")).Contains('?'), "la pagina non può leggere la credenziale, e nell'indirizzo non c'è");
        await room.Admit();
        await phone.Until("document.querySelectorAll('#richieste .scheda').length==2");
        await phone.Shot(File_("r03-telefono-due-richieste"));

        string nameA = await room.Pair(a), signB = await Room.Sign(b);
        c.That(room.Where(nameA) == Standing.Ready && room.Where(signB) == Standing.Asking && await a.Eval("document.getElementById('simbolo').offsetWidth") == "0", "confermato il simbolo di A, solo A è associata e il simbolo sparisce");
        await phone.Press("Rifiuta", signB);
        c.That(await b.Until("document.getElementById('simbolo').offsetWidth==0") && room.Where(signB) == null, "simbolo rifiutato: B torna neutra e non resta associata");
        await b.Reload(); await Task.Delay(300);
        string nameB = await room.Pair(b);

        // Un'altra pagina con comandi sbagliati, mandati dalla console della TV vera.
        await a.Eval("strofa.link.send({type:'size',value:1.7})");
        await Task.Delay(300);
        c.That(room.Hub.Size == 1, "un comando scritto nella pagina della TV non ha effetto");
        c.That(await Wait(() => room.Where(nameA) == Standing.Ready), "e la pagina rientra da sola");

        // Una notizia dal PC mentre il dito è già sul pulsante.
        var (x, y) = await phone.Aim("Mostra", nameB);
        await phone.Mouse("mousePressed", x, y);
        int told = int.Parse(await phone.Eval("strofa.link.seq"));
        await phone.Eval("strofa.link.send({type:'size',value:1.05})");
        await phone.Until($"strofa.link.seq>{told}");
        await phone.Mouse("mouseReleased", x, y);
        c.That(await Wait(() => room.Hub.Devices.Any(d => d.Symbol.Name == nameB) && b.Eval("strofa.link.busy").Result == "True", 2), "un tocco non si perde se proprio in quel momento arriva una notizia dal PC");
        await phone.Press("Termina su questa TV", nameB);
        await phone.Eval("strofa.link.send({type:'size',value:1})");
        await Wait(() => room.Hub.Size == 1);

        double started = Qpc.Now - 47.6;
        screens.Simulate(new Simulation(started, [], 300));
        await phone.Until("document.getElementById('titolo').textContent.indexOf('Scena A')==0");
        c.That((await phone.Eval("document.getElementById('titolo').textContent")).Contains("Simulazione") && await a.Eval("document.querySelectorAll('.frase').length") == "0", "il telefono vede scena ed etichetta; le TV, non ancora scelte, non hanno testo");
        await phone.Press("Mostra", nameA);
        c.That(await a.Until("document.querySelector('.accesa-scena .attivo .frase')") && await Wait(() => room.Where(nameA) == Standing.Showing) && room.Where(nameB) == Standing.Ready, "«Mostra» accende A e lascia B com'era");
        await a.Eval(Recorder); await Task.Delay(700);
        var frames = await Record(a);
        c.That(frames.Length > 20 && frames.Skip(5).All(f => Right(new Simulation(started, [], 300), f)), $"A entra a metà brano già allineata, su {frames.Length} fotogrammi");
        await Task.Delay(500);
        await a.Shot(File_("r04-tv-scena-a")); await phone.Shot(File_("r05-telefono-telecomando"));

        // Dimensione del testo.
        string Pixels = "parseFloat(document.querySelector('.strato.attivo').style.fontSize)";
        double before = double.Parse(await a.Eval(Pixels), CultureInfo.InvariantCulture);
        string occurrence = await a.Eval("strofa.stage.occurrence");
        await phone.Eval("(function(){var m=document.getElementById('misura');m.value=150;m.dispatchEvent(new Event('input'));})()");
        c.That(await a.Until($"{Pixels}!={before.ToString(CultureInfo.InvariantCulture)}") && await a.Eval("strofa.stage.occurrence") == occurrence, $"la dimensione cambia dal telefono senza riavviare la scena: da {before:0} a {await a.Eval(Pixels)} pixel");
        c.That(await a.Eval("(function(){var t=document.querySelector('.attivo .blocco').getBoundingClientRect();return t.left>=0&&t.right<=innerWidth&&t.top>=0&&t.bottom<=innerHeight})()") == "True", "e il testo resta dentro lo schermo");
        await a.Shot(File_("r06-tv-testo-grande"));
        await phone.Eval("(function(){var m=document.getElementById('misura');m.value=100;m.dispatchEvent(new Event('input'));})()");

        await phone.Press("Mostra", nameB);
        await Wait(() => room.Where(nameB) == Standing.Showing);
        await b.Shot(File_("r07-tv-scena-b"));
        await phone.Press("+", nameB); await phone.Press("+", nameB);
        bool told40 = await phone.Until("document.body.textContent.indexOf('40 ms')>0");
        await b.Eval(Recorder); await a.Eval("window.registro.splice(0)"); await Task.Delay(1800);
        double Ahead(Frame[] seen) => Percentile(seen.Where(f => f.On && !double.IsNaN(f.Position)).Select(f => f.Position - new Simulation(started, [], 300).At(f.At).Position), .5) * 1000;
        double aheadA = Ahead(await Record(a)), aheadB = Ahead(await Record(b));
        c.That(told40 && Math.Abs(aheadB - 40) < 12 && Math.Abs(aheadA) < 12, $"l'anticipo di uno schermo vale solo per lui: B avanti di {aheadB:0} ms, A di {aheadA:0} ms");
        await phone.Press("Termina su questa TV", nameA);
        c.That(await a.Until("!document.querySelector('.accesa-scena')") && room.Where(nameA) == Standing.Ready && room.Where(nameB) == Standing.Showing, "«Termina» oscura A; B continua");
        await Task.Delay(900);
        c.That(await a.Eval("document.querySelector('.scena').textContent") == "" && await a.Eval("strofa.stage.lines===null") == "True", "e nella pagina di A non resta il testo");
        await a.Shot(File_("r08-tv-terminata"));

        // Anteprima spenta.
        await phone.Eval("document.getElementById('mostra-anteprima').click()");
        await Task.Delay(300);
        string seq = await phone.Eval("strofa.link.seq");
        await Task.Delay(2600);
        c.That(await phone.Eval("strofa.link.seq") == seq && await phone.Eval("document.getElementById('anteprima').offsetWidth") == "0", "spenta l'anteprima, al telefono non arriva più nulla finché non cambia qualcosa");

        // Pagina chiusa e riaperta, dati cancellati.
        string context = b.Context;
        await b.Close();
        c.That(await Wait(() => room.Where(nameB) == Standing.Closed) && await phone.Until("document.body.textContent.indexOf('Non disponibile')>0"), "chiusa la pagina, B è associata ma non disponibile");
        await phone.Shot(File_("r09-telefono-non-disponibile"));
        b = await room.Edge.Open(room.Url(2) + "/tv", 1280, 720, context: context);
        c.That(await b.Until("document.querySelector('.accesa-scena .attivo .frase')"), "riaperta, riprende da sola dal punto giusto");
        await b.Forget(); await b.Reload();
        c.That(await b.Until("document.querySelector('#simbolo.visibile .nome')") && await b.Eval("document.querySelectorAll('.frase').length") == "0", "cancellati i suoi dati, B riparte da un simbolo");

        // Telefono revocato, poi PC spento e riacceso.
        room.Hub.Revoke(room.Hub.Devices.First(d => d.Role == Role.Phone).Id);
        c.That(await phone.Until("document.getElementById('telecomando').offsetWidth==0&&document.getElementById('ancora').offsetWidth>0"), "revocato, il telefono perde il telecomando e può solo chiedere di nuovo");
        await phone.Press("Chiedi di nuovo");
        c.That(await Wait(() => room.Hub.Devices.Any(d => d.Role == Role.Phone && d.Standing == Standing.Asking)), "e la richiesta torna al PC");
        int port = screens.Server!.Port;
        screens.Stop();
        await Task.Delay(1200);
        room.Light(port);
        c.That(await a.Until("document.querySelector('#simbolo.visibile .nome')", 6), "riavviato il PC, la TV chiede da sola una nuova associazione, senza ricaricare la pagina");
    }

    static async Task Events(Checks c, string folder)
    {
        await using var room = await Room.Open();
        var tabs = new[] { room.A, room.B };
        foreach (var tab in tabs) { await tab.Eval(Recorder); await tab.Origin(); }
        double started = Qpc.Now + .2;
        var sim = Dense(started);
        // A riceve tutto con 30 ms di ritardo in più: lo scarto tra gli orologi deve tenerne conto.
        room.Screens.Simulate(sim);
        while (!sim.Over(Qpc.Now + .1)) await Task.Delay(100);
        foreach (var (tab, name) in new[] { (room.A, "TV A, 1920×1080"), (room.B, "TV B, 1280×720") })
        {
            var frames = await Record(tab);
            var (reaction, error, bad) = Judge(sim, started, frames);
            foreach (var b in bad.Take(5)) Console.WriteLine("      " + b);
            c.That(bad.Length == 0 && reaction.Length == 36, $"{name}: dopo ognuno dei 36 eventi mostra il contenuto giusto fino all'evento dopo ({frames.Length} fotogrammi, precisione della misura {tab.Uncertainty * 1000:0.0} ms)");
            c.That(Percentile(reaction, .95) <= .1, $"{name}: tempo dall'evento al primo fotogramma giusto, mediano {Percentile(reaction, .5) * 1000:0} ms, p95 {Percentile(reaction, .95) * 1000:0} ms, massimo {reaction.Max() * 1000:0} ms");
            c.That(Percentile(error, .95) <= .1, $"{name}: scarto tra posizione prevista e disegnata su {error.Length} fotogrammi, mediano {Percentile(error, .5) * 1000:0.0} ms, p95 {Percentile(error, .95) * 1000:0.0} ms, massimo {error.Max() * 1000:0.0} ms");
        }
    }

    static async Task Outages(Checks c, string folder)
    {
        await using var room = await Room.Open();
        var tabs = new[] { room.A, room.B };
        foreach (var tab in tabs) { await tab.Eval(Recorder); await tab.Origin(); }
        double started = Qpc.Now;
        // Un salto ogni tre secondi, così ciò che si vedeva prima dell'interruzione è sempre sbagliato dopo.
        var sim = new Simulation(started, [.. Enumerable.Range(1, 40).Select(i => new Simulation.Step(i * 3.1, Cue.Seek, i % 2 == 0 ? -14.3 : 17.7))], 130);
        room.Screens.Simulate(sim);
        await Task.Delay(1500);

        var recoveries = new List<double>();
        foreach (var (cable, seconds, freeze) in new[] { (1, 2.0, false), (2, 7.0, false), (1, 7.0, true), (2, 3.5, true) })
        {
            var (hit, safe) = cable == 1 ? (room.A, room.B) : (room.B, room.A);
            string what = $"{(freeze ? "Wi-Fi fuori portata" : "collegamento staccato")} per {seconds:0.0} s";
            foreach (var tab in tabs) await Record(tab);
            double cut = Qpc.Now;
            if (freeze) room.Cables[cable].Freeze(); else room.Cables[cable].Cut();
            await Task.Delay((int)(seconds * 1000));
            var during = await Record(hit);
            double mended = Qpc.Now;
            room.Cables[cable].Mend();
            await Task.Delay(2600);
            var after = await Record(hit);
            int last = Array.FindLastIndex(after, f => !Right(sim, f) && f.At > mended);
            double back = last < 0 ? 0 : after[Math.Min(last + 1, after.Length - 1)].At - mended;
            // Un salto subito dopo il ripristino conta come evento, non come ritardo della ripresa: basta il primo tratto giusto di mezzo secondo.
            for (int i = 0; i < after.Length; i++) if (after[i].At > mended && after.Skip(i).TakeWhile(f => f.At < after[i].At + .5).All(f => Right(sim, f))) { back = after[i].At - mended; break; }
            recoveries.Add(back);
            c.That(back <= 2, $"{what}: di nuovo giusta {back * 1000:0} ms dopo il ripristino");
            if (seconds > 6)
            {
                double dark = during.FirstOrDefault(f => !f.On && f.At > cut).At - cut;
                // L'ultima notizia può essere arrivata fino a un secondo prima dell'interruzione.
                c.That(dark is > 3.8 and < 5.5 && during.Where(f => f.At > cut + 5.5).All(f => !f.On), $"{what}: dopo {dark:0.0} s smette di prevedere e si oscura");
            }
            var other = await Record(safe);
            c.That(other.Count(f => !Right(sim, f)) < other.Length * .03, $"intanto l'altra TV non se ne accorge ({other.Count(f => !Right(sim, f))} fotogrammi di assestamento su {other.Length})");
        }
        c.That(recoveries.Max() <= 2, $"ripresa più lenta: {recoveries.Max() * 1000:0} ms");

        // Messaggi in ritardo: arrivano tardi ma dicono a quale istante si riferiscono.
        room.Cables[1].Delay = 400;
        await Task.Delay(1000); await Record(room.A);
        await Task.Delay(6000);
        var late = (await Record(room.A)).Where(f => !double.IsNaN(f.Position) && f.On).ToArray();
        // Subito dopo un salto la notizia non è ancora arrivata: si giudicano gli istanti in cui poteva essere arrivata.
        double[] errors = [.. late.Where(f => (f.At - started) % 3.1 > .6).Select(f => Math.Abs(f.Position - sim.At(f.At).Position))];
        c.That(errors.Length > 50 && Percentile(errors, .95) <= .1, $"con 400 ms di ritardo sui messaggi lo scarto resta p95 {Percentile(errors, .95) * 1000:0.0} ms su {errors.Length} fotogrammi");
    }

    /// <summary>Una rete che va e viene: decine di interruzioni brevi, di durata casuale, su ogni TV. Serve a trovare ciò che va storto solo ogni tanto.</summary>
    static async Task Nervous(Checks c, string folder)
    {
        await using var room = await Room.Open();
        room.Screens.Simulate(new Simulation(Qpc.Now, [], 230));
        var times = await Task.WhenAll(new[] { (Tab: room.A, Cable: 1), (Tab: room.B, Cable: 2) }.Select(async tv =>
        {
            var (random, back) = (new Random(tv.Cable), new List<double>());
            await tv.Tab.Until("document.querySelector('.accesa-scena')");
            for (int i = 0; i < 25; i++)
            {
                bool freeze = random.Next(4) == 0;
                if (freeze) room.Cables[tv.Cable].Freeze(); else room.Cables[tv.Cable].Cut();
                await Task.Delay(random.Next(5, 900));
                double mended = Qpc.Now;
                await tv.Tab.Eval("window.prima=strofa.link.seq");
                room.Cables[tv.Cable].Mend();
                // Un filo congelato non torna: il collegamento vecchio va abbandonato, e la pagina lo capisce dal silenzio.
                bool ok = await tv.Tab.Until("strofa.link.seq>window.prima&&performance.now()-strofa.link.heard<1500&&document.querySelector('.accesa-scena .attivo .frase')", 6);
                back.Add(Qpc.Now - mended);
                if (!ok) { Console.WriteLine($"      TV {tv.Cable}, giro {i}, {(freeze ? "congelata" : "staccata")}: " + await tv.Tab.Eval("JSON.stringify({muta:performance.now()-strofa.link.heard,associata:strofa.link.trusted,ferma:strofa.link.stopped,fine:strofa.link.why,numero:strofa.link.seq,orologio:strofa.link.clock.known,scena:document.querySelector('.scena').className,simbolo:document.getElementById('simbolo').className})") + " " + string.Join("; ", room.Hub.Devices.Select(d => d.Name + " " + d.Standing))); break; }
                await Task.Delay(random.Next(50, 500));
            }
            return back;
        }));
        foreach (var (back, i) in times.Select((b, i) => (b, i))) c.That(back.Count == 25 && back.Max() <= 2, $"TV {"AB"[i]}: {back.Count} interruzioni brevi, sempre tornata; ripresa mediana {Percentile(back, .5) * 1000:0} ms, la più lenta {back.Max() * 1000:0} ms");
    }

    /// <summary>Chi guida la TV può metterci un po': il simbolo resta quello per tutta la sua validità, e quando smette, smette davvero.</summary>
    static async Task Patience(Checks c, string folder)
    {
        const double Long = 42;
        await using var room = await Room.Open(false, new Terms(60, 5));
        await using var hasty = await Room.Open(false, new Terms(4, 2));
        await room.Admit();
        string nameB = await room.Pair(room.B);
        await room.Phone.Press("Mostra", nameB);
        var sim = new Simulation(Qpc.Now, [], 200);
        room.Screens.Simulate(sim);
        await room.B.Until("document.querySelector('.accesa-scena .attivo .frase')");
        await room.B.Eval(Recorder); await room.B.Origin();

        // La TV A aspetta e basta. Intanto a B il PC risponde alle richieste semplici, ma i WebSocket non partono più: un proxy, un antivirus, un router capriccioso.
        double from = Qpc.Now;
        string sign = await Room.Sign(room.A), id = room.Hub.Devices.First(d => d.Symbol.Name == sign).Id;
        await room.B.Eval("(function(){window.vero=WebSocket;window.WebSocket=function(){var s=this;s.readyState=0;s.close=function(){};setTimeout(function(){if(s.onerror)s.onerror();},60);}})()");
        room.Cables[2].Cut(); room.Cables[2].Mend();
        double cut = Qpc.Now;
        var (signs, asks, frames) = (new HashSet<string>(), new HashSet<string>(), new List<Frame>());
        string Gone = "document.querySelector('#simbolo.visibile')?1:0";
        int back = 0, asked = 0;
        while (Qpc.Now < from + Long)
        {
            await Task.Delay(250);
            signs.Add(await Room.Sign(room.A));
            asks.Add(string.Join(",", room.Hub.Devices.Where(d => d.Role == Role.Screen && d.Standing == Standing.Asking).Select(d => d.Id)));
            frames.AddRange(await Record(room.B));
            // Con richieste da quattro secondi e due tentativi, dopo una decina di secondi nessuno deve più chiedere nulla.
            if (Qpc.Now < from + 12) continue;
            if (await hasty.A.Eval(Gone) == "1") back++;
            if (hasty.Hub.Devices.Any(d => d.Standing == Standing.Asking)) asked++;
        }
        c.That(signs.Count == 1 && asks.SetEquals([id]), $"per {Long:0} s la TV mostra sempre lo stesso simbolo e la richiesta resta la stessa ({signs.Count} simboli, {asks.Count} richieste)");
        c.That(await room.Pair(room.A) == sign, "e alla fine si può ancora confermare");
        c.That(back == 0 && asked == 0, $"finiti i tentativi, TV e telefono non ricominciano a chiedere da soli ({back} e {asked} volte su {(Long - 12) * 4:0})");
        double dark = frames.FirstOrDefault(f => !f.On && f.At > cut).At - cut;
        c.That(dark is > 3.8 and < 5.5 && frames.Where(f => f.At > cut + 5.5).All(f => !f.On), dark < 0 ? "senza notizie della scena la TV non si è mai oscurata" : $"senza notizie della scena la TV si oscura dopo {dark:0.0} s, anche se il PC risponde ancora alle richieste semplici");
        await room.B.Eval("(function(){window.WebSocket=window.vero})()");
        c.That(await room.B.Until("document.querySelector('.accesa-scena .attivo .frase')", 3), "e riprende appena il collegamento torna");
        await hasty.Phone.Press("Chiedi di nuovo");
        c.That(await Wait(() => hasty.Hub.Devices.Any(d => d.Role == Role.Phone && d.Standing == Standing.Asking)), "il telefono può sempre chiedere di nuovo");
    }

    /// <summary>
    /// Il telefono sparisce davvero: prima bloccato, poi senza rete per oltre cinque minuti, mentre la sorgente cambia di continuo.
    /// Dura quanto la simulazione, sei minuti e mezzo.
    /// </summary>
    public static int Long(string folder) => LongRun(folder).GetAwaiter().GetResult();

    static async Task<int> LongRun(string folder)
    {
        Directory.CreateDirectory(folder);
        var c = new Checks();
        await using var room = await Room.Open();
        var tabs = new[] { room.A, room.B };
        foreach (var tab in tabs) { await tab.Eval(Recorder); await tab.Origin(); }
        double started = Qpc.Now;
        var sim = new Simulation(started);
        room.Screens.Simulate(sim);
        await Task.Delay(8000);
        await room.Phone.Sleep(true);
        await Task.Delay(7000);
        double gone = Qpc.Now;
        room.Cables[0].Cut();
        var frames = tabs.Select(_ => new List<Frame>()).ToArray();
        while (Qpc.Now - started < 372) { await Task.Delay(5000); for (int i = 0; i < 2; i++) frames[i].AddRange(await Record(tabs[i])); }
        double away = Qpc.Now - gone;
        string before = await room.A.Eval("strofa.stage.occurrence");
        room.Cables[0].Mend();
        await room.Phone.Sleep(false);
        c.That(away >= 300, $"telefono bloccato e poi senza rete per {away / 60:0.0} minuti");
        c.That(await room.Phone.Until("document.getElementById('collegamento').textContent=='Collegato al PC'", 5) && await room.Phone.Until("document.body.textContent.indexOf('In visualizzazione')>0", 5), "al ritorno il telefono rilegge lo stato dal PC");
        c.That(await room.A.Eval("strofa.stage.occurrence") == before, "e il suo ritorno non riavvia la scena");
        for (int i = 0; i < 2; i++) frames[i].AddRange(await Record(tabs[i]));
        // L'ultimo evento è dopo il ritorno del telefono: si giudicano quelli avvenuti mentre mancava.
        var part = new Simulation(started, [.. sim.Parts.Skip(1).Select(p => new Simulation.Step(p.From, Cue.Pause))], 0);
        for (int i = 0; i < 2; i++)
        {
            var seen = frames[i].Where(f => f.At > gone).ToArray();
            var wrong = seen.Where(f => !Right(sim, f)).ToArray();
            var error = seen.Where(f => f.On && !double.IsNaN(f.Position) && sim.At(f.At).State != SceneState.Lost && Right(sim, f)).Select(f => Math.Abs(f.Position - sim.At(f.At).Position)).ToArray();
            int events = sim.Parts.Count(p => started + p.From > gone && started + p.From < gone + away), followed = 0;
            foreach (var p in sim.Parts.Where(p => started + p.From > gone && started + p.From < gone + away))
                if (seen.Where(f => f.At > started + p.From + .3 && f.At < started + p.From + 2.5).ToArray() is { Length: > 30 } then && then.All(f => Right(sim, f))) followed++;
            c.That(followed == events && events >= 20, $"TV {"AB"[i]}: seguiti {followed} eventi su {events} mentre il telefono mancava");
            c.That(wrong.Length < seen.Length * .005 && Percentile(error, .95) <= .1, $"TV {"AB"[i]}: {seen.Length} fotogrammi, {wrong.Length} di assestamento; scarto p95 {Percentile(error, .95) * 1000:0.0} ms, massimo {error.Max() * 1000:0.0} ms");
        }
        return c.Result();
    }
}