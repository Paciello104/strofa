using System.Diagnostics;
using System.Runtime.InteropServices;
using Strofa.Media;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Sincronizzazione con un lettore vero mentre suona. Aspetta che l'utente prema play, poi osserva e misura: non comanda nulla.
/// Il momento in cui il suono parte o si ferma viene dall'indicatore di livello di Windows, lo stesso del mixer del volume:
/// è un solo numero per volta, l'audio non viene né letto né registrato.
/// </summary>
static class Listening
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

    const float Audible = .0015f;

    public static int Run(string player, double wait, double seconds)
    {
        timeBeginPeriod(1);
        using var session = new WindowsSession([player], () => { });
        session.Start();
        for (int i = 0; i < 60 && session.Track == null; i++) Thread.Sleep(50);
        if (session.Track is not { } track) { Console.WriteLine($"{player} non ha un brano aperto. {session.Problem}"); return 3; }
        for (int i = 0; i < 40 && session.Cover == null; i++) Thread.Sleep(50);
        Console.WriteLine($"brano presente, {track.Duration:0} s; copertina {(session.Cover is { } c ? $"{c.Width}x{c.Height}" : "assente")}");

        var meter = new Meter(player);
        double begun = Qpc.Now, started = 0, last = 0, lastPosition = 0, meterAt = 0;
        double paused = session.PositionAt(begun);        // dove si è fermato: da lì riparte il suono
        bool playing = session.Playing, loud = false;
        if (playing) { started = begun; Console.WriteLine("già in riproduzione"); }
        double silentSince = begun, soundAt = 0, statusAt = 0, stoppedAt = 0;
        int seeks = session.Seeks, updates = session.Updates, back = 0, resumes = 0, songs = 0;
        double worstStep = 0, levelAt = 0;
        var levels = new List<float>();                   // livello ogni centesimo di secondo: solo numeri tra 0 e 1, per tarare le onde
        var errors = new List<double>();
        var leads = new List<double>();

        while (true)
        {
            double now = Qpc.Now;
            if (started == 0 && now - begun > wait) { Console.WriteLine($"nessuna riproduzione in {wait:0} s"); return 3; }
            if (started != 0 && now - started > seconds) break;
            if (now - meterAt > 2 && !loud) { meterAt = now; meter.Find(); }      // il canale audio può nascere solo alla ripresa

            bool nowPlaying = session.Playing;
            double position = session.PositionAt(now);
            float level = meter.Level();
            if (nowPlaying && started != 0 && now - levelAt >= .01) { levelAt = now; levels.Add(level); }

            if (level > Audible) { if (!loud && now - silentSince > .25) { soundAt = now; loud = true; } silentSince = now; }
            else if (loud && now - silentSince > .25) { loud = false; stoppedAt = silentSince; }

            if (session.Track is { } heard && heard.Key != track.Key)
            {
                track = heard; songs++;
                Console.WriteLine($"{now - begun,6:0.0} s  cambio brano: {heard.Duration:0} s, posizione {position:0.00} s");
                last = 0; seeks = session.Seeks;
            }
            if (nowPlaying != playing)
            {
                playing = nowPlaying;
                last = 0;
                if (playing) { statusAt = now; if (started == 0) started = now; Console.WriteLine($"{now - begun,6:0.0} s  ripresa da {paused:0.00} s"); resumes++; }
                else Console.WriteLine($"{now - begun,6:0.0} s  pausa a {position:0.00} s");
            }
            // Un secondo e mezzo dopo la ripresa l'orologio si è assestato: si torna indietro fino al primo suono.
            if (playing && statusAt != 0 && now - statusAt > 1.5)
            {
                if (soundAt > statusAt - 1.5 && session.Seeks - seeks <= 1)
                {
                    double lead = position - (now - soundAt) - paused;
                    leads.Add(lead);
                    Console.WriteLine($"          posizione prima {paused:0.00} s, ora {position:0.00} s; primo suono {(soundAt - statusAt) * 1000:+0;-0} ms rispetto all'avviso di Windows; il testo è {(lead >= 0 ? "in anticipo" : "in ritardo")} di {Math.Abs(lead) * 1000:0} ms sul suono");
                }
                else Console.WriteLine("          suono non rilevato: uscita audio su un altro dispositivo, volume a zero o salto subito dopo");
                statusAt = 0; seeks = session.Seeks;
            }
            if (!playing) paused = position;

            if (playing && statusAt == 0)
            {
                bool jumped = session.Seeks != seeks;
                if (jumped) { seeks = session.Seeks; Console.WriteLine($"{now - begun,6:0.0} s  salto a {position:0.00} s"); last = 0; }
                if (last != 0)
                {
                    double step = position - lastPosition - (now - last);
                    worstStep = Math.Max(worstStep, Math.Abs(step));
                    if (position < lastPosition - 1e-6) back++;
                }
                (last, lastPosition) = (now, position);
                if (session.Updates != updates && !jumped)
                {
                    errors.Add(session.LastError);
                    Console.WriteLine($"{now - begun,6:0.0} s  aggiornamento a {position:0.00} s, scarto {session.LastError * 1000:+0;-0} ms");
                }
            }
            updates = session.Updates;
            Thread.Sleep(2);
        }

        if (levels.Count > 100)
        {
            var order = levels.Order().ToArray();
            var spans = levels.Chunk(100).Select(c => c.Max() - c.Min()).Order().ToArray();
            string At(float[] values, double share) => $"{values[(int)((values.Length - 1) * share)]:0.00}";
            Console.WriteLine($"livello: 5% {At(order, .05)}, 25% {At(order, .25)}, metà {At(order, .5)}, 75% {At(order, .75)}, 95% {At(order, .95)}; escursione in un secondo {At(spans, .1)} / {At(spans, .5)} / {At(spans, .9)}");
        }
        var checks = new Checks();
        var sorted = errors.Select(Math.Abs).Order().ToArray();
        Console.WriteLine($"riprese {resumes}, cambi di brano {songs}, aggiornamenti di posizione {errors.Count} in {seconds:0} s");
        if (sorted.Length > 0) checks.That(sorted[^1] < .1, $"Scarto tra orologio del programma e posizione dichiarata: mediana {sorted[sorted.Length / 2] * 1000:0} ms, massimo {sorted[^1] * 1000:0} ms");
        checks.That(back == 0 && worstStep < .02, $"Il testo scorre senza strappi: correzione massima tra due letture {worstStep * 1000:0.0} ms, ritorni indietro {back}");
        if (leads.Count > 0) checks.That(leads.All(l => Math.Abs(l) < .1), $"Testo rispetto al suono dopo una ripresa: {string.Join(", ", leads.Select(l => $"{l * 1000:+0;-0} ms"))}");
        else Console.WriteLine("nota   nessuna ripresa misurata: il confronto con il suono richiede pausa e play");
        return checks.Result();
    }

    /// <summary>Livello del suono di un solo programma, come lo mostra il mixer di Windows.</summary>
    sealed class Meter(string process)
    {
        readonly List<IAudioMeterInformation> _meters = [];

        public void Find()
        {
            _meters.Clear();
            var ids = Process.GetProcessesByName(process).Select(p => (uint)p.Id).ToHashSet();
            var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
            devices.EnumAudioEndpoints(0, 1, out var all);
            all.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                all.Item(i, out var device);
                var iid = typeof(IAudioSessionManager2).GUID;
                if (device.Activate(ref iid, 23, 0, out var found) < 0) continue;
                ((IAudioSessionManager2)found).GetSessionEnumerator(out var sessions);
                sessions.GetCount(out int n);
                for (int k = 0; k < n; k++)
                {
                    sessions.GetSession(k, out var control);
                    if (control is IAudioSessionControl2 c && c.GetProcessId(out uint id) >= 0 && ids.Contains(id)) _meters.Add((IAudioMeterInformation)control);
                }
            }
        }

        public float Level()
        {
            float most = 0;
            foreach (var meter in _meters) if (meter.GetPeakValue(out float level) >= 0) most = Math.Max(most, level);
            return most;
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices); }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int index, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object found); }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(nint id, int flags, out nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint id, int flags, out nint volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object control); }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(); void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath(); void GetGroupingParam(); void SetGroupingParam(); void Register(); void Unregister();
        void GetSessionIdentifier(); void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint id);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float level); }
}
