using System.Text.Json;
using Strofa.Media;
using Strofa.Native;
using Strofa.Remote;
using Strofa.Render;
using Strofa.Sync;

namespace Strofa.Prove;

static partial class Remote
{
    /// <summary>
    /// Il brano di prova sul desktop e su una TV, negli stessi istanti. Il lettore vero, muto, va in pausa su un punto; si leggono frase e parola accesa
    /// nella pagina e si confrontano con quelle del programma. Le due immagini servono all'occhio: gli stili non sono e non devono essere uguali.
    /// </summary>
    public static int Compare(string example, string photos)
    {
        Directory.CreateDirectory(photos);
        var c = new Checks();
        string folder = Path.Combine(Path.GetTempPath(), "strofa-prove-c" + Environment.ProcessId);
        Exception? broken = null;
        try
        {
            using var app = Launch(folder);
            var driver = Task.Run(async () => { try { await Beside(app, c, example, photos); } catch (Exception e) { broken = e; } app.Post(app.Quit); });
            app.Run();
            driver.Wait(5000);
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        if (broken != null) c.That(false, "confronto interrotto: " + broken);
        return c.Result();
    }

    static async Task Beside(App app, Checks c, string example, string photos)
    {
        async Task<T> Ask<T>(Func<T> read) { var done = new TaskCompletionSource<T>(); app.Post(() => { try { done.SetResult(read()); } catch (Exception e) { done.SetException(e); } }); return await done.Task; }
        var screens = app.Screens;
        await Ask(() => screens.Start(Network.Here, port: 0));
        using var edge = await Browser.Start();
        var phone = await edge.Open(screens.Server!.Address + "/mobile", 440, 956, 3, true);
        await Wait(() => screens.Hub!.Devices.Length == 1);
        screens.Hub!.AnswerPhone(screens.Hub.Devices[0].Id, true);
        var tv = await edge.Open(screens.Server.Address + "/tv", 1920, 1080);
        await tv.Until("document.querySelector('#simbolo.visibile .nome')");
        string sign = await Room.Sign(tv);
        await phone.Press("Associa", sign); await phone.Press("Mostra", sign);
        await Ask(() => { app.OpenAudio(example); return 0; });
        c.That(await tv.Until("document.querySelector('.accesa-scena .attivo')", 6), "il brano di prova è sulla TV");
        var lines = await Ask(() => app.Song!.Lyrics.Lines);

        int shot = 0;
        foreach (var (line, word) in new[] { (2, 1), (7, 2), (12, 0), (20, 1) })
        {
            var target = lines[Math.Min(line, lines.Length - 1)];
            var at = target.Words[Math.Min(word, target.Words.Length - 1)];
            // A metà di una parola: si deve vedere accesa a metà da entrambe le parti.
            await Ask(() => { app.Player.Seek((at.Start + at.End) / 2 - .4); if (!app.Player.Playing) app.TogglePlay(); return 0; });
            await Task.Delay(400);
            await Ask(() => { app.TogglePlay(); return 0; });
            await Task.Delay(1200);
            double time = await Ask(() => app.TimeAt(Qpc.Now));
            var now = lines.Last(l => l.Start <= time);
            double lit = now.Words.Sum(w => Math.Clamp((time - w.Start) / Math.Max(.001, w.End - w.Start), 0, 1));
            using var seen = JsonDocument.Parse(await tv.Eval("(function(){var a=document.querySelectorAll('.strato.attivo .accesa'),t=[],s=0,i;for(i=0;i<a.length;i++){t.push(a[i].textContent);s+=(parseFloat(a[i].style.width)||0)/100;}return JSON.stringify({t:t.join(' '),s:s})})()"));
            string text = seen.RootElement.GetProperty("t").GetString()!;
            double shown = seen.RootElement.GetProperty("s").GetDouble();
            c.That(text == string.Join(' ', now.Words.Select(w => w.Text)) && Math.Abs(shown - lit) < .12, $"in pausa a {time:0.00} s: stessa frase, accese {lit:0.00} parole sul PC e {shown:0.00} sulla TV");
            shot++;
            await tv.Shot(Path.Combine(photos, $"c{shot}-tv.png"));
            string file = Path.Combine(photos, $"c{shot}-desktop.png");
            await Ask(() => { Desktop(app, time, file); return 0; });
        }
    }

    static unsafe void Desktop(App app, double time, string file)
    {
        using var renderer = new SceneRenderer(app.Gpu, app.Text);
        using var target = app.Gpu.CreateTexture(1920, 1080, Format.Bgra8);
        for (int i = 0; i < 2; i++) renderer.Render(app.Frame(time), target.Target, 1920, 1080, new RenderOptions(true, false, true));
        Png.Write(file, app.Gpu.Read(target), 1920, 1080);
    }
}