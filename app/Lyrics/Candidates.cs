using System.Text.Json.Serialization;
using Strofa.Media;

namespace Strofa.Lyrics;

/// <summary>Un risultato di LRCLIB. I nomi sono quelli della sua API pubblica.</summary>
sealed class OnlineRecord
{
    public long Id { get; set; }
    public string? TrackName { get; set; }
    public string? ArtistName { get; set; }
    public string? AlbumName { get; set; }
    /// <summary>In qualche scheda manca: allora non si può sapere di quale registrazione sia.</summary>
    [JsonConverter(typeof(LooseNumber))] public double Duration { get; set; }
    public bool Instrumental { get; set; }
    public bool HasWordSync { get; set; }
    public string? PlainLyrics { get; set; }
    public string? SyncedLyrics { get; set; }
    public string? Lyricsfile { get; set; }

    /// <summary>Un numero assente o nullo vale zero: una scheda incompleta non deve far perdere tutte le altre.</summary>
    internal sealed class LooseNumber : JsonConverter<double>
    {
        public override bool HandleNull => true;
        public override double Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options)
        {
            if (reader.TokenType == System.Text.Json.JsonTokenType.Number) return reader.GetDouble();
            reader.Skip();
            return 0;
        }
        public override void Write(System.Text.Json.Utf8JsonWriter writer, double value, System.Text.Json.JsonSerializerOptions options) => writer.WriteNumberValue(value);
    }
}

/// <summary>Quanto è ricco un testo. L'ordine è quello di preferenza.</summary>
enum Tier { Empty, Plain, Lines, Words }

/// <summary>Perché una scheda non vale per il brano cercato.</summary>
enum Refusal { None, Title, Artist, Version, Length, NoLength }

/// <summary>Una scheda confrontata con il brano in ascolto: se è lo stesso, quanto è sicuro e quanto è buono il suo testo.</summary>
sealed class Candidate
{
    const double SameRecording = 3.2;                     // secondi: oltre, i tempi potrebbero essere di un'altra registrazione
    const double SameSong = 15;                           // le parole sono le stesse, i tempi no

    public readonly OnlineRecord Record;
    public readonly Refusal Refused;
    /// <summary>Da 0 a 100: titolo, artista, durata, album.</summary>
    public readonly double Identity;
    /// <summary>Vero se dell'artista si sa solo che è scritto in un altro alfabeto.</summary>
    public readonly bool Unsure;
    /// <summary>Vero se le parole sono quelle ma la durata no: i tempi non si possono usare.</summary>
    public readonly bool WordsOnly;
    public readonly double Off;

    LyricSheet? _sheet;
    string[]? _keys;
    Tier? _tier;
    bool _rich;

    /// <summary>Quante altre schede hanno lo stesso testo, e quante anche gli stessi tempi.</summary>
    public int Agree, InTime;
    public double Score;

    public Candidate(OnlineRecord record, Track track, SongTitle wanted, IReadOnlyCollection<string>? artists, IReadOnlyList<SongTitle>? titles)
    {
        Record = record;
        Off = Math.Abs(record.Duration - track.Duration);
        var got = SongNames.Read(record.TrackName ?? "", record.ArtistName ?? "");
        double title = SongNames.Match(wanted, got), artist = SongNames.SameArtist(track.Artist, record.ArtistName ?? "", artists);
        if (titles != null) foreach (var other in titles) title = Math.Max(title, SongNames.Match(other, got) * .95);
        Unsure = artist == 0 && SongNames.Unsure(track.Artist, record.ArtistName ?? "");
        Refused = title == 0 ? Refusal.Title : artist == 0 && !Unsure ? Refusal.Artist : record.Duration < 1 ? Refusal.NoLength
            : Off > Math.Min(SameSong, track.Duration * .08) ? Refusal.Length : !SameVersion(wanted, got, Off) ? Refusal.Version : Refusal.None;
        WordsOnly = Off > SameRecording;
        Identity = title * 45 + artist * 30 + Math.Clamp(20 - 6 * Math.Max(0, Off - .6), 0, 20)
            + (track.Album.Length > 0 && SongNames.Album(track.Album) == SongNames.Album(record.AlbumName ?? "") ? 5 : 0) - (wanted.Version != got.Version ? 6 : 0);
    }

    /// <summary>
    /// Un concerto, un remix o una cover non valgono per l'originale. Rallentati, accelerati e accorciati cambiano durata: se la durata è proprio
    /// quella, la scheda ha solo un titolo meno preciso.
    /// </summary>
    static bool SameVersion(SongTitle wanted, SongTitle got, double off)
    {
        const Version Strict = Version.Live | Version.Acoustic | Version.Remix | Version.Demo | Version.Cover | Version.Voiceless;
        if (((wanted.Version ^ got.Version) & Strict) != 0) return false;
        if (wanted.Mixer.Length > 0 && got.Mixer.Length > 0 && wanted.Mixer != got.Mixer && SongNames.Alike(wanted.Mixer, got.Mixer) < .7 && !wanted.Mixer.Contains(got.Mixer) && !got.Mixer.Contains(wanted.Mixer)) return false;
        return wanted.Version == got.Version || off <= 1.6;
    }

    // ------------------------------------------------------------ il testo

    /// <summary>Il testo migliore della scheda, già letto.</summary>
    public LyricSheet Sheet => _sheet ??= ReadSheet();
    /// <summary>Le frasi ridotte alla forma da confrontare.</summary>
    public string[] Keys => _keys ??= [.. (Sheet.Lines.Length > 0 ? Sheet.Lines.Select(l => l.Text) : Sheet.Plain.Split('\n')).Select(SongNames.Fold).Where(k => k.Length > 0)];
    public Tier Tier { get { _ = Sheet; return WordsOnly && _tier > Tier.Plain ? Tier.Plain : _tier!.Value; } }
    /// <summary>Il testo com'è nella scheda, con l'estensione del suo formato.</summary>
    public (string Extension, string Text) File => Tier switch
    {
        Tier.Words => (".yaml", Record.Lyricsfile!),
        Tier.Lines => _rich ? (".yaml", Record.Lyricsfile!) : (".lrc", Record.SyncedLyrics!),
        _ => (".txt", Record.PlainLyrics is { Length: > 0 } plain ? plain : string.Join('\n', Sheet.Lines.Select(l => l.Text))),
    };

    LyricSheet ReadSheet()
    {
        try
        {
            if (Record is { HasWordSync: true, Lyricsfile: { Length: > 0 } file } && LyricFile.Parse(file) is { Lines.Length: > 0 } rich)
            {
                // Alcune schede dichiarano i tempi delle parole ma hanno una sola «parola» per frase: sono tempi di frase, con in più la fine di ognuna.
                if (Timed(rich)) { (_tier, _rich) = (RealWords(rich) ? Tier.Words : Tier.Lines, true); return rich; }
            }
            if (Record.SyncedLyrics is { Length: > 0 } synced && LyricFile.Parse(synced) is { Lines.Length: > 0 } lines) { _tier = Timed(lines) ? Tier.Lines : Tier.Plain; return lines; }
            var text = LyricFile.Parse(Record.PlainLyrics ?? "");
            _tier = text.Plain.Length > 0 || text.Lines.Length > 0 ? Tier.Plain : Tier.Empty;
            return text;
        }
        catch (Exception error) when (error is FormatException or ArgumentException or IndexOutOfRangeException) { _tier = Tier.Empty; return new(); }
    }

    static bool RealWords(LyricSheet sheet)
    {
        int able = 0, real = 0;
        foreach (var line in sheet.Lines)
        {
            // Nelle lingue senza spazi una marca vale per un gruppo di caratteri: due gruppi in una frase sono già meglio di una stima.
            bool spaced = line.Words[0].SpaceAfter;
            if (line.Words.Length < (spaced ? 3 : 8)) continue;
            able++;
            if (line.Words.Count(w => !w.Guess) * (spaced ? 2 : 9) >= line.Words.Length) real++;
        }
        return able > 0 && real * 10 >= able * (sheet.Lines[0].Words[0].SpaceAfter ? 6 : 5);
    }

    /// <summary>Vero se i tempi sono tempi: crescono, non sono tutti uguali e non vanno oltre la fine del brano.</summary>
    bool Timed(LyricSheet sheet)
    {
        var lines = sheet.Lines;
        if (lines.Length > 3 && lines.Select(l => l.Start).Distinct().Count() < lines.Length * .6) return false;
        return lines[^1].Start <= Record.Duration + 3;
    }

    /// <summary>Vero se la scheda dice anche quando ogni frase finisce.</summary>
    public bool Ends => Tier >= Tier.Lines && _rich;
    /// <summary>Vero se è un testo cantato, non una nota come «Strumentale» o una sola riga.</summary>
    public bool Sung => Tier != Tier.Empty && Keys.Length > 0 && (Record.Instrumental ? Keys.Length >= 3 && Keys.Sum(k => k.Length) >= 40 && Keys.Distinct().Count() >= 2
        : Keys.Any(k => k is not ("instrumental" or "strumentale" or "instrumentalmusic" or "thissongisaninstrumental" or "nolyrics" or "music")));
    /// <summary>Vero se la scheda dice soltanto che il brano non ha voce.</summary>
    public bool Voiceless => Record.Instrumental && !Sung;

    /// <summary>Quota di lettere orientali: riconosce le traslitterazioni di un testo giapponese o coreano.</summary>
    public double Eastern { get { int east = 0, all = 0; foreach (var key in Keys) foreach (char c in key) { all++; if (SongNames.Eastern(c)) east++; } return all == 0 ? 0 : (double)east / all; } }
    /// <summary>Quota di frasi che cominciano insieme a un'altra: di solito è una traduzione scritta sotto.</summary>
    public double Doubled { get { var lines = Sheet.Lines; int same = 0; for (int i = 1; i < lines.Length; i++) if (lines[i].Start - lines[i - 1].Start < .02) same++; return lines.Length == 0 ? 0 : (double)same / lines.Length; } }

    /// <summary>Quota delle frasi in comune, sul testo più corto dei due.</summary>
    public double Shares(Candidate other)
    {
        if (Keys.Length == 0 || other.Keys.Length == 0) return 0;
        var set = _set ??= [.. Keys];
        int common = other.Keys.Count(set.Contains);
        if (common * 2 >= Math.Min(Keys.Length, other.Keys.Length)) return Math.Min(1, (double)common / Math.Min(Keys.Length, other.Keys.Length));
        // Le stesse parole divise in frasi diverse.
        string a = string.Concat(Keys), b = string.Concat(other.Keys);
        int length = Math.Min(a.Length, b.Length), found = 0, tried = 0;
        const int Piece = 12;
        var (small, large) = a.Length <= b.Length ? (a, b) : (b, a);
        for (int i = 0; i + Piece <= length; i += Piece) { tried++; if (large.Contains(small.AsSpan(i, Piece), StringComparison.Ordinal)) found++; }
        return tried == 0 ? 0 : (double)found / tried;
    }
    HashSet<string>? _set;
    ILookup<string, double>? _starts;

    /// <summary>Di quanto le frasi di un'altra scheda sono spostate rispetto a queste. Nullo se non ce ne sono abbastanza in comune.</summary>
    public double? Shift(Candidate other)
    {
        if (Sheet.Lines.Length == 0 || other.Sheet.Lines.Length == 0) return null;
        // Un ritornello torna più volte: si confronta con la ripetizione più vicina.
        _starts ??= Sheet.Lines.ToLookup(l => SongNames.Fold(l.Text), l => l.Start);
        var gaps = new List<double>();
        foreach (var line in other.Sheet.Lines) if (SongNames.Fold(line.Text) is { Length: > 0 } key && _starts[key].Select(s => line.Start - s).OrderBy(Math.Abs).Take(1).ToArray() is [var gap]) gaps.Add(gap);
        if (gaps.Count < 4) return null;
        gaps.Sort();
        return gaps[gaps.Count / 2];
    }
}

/// <summary>Che cosa si è deciso guardando tutte le schede insieme.</summary>
/// <param name="Notes">Perché, in frasi brevi per la diagnostica.</param>
sealed record Choice(SearchState State, Candidate? Best, List<string> Notes);

/// <summary>Confronta tutte le schede trovate e sceglie. Una sola scheda può sbagliare: quando ce ne sono molte, decidono insieme.</summary>
static class Jury
{
    /// <param name="artists">Altri nomi verificati dell'artista.</param>
    /// <param name="titles">Altri titoli verificati del brano.</param>
    public static Choice Decide(IEnumerable<OnlineRecord> found, Track track, IReadOnlyCollection<string>? artists = null, IReadOnlyList<SongTitle>? titles = null)
    {
        var wanted = SongNames.Read(track.Title, track.Artist);
        var all = found.Select(r => new Candidate(r, track, wanted, artists, titles)).ToList();
        var good = all.Where(c => c.Refused == Refusal.None && !c.Unsure).ToList();
        var notes = new List<string>();
        var state = SearchState.NotFound;

        // Artista in un altro alfabeto e nessuna scheda sicura: vale se titolo e durata coincidono e più schede sono d'accordo.
        if (!good.Exists(c => c.Sung))
        {
            var unsure = all.Where(c => c.Refused == Refusal.None && c.Unsure && c.Off <= 1.6 && c.Sung).ToList();
            var same = unsure.Where(c => unsure.Count(o => c.Shares(o) >= .6) >= 2).ToList();
            if (same.Count >= 2 && SongNames.Fold(wanted.Main).Length >= 3) { good.AddRange(same); notes.Add($"Artista scritto in un altro alfabeto: riconosciuto da {same.Count} schede con lo stesso testo e la stessa durata"); }
            else if (unsure.Count > 0) { state = SearchState.Ambiguous; notes.Add("Ci sono testi con questo titolo, ma l'artista è scritto in un altro alfabeto e non si può verificare"); }
        }

        var sung = good.Where(c => c.Sung).ToList();
        int voiceless = good.Count(c => c.Voiceless);
        if (wanted.Version.HasFlag(Version.Voiceless)) { notes.Add("Il titolo dice che è una versione senza voce"); return new(SearchState.Instrumental, null, notes); }
        if (sung.Count == 0)
        {
            if (voiceless >= 2) { notes.Add($"{voiceless} schede concordi lo indicano come strumentale"); return new(SearchState.Instrumental, null, notes); }
            if (voiceless == 1) notes.Add("Una sola scheda lo indica come strumentale: non basta per esserne sicuri");
            Explain(all, track, notes);
            return new(state, null, notes);
        }
        if (voiceless > 0)
        {
            notes.Add($"{voiceless} schede lo indicano come strumentale, {sung.Count} hanno il testo");
            // Un solo testo contro molte schede concordi: più probabile che sia del brano sbagliato.
            if (sung.Count == 1 && voiceless >= 6) { notes.Add("Un testo solo contro molte schede: non è abbastanza sicuro"); return new(SearchState.Ambiguous, null, notes); }
        }

        Weigh(sung);
        var best = sung.MaxBy(c => c.Score)!;
        // Due testi diversi, sostenuti allo stesso modo: non c'è modo di sapere quale sia quello giusto.
        var rival = sung.Where(c => c.Shares(best) < .25 && c.Eastern > .3 == best.Eastern > .3).MaxBy(c => c.Score);
        if (rival != null && rival.Agree >= best.Agree && rival.Identity >= best.Identity - 2 && rival.Tier >= best.Tier)
        {
            notes.Add("Due testi diversi per lo stesso brano, senza modo di sapere quale sia quello giusto");
            return new(SearchState.Ambiguous, best, notes);
        }
        notes.Add($"Scelta 1 scheda su {all.Count}: {(best.Tier switch { Tier.Words => "parole e frasi a tempo", Tier.Lines => "frasi a tempo", _ => best.WordsOnly ? $"solo testo, perché la durata è diversa ({Clock(best.Record.Duration)} invece di {Clock(track.Duration)})" : "solo testo" })}"
            + (best.Agree > 0 ? $", testo confermato da {(best.Agree == 1 ? "un'altra" : "altre " + best.Agree)}" : ""));
        return new(best.Tier == Tier.Plain ? SearchState.PlainOnly : SearchState.Found, best, notes);
    }

    /// <summary>Tutte le schede con il loro punteggio, per le prove.</summary>
    internal static List<Candidate> Weighed(IEnumerable<OnlineRecord> found, Track track)
    {
        var wanted = SongNames.Read(track.Title, track.Artist);
        var all = found.Select(r => new Candidate(r, track, wanted, null, null)).ToList();
        Weigh([.. all.Where(c => c.Refused == Refusal.None && !c.Unsure && c.Sung)]);
        return [.. all.OrderByDescending(c => c.Score)];
    }

    static void Weigh(List<Candidate> sung)
    {
        // Con venti schede bastano le più sicure: il confronto a coppie resta breve.
        if (sung.Count > 40) { sung.Sort((a, b) => b.Identity.CompareTo(a.Identity)); sung.RemoveRange(40, sung.Count - 40); }
        double east = sung.Max(c => c.Eastern);
        var sizes = sung.Select(c => c.Keys.Sum(k => k.Length)).Order().ToArray();
        double usual = sizes[sizes.Length / 2];
        foreach (var c in sung)
        {
            foreach (var other in sung)
            {
                if (other == c || c.Shares(other) < .6) continue;
                c.Agree++;
                if (c.Tier >= Tier.Lines && other.Tier >= Tier.Lines && c.Shift(other) is { } shift) c.InTime += Math.Abs(shift) <= .6 ? 1 : -1;
            }
            double size = c.Keys.Sum(k => k.Length), whole = Math.Min(1, size / Math.Max(1, usual));
            c.Score = c.Identity + (c.Tier switch { Tier.Words => 34, Tier.Lines => c.Ends ? 24 : 22, _ => 4 }) + Math.Min(8, c.Agree) + Math.Clamp(c.InTime, -8, 6) - 40 * (1 - whole)
                // Testo originale, non una traslitterazione né una traduzione riga per riga.
                - (east > .3 && c.Eastern < .12 ? 45 : 0) - (c.Doubled > .3 ? 18 : 0) - (c.Record.Instrumental ? 3 : 0);
        }
    }

    /// <summary>Che cosa è mancato alla scheda più vicina: è la risposta a «perché non c'è?».</summary>
    static void Explain(List<Candidate> all, Track track, List<string> notes)
    {
        if (all.Count == 0) { notes.Add("Nessuna scheda con questo titolo"); return; }
        int Count(Refusal why) => all.Count(c => c.Refused == why);
        if (Count(Refusal.Length) > 0)
        {
            var near = all.Where(c => c.Refused == Refusal.Length).MinBy(c => c.Off)!;
            notes.Add($"{Count(Refusal.Length)} schede dello stesso brano con un'altra durata: la più vicina è {Clock(near.Record.Duration)}, qui sono {Clock(track.Duration)}");
        }
        if (Count(Refusal.Version) > 0) notes.Add($"{Count(Refusal.Version)} schede di un'altra versione, come concerti o remix");
        if (Count(Refusal.NoLength) > 0) notes.Add($"{Count(Refusal.NoLength)} schede senza durata, che non si possono verificare");
        if (Count(Refusal.Artist) > 0) notes.Add($"{Count(Refusal.Artist)} schede con lo stesso titolo ma di altri artisti");
        if (Count(Refusal.Title) == all.Count) notes.Add($"{all.Count} schede, nessuna con questo titolo");
    }

    static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
}
