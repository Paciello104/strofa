using System.Text.Json.Serialization;
using Strofa.Lyrics;

namespace Strofa.Remote;

/// <summary>Regole che valgono per il PC e per le pagine: se cambiano qui, cambiano anche in strofa.js.</summary>
static class Protocol
{
    public const int Version = 1;
    /// <summary>Byte di un messaggio in arrivo. Telefono e schermi mandano solo comandi brevi.</summary>
    public const int LongestMessage = 512;
    /// <summary>Secondi tra due correzioni della posizione, mentre qualcuno guarda.</summary>
    public const double Beat = 1;
    /// <summary>Secondi senza notizie del PC dopo i quali una pagina smette di prevedere e oscura la scena.</summary>
    public const double Tolerance = 5;
}

enum SceneState { None, Playing, Paused, Lost }

/// <summary>Un messaggio in arrivo. I campi sconosciuti lo rendono non valido.</summary>
sealed class Request
{
    public int V { get; set; }
    public string Type { get; set; } = "";
    public int Id { get; set; }
    /// <summary>Schermo o richiesta a cui il comando si riferisce.</summary>
    public string? Target { get; set; }
    public bool Ok { get; set; }
    public double Value { get; set; }
    public long Revision { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public int ScreenW { get; set; }
    public int ScreenH { get; set; }
}

sealed record WireSymbol(string Shape, string Color, string Name);
sealed record WireHello(int V, string Type, string Session, long Seq, string Standing, WireSymbol? Symbol);
sealed record WirePong(int V, string Type, int Id, double At);
/// <param name="Why">refused, revoked, expired, replaced, off.</param>
sealed record WireEnd(int V, string Type, string Why);

/// <param name="From">Millisecondi nel brano, come tutte le posizioni.</param>
/// <param name="Joined">Vero se la parola dopo è attaccata a questa, come in giapponese.</param>
sealed record WireWord(string Text, long From, long To, bool? Joined);
/// <param name="Words">Solo se il testo indica davvero i tempi delle parole: quelli stimati non si trasmettono.</param>
sealed record WireLine(string Text, long From, long To, WireWord[]? Words);

/// <summary>Dove si è nel brano. Con <see cref="Lines"/> è lo stato completo, senza è solo una correzione.</summary>
/// <param name="Occurrence">Cambia a ogni nuovo ascolto: A dopo B non è l'A di prima.</param>
/// <param name="Position">Millisecondi nel testo all'istante <paramref name="At"/>. La correzione musicale è già compresa.</param>
/// <param name="At">Millisecondi dall'inizio della sessione, su un orologio che non torna mai indietro.</param>
/// <param name="Trim">Calibrazione del solo schermo che riceve, in millisecondi: la applica lui.</param>
sealed record WireScene(int V, string Type, string Session, long Seq, long Revision, long Occurrence, SceneState State, double Position, double At, double Rate, double Size, double Trim,
    string? Title = null, string? Artist = null, string? Label = null, bool? Calm = null, WireLine[]? Lines = null);
sealed record WireDark(int V, string Type, string Session, long Seq);

/// <param name="Status">closed, open, ready, showing.</param>
/// <param name="Chosen">Vero se si è chiesto di mostrare la scena qui, anche se adesso la pagina è chiusa.</param>
sealed record WireScreen(string Id, string Name, WireSymbol Symbol, string Status, bool Chosen, int W, int H, int ScreenW, int ScreenH, double Trim);
sealed record WireAsk(string Id, string Name, WireSymbol Symbol);
/// <param name="Blocked">Vero se il PC sta suonando qualcosa che in questa fase non può uscire. Non si dice che cosa.</param>
sealed record WireStatus(int V, string Type, string Session, long Seq, SceneState State, string? Title, string? Artist, string? Label, bool Blocked, double Size, bool Preview, WireScreen[] Screens, WireAsk[] Asks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(WireHello))]
[JsonSerializable(typeof(WirePong))]
[JsonSerializable(typeof(WireEnd))]
[JsonSerializable(typeof(WireScene))]
[JsonSerializable(typeof(WireDark))]
[JsonSerializable(typeof(WireStatus))]
partial class WireJson : JsonSerializerContext;

/// <summary>Un simbolo che si riconosce da lontano e si può dire a voce.</summary>
/// <param name="Glyph">Lo stesso segno come carattere, per il pannello.</param>
readonly record struct Symbol(string Shape, string Glyph, uint Color, string Name)
{
    static readonly (string Name, bool Feminine, string Glyph)[] Shapes = [("stella", true, "★"), ("cerchio", false, "●"), ("quadrato", false, "■"), ("triangolo", false, "▲"), ("rombo", false, "◆"), ("cuore", false, "♥"), ("croce", true, "✚"), ("esagono", false, "⬢")];
    static readonly (string He, string She, uint Color)[] Colors = [("azzurro", "azzurra", 0xFF5BB8FF), ("verde", "verde", 0xFF5FD38A), ("giallo", "gialla", 0xFFFFD84D), ("arancione", "arancione", 0xFFFF9A3D), ("rosa", "rosa", 0xFFFF8FC7), ("bianco", "bianca", 0xFFF4F4F4)];

    public static int Count => Shapes.Length * Colors.Length;
    public static Symbol At(int i)
    {
        var (shape, color) = (Shapes[i % Shapes.Length], Colors[i / Shapes.Length % Colors.Length]);
        return new(shape.Name, shape.Glyph, color.Color, $"{shape.Name} {(shape.Feminine ? color.She : color.He)}");
    }

    public WireSymbol Wire => new(Shape, "#" + (Color & 0xFFFFFF).ToString("X6"), Name);
}

/// <summary>Una scena che può uscire dal PC: solo testo e tempi. Non contiene percorsi, copertine o dati del profilo.</summary>
/// <param name="Label">Etichetta che resta visibile, per esempio per una simulazione.</param>
/// <param name="Calm">Movimento ridotto.</param>
sealed record Piece(string Title, string Artist, string? Label, LyricLine[] Lines, bool Calm)
{
    public WireLine[] Wire { get; } = [.. Lines.Select(l => new WireLine(l.Text, Ms(l.Start), Ms(l.End),
        l.WordTiming != Timing.Exact ? null : [.. l.Words.Select(w => new WireWord(w.Text, Ms(w.Start), Ms(w.End), w.SpaceAfter ? null : true))]))];
    static long Ms(double seconds) => (long)Math.Round(seconds * 1000);
}

/// <summary>Che cosa si sta ascoltando in un istante.</summary>
/// <param name="Listen">Oggetto diverso a ogni nuovo ascolto.</param>
/// <param name="Position">Secondi nel testo all'istante <paramref name="At"/>, correzione musicale compresa.</param>
/// <param name="Blocked">C'è un brano, ma in questa fase non può uscire dal PC.</param>
readonly record struct Moment(Piece? Piece, object? Listen, double Position, SceneState State, double At, bool Blocked = false);