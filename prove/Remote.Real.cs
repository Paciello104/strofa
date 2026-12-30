using System.Diagnostics;
using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Il programma pubblicato, avviato come farebbe una persona e comandato da fuori: clic sul pannello vero, pagine vere in Edge.
/// Serve a sapere che anche il file unico, da cui è stato tolto il codice che sembrava inutile, sa fare tutto; e quanto consuma.
/// Usa una cartella dati temporanea e resta su questo PC.
/// </summary>
static partial class Remote
{
    [DllImport("ntdll.dll")] static extern unsafe int NtQuerySystemInformation(int kind, byte* buffer, int size, out int needed);
    [DllImport("user32.dll")] static extern unsafe bool EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern unsafe int GetWindowTextW(nint window, char* text, int length);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("kernel32.dll")] static extern nint OpenThread(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern unsafe int GetThreadDescription(nint thread, char** text);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);

    sealed unsafe class Launched(string exe, string folder, params string[] args) : IDisposable
    {
        public readonly Process Process = Launch(exe, folder, args);
        nint _panel;
        [ThreadStatic] static (uint Process, nint Found) s_looking;

        static Process Launch(string exe, string folder, string[] args)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "impostazioni.json"), """{ "version": 2, "spotify": false, "onlineLyrics": false, "mode": 2, "studio": { "visible": true, "x": 2620, "y": 30, "width": 1616, "height": 999 }, "overlay": { "visible": false }, "visualizer": { "visible": false }, "obs": { "visible": false } }""");
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in args.Concat(["--dati", folder])) start.ArgumentList.Add(a);
            return Process.Start(start)!;
        }

        [UnmanagedCallersOnly]
        static int Look(nint window, nint _)
        {
            Win32.GetWindowThreadProcessId(window, out uint process);
            if (process != s_looking.Process || !IsWindowVisible(window)) return 1;
            char* text = stackalloc char[16];
            if (new string(text, 0, GetWindowTextW(window, text, 16)) != "Strofa") return 1;
            s_looking.Found = window;
            return 0;
        }
        public nint Panel()
        {
            s_looking = ((uint)Process.Id, 0);
            EnumWindows(&Look, 0);
            return _panel = s_looking.Found;
        }
        public (int W, int H) Inside() { Rect r; Win32.GetClientRect(_panel, &r); return (r.Width, r.Height); }
        /// <summary>Preme un comando per nome, come lo trova un lettore dello schermo: così la prova non dipende da dove sta.</summary>
        public bool Press(string name, int role = 0)
        {
            var panel = new Live.Window(_panel);
            for (int i = 0; i < 40 && panel.Find(name, role) is not { Box.Width: > 0 }; i++) Thread.Sleep(100);
            bool found = panel.Click(name, role);
            Thread.Sleep(250);
            return found;
        }
        public void ClosePanel() => Win32.PostMessageW(_panel, 0x10, 0, 0);

        /// <summary>Quante volte i thread del programma hanno ricevuto un processore: ogni risveglio ne costa almeno uno.</summary>
        Dictionary<int, uint> Switches()
        {
            var buffer = new byte[4 << 20];
            fixed (byte* start = buffer)
            {
                var found = new Dictionary<int, uint>();
                if (NtQuerySystemInformation(5, start, buffer.Length, out _) != 0) return found;
                for (byte* p = start; ; p += *(uint*)p)
                {
                    if (*(nint*)(p + 0x50) == Process.Id)
                    {
                        for (int i = 0; i < *(int*)(p + 4); i++) { byte* thread = p + 0x100 + i * 80; found[(int)*(nint*)(thread + 48)] = *(uint*)(thread + 64); }
                        return found;
                    }
                    if (*(uint*)p == 0) return found;
                }
            }
        }

        public (double Cpu, double Memory, double Private, double Switches) Measure(double seconds)
        {
            Process.Refresh();
            var (cpu, switches, from) = (Process.TotalProcessorTime, Switches(), Qpc.Now);
            Thread.Sleep((int)(seconds * 1000));
            Process.Refresh();
            double elapsed = Qpc.Now - from;
            var each = Switches().Select(t => (t.Key, Rate: (t.Value - switches.GetValueOrDefault(t.Key)) / elapsed)).OrderByDescending(t => t.Rate).ToArray();
            Busiest = string.Join(", ", each.Take(4).Where(t => t.Rate >= 1).Select(t => $"{Name(t.Key)} {t.Rate:0}"));
            return ((Process.TotalProcessorTime - cpu).TotalSeconds / elapsed / Environment.ProcessorCount * 100, Process.WorkingSet64 / 1048576.0, Process.PrivateMemorySize64 / 1048576.0, each.Sum(t => t.Rate));
        }
        /// <summary>I thread che si sono svegliati di più nell'ultima misura.</summary>
        public string Busiest { get; private set; } = "";
        static string Name(int id)
        {
            nint thread = OpenThread(0x800, false, id);
            char* text = null;
            string name = thread != 0 && GetThreadDescription(thread, &text) >= 0 && *text != 0 ? new string(text) : "senza nome";
            Marshal.FreeHGlobal((nint)text);
            if (thread != 0) CloseHandle(thread);
            return name;
        }

        public void Dispose() { try { Process.Kill(); Process.WaitForExit(5000); } catch (InvalidOperationException) { } Process.Dispose(); }
    }

    /// <param name="old">La versione precedente, per confronto a funzione spenta; può mancare.</param>
    public static int Published(string exe, string folder, string? old) => PublishedRun(exe, folder, old).GetAwaiter().GetResult();

    static async Task<int> PublishedRun(string exe, string folder, string? old)
    {
        const double Long = 14;
        Directory.CreateDirectory(folder);
        string data = Path.Combine(Path.GetTempPath(), $"strofa-prove-v{Environment.ProcessId}-");
        var c = new Checks();
        var table = new List<string>();
        void Row(string name, Launched program, (double Cpu, double Memory, double Private, double Switches) m) { table.Add($"{name}: CPU {m.Cpu:0.000}%, RAM privata {m.Private:0} MB, in memoria {m.Memory:0} MB, {m.Switches:0} risvegli dei thread al secondo ({program.Busiest})"); Console.WriteLine("      " + table[^1]); }
        try
        {
            using var off = new Launched(exe, data + "spenta");
            using var before = old == null ? null : new Launched(old, data + "vecchia");
            using var on = new Launched(exe, data + "accesa", "--rete", "127.0.0.1");
            using var refused = new Launched(exe, data + "rifiutata", "--rete", "8.8.8.8");
            using var http = new HttpClient();
            string url = "";
            for (int i = 0; i < 100 && url == ""; i++)
            {
                await Task.Delay(100);
                for (int port = 47820; port < 47825 && url == ""; port++) try { if ((await http.GetAsync($"http://127.0.0.1:{port}/tv")).IsSuccessStatusCode) url = $"http://127.0.0.1:{port}"; } catch (HttpRequestException) { }
            }
            c.That(url != "", "il programma pubblicato, avviato con --rete, risponde a " + url);
            if (url == "") return c.Result();
            await Task.Delay(4000);
            on.Panel();
            var work = Displays.Main.Work;                       // su uno schermo più piccolo il pannello si restringe per starci
            c.That(on.Inside() == (1600, 960) || work.Height < 1060 && on.Inside().Item1 <= work.Width && on.Inside().Item2 is > 700 and var tall && tall < work.Height, $"pannello alla misura prevista: {on.Inside()}, area di lavoro {work.Width}×{work.Height}");
            c.That(on.Press("Impostazioni") && on.Press("Rete locale"), "la pagina Rete locale si raggiunge dal pannello iniziale con due clic");

            var idle = new[] { off, before, on }.Where(p => p != null).Select(p => Task.Run(() => p!.Measure(Long))).ToArray();
            await Task.WhenAll(idle);
            Row("spenta, pannello aperto", off, idle[0].Result);
            if (before != null) Row("versione precedente, pannello aperto", before, idle[1].Result);
            Row("accesa e nessuno collegato, pannello aperto", on, idle[^1].Result);

            using var edge = await Browser.Start();
            var phone = await edge.Open(url + "/mobile", 440, 956, 3, true);
            await phone.Until("document.querySelector('#attesa svg')");
            await Task.Delay(600);
            on.Press("Autorizza"); on.Press("Avvia la simulazione");
            c.That(await phone.Until("document.getElementById('telecomando').offsetWidth>0", 5), "telefono autorizzato con un clic sul pannello vero");
            c.That((await phone.Eval("document.getElementById('titolo').textContent")).Contains("Simulazione"), "la simulazione avviata dal pannello arriva al telefono");
            await phone.Eval("document.getElementById('mostra-anteprima').click()");

            on.ClosePanel();
            await Task.Delay(1000);
            c.That(!on.Process.HasExited && on.Panel() == 0, "chiuso il pannello, il programma resta acceso senza finestre");
            off.Panel(); off.ClosePanel();
            c.That(off.Process.WaitForExit(5000) && off.Process.ExitCode == 0, "a funzione spenta, chiudere il pannello chiude il programma come prima");

            var tvs = new List<Tab>();
            foreach (var (name, w, h) in new[] { ("una TV", 1920, 1080), ("due TV", 1280, 720) })
            {
                var tv = await edge.Open(url + "/tv", w, h);
                tvs.Add(tv);
                await tv.Until("document.querySelector('#simbolo.visibile .nome')");
                string sign = await Room.Sign(tv);
                await phone.Press("Associa", sign);
                await phone.Press("Mostra", sign);
                c.That(await tv.Until("document.querySelector('.accesa-scena .attivo .frase')", 6), $"{name}: il testo compare");
                await Task.Delay(1500);
                Row($"accesa, senza finestre, {name} in visualizzazione", on, await Task.Run(() => on.Measure(Long)));
            }
            await tvs[0].Shot(Path.Combine(folder, "v01-tv.png"));
            string Shown = "[].map.call(document.querySelectorAll('.attivo .accesa'),function(e){return e.textContent}).join(' ')", one = await tvs[0].Eval(Shown), two = await tvs[1].Eval(Shown);
            c.That(one.Length > 0, $"le due TV mostrano «{one}» e «{two}»");
            foreach (var tv in tvs) await tv.Close();
            await phone.Close();
            await Task.Delay(9000);
            Row("accesa, senza finestre, tutti scollegati", on, await Task.Run(() => on.Measure(Long)));
            bool answered = false;
            for (int port = 47820; port < 47825; port++) try { using var probe = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/tv"); if ($"http://127.0.0.1:{port}" != url) answered |= (await http.SendAsync(probe)).IsSuccessStatusCode; } catch (HttpRequestException) { }
            c.That(!answered && !refused.Process.HasExited, "con un indirizzo che non è di questo PC la funzione resta spenta");
        }
        finally
        {
            foreach (var name in new[] { "spenta", "vecchia", "accesa", "rifiutata" }) for (int i = 0; i < 20 && Directory.Exists(data + name); i++) { try { Directory.Delete(data + name, true); } catch (IOException) { Thread.Sleep(100); } }
        }
        File.WriteAllLines(Path.Combine(folder, "consumi.txt"), table);
        return c.Result();
    }
}