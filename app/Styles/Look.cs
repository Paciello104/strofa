using System.Numerics;
using System.Text.Json;
using Strofa.Scenes;

namespace Strofa.Styles;

/// <summary>Ogni aspetto regolabile. Aggiungerne uno qui e nella tabella basta perché compaia in stili, profili e pannello.</summary>
enum P
{
    Base, LightA, LightB, Text, Accent, Gradient, Palette,
    Size, Weight, Case, Tracking, KeyScale,
    Layout, PosX, PosY, Width, Align, Angle, Context,
    Entrance, Speed, Motion, Pulse, Camera, TiltX, TiltY, Trail, Beat,
    Glow, Shadow, Depth, Flare, Reflection, Vignette,
    Backdrop, BackLight, BackMix, BackSpeed, BackScale, BackBlur, PhotoMove, PhotoForce, PhotoLight,
    Motes, MotesAmount, MotesSize, MotesSpeed, MotesLight,
    Grain, Aberration, Scanlines, Glitch, Liquid, EdgeBlur, Bloom, Flash,
    Prop, PropX, PropY, PropSize, PropTurn, PropOpacity, PropRound, PropBeside, PropGap, PropSpin, PropTilt, PropShine, PropShadow, PropGlow, PropMirror, PropText, PropBar, PropWhen, PropEnter, PropLeave,
    OverLayout, OverSize, OverOpacity, OverX, OverY, OverGlow, OverShadow, OverColor, OverProp,
    MoveX, MoveY, Scale, Turn, Opacity,
    Template,
    WaveWhen, Wave, WaveForce, WaveSize, WaveY, OverWave,
    Steady,
    Spark, Fade,
    WavePlace, WaveMove, WaveX, WaveWide, WaveLight,
    Print, PrintMix, Smear, Arc, Fill, Leading, Weighty, Mark, Outline, Ghost, Halation, Relief,
    Skyline, Lamp, Phantom, Dusk, WaveTint, Rhythm,
    OverPlate, OverPlateTint, OverPlateColor, OverPlateAlpha, OverPlateAir, OverPlateRound, OverPlateLine,
    OverEdge, OverShadowFar, OverShadowHard, OverText, OverAccent, OverWeight, OverAlign, OverEnter, OverMove, OverRest,
    Duo,
}

enum ParamKind { Slider, Color, Choice }

/// <param name="Shapes">Vero se cambia forma o posto delle parole: la frase va ricomposta. Gli altri valori si applicano al volo.</param>
sealed record Param(P Id, string Group, string Label, ParamKind Kind, float Min, float Max, float Default, string[]? Options, bool Advanced, bool Shapes)
{
    public string Key { get; } = JsonNamingPolicy.CamelCase.ConvertName(Enum.GetName(Id)!);
}

static class Params
{
    public const string Colors = "Colori", Type = "Carattere", Layout = "Composizione", Motion = "Movimento", Light = "Luce",
        Backdrop = "Sfondo", Motes = "Particelle", Effects = "Effetti", Prop = "Oggetto", Overlay = "Overlay", Element = "Elemento", Atmosphere = "Atmosfera", Model = "Modello", Waves = "Onde";

    /// <summary>
    /// Come si chiama un gruppo sullo schermo. I nomi qui sopra stanno nei profili salvati e nel calcolo della generazione:
    /// cambiandone uno, i brani già ascoltati prenderebbero un altro aspetto.
    /// </summary>
    public static string Title(string group) => group switch { Prop => "Copertina", Effects => "Effetti sull'immagine", Motes => "Particelle dello stile", Waves => "Barra audio", _ => group };

    /// <summary>Gruppi che la generazione decide. Ognuno ha il proprio seed, quindi si può bloccare o rigenerare da solo.</summary>
    public static readonly string[] Generated = [Colors, Type, Layout, Motion, Light, Backdrop, Motes, Effects, Prop];

    /// <summary>I colori che la copertina può dare: fondo, luce principale, luce secondaria, testo e accento.</summary>
    public static readonly P[] Shades = [P.Base, P.LightA, P.LightB, P.Text, P.Accent];

    /// <summary>I colori della scena e quelli delle scritte. Nascono dagli stessi cinque, ma da lì in poi non si toccano: cambiarne uno non muove l'altra parte.</summary>
    public static readonly P[] Ground = [P.Base, P.LightA, P.LightB, P.Spark], Words = [P.Text, P.Accent, P.Fade];
    public static readonly P[] Tones = [.. Ground, .. Words];

    /// <summary>Scrive i cinque colori di una tavolozza e i due che ne derivano: riflessi ed effetti partono dall'accento, la sfumatura del testo da accento e luce principale.</summary>
    public static void Paint(Patch patch, ReadOnlySpan<int> shades)
    {
        for (int i = 0; i < Shades.Length; i++) patch.Set(Shades[i], shades[i]);
        patch.Set(P.Spark, shades[4]);
        patch.Set(P.Fade, Blend(shades[0], shades[1], shades[4]));
    }

    /// <summary>Dove va la sfumatura del testo quando nessuno l'ha scelta. Sui fondi chiari è l'accento, sugli altri un tono tra accento e luce principale, che il disegno schiarisce.</summary>
    public static int Blend(int ground, int light, int accent) => Look.Luma(Look.ToColor(ground)) > .5f ? accent
        : Look.ToHex(Vector3.Lerp(Look.ToColor(light), Look.ToColor(accent), .55f));

    /// <summary>Livelli dell'immagine, dal fondo in su, con i valori che li spengono. L'atmosfera è un elenco di effetti: la spegne chi lo legge.</summary>
    public static readonly (string Name, (P Id, float Value)[] Off)[] Layers =
    [
        (Backdrop, [(P.Backdrop, 2), (P.BackLight, 0)]), (Atmosphere, []), (Motes, [(P.Motes, 0)]), (Waves, [(P.WaveWhen, 2)]), (Prop, [(P.Prop, 0)]), ("Testo", [(P.Opacity, 0)]),
        (Effects, [(P.Grain, 0), (P.Aberration, 0), (P.Scanlines, 0), (P.Glitch, 0), (P.Liquid, 0), (P.EdgeBlur, 0), (P.Bloom, 0), (P.Flash, 0), (P.Flare, 0)]),
    ];

    public static readonly string[] Entrances = ["Automatico", "Dissolvenza", "Salita", "Zoom", "Elastica", "Lettere", "Macchina da scrivere", "Glitch", "Liquida", "Capovolta 3D", "Rotazione", "Scorrimento", "Metamorfosi", "Messa a fuoco", "Spinta", "Respiro"];
    public static readonly string[] Backdrops = ["Aurora", "Sfumatura", "Tinta unita", "Raggi", "Griglia", "Onde", "Punti", "Foto", "Copertina", "Fluido", "Mare", "Città di notte", "Nuvole", "Fuoco",
        "Tramonto", "Cielo notturno", "Aurora boreale", "Spazio", "Foresta", "Montagne", "Dreamcore"];
    /// <summary>Come è stampata la foto di sfondo. I colori sono quelli della scena, quindi della copertina.</summary>
    public static readonly string[] Marks = ["Nessuno", "Sottolineatura", "Targhetta", "Evidenziatore"];
    public static readonly string[] Prints = ["Naturale", "Due tinte", "Bianco e nero", "Retino", "Carta", "Pellicola", "Contrasto duro"];
    /// <summary>Oggetti che possono accompagnare il testo. L'immagine è sempre la copertina del brano.</summary>
    public static readonly string[] Props = ["Nessuno", "CD", "Vinile", "Custodia con CD", "Musicassetta", "Copertina", "Cristallo", "Anelli", "Custodia 3D"];
    public static readonly string[] Arrivals = ["Nessuna", "Dissolvenza", "Zoom", "Da sinistra", "Dal basso", "Rotazione 3D"];
    /// <summary>Foto: quella scelta dall'utente, oppure la copertina finché non ne sceglie una. Copertina: sempre quella del brano.</summary>
    public const int BackImage = 7, BackCover = 8, BackFluid = 9, BackCity = 11, Sleeve = 5, Case3D = 8;

    public static readonly Param[] All =
    [
        Color(P.Base, Colors, "Fondo", 0x07070F), Color(P.LightA, Colors, "Luce principale", 0x3B1FA8), Color(P.LightB, Colors, "Luce secondaria", 0x0E5FA8),
        Color(P.Text, Colors, "Testo", 0xF4F2FF), Color(P.Accent, Colors, "Accento", 0x9FB4FF), Slide(P.Gradient, Colors, "Sfumatura nel testo", 0, 1, 0),
        Choice(P.Palette, Colors, "Colori dalla copertina", 0, ["No", "Sì"]),

        Slide(P.Size, Type, "Dimensione", .4f, 1.8f, 1, shapes: true), Slide(P.Weight, Type, "Spessore", -300, 300, 0, true, true),
        Choice(P.Case, Type, "Maiuscole", 0, ["Come lo stile", "Come nel testo", "Tutto maiuscolo", "Tutto minuscolo"], shapes: true),
        Slide(P.Tracking, Type, "Spaziatura lettere", -.05f, .3f, 0, true, true), Slide(P.KeyScale, Type, "Risalto parola chiave", .7f, 1.6f, 1, true, true),

        Choice(P.Layout, Layout, "Composizione", 0, ["Automatica", "Soglia", "Deriva", "Blocco", "Colonna", "Editoriale", "Karaoke", "Elenco", "Verticale", "In sequenza"], shapes: true),
        Slide(P.PosX, Layout, "Posizione orizzontale", 0, 1, .5f, shapes: true), Slide(P.PosY, Layout, "Posizione verticale", 0, 1, .5f, shapes: true),
        Slide(P.Width, Layout, "Larghezza occupata", .3f, 1, 1, true, true), Choice(P.Align, Layout, "Allineamento", 1, ["Sinistra", "Centro", "Destra"], shapes: true),
        Slide(P.Angle, Layout, "Inclinazione", -20, 20, 0, true), Slide(P.Context, Layout, "Frasi vicine (Karaoke)", 0, 2, 1, true, true),

        Choice(P.Entrance, Motion, "Ingresso delle parole", 0, Entrances, shapes: true), Slide(P.Speed, Motion, "Velocità", .4f, 2, 1), Slide(P.Motion, Motion, "Intensità", 0, 2, 1),
        Slide(P.Pulse, Motion, "Accento sull'attacco", 0, 2, 1), Slide(P.Camera, Motion, "Movimento di camera", 0, 3, 1, true),
        Slide(P.TiltX, Motion, "Prospettiva verticale", -45, 45, 0, true), Slide(P.TiltY, Motion, "Prospettiva laterale", -45, 45, 0, true),
        Slide(P.Trail, Motion, "Scia", 0, 1, 0, true), Slide(P.Beat, Motion, "Reazione alla musica (file locali)", 0, 2, .6f, true),

        Slide(P.Glow, Light, "Bagliore", 0, 2.5f, 1), Slide(P.Shadow, Light, "Ombra", 0, 1, 0, true), Slide(P.Depth, Light, "Volume 3D", 0, 1, 0), Slide(P.Flare, Light, "Riflesso della lente", 0, 1, 0, true),
        Slide(P.Reflection, Light, "Riflesso del testo", 0, 1, 0, true), Slide(P.Vignette, Light, "Bordi scuri", 0, 1, .62f, true),

        Choice(P.Backdrop, Backdrop, "Scena", 0, Backdrops), Slide(P.BackLight, Backdrop, "Luminosità", 0, 3, 1), Slide(P.BackMix, Backdrop, "Equilibrio tra le due luci", -1, 1, 0, true), Slide(P.BackSpeed, Backdrop, "Velocità", 0, 3, 1, true),
        Slide(P.BackScale, Backdrop, "Ingrandimento", .3f, 3, 1, true), Slide(P.BackBlur, Backdrop, "Sfocatura della foto", 0, 1, .5f),
        Choice(P.PhotoMove, Backdrop, "Movimento della foto", 0, ["Ferma", "Zoom lento", "Panoramica", "Profondità", "Riflesso sull'acqua", "Onde lente"]), Slide(P.PhotoForce, Backdrop, "Intensità del movimento", 0, 2, 1),
        Slide(P.PhotoLight, Backdrop, "Luce che si sposta", 0, 1, 0),

        Choice(P.Motes, Motes, "Particelle", 1, ["Nessuna", "Polvere", "Stelle", "Pioggia", "Neve", "Bolle", "Scintille", "Luci", "Petali", "Lucciole"]),
        Slide(P.MotesAmount, Motes, "Quantità", 0, 1, .4f), Slide(P.MotesSize, Motes, "Dimensione", .3f, 3, 1, true),
        Slide(P.MotesSpeed, Motes, "Velocità", 0, 3, 1, true), Slide(P.MotesLight, Motes, "Luminosità", 0, 2, 1, true),

        Slide(P.Grain, Effects, "Grana", 0, 1, .3f), Slide(P.Aberration, Effects, "Frange di colore", 0, 1, 0), Slide(P.Scanlines, Effects, "Nastro VHS", 0, 1, 0),
        Slide(P.Glitch, Effects, "Disturbo digitale", 0, 1, 0), Slide(P.Liquid, Effects, "Distorsione liquida", 0, 1, 0), Slide(P.EdgeBlur, Effects, "Bordi sfocati", 0, 1, 0), Slide(P.Bloom, Effects, "Alone delle luci", 0, 1, 0),
        Slide(P.Flash, Effects, "Lampi", 0, 1, 0, true),

        Choice(P.Prop, Prop, "Formato", 0, Props),
        Slide(P.PropX, Prop, "Posizione orizzontale", 0, 1, .27f), Slide(P.PropY, Prop, "Posizione verticale", 0, 1, .5f), Slide(P.PropSize, Prop, "Dimensione", .1f, 1.2f, .56f),
        Slide(P.PropTurn, Prop, "Rotazione", -180, 180, 0), Slide(P.PropOpacity, Prop, "Opacità", 0, 1, 1), Slide(P.PropRound, Prop, "Angoli arrotondati", 0, 1, .022f),
        Choice(P.PropBeside, Prop, "Rispetto al testo", 0, ["Posizione libera", "Accanto al testo"]), Slide(P.PropGap, Prop, "Distanza dal testo", 0, .3f, .05f),
        Slide(P.PropSpin, Prop, "Velocità di rotazione", 0, 3, 1, true), Slide(P.PropTilt, Prop, "Inclinazione 3D", -70, 70, 14, true), Slide(P.PropShine, Prop, "Riflessi di luce", 0, 2, 1, true),
        Slide(P.PropShadow, Prop, "Ombra", 0, 1.8f, 1), Slide(P.PropGlow, Prop, "Bagliore", 0, 2, 0), Slide(P.PropMirror, Prop, "Riflesso in basso", 0, 1, 0),
        Choice(P.PropText, Prop, "Titolo e artista", 0, ["Nascosti", "Solo titolo", "Titolo e artista"]), Choice(P.PropBar, Prop, "Barra di avanzamento", 0, ["Nascosta", "Visibile"]),
        Choice(P.PropWhen, Prop, "Quando si vede", 0, ["Sempre", "Nelle pause del testo", "Solo all'inizio"]), Choice(P.PropEnter, Prop, "Entrata", 0, Arrivals), Choice(P.PropLeave, Prop, "Uscita", 0, Arrivals),

        Choice(P.OverLayout, Overlay, "Contenuto", 0, ["Come il brano", "Frase su una riga", "Più frasi"], shapes: true), Slide(P.OverSize, Overlay, "Dimensione", .4f, 1.6f, 1, shapes: true),
        Slide(P.OverOpacity, Overlay, "Opacità", .1f, 1, 1), Slide(P.OverX, Overlay, "Posizione orizzontale", 0, 1, .5f, shapes: true), Slide(P.OverY, Overlay, "Posizione verticale", 0, 1, .5f, shapes: true),
        Slide(P.OverGlow, Overlay, "Bagliore", 0, 2, 1), Slide(P.OverShadow, Overlay, "Ombra", 0, 1, .6f),
        Choice(P.OverColor, Overlay, "Colori", 0, ["Come il brano", "Bianco", "Nero", "Scelti da te"]), Choice(P.OverProp, Overlay, "Copertina accanto al testo", 0, ["Nascosto", "Visibile"], shapes: true),

        Slide(P.MoveX, Element, "Sposta in orizzontale", -1, 1, 0), Slide(P.MoveY, Element, "Sposta in verticale", -1, 1, 0),
        Slide(P.Scale, Element, "Scala", .2f, 3, 1), Slide(P.Turn, Element, "Rotazione", -180, 180, 0), Slide(P.Opacity, Element, "Opacità", 0, 1, 1),

        Choice(P.Template, Model, "Modello", 0, Templates.Names),

        Choice(P.WaveWhen, Waves, "Quando", 0, ["Automatica", "Accesa", "Spenta", "Solo senza voce"], shapes: true),
        // La prima voce esiste solo per i valori salvati dalla 0.6: a spegnere la barra è "Quando".
        Choice(P.Wave, Waves, "Forma", 3, ["Nessuna", "Nastri", "Linee", "Barre", "Punti", "Blocchi", "Rilievo", "Cerchio", "Anello", "Colline", "Fasci di luce", "Increspature", "Orizzonte"], shapes: true, least: 1), Slide(P.WaveForce, Waves, "Reazione al suono", 0, 2, 1),
        Slide(P.WaveSize, Waves, "Altezza", .3f, 2, 1, shapes: true), Slide(P.WaveY, Waves, "Posizione verticale", -.5f, .5f, 0),
        Choice(P.OverWave, Overlay, "Barra audio", 1, ["Nascosta", "Come il brano", "Sempre accesa"], shapes: true),

        // Spenta se non c'è scritto niente: i brani salvati prima della 0.9 restano composti com'erano.
        Choice(P.Steady, Layout, "Punto di lettura", 0, ["Cambia con la frase", "Sempre lo stesso"], shapes: true),

        // Dalla 0.9.1: prima li decideva l'accento, e cambiando il colore delle scritte cambiava anche lo sfondo.
        Color(P.Spark, Colors, "Riflessi ed effetti", 0x9FB4FF), Color(P.Fade, Colors, "Colore della sfumatura", 0x7271D8),

        Choice(P.WavePlace, Waves, "Dove sta", 0, ["In primo piano", "Nello sfondo"], shapes: true), Choice(P.WaveMove, Waves, "Movimento", 0, ["Dal centro ai lati", "Verso sinistra", "Verso destra", "Sul posto"]),
        Slide(P.WaveX, Waves, "Posizione orizzontale", -.5f, .5f, 0), Slide(P.WaveWide, Waves, "Larghezza", .2f, 1, 1), Slide(P.WaveLight, Waves, "Intensità", .1f, 1.5f, 1),

        // Dalla 0.11.0. Spenti se non c'è scritto niente.
        Choice(P.Print, Backdrop, "Stampa della foto", 0, Prints), Slide(P.PrintMix, Backdrop, "Intensità della stampa", 0, 1, 1),
        Slide(P.Smear, Motion, "Sfocatura di movimento", 0, 1, 0), Slide(P.Arc, Motion, "Evoluzione nel brano", 0, 1, 0),
        Slide(P.Fill, Type, "Quanto riempie lo spazio", 0, 1, 0, shapes: true), Slide(P.Leading, Type, "Interlinea", .7f, 1.4f, 1, true, true),
        Slide(P.Weighty, Type, "Gerarchia tra le parole", 0, 1, 0, shapes: true), Choice(P.Mark, Type, "Segno sulla parola chiave", 0, Marks, shapes: true),
        Slide(P.Outline, Type, "Contorno prima del canto", 0, 1, 0), Slide(P.Ghost, Type, "Eco della parola chiave", 0, 1, 0),
        Slide(P.Halation, Effects, "Alone della pellicola", 0, 1, 0), Slide(P.Relief, Backdrop, "Luci e ombre della foto", 0, 1, 0),

        // Dalla 0.12.0. Spenti se non c'è scritto niente.
        Slide(P.Skyline, Backdrop, "Palazzi e finestre accese", 0, 1, 0), Slide(P.Lamp, Backdrop, "Una finestra calda", 0, 1, 0), Slide(P.Phantom, Backdrop, "Copertina riflessa nel vetro", 0, 1, 0, true),
        Slide(P.Dusk, Prop, "Luce della scena sulla copertina", 0, 1, 0, true), Choice(P.WaveTint, Waves, "Colori", 0, ["Quelli della scena", "Da un lato all'altro"]),
        Slide(P.Rhythm, Backdrop, "Finestre che seguono il suono", 0, 1, 0, true),

        // Dalla 0.13.0. Con questi valori l'overlay è quello di sempre.
        Choice(P.OverPlate, Overlay, "Dietro al testo", 0, ["Niente", "Velo sfumato", "Pannello", "Fascia"], shapes: true), Choice(P.OverPlateTint, Overlay, "Colore del fondo", 0, ["Scuro", "Dalla copertina", "Chiaro", "Scelto da te"]),
        Color(P.OverPlateColor, Overlay, "Il tuo colore", 0x1B2436), Slide(P.OverPlateAlpha, Overlay, "Opacità del fondo", .05f, 1, .6f), Slide(P.OverPlateAir, Overlay, "Spazio attorno al testo", 0, 1, .4f, shapes: true),
        Slide(P.OverPlateRound, Overlay, "Angoli arrotondati", 0, 1, .45f), Slide(P.OverPlateLine, Overlay, "Bordo luminoso", 0, 1, 0),
        Slide(P.OverEdge, Overlay, "Contorno", 0, 1, 0), Slide(P.OverShadowFar, Overlay, "Distanza dell'ombra", 0, 1, 0), Slide(P.OverShadowHard, Overlay, "Nitidezza dell'ombra", 0, 1, 0),
        Color(P.OverText, Overlay, "Colore del testo", 0xFFFFFF), Color(P.OverAccent, Overlay, "Colore delle parole in risalto", 0xFFD166), Slide(P.OverWeight, Overlay, "Spessore", -300, 400, 0, shapes: true),
        Choice(P.OverAlign, Overlay, "Allineamento", 0, ["Come il brano", "A sinistra", "Al centro", "A destra"], shapes: true),
        Choice(P.OverEnter, Overlay, "Ingresso delle parole", 0, ["Come il brano", .. Entrances[1..]], shapes: true), Slide(P.OverMove, Overlay, "Quanto si muove", 0, 1.5f, 1),
        Choice(P.OverRest, Overlay, "Quando metti in pausa", 0, ["Il testo resta", "Il testo svanisce"]),

        // Dalla 0.15.0. Spenta se non c'è scritto niente: gli aspetti salvati tengono i loro colori.
        Choice(P.Duo, Colors, "Anche la seconda tinta nello sfondo", 0, ["No", "Sì"]),
    ];

    static readonly Dictionary<string, Param> ByKey = All.ToDictionary(p => p.Key);
    public static Param? Find(string key) => ByKey.GetValueOrDefault(key);
    public static Param Of(P id) => All[(int)id];
    public static IEnumerable<Param> In(string group) => All.Where(p => p.Group == group);

    static Param Slide(P id, string group, string label, float min, float max, float value, bool advanced = false, bool shapes = false) => new(id, group, label, ParamKind.Slider, min, max, value, null, advanced, shapes);
    static Param Color(P id, string group, string label, int value) => new(id, group, label, ParamKind.Color, 0, 0xFFFFFF, value, null, false, false);
    static Param Choice(P id, string group, string label, int value, string[] options, bool shapes = false, int least = 0) => new(id, group, label, ParamKind.Choice, least, options.Length - 1, value, options, false, shapes);
}

/// <summary>Un livello di modifiche: contiene solo ciò che cambia. Cancellare una voce la riporta al livello superiore.</summary>
sealed class Patch
{
    public SortedDictionary<string, float> Values { get; set; } = [];
    /// <summary>Font ("text", "display", "voice"; "over" solo per l'overlay, vuoto: quelli del brano), foto di sottofondo ("picture"; vuota: la copertina), scelte della regia ("layouts", "entrances").</summary>
    public SortedDictionary<string, string> Names { get; set; } = [];

    /// <summary>Livelli di atmosfera, dal più lontano. Nullo: quelli del livello superiore. Vuoto: nessuno.</summary>
    public List<Effect>? Effects { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public bool Empty => Values.Count == 0 && Names.Count == 0 && Effects == null;
    public void Set(P id, float value) => Values[Params.Of(id).Key] = value;
    public bool Has(P id) => Values.ContainsKey(Params.Of(id).Key);
    public void Clear(P id) => Values.Remove(Params.Of(id).Key);
    public Patch Copy() => new() { Values = new(Values), Names = new(Names), Effects = Effects?.ConvertAll(e => e.Copy()) };
}

/// <summary>Tutti i valori risolti per un brano, una frase o una parola. Immutabile: si legge a ogni fotogramma senza allocare.</summary>
sealed class Look
{
    readonly float[] _values;

    public FontSpec TextFont { get; private init; }
    public FontSpec DisplayFont { get; private init; }
    public FontSpec VoiceFont { get; private init; }
    /// <summary>Il font del solo overlay. Nullo: quelli del brano.</summary>
    public FontSpec? OverFont { get; private init; }
    public string? Picture { get; private init; }
    /// <summary>La scrittura del brano, se è orientale: non è una scelta, la dice il testo.</summary>
    public Tongue Tongue { get; private init; }
    /// <summary>Lo stesso aspetto per un brano scritto così.</summary>
    public Look Speaking(Tongue tongue) => tongue == Tongue ? this : new Look(_values) { TextFont = TextFont, DisplayFont = DisplayFont, VoiceFont = VoiceFont, OverFont = OverFont, Picture = Picture, Layouts = Layouts, Entrances = Entrances, Effects = Effects, Tongue = tongue };
    /// <summary>Lo stesso aspetto, con i caratteri segnati come scelti dal programma.</summary>
    public Look Supple() => new(_values) { TextFont = TextFont with { Supple = true }, DisplayFont = DisplayFont with { Supple = true }, VoiceFont = VoiceFont with { Supple = true }, OverFont = OverFont, Picture = Picture, Layouts = Layouts, Entrances = Entrances, Effects = Effects, Tongue = Tongue };
    /// <summary>Composizioni e ingressi tra cui la regia alterna quando la scelta è automatica.</summary>
    public int[] Layouts { get; private init; } = [0, 1, 2];
    public int[] Entrances { get; private init; } = [0];
    /// <summary>Livelli di atmosfera accesi, dal più lontano.</summary>
    public Effect[] Effects { get; private init; } = [];

    Look(float[] values) => _values = values;

    public static readonly Look Default = new(Array.ConvertAll(Params.All, p => p.Default))
    {
        TextFont = FontSpec.Parse("Segoe UI Variable Display 600"), DisplayFont = FontSpec.Parse("Bahnschrift 700 c"), VoiceFont = FontSpec.Parse("Sitka Display 400 i"),
    };

    /// <summary>Lo sfondo quando non c'è musica: grafite, quasi ferma. I colori arrivano con il brano.</summary>
    public static readonly Look Waiting = Default.With(Neutral());
    static Patch Neutral()
    {
        var patch = new Patch();
        foreach (var (id, value) in new[] { (P.Base, (float)0x0F1012), (P.LightA, 0x38352E), (P.LightB, 0x24282E), (P.Accent, 0x8C8778), (P.Spark, 0x8C8778), (P.BackSpeed, .5f), (P.MotesAmount, .15f) }) patch.Set(id, value);
        return patch;
    }

    public float this[P id] => _values[(int)id];
    public int Pick(P id) => (int)MathF.Round(_values[(int)id]);
    public Vector3 Color(P id) => ToColor(Pick(id));
    /// <summary>I valori di <see cref="Params.Shades"/>, nello stesso ordine.</summary>
    public int[] Colors => Array.ConvertAll(Params.Shades, Pick);

    /// <summary>
    /// Colori del testo. Senza fondo proprio (overlay, OBS trasparente) una tavolozza chiara avrebbe lettere scure sopra immagini
    /// quasi sempre scure: lì il testo prende il colore della carta, l'accento e la sfumatura vengono schiariti.
    /// </summary>
    public (Vector3 Text, Vector3 Accent, Vector3 Fade) Ink(bool clear)
    {
        if (_inks is { } own) return own;
        var (text, accent, fade, paper) = (Color(P.Text), Color(P.Accent), Color(P.Fade), Color(P.Base));
        if (!clear || Luma(paper) < .5f || Luma(text) > .5f) return (text, accent, fade);
        const float Enough = .62f;
        // Con i colori della copertina la carta è quasi bianca: la tinta sta nella luce principale.
        if (Pick(P.Palette) == 1 && Color(P.LightA) is var light && Luma(light) > Enough) paper = light;
        return (Vector3.Lerp(paper, Vector3.One, .4f), Lift(accent), Lift(fade));

        static Vector3 Lift(Vector3 color)
        {
            color /= Math.Max(.05f, Math.Max(color.X, Math.Max(color.Y, color.Z)));
            float luma = Luma(color);
            return luma < Enough ? Vector3.Lerp(color, Vector3.One, (Enough - luma) / (1 - luma)) : color;
        }
    }

    Look? _over;
    (Vector3 Text, Vector3 Accent, Vector3 Fade)? _inks;

    /// <summary>Lo stesso aspetto come si vede nell'overlay: ciò che è stato scelto per l'overlay prende il posto di ciò che decide il brano, o ne cambia la misura.</summary>
    public Look Over()
    {
        if (_over != null) return _over;
        var values = (float[])_values.Clone();
        values[(int)P.Glow] = Shine(this[P.Glow], this[P.OverGlow]); values[(int)P.Opacity] *= this[P.OverOpacity]; values[(int)P.Motion] *= this[P.OverMove]; values[(int)P.Weight] += this[P.OverWeight];
        if (Pick(P.OverAlign) is > 0 and var align) values[(int)P.Align] = align - 1;
        int colors = Pick(P.OverColor);
        if (colors is 1 or 2) values[(int)P.Gradient] = 0;
        bool light = (Pick(P.OverPlate) > 1 ? this[P.OverPlateAlpha] >= .45f : Pick(P.OverPlate) == 1 && this[P.OverPlateAlpha] >= .65f) && Luma(Plate) > .5f;
        // Una luce scura non esiste: attorno alle scritte scure farebbe soltanto una macchia.
        if (light && colors is 0 or 2) values[(int)P.Glow] = 0;
        Vector3 white = Vector3.One, black = new(.04f), accent = Color(P.Accent);
        _over = new Look(values)
        {
            Tongue = Tongue, TextFont = OverFont ?? TextFont, DisplayFont = OverFont ?? DisplayFont, VoiceFont = OverFont ?? VoiceFont, OverFont = OverFont, Picture = Picture, Layouts = Layouts, Entrances = Entrances, Effects = Effects,
            // Su un fondo chiaro i colori del brano, schiariti per le immagini scure, non si leggerebbero: tengono la tinta e scendono.
            _inks = colors switch { 1 => (white, white, white), 2 => (black, black, black), 3 => (Color(P.OverText), Color(P.OverAccent), Color(P.OverAccent)), _ => light ? (Down(accent, .10f), Down(accent, .30f), Down(accent, .30f)) : null },
        };
        return _over._over = _over;

        // Oltre il 100% la luce si vede anche se nel brano è spenta o debole: chi la chiede qui la vuole qui.
        static float Shine(float song, float share) => share <= 1 ? song * share : song + (share - 1) * Math.Max(song, .7f);
        static Vector3 Down(Vector3 color, float luma) => color * Math.Min(1, luma / Math.Max(.01f, Luma(color)));
    }

    /// <summary>Il colore di ciò che nell'overlay sta dietro al testo.</summary>
    public Vector3 Plate => Pick(P.OverPlateTint) switch
    {
        0 => new(.040f, .043f, .055f), 2 => new(.955f, .955f, .965f), 3 => Color(P.OverPlateColor),
        _ => Luma(Color(P.Base)) > .5f ? Color(P.Base) : Vector3.Lerp(Color(P.Base), Color(P.LightA), .22f),
    };

    public static float Luma(Vector3 c) => c.X * .3f + c.Y * .59f + c.Z * .11f;
    public static Vector3 ToColor(int hex) => new Vector3(hex >> 16 & 255, hex >> 8 & 255, hex & 255) / 255f;
    public static int ToHex(Vector3 c) => (int)MathF.Round(Math.Clamp(c.X, 0, 1) * 255) << 16 | (int)MathF.Round(Math.Clamp(c.Y, 0, 1) * 255) << 8 | (int)MathF.Round(Math.Clamp(c.Z, 0, 1) * 255);

    /// <summary>Ogni valore scritto per esteso: applicato a qualsiasi aspetto, ridà questo.</summary>
    public Patch ToPatch()
    {
        var patch = new Patch { Effects = [.. Effects.Select(e => e.Copy())] };
        foreach (var p in Params.All) patch.Set(p.Id, this[p.Id]);
        foreach (var group in new[] { Params.Type, Params.Layout, Params.Motion, Params.Overlay }) CopyNames(group, patch.Names);
        if (Picture != null) patch.Names["picture"] = Picture;
        return patch;
    }

    /// <summary>La parte di un gruppo che non è un numero: font, composizioni e ingressi della regia.</summary>
    public void CopyNames(string group, IDictionary<string, string> names)
    {
        if (group == Params.Type) (names["text"], names["display"], names["voice"]) = (TextFont.Format(), DisplayFont.Format(), VoiceFont.Format());
        // Accanto ai font si segna quali ha scelto il programma: una configurazione salvata deve restare identica anche nell'overlay.
        if (group == Params.Type) names["supple"] = string.Join(',', new[] { (TextFont, "text"), (DisplayFont, "display"), (VoiceFont, "voice") }.Where(f => f.Item1.Supple).Select(f => f.Item2));
        if (group == Params.Overlay && OverFont is { } over) names["over"] = over.Format();
        if (group == Params.Layout) names["layouts"] = string.Join(',', Layouts);
        if (group == Params.Motion) names["entrances"] = string.Join(',', Entrances);
    }

    public Look With(Patch? patch, int[]? layouts = null, int[]? entrances = null)
    {
        if (patch is null or { Empty: true } && layouts == null && entrances == null) return this;
        var values = (float[])_values.Clone();
        foreach (var (key, value) in patch!.Values) if (Params.Find(key) is { } p) values[(int)p.Id] = Math.Clamp(value, p.Min, p.Max);
        // Chi sceglie l'accento e non la sfumatura si aspetta che le lettere vadano verso quel colore, non verso quello di prima.
        if (patch.Has(P.Accent) && !patch.Has(P.Fade)) values[(int)P.Fade] = values[(int)P.Accent];
        string? Name(string key) => patch.Names.GetValueOrDefault(key);
        FontSpec? Font(string key) => Name(key) is { } font ? FontSpec.Parse(font) with { Supple = Name("supple")?.Split(',').Contains(key) == true } : null;
        int[]? List(string key) => Name(key) is { } list ? [.. list.Split(',').Select(n => int.TryParse(n, out int v) ? v : -1).Where(v => key == "layouts" ? Composer.Known(v) : v >= 0 && v < Params.Entrances.Length)] : null;
        layouts ??= List("layouts"); entrances ??= List("entrances");
        return new Look(values)
        {
            Tongue = Tongue,
            TextFont = Font("text") ?? TextFont, DisplayFont = Font("display") ?? DisplayFont, VoiceFont = Font("voice") ?? VoiceFont,
            OverFont = Name("over") is { } over ? over.Length > 0 ? FontSpec.Parse(over) : null : OverFont,
            Picture = Name("picture") is { } photo ? photo.Length > 0 ? photo : null : Picture,
            Layouts = layouts is { Length: > 0 } ? layouts : Layouts, Entrances = entrances is { Length: > 0 } ? entrances : Entrances,
            Effects = patch.Effects is { } layers ? Styles.Effects.Usable(layers) : Effects,
        };
    }

    /// <summary>Lo stesso aspetto con alcuni valori spostati, senza passare da un elenco di modifiche: si fa a ogni fotogramma.</summary>
    /// <param name="but">Le scelte che vincono: quei valori restano dove sono.</param>
    /// <param name="layers">Gli effetti; nullo, gli stessi.</param>
    public Look Led(ReadOnlySpan<Param> which, ReadOnlySpan<float> values, Patch? but, Effect[]? layers)
    {
        var all = (float[])_values.Clone();
        for (int i = 0; i < which.Length; i++) if (but?.Has(which[i].Id) != true) all[(int)which[i].Id] = Math.Clamp(values[i], which[i].Min, which[i].Max);
        return new Look(all) { Tongue = Tongue, TextFont = TextFont, DisplayFont = DisplayFont, VoiceFont = VoiceFont, OverFont = OverFont, Picture = Picture, Layouts = Layouts, Entrances = Entrances, Effects = layers ?? Effects };
    }

    /// <summary>Passaggio graduale tra due aspetti: i colori sfumano canale per canale, le scelte cambiano a metà.</summary>
    public Look Mix(Look other, float amount)
    {
        if (amount <= 0 || ReferenceEquals(this, other)) return this;
        if (amount >= 1) return other;
        var values = new float[_values.Length];
        foreach (var p in Params.All)
        {
            int i = (int)p.Id;
            values[i] = p.Kind switch
            {
                ParamKind.Color => ToHex(Vector3.Lerp(ToColor((int)_values[i]), ToColor((int)other._values[i]), amount)),
                ParamKind.Choice => amount < .5f ? _values[i] : other._values[i],
                _ => float.Lerp(_values[i], other._values[i], amount),
            };
        }
        var near = amount < .5f ? this : other;
        return new Look(values) { Tongue = Tongue, TextFont = near.TextFont, DisplayFont = near.DisplayFont, VoiceFont = near.VoiceFont, OverFont = near.OverFont, Picture = near.Picture, Layouts = near.Layouts, Entrances = near.Entrances, Effects = Styles.Effects.Fade(Effects, other.Effects, amount) };
    }

    /// <summary>Ciò che della copertina cambia lo spazio del testo: le frasi si ricompongono solo quando cambia questo.</summary>
    (bool Shown, bool Beside, (float, float, float, float, float) Place) Room => Pick(P.Prop) == 0 || Pick(P.PropWhen) != 0 ? default
        : (true, Pick(P.PropBeside) == 1, (this[P.Prop], this[P.PropX], this[P.PropSize], Pick(P.PropBeside) == 1 ? this[P.PropGap] : 0, this[P.Camera]));

    /// <summary>Vero se passare all'altro aspetto richiede di ricomporre le frasi.</summary>
    public bool ShapesLike(Look other)
    {
        foreach (var p in Params.All) if (p.Shapes && _values[(int)p.Id] != other._values[(int)p.Id]) return false;
        return Room == other.Room && Scenes.Waves.Strip(this, false) == Scenes.Waves.Strip(other, false) && TextFont == other.TextFont && DisplayFont == other.DisplayFont && VoiceFont == other.VoiceFont && OverFont == other.OverFont
            && Layouts.AsSpan().SequenceEqual(other.Layouts) && Entrances.AsSpan().SequenceEqual(other.Entrances);
    }
}
