using System.Globalization;
using System.Numerics;
using System.Text;
using Strofa.Lyrics;
using Strofa.Styles;

namespace Strofa.Scenes;

enum SceneKind
{
    /// <summary>Frase centrata che si accende parola per parola.</summary>
    Threshold,
    /// <summary>Parole in zone diverse, a profondità diverse, attorno a una parola dominante.</summary>
    Drift,
    /// <summary>Blocco compatto di righe della stessa larghezza.</summary>
    Block,
    /// <summary>Parole impilate in verticale.</summary>
    Column,
    /// <summary>Da rivista: parola grande a margine e testo piccolo accanto.</summary>
    Editorial,
    /// <summary>Frase corrente con la precedente e la successiva.</summary>
    Karaoke,
    /// <summary>Tutto il testo in una colonna che scorre: la frase corrente accesa, le altre più tenui e sfocate.</summary>
    List,
    /// <summary>Titolo e artista: usato quando non c'è testo da mostrare.</summary>
    Card,
    /// <summary>Righe di servizio senza animazione.</summary>
    Note,
    /// <summary>Seconda voce, in piccolo sotto la frase principale.</summary>
    Echo,
    /// <summary>Titolo e artista sotto la copertina.</summary>
    Badge,
    /// <summary>Colonne dall'alto in basso, da destra a sinistra: come si scrive il giapponese.</summary>
    Vertical,
    /// <summary>Poche parole alla volta, grandi: ogni gruppo scaccia quello prima.</summary>
    Sequence,
}

/// <summary>In che lingua sono i caratteri orientali di un brano: lo stesso segno si disegna in modo diverso in Giappone, Cina e Corea.</summary>
enum Tongue : byte { None, Japanese, Chinese, Korean }

/// <param name="Stretch">Larghezza del font secondo DirectWrite, da 1 a 9: 3 stretto, 5 normale.</param>
/// <param name="Tracking">Spazio aggiunto dopo ogni lettera, rispetto al corpo.</param>
/// <param name="Supple">Vero se l'ha scelto il programma: sopra un gioco o un video un tratto sottilissimo si perde, e lì può irrobustirsi. Ciò che sceglie l'utente resta com'è.</param>
readonly record struct FontSpec(string Family, int Weight, bool Italic = false, int Stretch = 5, float Tracking = 0, Tongue Tongue = Tongue.None, bool Supple = false)
{
    /// <summary>Formato dei preset: famiglia, spessore e, se servono, "c" (stretto) o "l" con un'altra larghezza, e "i" (corsivo). Esempio: "Bahnschrift 700 c".</summary>
    public static FontSpec Parse(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        bool italic = false; int stretch = 5;
        while (parts.Count > 1 && parts[^1] is "c" or "i" or ['l', >= '1' and <= '9'])
        {
            if (parts[^1] == "i") italic = true; else stretch = parts[^1] == "c" ? 3 : parts[^1][1] - '0';
            parts.RemoveAt(parts.Count - 1);
        }
        int weight = 400;
        if (parts.Count > 1 && int.TryParse(parts[^1], out int w) && w is >= 1 and <= 999) { weight = w; parts.RemoveAt(parts.Count - 1); }
        return new(string.Join(' ', parts), weight, italic, stretch);
    }

    public string Format() => $"{Family} {Weight.ToString(CultureInfo.InvariantCulture)}{Stretch switch { 5 => "", 3 => " c", var other => " l" + other }}{(Italic ? " i" : "")}";
}

/// <summary>Misure di un testo con corpo 1. L'inchiostro è il rettangolo realmente occupato dai caratteri.</summary>
readonly record struct TextBox(float Advance, float Baseline, float InkLeft, float InkTop, float InkRight, float InkBottom)
{
    public float InkWidth => InkRight - InkLeft;
    public float InkHeight => InkBottom - InkTop;
}

interface ITextMeasure { TextBox Measure(string text, FontSpec font); }

/// <summary>Superficie da comporre. Ogni formato ricompone il layout, non lo ritaglia.</summary>
/// <param name="Rows">Contenuto dell'overlay: 0 come il brano, 1 frase su una riga, 2 più frasi.</param>
/// <param name="Inset">Spazio a sinistra riservato all'oggetto o alla copertina.</param>
/// <param name="Zoom">Quanto ingrandire il testo rispetto a ciò che dice l'aspetto: lo sfondo del desktop ha una misura sua.</param>
readonly record struct ViewSpec(float Width, float Height, bool Compact, int Rows = 0, float Inset = 0, bool Clear = false, float Zoom = 1);

sealed class PlanItem
{
    public required string Text;
    public required FontSpec Font;
    public required TextBox Box;
    public LyricWord Word;
    public float Size, X, Y;          // corpo e origine del testo, in pixel
    public float Angle, Depth = 1;
    public int Order, Row;
    public bool Key, Voice;
    public int Context;               // karaoke ed elenco: -1 frase precedente, 1 successiva
    public int Slot;                  // elenco: a quale voce appartiene
    public Vector2 Shift;             // elenco: quanto le modifiche dell'utente l'hanno spostata e ingrandita
    public float Grow = 1;
    // Modifiche fatte dall'utente a questa sola parola.
    public Vector3? Color;
    public float Glow = 1, Opacity = 1;
    public int Entrance = -1;
    /// <summary>L'ultima parola del testo che contiene, se ne unisce più di una.</summary>
    public int Through = -1;
    public bool Holds(int word) => word >= Order && word <= Math.Max(Order, Through);
    /// <summary>Quando cede il posto al gruppo successivo, se la frase non resta tutta insieme sullo schermo.</summary>
    public double Until = double.MaxValue;
    /// <summary>Da quando può mostrarsi, se prima al suo posto c'è un altro gruppo.</summary>
    public double Since = double.MinValue;
    /// <summary>
    /// Il posto che la parola ha nel tempo: quanto prima dell'attacco può cominciare a muoversi e quanto manca alla parola successiva. Da qui, e non da una durata
    /// fissa, viene la velocità del suo ingresso: in una strofa rappata si stringe, nel ritornello lento dello stesso brano resta quella dello stile.
    /// </summary>
    public double Ahead = Composer.Anticipation, Room = 2;

    public double Start => Word.Start;
    public double End => Word.End;
    public float Left => X + Box.InkLeft * Size;
    public float Right => X + Box.InkRight * Size;
    public float Top => Y + Box.InkTop * Size;
    public float Bottom => Y + Box.InkBottom * Size;
    public void Move(float dx, float dy) { X += dx; Y += dy; }
}

/// <summary>Una frase composta: che cosa va dove e quando. Non conosce la grafica, quindi si prova senza finestre.</summary>
sealed class Plan
{
    public required SceneKind Kind;
    public required ViewSpec View;
    public PlanItem[] Items = [];
    public float[] RowTop = [], RowBottom = [];
    public double[] RowStart = [];
    public double VisibleFrom, VisibleTo, ExitAt;
    /// <summary>Quanto prima della prima parola compare la frase, e quanto è svelta l'uscita: 1 quella normale, meno se la frase dopo incalza.</summary>
    public double Lead = Composer.Lead, Haste = 1;
    public float Side = 1;            // verso dei movimenti laterali, deciso dal seed
    public int Entrance;              // indice in Params.Entrances
    public ulong Seed;
    public float StepBefore, StepAfter, ContextScale = 1;       // karaoke: distanza e misura delle frasi vicine
    public float Turn, Opacity = 1;   // modifiche alla sola frase
    public bool Moved;                // l'utente ha spostato o ingrandito la frase o una parola: se l'ha portata oltre il margine, lì resta
    public float Left = 1;            // quanto resta della frase mentre il brano finito svanisce dallo sfondo del desktop
    public Vector2 Center;
    public (float From, float To) Zone;       // la parte dello schermo che spetta al testo: la copertina ne prende un'altra. Vuota: tutto lo schermo
    public float Zoom = 1;            // solo titolo e artista sotto la copertina, che entrano ed escono con lei
    public float Bottom;
    public Roll? Roll;                // solo per l'elenco

    /// <summary>Vero se l'ingresso anima le lettere una per una.</summary>
    public bool Letters => Kind is SceneKind.Block or SceneKind.List || Splits(Entrance) || Items.Any(i => Splits(i.Entrance));
    public static bool Splits(int entrance) => entrance is 5 or 6 or 7 or 8 or 15;
    /// <summary>Vero se le parole arrivano da un'altra parte: solo lì c'è una scia da vedere. L'automatico dipende dalla composizione.</summary>
    public static bool Travels(int entrance, SceneKind kind) => entrance is 2 or 11 or 14 || entrance == 0 && kind is SceneKind.Block or SceneKind.Column or SceneKind.Sequence;
}

/// <summary>
/// Elenco che scorre. Ogni voce è una frase, più una con i puntini durante le pause. Le frasi hanno sempre la stessa misura e gli stessi
/// a capo, quindi la composizione successiva comincia esattamente dove finisce questa e lo scorrimento non ha giunture.
/// </summary>
sealed class Roll
{
    /// <summary>Altezza di ogni voce e posto della frase rispetto a quella corrente: -1 la precedente, 1 la successiva.</summary>
    public required float[] Height;
    public required int[] Offset;
    /// <summary>Ordinata per cui è stata composta ogni voce.</summary>
    public required float[] Origin;
    /// <summary>Voci da cui si passa: precedente, puntini, corrente. -1 se manca.</summary>
    public int Before = -1, Dots = -1, Here;
    /// <summary>Ingresso e verso della frase precedente: deve spegnersi con lo stesso gesto con cui si era accesa.</summary>
    public int PastEntrance;
    public float PastSide = 1;
    /// <summary>Distanza tra le voci, ordinata della voce corrente, zona visibile, ascissa attorno a cui le frasi si rimpiccioliscono.</summary>
    public float Gap, Anchor, Top, Bottom, Axis;
    /// <summary>Quanto dura il passo da una frase all'altra se c'è tempo, e quanto tempo gli serve attorno perché non si affretti.</summary>
    public const double Length = .72, Usual = 1.05;
    /// <summary>Quando l'elenco avanza fino alla frase corrente, e quanto tempo ha per farlo.</summary>
    public double StepAt, Room;
    /// <summary>Vero se prima o dopo non c'è un altro elenco: la composizione compare o svanisce.</summary>
    public bool Enters, Leaves;
}

/// <summary>Numeri pseudocasuali definiti qui (SplitMix64), così un seed vale lo stesso anche con versioni future di .NET.</summary>
struct Rng(ulong state)
{
    ulong _state = state;

    public ulong NextBits()
    {
        ulong z = _state += 0x9E3779B97F4A7C15;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return z ^ (z >> 31);
    }

    public int Next(int count) => (int)(NextBits() % (ulong)count);
    public float Range(float from, float to) => from + (to - from) * (NextBits() >> 40) / (1 << 24);
    public bool Chance(float probability) => Range(0, 1) < probability;

    /// <summary>FNV-1a a 64 bit.</summary>
    public static ulong Hash(string text, ulong seed = 0xCBF29CE484222325)
    {
        foreach (byte b in Encoding.UTF8.GetBytes(text)) seed = (seed ^ b) * 0x100000001B3;
        return seed;
    }
}
