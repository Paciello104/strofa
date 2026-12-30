using System.Numerics;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;

namespace Strofa.Styles;

/// <summary>
/// Una partitura: un preset con la sua linea del tempo, scritto per un brano solo. Dice com'è la scena in ogni punto della canzone, su che griglia ritmica
/// si muovono le luci e come si presenta ogni frase. Ogni partitura è un file in app/Scores: aggiungerne una non richiede altro codice.
/// Ciò che l'utente cambia resta sopra: un cursore spostato alza o abbassa tutta la curva, un colore o una scelta la sostituiscono.
/// </summary>
sealed class Score
{
    /// <summary>Nome salvato nei profili: non cambia mai.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    public ScoreSong Song { get; set; } = new();
    public ScoreTempo? Tempo { get; set; }
    /// <summary>L'aspetto su cui si muove tutto il resto, per esteso: è anche ciò che mostra una versione del programma che non conosce le partiture.</summary>
    public Patch Look { get; set; } = new();
    /// <summary>I colori dell'aspetto, scritti come in una tavolozza.</summary>
    public Dictionary<string, string> Colors { get; set; } = [];
    public ScoreCue[] Cues { get; set; } = [];
    public ScoreLines[] Lines { get; set; } = [];

    // ------------------------------------------------------------ raccolta

    static readonly Lazy<Score[]> _all = new(() => [.. typeof(Score).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("partiture/", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(n =>
    {
        using var stream = typeof(Score).Assembly.GetManifestResourceStream(n)!;
        return JsonSerializer.Deserialize(stream, StoreJson.Default.Score)!.Ready();
    })]);
    public static Score[] All => _all.Value;
    public static Score? Find(string? key) => key == null ? null : Array.Find(All, s => s.Key == key);

    /// <summary>La partitura scritta per una registrazione, se c'è. Titolo e artista non bastano: con un'altra durata è un'altra versione, e i tempi non tornerebbero.</summary>
    public static Score? For(Track track) => Array.Find(All, s => s.Song.Is(track));

    // ------------------------------------------------------------ preparazione

    /// <summary>Come cambia un valore nel tempo. <paramref name="Field"/> è vuoto per i parametri, altrimenti dice quale regolazione dell'effetto <paramref name="Param"/>.</summary>
    internal sealed record Curve(string Param, string Field, Param? Known, Keyframe[] Keys);

    internal Curve[] Curves { get; private set; } = [];
    Keyframe[] _rate = [], _pan = [];
    double[] _lost = [];                                  // quanto tempo hanno perduto le cose che si muovono da sé, a ogni punto di _rate
    public Arc Arc { get; private set; } = null!;

    /// <summary>I nomi che non sono parametri: la velocità del tempo nella scena, e quanto la camera si è spostata di lato lungo la città.</summary>
    const string Rate = "rate", Pan = "pan";

    Score Ready()
    {
        foreach (var (key, hex) in Colors) Look.Values[key] = Convert.ToInt32(hex, 16);
        var points = new Dictionary<string, List<Keyframe>>();
        foreach (var cue in Cues)
        {
            double at = cue.At ?? Bar(cue.Bar);
            foreach (var (key, value) in cue.Set.Concat(cue.Colors.Select(c => KeyValuePair.Create(c.Key, (float)Convert.ToInt32(c.Value, 16)))))
                (points.TryGetValue(key, out var list) ? list : points[key] = []).Add(new() { Param = key, Time = at, Value = value });
        }
        Keyframe[] Of(string key) => points.Remove(key, out var list) ? [.. list.OrderBy(k => k.Time)] : [];
        (_rate, _pan) = (Of(Rate), Of(Pan));
        Curves = [.. points.Keys.ToArray().Select(key => new Curve(key.Split('.')[0], key.Contains('.') ? key.Split('.')[1] : "", Params.Find(key), Of(key)))];
        _lost = new double[_rate.Length];
        for (int i = 1; i < _rate.Length; i++) _lost[i] = _lost[i - 1] + Gone(_rate[i - 1], _rate[i], _rate[i].Time);
        Arc = new([.. Cues.Where(c => c.Part != null).Select(c => (c.At ?? Bar(c.Bar), c.Part!.Value)).OrderBy(c => c.Item1)]);
        return this;
    }

    /// <summary>Quando comincia una battuta. La prima è la zero; i decimali cadono dentro la battuta.</summary>
    public double Bar(double bar) => Tempo is { } tempo ? tempo.First + bar * tempo.Beat * tempo.Bar : bar;

    // ------------------------------------------------------------ nel tempo

    /// <summary>
    /// Di quanti secondi pioggia, gocce e camera sono rimaste indietro rispetto alla musica. Un rallentamento è la somma del tempo perduto fin lì,
    /// quindi dipende solo dal punto del brano: tornando indietro o saltando avanti si ritrova la stessa immagine.
    /// </summary>
    public double Lost(double time)
    {
        int next = Array.FindIndex(_rate, k => k.Time > time);
        if (_rate.Length == 0 || next == 0) return 0;
        return next < 0 ? _lost[^1] + (time - _rate[^1].Time) * (1 - _rate[^1].Value) : _lost[next - 1] + Gone(_rate[next - 1], _rate[next], time);
    }

    /// <summary>A che velocità scorre il tempo della scena in un istante: uno è quello del brano.</summary>
    public float RateAt(double time) => _rate.Length == 0 ? 1 : Show.ValueAt(null, _rate, time);

    static double Gone(Keyframe a, Keyframe b, double time)
    {
        double length = b.Time - a.Time, u = length > 0 ? (time - a.Time) / length : 0;
        return length * ((1 - a.Value) * u - (b.Value - a.Value) * (u * u * u - u * u * u * u / 2));
    }

    public float PanAt(double time) => _pan.Length == 0 ? 0 : Show.ValueAt(null, _pan, time);

    /// <summary>La griglia ritmica in un istante. X: colpo di ogni movimento, che si spegne prima del successivo. Y: battute passate, con i decimali. Zero prima del primo battito e dove la griglia non c'è.</summary>
    public Vector2 Pulse(double time)
    {
        if (Tempo is not { } tempo || time < tempo.First) return default;
        double beats = (time - tempo.First) / tempo.Beat, part = beats - Math.Floor(beats);
        // Sale in quattro centesimi, così non è mai uno scatto.
        double rise = Math.Min(1, part * tempo.Beat / .04);
        return new((float)(rise * rise * (3 - 2 * rise) * Math.Exp(-part * 4.6)), (float)(beats / tempo.Bar));
    }

    /// <summary>Che cosa la partitura chiede a una frase, con le scelte che alternano nel suo tratto. Nullo se niente.</summary>
    /// <param name="lines">Tutte le frasi: il posto di una nel tratto si conta da qui.</param>
    public Patch? Of(LyricLine[] lines, int line)
    {
        Patch? patch = null;
        foreach (var part in Lines)
        {
            if (lines[line].Start < part.From || lines[line].Start >= part.To) continue;
            int first = line;
            while (first > 0 && lines[first - 1].Start >= part.From) first--;
            patch ??= new();
            foreach (var (key, value) in part.Look.Values) patch.Values[key] = value;
            foreach (var (key, value) in part.Look.Names) patch.Names[key] = value;
            foreach (var (key, values) in part.Turn) patch.Values[key] = values[(line - first) % values.Length];
        }
        return patch;
    }

    // ------------------------------------------------------------ versione di un brano

    /// <summary>L'aspetto da cui parte la partitura. Dell'overlay restano le scelte fatte per tutti i brani: dipendono da dove sta, non da che cosa suona.</summary>
    public Patch Under(Patch? global)
    {
        var patch = Look.Copy();
        foreach (var p in Params.In(Params.Overlay)) if (global?.Values.TryGetValue(p.Key, out float value) == true) patch.Values.TryAdd(p.Key, value);
        if (global?.Names.TryGetValue("over", out var font) == true) patch.Names.TryAdd("over", font);
        return patch;
    }

    /// <summary>La versione che contiene il preset, com'è stato scritto.</summary>
    public Variant NewVariant() => new() { Name = Name, Score = Key, Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = Rng.Hash(Key), Kept = Look.Copy(), KeptFollows = true };

    /// <summary>Vero se in una versione non è stato cambiato nulla: preferita o no, resta il preset.</summary>
    public bool Intact(Variant variant)
    {
        var (own, plain) = (variant.Copy(), NewVariant());
        (own.Name, own.Favourite, own.LastProp, own.Kept, own.KeptFollows) = (plain.Name, plain.Favourite, plain.LastProp, plain.Kept, plain.KeptFollows);
        foreach (var patches in new[] { own.Scenes, own.Lines }) foreach (var key in patches.Where(p => p.Value.Empty).Select(p => p.Key).ToArray()) patches.Remove(key);
        foreach (var key in own.Words.Where(p => p.Value.Empty).Select(p => p.Key).ToArray()) own.Words.Remove(key);
        return JsonSerializer.SerializeToUtf8Bytes(own, StoreJson.Default.Variant).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(plain, StoreJson.Default.Variant));
    }

    /// <summary>
    /// Offre al profilo di un brano il preset scritto per lui: come versione in più, mai al posto di un'altra. Si fa una volta sola:
    /// chi poi lo elimina o torna a un'altra versione non se lo ritrova davanti.
    /// </summary>
    /// <returns>Vero se il preset è appena stato aggiunto.</returns>
    public static bool Offer(SongProfile profile, Track track)
    {
        if (For(track) is not { } score || profile.Offered?.Contains(score.Key) == true) return false;
        (profile.Offered ??= []).Add(score.Key);
        score.Add(profile);
        return true;
    }

    /// <summary>Mette il preset tra le versioni di un brano e lo rende quella attiva. Se c'è già, la sceglie soltanto.</summary>
    public void Add(SongProfile profile)
    {
        // Una versione del programma che non conosce le partiture riscrive il profilo senza questo segno: la si riconosce dal nome.
        var own = profile.Variants.Find(v => v.Score == Key) ?? profile.Variants.Find(v => v.Score == null && v.Name == Name && v.Kept != null);
        if (own == null) profile.Variants.Add(own = NewVariant());
        own.Score = Key;
        profile.Current = profile.Variants.IndexOf(own);
    }
}

/// <summary>Per quale registrazione è scritta una partitura.</summary>
sealed class ScoreSong
{
    public string[] Titles { get; set; } = [];
    /// <summary>Basta che uno compaia tra gli artisti.</summary>
    public string[] Artists { get; set; } = [];
    public double Duration { get; set; }
    /// <summary>Di quanti secondi la durata può essere diversa.</summary>
    public double Slack { get; set; } = 1.5;

    public bool Is(Track track)
    {
        if (Math.Abs(track.Duration - Duration) > Slack) return false;
        var title = SongNames.Read(track.Title, track.Artist);
        if (title.Version != Lyrics.Version.None) return false;
        string name = SongNames.Fold(title.Main), artist = SongNames.Fold(track.Artist);
        return Array.Exists(Titles, t => SongNames.Fold(t) == name) && Array.Exists(Artists, a => artist.Contains(SongNames.Fold(a), StringComparison.Ordinal));
    }
}

/// <summary>La griglia ritmica di una registrazione, misurata.</summary>
sealed class ScoreTempo
{
    public double Bpm { get; set; }
    /// <summary>Secondo in cui cade il primo battito.</summary>
    public double First { get; set; }
    /// <summary>Movimenti in una battuta.</summary>
    public int Bar { get; set; } = 4;
    [System.Text.Json.Serialization.JsonIgnore] public double Beat => 60 / Bpm;
}

/// <summary>Com'è la scena in un punto del brano. Tra un punto e il successivo ogni valore passa gradualmente; ciò che un punto non nomina continua per la sua strada.</summary>
sealed class ScoreCue
{
    public double Bar { get; set; }
    /// <summary>In secondi, invece che in battute.</summary>
    public double? At { get; set; }
    /// <summary>A che cosa serve, per chi legge il file.</summary>
    public string Why { get; set; } = "";
    /// <summary>Se qui comincia una parte del brano, quale.</summary>
    public Passage? Part { get; set; }
    /// <summary>Parametri con il loro nome, effetti come "rain.amount", oppure "rate" e "pan".</summary>
    public Dictionary<string, float> Set { get; set; } = [];
    public Dictionary<string, string> Colors { get; set; } = [];
}

/// <summary>Come si presentano le frasi che cominciano in un tratto del brano.</summary>
sealed class ScoreLines
{
    public double From { get; set; }
    public double To { get; set; }
    public string Why { get; set; } = "";
    public Patch Look { get; set; } = new();
    /// <summary>Valori che cambiano da una frase all'altra, a turno.</summary>
    public Dictionary<string, float[]> Turn { get; set; } = [];
}
