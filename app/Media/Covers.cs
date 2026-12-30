using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Strofa.Lyrics;

namespace Strofa.Media;

/// <summary>Che cosa si sa della copertina grande di un album. L'immagine sta in un file accanto, com'è arrivata.</summary>
sealed class CoverNote
{
    public DateTime At { get; set; }
    /// <summary>L'album nell'archivio. Vuoto: lì non c'è, o la sua copertina è un'altra.</summary>
    public string Group { get; set; } = "";
    /// <summary>Vero se l'immagine è già la più grande che c'è.</summary>
    public bool Whole { get; set; }
}

/// <param name="File">Dove l'immagine è conservata: serve a rileggerla se la scheda video si riavvia.</param>
sealed record FoundCover(PixelImage Image, string File);

/// <summary>
/// La stessa copertina che dà il lettore, ma a piena risoluzione. Windows consegna una miniatura da 300 punti: ingrandita su tutto lo schermo è per forza sgranata.
/// Quella grande arriva da Cover Art Archive e si accetta solo se, rimpicciolita, è proprio la stessa immagine. Resta su questo PC: ogni album si chiede una volta.
/// </summary>
sealed class Covers(string folder, OpenCatalog catalog, Func<bool> allowed)
{
    public const int Largest = 2048;
    /// <summary>Quanto due immagini devono somigliarsi per essere la stessa copertina.</summary>
    public const double Alike = .75;
    const int Grid = 20, MostFiles = 1200;
    const long MostBytes = 600L << 20;

    /// <summary>Attesa prima di usare la rete: chi salta da un brano all'altro non fa partire richieste inutili.</summary>
    public double Pause = 1.2;

    /// <summary>Brani dello stesso album hanno la stessa copertina: conta l'album, non il brano. Senza album, il brano.</summary>
    internal static string Name(Track track)
    {
        string album = SongNames.Album(track.Album), who = SongNames.Fold(SongNames.First(track.Artist));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(album.Length > 0 ? $"{who}\n{album}" : track.Key)))[..24];
    }

    /// <summary>Le versioni via via migliori di una copertina, dalla più svelta. Nessuna se <paramref name="given"/> basta già o se non se ne trovano.</summary>
    /// <param name="given">Quella che si ha già.</param>
    /// <param name="whole">Vero se serve la più grande che c'è, per riempire uno schermo ampio.</param>
    public async IAsyncEnumerable<FoundCover> Improve(Track track, PixelImage? given, bool whole, [EnumeratorCancellation] CancellationToken stop)
    {
        if (given != null && Math.Max(given.Width, given.Height) >= 1000 || SongNames.First(track.Artist).Length == 0) yield break;
        string path = Path.Combine(folder, Name(track)), file = path + ".immagine";
        var note = Read(path + ".scheda");
        PixelImage? best = null;
        if (note is { Group.Length: > 0 } && await Artwork.Load(file, Largest) is { } kept && Fits(kept, given))
        {
            Touch(file);
            yield return new(best = kept, file);
            if (note.Whole || !whole) yield break;
        }
        else if (note is { Group.Length: 0 } && DateTime.UtcNow - note.At < TimeSpan.FromDays(30)) yield break;
        if (!allowed()) yield break;
        await Task.Delay(TimeSpan.FromSeconds(Pause), stop);

        if (best == null)
        {
            note = new() { At = DateTime.UtcNow };
            int tried = 0;
            await foreach (var album in Candidates(track, given != null, stop))
            {
                if (++tried > 5) break;
                // Certe scansioni sono poco più grandi della miniatura: si tengono solo se nessun'altra edizione ne ha una migliore.
                if (await catalog.Cover(album, false, stop) is not { } body || await Artwork.Decode(body, Largest) is not { } image || image.Width < 1.3 * (best ?? given)?.Width || !Fits(image, given)) continue;
                note.Group = album.Group;
                Keep(file, body);
                best = image;
                if (image.Width >= 1000) break;
            }
            Keep(path + ".scheda", JsonSerializer.SerializeToUtf8Bytes(note, Profiles.StoreJson.Default.CoverNote));
            if (best == null) yield break;
            yield return new(best, file);
            if (!whole) yield break;
        }
        // L'originale può essere molto più grande, o la stessa immagine: si chiede una volta sola.
        if (await catalog.Cover(new() { Group = note!.Group }, true, stop) is { } original && await Artwork.Decode(original, Largest) is { } large && large.Width > best.Width * 1.1 && Fits(large, given ?? best))
        {
            // Certe scansioni pesano dieci megabyte: si conserva la misura che serve, con una compressione che non si vede.
            Keep(file, original.Length > 3 << 20 && await Artwork.Encode(large) is { } packed ? packed : original);
            best = large;
            yield return new(large, file);
        }
        note.Whole = true;
        Keep(path + ".scheda", JsonSerializer.SerializeToUtf8Bytes(note, Profiles.StoreJson.Default.CoverNote));
        Tidy();
    }

    /// <summary>Gli album da provare. Senza un'immagine con cui confrontarla, si accetta solo un album con lo stesso nome.</summary>
    async IAsyncEnumerable<CatalogAlbum> Candidates(Track track, bool compare, [EnumeratorCancellation] CancellationToken stop)
    {
        // Una domanda per volta, e solo se la risposta di prima non è bastata: l'archivio è lento e aperto a tutti.
        string wanted = SongNames.Album(track.Album);
        var seen = new HashSet<string>();
        foreach (var album in (catalog.Known(track)?.Albums ?? []).Where(Same)) if (seen.Add(album.Group)) yield return album;
        if (wanted.Length > 0) foreach (var album in await catalog.Albums(track, stop)) if (seen.Add(album.Group)) yield return album;
        foreach (var album in (await catalog.Look(track, stop))?.Albums ?? []) if ((compare || Same(album)) && seen.Add(album.Group)) yield return album;
        bool Same(CatalogAlbum album) => wanted.Length > 0 && SongNames.Album(album.Title) == wanted;
    }

    static bool Fits(PixelImage image, PixelImage? given) => given == null || Resemblance(image, given) >= Alike;

    /// <summary>
    /// Quanto due immagini sono la stessa, da 0 a 1: si confrontano ridotte a pochi punti, tolte luminosità e contrasto dell'insieme, che cambiano da una scansione all'altra.
    /// Una scansione può avere un margine in più: si prova anche a togliere un bordo sottile, dall'una o dall'altra.
    /// </summary>
    public static double Resemblance(PixelImage a, PixelImage b)
    {
        double ratio = (double)a.Width / a.Height / ((double)b.Width / b.Height);
        if (ratio is < .85 or > 1.18) return 0;
        double best = 0;
        foreach (var (first, second) in new[] { (0.0, 0.0), (.025, 0), (.05, 0), (0, .025), (0, .05) }) best = Math.Max(best, Compare(Small(a, first), Small(b, second)));
        return best;
    }

    static double Compare(float[] a, float[] b)
    {
        // Chiaro e scuro dicono la forma; le due differenze di colore distinguono due edizioni con lo stesso disegno e un altro colore.
        double total = 0, weight = 0;
        for (int channel = 0; channel < 3; channel++)
        {
            double sa = 0, sb = 0, aa = 0, bb = 0, ab = 0;
            const int N = Grid * Grid;
            for (int i = channel * N; i < (channel + 1) * N; i++) { sa += a[i]; sb += b[i]; }
            (sa, sb) = (sa / N, sb / N);
            for (int i = channel * N; i < (channel + 1) * N; i++) { double x = a[i] - sa, y = b[i] - sb; aa += x * x; bb += y * y; ab += x * y; }
            double spread = Math.Sqrt(Math.Max(aa, bb) / N), share = Math.Min(1, spread / 18) * (channel == 0 ? 2 : 1);
            total += share * (aa * bb > 0 ? Math.Max(0, ab / Math.Sqrt(aa * bb)) : 0) * Math.Max(0, 1 - Math.Abs(sa - sb) / (channel == 0 ? 160 : 90));
            weight += share;
        }
        // Una copertina quasi tutta di un colore ha poco da confrontare: serve che anche quel colore sia lo stesso.
        double plain = 1;
        for (int channel = 0; channel < 3; channel++) { double d = 0; for (int i = channel * Grid * Grid; i < (channel + 1) * Grid * Grid; i++) d += a[i] - b[i]; plain = Math.Min(plain, 1 - Math.Abs(d / (Grid * Grid)) / 40); }
        double flat = Math.Max(0, 1 - weight);
        return (total + flat * Math.Max(0, plain)) / (weight + flat);
    }

    /// <summary>L'immagine ridotta a una griglia: prima la luminosità di ogni casella, poi le due differenze di colore.</summary>
    static float[] Small(PixelImage image, double trim)
    {
        var grid = new float[Grid * Grid * 3];
        int left = (int)(image.Width * trim), top = (int)(image.Height * trim), wide = image.Width - 2 * left, tall = image.Height - 2 * top;
        for (int gy = 0; gy < Grid; gy++)
            for (int gx = 0; gx < Grid; gx++)
            {
                int x0 = left + gx * wide / Grid, x1 = Math.Max(x0 + 1, left + (gx + 1) * wide / Grid), y0 = top + gy * tall / Grid, y1 = Math.Max(y0 + 1, top + (gy + 1) * tall / Grid);
                int step = Math.Max(1, (x1 - x0) / 12);
                long r = 0, g = 0, b = 0, n = 0;
                for (int y = y0; y < y1; y += step) for (int x = x0; x < x1; x += step) { int i = (y * image.Width + x) * 4; b += image.Bgra[i]; g += image.Bgra[i + 1]; r += image.Bgra[i + 2]; n++; }
                float red = (float)r / n, green = (float)g / n, blue = (float)b / n, light = .299f * red + .587f * green + .114f * blue;
                int at = gy * Grid + gx;
                (grid[at], grid[at + Grid * Grid], grid[at + 2 * Grid * Grid]) = (light, red - light, blue - light);
            }
        return grid;
    }

    // ------------------------------------------------------------ disco

    static CoverNote? Read(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllBytes(path), Profiles.StoreJson.Default.CoverNote) : null; }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    static void Keep(string path, byte[] content)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path + ".tmp", content); File.Move(path + ".tmp", path, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    static void Touch(string file) { try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } }

    /// <summary>Le copertine non ascoltate da più tempo lasciano il posto alle nuove.</summary>
    void Tidy()
    {
        try
        {
            var files = new DirectoryInfo(folder).GetFiles("*.immagine").OrderByDescending(f => f.LastWriteTimeUtc).ToArray();
            long sum = 0;
            for (int i = 0; i < files.Length; i++) { sum += files[i].Length; if (i >= MostFiles || sum > MostBytes) { files[i].Delete(); File.Delete(Path.ChangeExtension(files[i].FullName, ".scheda")); } }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
