using System.Text.Json;
using System.Text.Json.Serialization;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Profiles;

/// <summary>Posizione in pixel dello schermo. Larghezza zero significa "mai spostata": si usa quella predefinita.</summary>
sealed class WindowPlace
{
    public bool Visible { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
    /// <summary>A schermo intero. Nullo: non lo si è mai deciso.</summary>
    public bool? Full { get; set; }
}

enum QualityProfile { Low, Medium, High, Ultra, Custom, Gaming, Auto }

/// <param name="Motes">Quota delle particelle disegnate.</param>
/// <param name="FieldScale">Riduzione dello sfondo sfumato: non si vede, perché contiene solo sfumature larghe.</param>
/// <param name="Flashes">Vero se i fulmini possono illuminare lo schermo.</param>
/// <param name="Pace">Velocità degli effetti di atmosfera: minore di 1 con il movimento ridotto.</param>
readonly record struct Quality(int FrameRate, float Motes, bool Effects, int FieldScale, bool Flashes = false, float Pace = 1)
{
    public static Quality Of(Settings s) => Level(s) with { Flashes = !s.FlashProtection && !s.Calm, Pace = s.Calm ? .25f : 1 };

    /// <summary>Ciò che vale adesso «Automatico»: lo decide <see cref="App"/> da scheda video e alimentazione. Se il PC rallenta ci pensa poi <see cref="Sync.Governor"/>.</summary>
    public static QualityProfile Automatic { get; set; } = QualityProfile.High;

    static Quality Level(Settings s)
    {
        if (s.Quality != QualityProfile.Auto) return Level(s, s.Quality);
        var level = Level(s, Automatic);
        return level with { FrameRate = Math.Min(60, level.FrameRate) };     // il dettaglio non costa quasi nulla, il doppio dei fotogrammi sì: quelli si chiedono con Ultra
    }

    static Quality Level(Settings s, QualityProfile profile) => profile switch
    {
        QualityProfile.Low => new(30, .25f, false, 8), QualityProfile.Medium => new(30, .6f, true, 6), QualityProfile.High => new(60, 1, true, 4), QualityProfile.Ultra => new(120, 1, true, 2),
        QualityProfile.Gaming => new(30, 0, false, 8), _ => new(Math.Clamp(s.FrameRate, 15, 240), Math.Clamp(s.CustomMotes, 0, 1), s.CustomEffects, 4),
    };
}

/// <summary>Dove si vede l'overlay quando si registra lo schermo.</summary>
enum OverlayCapture { Everywhere, DesktopOnly, RecordingOnly }

/// <summary>Quanti fotogrammi al secondo usa l'overlay. In automatico una sessantina, di più solo mentre qualcosa corre.</summary>
enum OverlayPace { Auto, Light, Full }

/// <summary>Su quali schermi sta lo sfondo del desktop.</summary>
enum WallOn { Main, Second, One, All }
/// <summary>Dove lo sfondo del desktop mette copertina e testo.</summary>
enum WallPlace { Song, CoverLeft, CoverRight }
/// <summary>Il lato dello schermo lasciato alle icone.</summary>
enum WallFree { None, Left, Right, Top, Bottom }

/// <summary>Lo sfondo animato del desktop. L'aspetto è quello del brano; qui c'è solo ciò che riguarda il desktop.</summary>
sealed class WallSettings
{
    public bool On { get; set; }
    public WallOn Where { get; set; }
    /// <summary>Lo schermo scelto, se è uno preciso.</summary>
    public string? Screen { get; set; }
    /// <summary>Con più schermi: una sola scena distesa su tutti, invece di una per ciascuno.</summary>
    public bool Wide { get; set; }

    public bool Cover { get; set; } = true;
    public bool Words { get; set; } = true;
    public bool Title { get; set; } = true;
    public float Zoom { get; set; } = 1;
    public WallPlace Place { get; set; }
    /// <summary>Spostamento di copertina e testo, in frazioni dello schermo.</summary>
    public float X { get; set; }
    public float Y { get; set; }
    public WallFree Free { get; set; }
    public float FreeSize { get; set; } = .15f;

    /// <summary>Luminosità dello sfondo della scena, e quanto scurire tutta l'immagine insieme.</summary>
    public float Light { get; set; } = 1;
    public float Dim { get; set; }
    public float Force { get; set; } = 1;
    public float Speed { get; set; } = 1;
    /// <summary>Durata della dissolvenza tra un brano e l'altro, in secondi.</summary>
    public float Fade { get; set; } = 1.2f;

    public int FrameRate { get; set; } = 30;
    public bool Saver { get; set; }
    /// <summary>Quando fermarsi o rallentare: schermo coperto, programma a schermo intero, PC lasciato lì, batteria, troppo carico.</summary>
    public bool WhenCovered { get; set; } = true;
    public bool WhenGaming { get; set; }
    public bool WhenIdle { get; set; } = true;
    public bool WhenOnBattery { get; set; } = true;
    public bool WhenLoaded { get; set; } = true;
}

/// <summary>L'ultima scena vista sul desktop, per ritrovarla al prossimo avvio finché non suona qualcosa. La copertina sta in un file accanto.</summary>
sealed class LastScene
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public double Duration { get; set; }
    public double Time { get; set; }
    public ulong Seed { get; set; }
    /// <summary>Vero se il brano aveva un testo: la copertina resta dov'era.</summary>
    public bool Sung { get; set; }
    /// <summary>Il preset scritto per il brano, se lo guidava.</summary>
    public string? Score { get; set; }
    public Patch Look { get; set; } = new();
    public int CoverWidth { get; set; }
    public int CoverHeight { get; set; }
    /// <summary>Dov'è la stessa copertina a piena risoluzione, se c'è.</summary>
    public string? CoverFile { get; set; }
}

/// <summary>Configurazione dell'uscita per OBS: misura e contenuto.</summary>
sealed class ObsScene { public string Name { get; set; } = ""; public int Width { get; set; } = 1920; public int Height { get; set; } = 1080; public bool Background { get; set; } }

/// <summary>Che cosa succede, da un ascolto all'altro, a un brano senza un aspetto fissato.</summary>
enum LookChoice
{
    /// <summary>Resta nell'identità di artista e album; cambiano solo particelle, atmosfera e movimenti secondari.</summary>
    Identity,
    /// <summary>Una composizione nuova ogni volta.</summary>
    Fresh,
    /// <summary>Sempre la stessa, brano per brano.</summary>
    Fixed,
}

sealed class Settings
{
    public int Version { get; set; } = 2;
    public bool Spotify { get; set; } = true;
    public bool OnlineLyrics { get; set; } = true;
    /// <summary>Copertine a piena risoluzione, anno, generi e altri nomi da archivi aperti. Nullo: come la ricerca dei testi, così chi aveva già spento la rete non la ritrova accesa.</summary>
    public bool? OnlineCatalog { get; set; }
    /// <summary>
    /// Com'è scritta nel file la qualità. «Automatico» è arrivato con la 0.11.0 e sta a parte: davanti a un nome che non conosce, una versione precedente
    /// scarterebbe il file intero e con lui tutte le impostazioni. Così trova invece «Alta».
    /// </summary>
    [JsonPropertyName("quality")] public QualityProfile QualityLevel
    {
        get => _level;
        set { if (value == QualityProfile.Auto) AutoQuality = true; else _level = value; _told = true; }
    }
    QualityProfile _level = QualityProfile.High;
    bool _told;
    /// <summary>Nullo in un file di prima: allora vale il livello scelto.</summary>
    public bool? AutoQuality { get; set; }
    [JsonIgnore] public QualityProfile Quality
    {
        get => AutoQuality ?? !_told ? QualityProfile.Auto : _level;
        set => (AutoQuality, _level, _told) = (value == QualityProfile.Auto, value == QualityProfile.Auto ? QualityProfile.High : value, true);
    }
    /// <summary>Valori del profilo Custom.</summary>
    public int FrameRate { get; set; } = 60;
    public float CustomMotes { get; set; } = 1;
    public bool CustomEffects { get; set; } = true;
    public bool AdaptiveQuality { get; set; } = true;
    public bool ReducedMotion { get; set; }
    /// <summary>Vero se in Strofa si vuole il movimento anche con le animazioni di Windows spente.</summary>
    public bool FullMotion { get; set; }
    /// <summary>Movimento ridotto: lo chiede Strofa, oppure lo chiede Windows e qui nessuno ha detto il contrario.</summary>
    [JsonIgnore] public bool Calm => ReducedMotion || !FullMotion && Native.Preferences.Still;
    public bool FlashProtection { get; set; } = true;
    /// <summary>Falso: le modifiche a un brano arrivano su disco solo quando si salva la sua configurazione.</summary>
    public bool AutoSave { get; set; } = true;
    /// <summary>Correzione per tutti i brani, in millisecondi. Positiva: il testo arriva prima.</summary>
    public int OffsetMs { get; set; }
    /// <summary>Cartella dell'ultimo testo scelto: le canzoni successive si cercano lì per nome.</summary>
    public string? LyricsFolder { get; set; }

    /// <summary>Come nasce l'aspetto di un brano mai visto.</summary>
    public GenerationMode Mode { get; set; } = GenerationMode.Adaptive;
    public string Style { get; set; } = "Cinematic";
    /// <summary>Preset globale: vale per tutti i brani, salvo ciò che un brano cambia.</summary>
    public Patch Global { get; set; } = new();
    public List<string> FavouriteStyles { get; set; } = [];
    /// <summary>
    /// Vero se l'aspetto di un brano non fissato si compone a ogni ascolto: nell'identità del suo artista, oppure del tutto nuovo se lo chiede
    /// <see cref="FreshLooks"/>. Falso: ogni brano ritrova sempre lo stesso aspetto, quello del suo seed.
    /// </summary>
    public bool RandomLooks { get; set; } = true;
    /// <summary>Dalla 0.11.0. Vero: a ogni ascolto una composizione senza legami con quelle di prima, com'era dalla 0.8.0.</summary>
    public bool FreshLooks { get; set; }
    /// <summary>Come cambia l'aspetto dei brani non fissati, in una scelta sola.</summary>
    [JsonIgnore] public LookChoice Looks
    {
        get => !RandomLooks ? LookChoice.Fixed : FreshLooks ? LookChoice.Fresh : LookChoice.Identity;
        set => (RandomLooks, FreshLooks) = (value != LookChoice.Fixed, value == LookChoice.Fresh);
    }
    /// <summary>Le ultime composizioni viste, dalla più recente: la prossima deve essere diversa.</summary>
    public List<string> RecentLooks { get; set; } = [];
    public List<string> FavouriteFonts { get; set; } = [];
    /// <summary>I font scelti di recente, dal più recente.</summary>
    public List<string> RecentFonts { get; set; } = [];

    public WindowPlace Overlay { get; set; } = new();
    public OverlayCapture OverlayCapture { get; set; }
    /// <summary>Dalla 0.13.0.</summary>
    public OverlayPace OverlayPace { get; set; }
    public WindowPlace Visualizer { get; set; } = new();
    /// <summary>Lo schermo scelto per il visualizzatore. Nullo: quello su cui sta il pannello.</summary>
    public string? Screen { get; set; }
    public WindowPlace Obs { get; set; } = new();
    public bool ObsBackground { get; set; }
    public List<ObsScene> ObsScenes { get; set; } = [];
    public WallSettings Wallpaper { get; set; } = new();
    public WindowPlace Studio { get; set; } = new() { Visible = true };
    /// <summary>Non serve più: le regolazioni di dettaglio stanno nell'editor avanzato. Resta perché lo leggono le versioni precedenti.</summary>
    public bool Advanced { get; set; }
    /// <summary>La linea del tempo nell'editor avanzato.</summary>
    public bool Timeline { get; set; } = true;
}

/// <summary>Un punto dell'animazione: da qui in poi il valore raggiunge gradualmente quello del punto successivo.</summary>
sealed class Keyframe { public string Param { get; set; } = ""; public double Time { get; set; } public float Value { get; set; } public bool Hold { get; set; } }

/// <summary>Una versione dell'edit di un brano: come si genera e che cosa l'utente ha cambiato, a ogni livello.</summary>
sealed class Variant
{
    public string Name { get; set; } = "Originale";
    public bool Favourite { get; set; }
    public GenerationMode Mode { get; set; }
    public string? Style { get; set; }
    public ulong Seed { get; set; }
    /// <summary>Seed dei soli gruppi rigenerati separatamente.</summary>
    public SortedDictionary<string, ulong> Seeds { get; set; } = [];
    /// <summary>Gruppi bloccati: i loro valori sono copiati in <see cref="Frozen"/> e la rigenerazione non li tocca.</summary>
    public List<string> Locked { get; set; } = [];
    public Patch Frozen { get; set; } = new();
    /// <summary>
    /// Presente se la configurazione è stata salvata con il suo pulsante: tutto ciò che la generazione e le scelte per tutti i brani
    /// avevano deciso, scritto per esteso. Da allora il brano non dipende più da loro. Le modifiche in <see cref="Look"/> restano sopra.
    /// </summary>
    public Patch? Kept { get; set; }
    /// <summary>I colori che si vedevano in quel momento, se seguivano la copertina. Nulli: la seguono ancora.</summary>
    public int[]? KeptColors { get; set; }
    /// <summary>Vero dalla 0.8.0: quei colori servono solo finché non arriva la copertina, poi la seguono. Prima restavano fermi, e i brani salvati allora restano così.</summary>
    public bool KeptFollows { get; set; }
    /// <summary>Tra quelli, i colori fissati per tutti i brani: se poi la copertina cambia, non devono seguirla.</summary>
    public Patch? KeptFixed { get; set; }
    public Patch Look { get; set; } = new();
    /// <summary>La partitura che guida questa versione, se è un preset scritto per il brano: <see cref="Styles.Score.Key"/>.</summary>
    public string? Score { get; set; }
    /// <summary>
    /// La composizione dell'ascolto in corso, o dell'ultimo in cui si è modificato qualcosa. Nulla: decide <see cref="Seed"/>, sempre uguale.
    /// Un ascolto nuovo la sostituisce, a meno che il brano non abbia una configurazione salvata.
    /// </summary>
    public Take? Take { get; set; }
    /// <summary>Effetti scelti a mano in un ascolto passato e mai salvati con il pulsante: un ascolto nuovo ne genera altri, ma questi non si perdono.</summary>
    public Variant? Shelf { get; set; }
    /// <summary>Formato della copertina prima che venisse nascosta; zero se non ne ha mai avuto uno.</summary>
    public int LastProp { get; set; }
    public SortedDictionary<int, Patch> Scenes { get; set; } = [];
    public SortedDictionary<int, Patch> Lines { get; set; } = [];
    /// <summary>Chiave "frase:parola".</summary>
    public SortedDictionary<string, Patch> Words { get; set; } = [];
    public List<Keyframe> Keys { get; set; } = [];
    /// <summary>Livelli nascosti: gruppi di <see cref="Params.Layers"/>.</summary>
    public List<string> Hidden { get; set; } = [];

    /// <summary>Il seed da cui nasce tutto ciò che non è stato rigenerato a parte.</summary>
    [JsonIgnore] public ulong Root => Take?.Seed ?? Seed;
    /// <summary>I seed che valgono adesso per i gruppi rigenerati da soli: quelli dell'ascolto, se ce n'è uno.</summary>
    [JsonIgnore] public SortedDictionary<string, ulong> Reseeded => Take?.Seeds ?? Seeds;
    public ulong SeedOf(string group) => (Locked.Contains(group) ? Seeds : Reseeded).TryGetValue(group, out ulong seed) ? seed : BaseOf(group);
    /// <summary>Il seed di un gruppo finché nessuno lo rigenera: con un'identità dipende da artista, album o brano, non dall'ascolto.</summary>
    public ulong BaseOf(string group) => Take?.Roots.TryGetValue(group, out ulong seed) == true ? seed : Root;

    static readonly string[] Airy = [Params.Backdrop, Params.Motes, Params.Effects];

    /// <summary>
    /// Mette da parte gli effetti scelti a mano, perché se ne vedano di nuovi. Testo, caratteri, colori, copertina, disposizione e foto scelta
    /// restano dove sono: non sono effetti.
    /// </summary>
    public void Shelve()
    {
        var aside = Shelf ?? new Variant();
        bool scene = Templates.In(Look) > 0, photo = Look.Names.GetValueOrDefault("picture") is { Length: > 0 }, moved = false;
        Move(Look, aside.Look);
        foreach (var (index, patch) in Scenes)
        {
            if (!aside.Scenes.TryGetValue(index, out var to)) to = new();
            Move(patch, to);
            if (!to.Empty) aside.Scenes[index] = to;
        }
        var keys = Keys.FindAll(k => Is(k.Param));
        if (keys.Count > 0) { aside.Keys.RemoveAll(k => keys.Exists(n => n.Param == k.Param)); aside.Keys.AddRange(keys); Keys.RemoveAll(keys.Contains); moved = true; }
        foreach (var layer in Hidden.FindAll(h => Airy.Contains(h) || h == Params.Atmosphere)) { Hidden.Remove(layer); if (!aside.Hidden.Contains(layer)) aside.Hidden.Add(layer); moved = true; }
        if (moved) Shelf = aside;

        bool Is(string key) => Params.Find(key) is { } p && (Airy.Contains(p.Group) || p.Id == P.Flare) && !(scene && Templates.Owned.Contains(p.Id)) && !(photo && p.Group == Params.Backdrop);
        void Move(Patch from, Patch to)
        {
            foreach (var key in from.Values.Keys.Where(Is).ToArray()) { to.Values[key] = from.Values[key]; from.Values.Remove(key); moved = true; }
            if (from.Effects == null) return;
            (to.Effects, from.Effects, moved) = (from.Effects, null, true);
        }
    }

    /// <summary>Riprende gli effetti messi da parte. Dove nel frattempo si è scelto altro, resta l'ultima scelta.</summary>
    public void Unshelve()
    {
        if (Shelf is not { } aside) return;
        Shelf = null;
        Return(aside.Look, Look);
        foreach (var (index, patch) in aside.Scenes) { if (!Scenes.TryGetValue(index, out var to)) Scenes[index] = to = new(); Return(patch, to); }
        Keys.AddRange(aside.Keys.Where(k => !Keys.Exists(n => n.Param == k.Param)).ToArray());
        Hidden.AddRange(aside.Hidden.Except(Hidden).ToArray());

        static void Return(Patch from, Patch to)
        {
            foreach (var (key, value) in from.Values) to.Values.TryAdd(key, value);
            to.Effects ??= from.Effects;
        }
    }

    /// <summary>La composizione dell'ascolto diventa quella della versione: da qui in poi non c'è più nulla di provvisorio.</summary>
    public void Settle()
    {
        if (Take is not { } take) return;
        foreach (var group in Seeds.Keys.Except(Locked).ToArray()) Seeds.Remove(group);
        // I colori restano quelli della copertina: un seed proprio vorrebbe dire che qualcuno li ha rigenerati.
        foreach (var (group, seed) in take.Roots) if (group != Params.Colors && !Locked.Contains(group)) Seeds[group] = seed;
        foreach (var (group, seed) in take.Seeds) if (!Locked.Contains(group)) Seeds[group] = seed;
        (Seed, Take) = (take.Seed, null);
    }

    /// <summary>Tutti gli insiemi di regolazioni che contiene, anche quelli messi da parte.</summary>
    public IEnumerable<Patch?> Patches() => new[] { Look, Frozen, Kept, KeptFixed, Take?.Look }.Concat(Scenes.Values).Concat(Lines.Values).Concat(Words.Values).Concat(Shelf?.Patches() ?? []);

    /// <summary>Toglie ciò che riguarda singole scene, frasi, parole e istanti: su un altro brano finirebbe nei posti sbagliati.</summary>
    public void Detach() { Score = null; Scenes.Clear(); Lines.Clear(); Words.Clear(); Keys.Clear(); Shelf?.Detach(); }

    public Variant Copy() => JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(this, StoreJson.Default.Variant), StoreJson.Default.Variant)!;
}

/// <summary>Le scelte fatte per un singolo brano.</summary>
sealed class SongProfile
{
    public int Version { get; set; } = 2;
    /// <summary>Identità della registrazione: è anche il nome del file.</summary>
    public string? Key { get; set; }
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public double Duration { get; set; }
    /// <summary>File audio da cui si è ascoltato l'ultima volta, se era dell'utente.</summary>
    public string? AudioPath { get; set; }
    /// <summary>Quando la configurazione è stata salvata con il suo pulsante.</summary>
    public DateTime? Saved { get; set; }
    /// <summary>Posto dell'overlay per questo brano; nullo: quello di tutti.</summary>
    public WindowPlace? Overlay { get; set; }
    public string? LyricsPath { get; set; }
    /// <summary>Immagine scelta dall'utente per copertina e sfondo.</summary>
    public string? CoverPath { get; set; }
    public int OffsetMs { get; set; }
    public List<Variant> Variants { get; set; } = [];
    public int Current { get; set; }
    /// <summary>I preset scritti per questo brano già aggiunti alle sue versioni: non si propongono una seconda volta.</summary>
    public List<string>? Offered { get; set; }
    /// <summary>Vero se uno è stato aggiunto adesso, aprendo il brano.</summary>
    [JsonIgnore] public bool Gifted { get; set; }
    /// <summary>Solo per leggere i profili della versione 1.</summary>
    public SceneKind? Layout { get; set; }

    [JsonIgnore] public Variant Active => Variants[Math.Clamp(Current, 0, Variants.Count - 1)];
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(SongProfile))]
[JsonSerializable(typeof(LastScene))]
[JsonSerializable(typeof(Style[]))]
[JsonSerializable(typeof(Score))]
[JsonSerializable(typeof(OnlineRecord[]))]
[JsonSerializable(typeof(SearchNote))]
[JsonSerializable(typeof(OnlineRecord))]
[JsonSerializable(typeof(CatalogNote))]
[JsonSerializable(typeof(CoverNote))]
[JsonSerializable(typeof(GalleryFile))]
[JsonSerializable(typeof(Render.FontIndex))]
partial class StoreJson : JsonSerializerContext;
