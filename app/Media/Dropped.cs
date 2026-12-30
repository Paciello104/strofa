using Strofa.Lyrics;

namespace Strofa.Media;

/// <summary>File portati insieme dall'utente. Testo e immagini riguardano la musica che arriva con loro, in qualunque ordine Windows li elenchi.</summary>
static class Dropped
{
    public static bool IsPicture(string file) => Path.GetExtension(file).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".heic";
    public static bool IsLyrics(string file) => LyricFile.Extensions.Contains(Path.GetExtension(file).ToLowerInvariant());
    static bool IsMusic(string file) => !IsLyrics(file) && !IsPicture(file) && !VideoWall.Plays(file) && !Render.FontLibrary.IsFont(file) && Path.GetExtension(file).ToLowerInvariant() != ".json";

    /// <param name="music">Apre un file audio e lo rende il brano attuale. Falso se non ci riesce.</param>
    /// <param name="other">Riceve gli altri file, solo quando il brano a cui appartengono è pronto.</param>
    public static void Open(IReadOnlyList<string> files, Func<string, bool> music, Action<string> other)
    {
        var song = files.LastOrDefault(IsMusic);
        // Se la musica non si apre, il resto finirebbe sul brano di prima: meglio non toccare nulla.
        if (song != null && !music(song)) return;
        foreach (var file in files) if (!IsMusic(file)) other(file);
    }
}