using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace Strofa.Media;

/// <summary>Immagine decodificata, pronta per la scheda video.</summary>
sealed record PixelImage(byte[] Bgra, int Width, int Height);

/// <summary>Titoli, copertine e foto, letti con i componenti di Windows.</summary>
static class Artwork
{
    public const string Filter = "Immagini|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff;*.gif;*.heic|Tutti i file|*.*";
    /// <summary>Lato maggiore delle immagini, che possono riempire lo schermo. Un video, che cambia di continuo, si ferma prima.</summary>
    public const uint CoverSide = 2048, VideoSide = 1920;
    /// <summary>Lato della versione che resta in memoria: serve a ricavare i colori e a ritrovare la copertina al prossimo avvio, non a riempire lo schermo.</summary>
    const int KeptSide = 640;
    /// <summary>Una foto di sfondo non serve più larga dello schermo più grande.</summary>
    public static uint PhotoSide => (uint)Math.Clamp(Native.Displays.All.Max(d => Math.Max(d.Area.Width, d.Area.Height)), 1920, 3840);

    /// <summary>La versione piccola di un'immagine, senza seghettature. La stessa, se è già piccola.</summary>
    public static PixelImage Kept(PixelImage image)
    {
        int side = Math.Max(image.Width, image.Height);
        if (side <= KeptSide) return image;
        int w = Math.Max(1, image.Width * KeptSide / side), h = Math.Max(1, image.Height * KeptSide / side);
        var small = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int x0 = x * image.Width / w, x1 = Math.Max(x0 + 1, (x + 1) * image.Width / w), y0 = y * image.Height / h, y1 = Math.Max(y0 + 1, (y + 1) * image.Height / h), b = 0, g = 0, r = 0, n = (x1 - x0) * (y1 - y0);
                for (int sy = y0; sy < y1; sy++) for (int sx = x0; sx < x1; sx++) { int i = (sy * image.Width + sx) * 4; b += image.Bgra[i]; g += image.Bgra[i + 1]; r += image.Bgra[i + 2]; }
                int at = (y * w + x) * 4;
                (small[at], small[at + 1], small[at + 2], small[at + 3]) = ((byte)((b + n / 2) / n), (byte)((g + n / 2) / n), (byte)((r + n / 2) / n), 255);
            }
        return new(small, w, h);
    }

    public static async Task<byte[]?> Encode(PixelImage image)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, new BitmapPropertySet { ["ImageQuality"] = new(.94f, Windows.Foundation.PropertyType.Single) });
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)image.Width, (uint)image.Height, 96, 96, image.Bgra);
            await encoder.FlushAsync();
            var body = new byte[stream.Size];
            await stream.AsStreamForRead(0).ReadExactlyAsync(body);
            return body;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Un'immagine arrivata dalla rete, ancora compressa.</summary>
    public static async Task<PixelImage?> Decode(byte[] body, uint largest)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(body));
            stream.Seek(0);
            return await Decode(stream, largest);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Titolo, artista e album scritti nel file. Vuoti se mancano o se il file non è leggibile.</summary>
    public static (string Title, string Artist, string Album) Tags(string path)
    {
        try
        {
            var read = Task.Run(async () => await (await StorageFile.GetFileFromPathAsync(path)).Properties.GetMusicPropertiesAsync());
            if (!read.Wait(1500)) return ("", "", "");
            var tags = read.Result;
            return (tags.Title.Trim(), tags.Artist.Trim(), tags.Album.Trim());
        }
        catch (Exception) { return ("", "", ""); }        // un tag illeggibile non deve impedire l'ascolto
    }

    public static async Task<PixelImage?> Load(string path, uint largest = CoverSide)
    {
        try
        {
            using var stream = await (await StorageFile.GetFileFromPathAsync(path)).OpenReadAsync();
            return await Decode(stream, largest);
        }
        catch (Exception) { return null; }
    }

    public static async Task<PixelImage?> Read(IRandomAccessStreamReference source)
    {
        try { using var stream = await source.OpenReadAsync(); return await Decode(stream, CoverSide); }
        catch (Exception) { return null; }
    }

    /// <summary>Copertina incorporata nel file audio, oppure un'immagine "cover" o "folder" nella stessa cartella.</summary>
    public static async Task<PixelImage?> Cover(string audioPath)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(audioPath);
            using var thumbnail = await file.GetThumbnailAsync(ThumbnailMode.MusicView, CoverSide, ThumbnailOptions.UseCurrentScale);
            // Senza copertina Windows restituisce l'icona del programma associato: non è un'immagine del brano.
            if (thumbnail is { Type: ThumbnailType.Image }) return await Decode(thumbnail, CoverSide);
        }
        catch (Exception) { }
        foreach (var name in new[] { "cover", "folder", "front" })
            foreach (var extension in new[] { ".jpg", ".png", ".jpeg" })
                if (Path.Combine(Path.GetDirectoryName(audioPath)!, name + extension) is var near && File.Exists(near)) return await Load(near);
        return null;
    }

    static async Task<PixelImage?> Decode(IRandomAccessStream stream, uint largest)
    {
        var decoder = await BitmapDecoder.CreateAsync(stream);
        double scale = Math.Min(1.0, (double)largest / Math.Max(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * scale)), ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * scale)), InterpolationMode = BitmapInterpolationMode.Fant,
        };
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        bool turned = decoder.OrientedPixelWidth != decoder.PixelWidth;
        var pixels = data.DetachPixelData();
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        return new(pixels, (int)(turned ? transform.ScaledHeight : transform.ScaledWidth), (int)(turned ? transform.ScaledWidth : transform.ScaledHeight));
    }
}
