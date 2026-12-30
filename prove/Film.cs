using System.Diagnostics;
using Strofa.Media;
using Strofa.Render;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace Strofa.Prove;

/// <summary>Un video come sfondo: si crea un filmato sintetico, lo si riproduce e si guardano i fotogrammi che arrivano sulla scheda video.</summary>
static unsafe class Film
{
    /// <summary>Scrive un filmato di prova: un secondo rosso, uno verde, uno blu.</summary>
    public static void Write(string path, int width, int height, bool sound = true)
    {
        var composition = new MediaComposition();
        foreach (var color in new[] { Windows.UI.Color.FromArgb(255, 220, 20, 20), Windows.UI.Color.FromArgb(255, 20, 200, 20), Windows.UI.Color.FromArgb(255, 20, 20, 220) })
            composition.Clips.Add(MediaClip.CreateFromColor(color, TimeSpan.FromSeconds(1)));
        var folder = StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(Path.GetFullPath(path))!).AsTask().Result;
        var file = folder.CreateFileAsync(Path.GetFileName(path), CreationCollisionOption.ReplaceExisting).AsTask().Result;
        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        (profile.Video.Width, profile.Video.Height, profile.Video.FrameRate.Numerator, profile.Video.FrameRate.Denominator) = ((uint)width, (uint)height, 30, 1);
        if (!sound) profile.Audio = null;                 // altrimenti Windows aggiunge una traccia muta
        var result = composition.RenderToFileAsync(file, MediaTrimmingPreference.Precise, profile).AsTask().Result;
        if (result != TranscodeFailureReason.None) throw new InvalidOperationException("Filmato di prova non creato: " + result);
    }

    public static int Run()
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-v" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "prova.mp4");
            Write(path, 1280, 720);
            using var gpu = new Gpu();
            string? problem = null; int wakes = 0;
            using (var video = new VideoWall(path, () => Interlocked.Increment(ref wakes), text => problem = text))
            {
                // Fermo: si vede comunque il primo fotogramma, e solo quello.
                Wait(video, gpu, false, 1.5);
                checks.That(video.Image is { Width: 1280, Height: 720 } && Tint(gpu, video) == 'R', $"Video fermo: mostra il primo fotogramma {problem}");
                int still = video.Frames;
                Wait(video, gpu, false, 1);
                checks.That(video.Frames == still, "Video fermo: nessun fotogramma copiato, nessun lavoro");

                var seen = Wait(video, gpu, true, 7);
                int frames = video.Frames - still;
                checks.That(seen.Contains("RGBRGB"), $"Video in riproduzione: colori in ordine e ripetizione dall'inizio ({seen})");
                var rate = MediaEncodingProfile.CreateFromFileAsync(StorageFile.GetFileFromPathAsync(path).AsTask().Result).AsTask().Result.Video.FrameRate;
                double wanted = (double)rate.Numerator / rate.Denominator;
                checks.That(frames / 7.0 > wanted * .8, $"Video in riproduzione: {frames / 7.0:0.0} copie al secondo, il filmato ha {wanted:0.0} fotogrammi");
                // Windows annuncia un fotogramma a ogni giro del monitor, anche se è lo stesso: conta quanto costa copiarlo.
                using Texture from = gpu.CreateTexture(1920, 1080, Format.Bgra8), to = gpu.CreateTexture(1920, 1080, Format.Bgra8, mips: true);
                var costs = Enumerable.Range(0, 60).Select(_ => gpu.Measure(() => gpu.CopyTo(from, to))).Where(x => !double.IsNaN(x)).Order().ToArray();
                checks.That(costs[costs.Length / 2] < .15, $"Costo di una copia a 1920x1080: {costs[costs.Length / 2]:0.000} ms di GPU");
                Wait(video, gpu, false, .3);
                still = video.Frames;
                Wait(video, gpu, false, 1);
                checks.That(video.Frames - still <= 1, "Rimesso in pausa: si ferma");
            }
            checks.That(problem == null, "Nessun errore dal lettore");

            var fake = Path.Combine(folder, "finto.mp4");
            File.WriteAllText(fake, "questo non è un video");
            using (var broken = new VideoWall(fake, () => { }, text => problem = text)) { Wait(broken, gpu, true, 2); checks.That(broken.Image == null && problem != null, "Un file che non è un video: avviso e nessun blocco (" + problem + ")"); }
            problem = null;
            using (var missing = new VideoWall(Path.Combine(folder, "assente.mp4"), () => { }, text => problem = text)) { Wait(missing, gpu, true, 1); checks.That(problem != null, "Un file che non c'è più: avviso e nessun blocco"); }
            // Aprire e chiudere molte volte non lascia memoria occupata.
            long before = Memory();
            for (int i = 0; i < 12; i++) using (var video = new VideoWall(path, () => { }, _ => { })) Wait(video, gpu, true, .4);
            long grown = Memory() - before;
            checks.That(grown < 60, $"Dodici video aperti e chiusi: memoria privata {grown:+0;-0;0} MB");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        return checks.Result();

        static long Memory() { GC.Collect(); GC.WaitForPendingFinalizers(); Thread.Sleep(300); return Process.GetCurrentProcess().PrivateMemorySize64 >> 20; }
    }

    /// <summary>Fa girare il video per un po' e restituisce la successione dei colori visti.</summary>
    static string Wait(VideoWall video, Gpu gpu, bool running, double seconds)
    {
        var watch = Stopwatch.StartNew();
        string seen = "";
        int last = -1;
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            video.Update(gpu, running);
            if (video.Image != null && video.Frames != last) { last = video.Frames; char tint = Tint(gpu, video); if (tint != '?' && (seen.Length == 0 || seen[^1] != tint)) seen += tint; }
            Thread.Sleep(5);
        }
        return seen;
    }

    static char Tint(Gpu gpu, VideoWall video)
    {
        var image = video.Image!;
        var pixels = gpu.Read(image);
        int i = (image.Height / 2 * image.Width + image.Width / 2) * 4;
        var (b, g, r) = (pixels[i], pixels[i + 1], pixels[i + 2]);
        return r > 120 && g < 90 && b < 90 ? 'R' : g > 120 && r < 90 && b < 90 ? 'G' : b > 120 && r < 90 && g < 90 ? 'B' : '?';
    }
}
