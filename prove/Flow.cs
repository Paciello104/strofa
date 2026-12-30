using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Il programma vero, con il suo ciclo, su uno schermo finto da 2560×1440 lontano da quelli veri: si misurano fluidità e consumi senza coprire il lavoro di nessuno.
/// Che cosa arrivi su un monitor vero non si vede da qui: si contano i fotogrammi pronti e a che distanza l'uno dall'altro.
/// </summary>
static class Flow
{
    /// <param name="mode">visualizzatore, sfondo o insieme.</param>
    /// <param name="settings">Un file di impostazioni da cui partire. Non si modifica: se ne usa una copia.</param>
    public static unsafe int Run(string audio, double seconds, string mode, string settings, string report)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"strofa-prove-flusso{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            File.Copy(settings, Path.Combine(folder, "impostazioni.json"), true);
            var store = new Store(folder);
            var set = store.LoadSettings();
            (set.Spotify, set.OnlineLyrics, set.Studio, set.Wallpaper.On, set.Wallpaper.Where) = (false, false, new() { Visible = false }, false, WallOn.Main);
            set.Visualizer.Visible = false; set.Overlay.Visible = false; set.Obs.Visible = false; set.Visualizer.Full = true;
            store.Save(set);
            using var shell = new Walls.Shell(true);
            var screen = Walls.Fake("grande", 0, 0, 2560, 1440, true, double.Parse(Environment.GetEnvironmentVariable("HZ") ?? "60"));
            Displays.Pretend = () => [screen]; Displays.Forget();
            Surroundings.PretendWindows = () => []; (Surroundings.PretendBattery, Surroundings.PretendIdle, Surroundings.PretendGame) = (false, 0, false);
            using var app = new App(store, [], new FrameLog(seconds, report), "Strofa · misura " + Environment.ProcessId);
            app.Player.Silent = true;
            bool opened = app.OpenAudio(audio);
            app.Start(opened, mode != "sfondo", true);
            // DA=212: comincia da quel secondo del brano.
            double from = double.Parse(Environment.GetEnvironmentVariable("DA") ?? "0"); if (from > 0) app.Player.Seek(from);
            if (mode != "visualizzatore") app.Wallpaper.Set(true);
            app.Run();
            Console.WriteLine(File.ReadAllText(report));
            Console.WriteLine("partitura: " + (app.Frame(from).Show?.Score?.Name ?? "nessuna"));
            {
                using var target = app.Gpu.CreateTexture(2560, 1440, Render.Format.Bgra8); using var text = new Render.TextEngine(); using var renderer = new Render.SceneRenderer(app.Gpu, text);
                var t = new List<double>();
                for (int i = 0; i < 160; i++) { var f = app.Frame((from > 0 ? from : 20) + i / 60.0); double ms = app.Gpu.Measure(() => renderer.Render(f, target.Target, 2560, 1440, new(true, false, true))); if (i > 40 && !double.IsNaN(ms)) t.Add(ms); }
                t.Sort(); Console.WriteLine($"GPU per fotogramma {t[t.Count / 2]:0.000} ms, 99% {t[t.Count * 99 / 100]:0.000}");
            }
            return 0;
        }
        finally { Displays.Pretend = null; try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
