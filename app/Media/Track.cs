using System.Security.Cryptography;
using System.Text;

namespace Strofa.Media;

/// <param name="Key">Identità stabile del brano: nome del file che ne conserva il profilo.</param>
/// <param name="LyricsHint">Testo accanto al file audio, se c'è.</param>
/// <param name="Path">File audio dell'utente; nullo per i brani letti da un altro lettore.</param>
/// <param name="OldKey">L'identità che lo stesso file aveva fino alla 0.6.3, se era un'altra: può esserci ancora un profilo con quel nome.</param>
sealed record Track(string Key, string Title, string Artist, double Duration, string? LyricsHint = null, string Album = "", string? Path = null, string? OldKey = null)
{
    /// <summary>
    /// Identità di un brano letto da un lettore esterno. Durata e qualificatori ("live", "remix", "sped up") restano
    /// nella chiave, quindi due registrazioni con lo stesso titolo non condividono i tempi.
    /// </summary>
    public static string ExternalKey(string title, string artist, string album, double duration)
    {
        var text = string.Join('|', Normalize(title), Normalize(artist), Normalize(album), Math.Round(duration / 2));
        return "ext-" + Hash(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Vero se è lo stesso ascolto, di cui prima non si sapeva la durata.</summary>
    public bool Completes(Track early) => Path == null && early is { Path: null, Duration: < 1 } && Duration >= 1 && (Title, Artist, Album) == (early.Title, early.Artist, early.Album);

    public static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data))[..24];

    /// <summary>Minuscole, e una sola spaziatura al posto di qualsiasi segno non alfanumerico.</summary>
    public static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) result.Append(c);
            else if (result.Length > 0 && result[^1] != ' ') result.Append(' ');
        }
        return result.ToString().TrimEnd();
    }
}

/// <summary>Da dove arriva la posizione del brano. Le implementazioni sono il lettore interno e le sessioni di Windows.</summary>
interface IPlaybackSource
{
    Track? Track { get; }
    /// <summary>Numero dell'ascolto: cresce quando un brano comincia, anche se è di nuovo lo stesso. Pausa, ripresa e spostamenti non lo cambiano.</summary>
    int Listening { get; }
    bool Playing { get; }
    /// <summary>Posizione in secondi all'istante <paramref name="now"/> della base temporale <see cref="Sync.Qpc"/>.</summary>
    double PositionAt(double now);
}
