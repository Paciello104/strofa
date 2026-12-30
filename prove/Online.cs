using System.Diagnostics;
using System.Globalization;
using Strofa.Lyrics;
using Strofa.Media;

namespace Strofa.Prove;

/// <summary>Richieste vere a LRCLIB, in una cartella temporanea che viene eliminata alla fine.</summary>
static class Online
{
    public static void Run(string[] songs)
    {
        if (songs is ["schede", var one, ..])
        {
            var p = one.Split('|');
            var track = new Track("x", p[0], p[1], double.Parse(p[2], CultureInfo.InvariantCulture), Album: p.Length > 3 ? p[3] : "");
            var found = new[] { $"/api/search?track_name={Uri.EscapeDataString(p[0])}&artist_name={Uri.EscapeDataString(SongNames.First(p[1]))}", $"/api/search?q={Uri.EscapeDataString(p[0] + " " + SongNames.First(p[1]))}" }
                .SelectMany(q => System.Text.Json.JsonSerializer.Deserialize(Native.Http.Get("lrclib.net", q).Body, Profiles.StoreJson.Default.OnlineRecordArray)!).DistinctBy(r => r.Id).ToList();
            foreach (var c in Jury.Weighed(found, track)) Console.WriteLine($"{c.Score,6:0.0} {c.Tier,-6} {(c.Refused == Refusal.None ? c.Unsure ? "?" : "" : c.Refused)} id {c.Identity:0} scarto {c.Off:0.0} d'accordo {c.Agree} a tempo {c.InTime} frasi {c.Keys.Length} strum {c.Record.Instrumental} | {c.Record.TrackName} | {c.Record.ArtistName} | {c.Record.AlbumName}");
            return;
        }
        if (songs is ["elenco", var list, var report, ..]) { Everything(list, report, songs.Length > 3 && songs[3] == "nomi"); return; }
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-o" + Environment.ProcessId);
        try
        {
            var online = new OnlineLyrics(folder);
            for (int i = 0; i < songs.Length; i++)
            {
                var parts = songs[i].Split('|');
                var track = new Track("prova" + i, parts[0], parts[1], double.Parse(parts[2], CultureInfo.InvariantCulture));
                var watch = Stopwatch.StartNew();
                var (state, path, problem, _) = online.Find(track).Result;
                double wait = watch.Elapsed.TotalMilliseconds;
                var sheet = path != null ? LyricFile.Load(path) : null;
                string detail = sheet == null ? problem ?? "" : $"{sheet.Lines.Length} frasi, {sheet.Lines.Count(l => l.WordTiming == Timing.Exact)} con parole a tempo, {sheet.Second.Length} di seconda voce, {sheet.IgnoredLines} righe ignorate, ultima a {(sheet.Lines.Length > 0 ? sheet.Lines[^1].Start : 0):0} s, senza tempi: {(sheet.Unsynced ? "sì" : "no")}";
                Console.WriteLine($"{parts[0]} ({parts[2]} s): {state} in {wait:0} ms. {detail}");
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>Un elenco di brani famosi, uno per riga: categoria, titolo, artista, album, secondi. Scrive l'esito di ognuno, senza testi.</summary>
    static void Everything(string list, string report, bool names)
    {
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-o" + Environment.ProcessId);
        // Le risposte restano in una cartella di lavoro: ripetendo la prova non si interroga di nuovo il servizio.
        var kept = Path.Combine(Path.GetDirectoryName(report)!, "risposte");
        Directory.CreateDirectory(kept);
        int asked = 0;
        (int, byte[], int) Get(string host, string path)
        {
            var file = Path.Combine(kept, Track.Hash(System.Text.Encoding.UTF8.GetBytes(host + path)));
            if (File.Exists(file)) return (200, File.ReadAllBytes(file), 0);
            if (File.Exists(file + ".404")) return (404, [], 0);
            Interlocked.Increment(ref asked);
            Thread.Sleep(host == "lrclib.net" ? 250 : 0);
            var answer = Native.Http.Get(host, path);
            if (answer.Status == 200) File.WriteAllBytes(file, answer.Body); else if (answer.Status == 404) File.WriteAllBytes(file + ".404", []);
            return answer;
        }
        try
        {
            var online = new OnlineLyrics(folder, get: Get, names: names ? new OpenCatalog(Path.Combine(folder, "archivio"), () => true, Get) : null) { Gap = 0 };
            var totals = new SortedDictionary<string, int>();
            using var output = new StreamWriter(report, false, new System.Text.UTF8Encoding(false));
            int number = 0;
            foreach (var row in File.ReadLines(list).Select(l => l.Split('\t')).Where(p => p.Length >= 5))
            {
                var track = new Track("prova" + number++, row[1], row[2], double.Parse(row[4], CultureInfo.InvariantCulture), Album: row[3]);
                var (state, path, problem, note) = online.Find(track).Result;
                var kind = state == SearchState.Found ? note.Words ? "Parole" : "Frasi" : state.ToString();
                totals[kind] = totals.GetValueOrDefault(kind) + 1;
                output.WriteLine($"{row[0]}\t{kind}\t{row[1]}\t{row[2]}\t{problem}{string.Join(" / ", note.Notes)}");
            }
            Console.WriteLine(string.Join(", ", totals.Select(t => $"{t.Key} {t.Value}")) + $" su {number}; richieste {asked}");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}