using System.Diagnostics;
using System.Security.Cryptography;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Quanto costa leggere l'audio di un file per le onde, e quanto ne resta in corso dopo una serie di cambi rapidi.</summary>
static class Analysis
{
    /// <param name="song">Un brano qualsiasi: si legge soltanto.</param>
    /// <param name="quiet">Un brano muto, da aprire davvero più volte.</param>
    public static int Run(string song, string quiet)
    {
        var checks = new Checks();
        var process = Process.GetCurrentProcess();
        double Used() { process.Refresh(); return process.TotalProcessorTime.TotalMilliseconds; }

        var times = new List<double>();
        Envelope envelope = null!;
        for (int i = 0; i < 3; i++) { var watch = Stopwatch.StartNew(); envelope = Envelope.Analyze(song); times.Add(watch.Elapsed.TotalMilliseconds); }
        using var file = new AudioFile(song);
        double length = file.Duration;
        // Le onde devono restare identiche: l'impronta di tutta la tabella si confronta tra una versione e l'altra.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (double t = 0; t < length; t += .01) foreach (var v in new[] { envelope.At(t), envelope.Bands(t) }) for (int k = 0; k < 4; k++) hash.AppendData(BitConverter.GetBytes(v[k]));
        Console.WriteLine($"lettura di {length:0} s di audio: {times.Min():0} ms (tre volte: {string.Join(", ", times.Select(t => $"{t:0}"))}), battiti {envelope.Beats}, energia {envelope.Loudness:0.0000}, impronta {Convert.ToHexStringLower(hash.GetHashAndReset())[..16]}");

        // Dieci cambi, uno ogni 60 ms, tra due copie dello stesso file muto; poi si aspetta che torni la calma.
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-a" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        try
        {
            var copies = new[] { "uno.wav", "due.wav" }.Select(n => Path.Combine(folder, n)).ToArray();
            foreach (var copy in copies) File.Copy(quiet, copy, true);
            var store = new Store(Path.Combine(folder, "dati"));
            store.Save(new Settings { Spotify = false, OnlineLyrics = false, Studio = new() { Visible = false } });
            using var app = new App(store, []);
            int opened = 0;
            double Open(int count)
            {
                double before = Used();
                for (int i = 0; i < count; i++) { app.OpenAudio(copies[opened++ % 2]); app.TogglePlay(); app.Tick(); Thread.Sleep(60); }
                for (double calm = 0, last = Used(), end = Qpc.Now + 60; calm < .5 && Qpc.Now < end;) { app.Tick(); Thread.Sleep(50); double now = Used(); calm = app.Audio != null && now - last < 5 ? calm + .05 : 0; last = now; }
                return Used() - before;
            }
            Open(2);                                          // il primo carica anche i componenti di Windows
            double one = Open(1), ten = Open(10);
            checks.That(app.Audio != null, "Dopo i cambi rapidi l'ultimo brano ha le sue onde");
            // Aprire dieci file costa comunque: si confronta la sola parte che dipende dalle letture dell'audio.
            checks.That(ten < one * 5, $"Dieci cambi rapidi: {ten:0} ms di CPU contro {one:0} ms di un cambio solo");

            // Lo stesso per le immagini: dieci copertine scelte di seguito, tutte file diversi.
            var pictures = Enumerable.Range(0, 13).Select(i => Path.Combine(folder, $"foto{i}.jpg")).ToArray();
            foreach (var picture in pictures) File.Copy(@"C:\Windows\Web\Screen\img100.jpg", picture, true);
            double Choose(params string[] files)
            {
                double before = Used();
                foreach (var file in files) { app.SetCover(file); app.Tick(); Thread.Sleep(10); }
                for (double calm = 0, last = Used(), end = Qpc.Now + 30; calm < .5 && Qpc.Now < end;) { app.Tick(); Thread.Sleep(50); double now = Used(); calm = now - last < 5 ? calm + .05 : 0; last = now; }
                return Used() - before;
            }
            Choose(pictures[0]);
            // Windows conta la CPU a scatti di 16 ms: una lettura sola è una misura troppo incerta.
            double picked = pictures[1..4].Average(p => Choose(p)), all = Choose(pictures[4..]);
            checks.That(app.Art.Image != null && all < picked * 9 * .75, $"Nove immagini scelte di seguito costano meno di nove letture: {all:0} ms di CPU, una sola {picked:0} ms");
        }
        finally { Directory.Delete(folder, true); }
        return checks.Result();
    }
}