using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Profiles;

/// <summary>Impostazioni, profili e stili su disco: un file leggibile ciascuno, nessun database.</summary>
sealed class Store(string folder)
{
    /// <summary>Cresce a ogni cambiamento nei profili dei brani: chi ne tiene un elenco sa quando rileggerlo.</summary>
    public int Version { get; private set; }
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Strofa");

    public string Folder => folder;
    public string LyricsCache => Path.Combine(folder, "testi");
    public string CatalogCache => Path.Combine(folder, "archivio");
    public string CoverCache => Path.Combine(folder, "copertine");
    /// <summary>Il linguaggio visivo di ogni artista e di ogni album ascoltato.</summary>
    public Gallery Gallery { get; } = new(Path.Combine(folder, "identita.json"));
    string SettingsPath => Path.Combine(folder, "impostazioni.json");
    string SongFolder => Path.Combine(folder, "brani");
    string StyleFolder => Path.Combine(folder, "stili");
    string DeletedFolder => Path.Combine(SongFolder, "eliminati");
    string SongPath(string key) => Path.Combine(SongFolder, key + ".json");
    string KeptPath(string key) => Path.Combine(SongFolder, key + ".salvato");
    string DeletedPath(string key) => Path.Combine(DeletedFolder, key + ".json");
    string DeletedKeptPath(string key) => Path.Combine(DeletedFolder, key + ".salvato");

    public Settings LoadSettings() => Load(SettingsPath, StoreJson.Default.Settings) ?? new();
    public void Save(Settings settings) => Save(SettingsPath, settings, StoreJson.Default.Settings);

    /// <summary>Profilo di un brano. Se è nuovo riceve una versione generata, con un seed che dipende solo dal brano.</summary>
    public SongProfile LoadSong(Track track, Settings settings)
    {
        string key = KeyOf(track);
        var profile = Load(SongPath(key), StoreJson.Default.SongProfile) ?? new();
        (profile.Key, profile.Album, profile.AudioPath) = (key, track.Album, track.Path ?? profile.AudioPath);
        if (profile.Title.Length == 0) (profile.Title, profile.Artist) = (track.Title, track.Artist);
        if (track.Duration > 1) profile.Duration = track.Duration;
        if (profile.Variants.Count == 0)
        {
            var first = NewVariant(key, settings);
            if (profile.Layout is { } old and <= SceneKind.Block) first.Look.Set(P.Layout, (int)old + 1);
            profile.Variants.Add(first);
        }
        profile.Layout = null;
        profile.Version = 2;
        profile.Gifted = Styles.Score.Offer(profile, track);
        return profile;
    }

    /// <summary>
    /// Il profilo che appartiene a una registrazione. La durata fa parte dell'identità, arrotondata: se cade sul confine tra due arrotondamenti
    /// e il lettore la dichiara appena diversa, si cerca anche nel vicino, ma solo entro un secondo e mezzo.
    /// </summary>
    public string KeyOf(Track track)
    {
        if (File.Exists(SongPath(track.Key))) return track.Key;
        if (track is { OldKey: { } old, Path: { } file } && Load(SongPath(old), StoreJson.Default.SongProfile) is { } before && IsOf(before.AudioPath, file, track.Key)) return old;
        if (track.Path != null || track.Duration < 1) return track.Key;
        foreach (int side in new[] { -2, 2 })
        {
            var near = Track.ExternalKey(track.Title, track.Artist, track.Album, track.Duration + side);
            if (Load(SongPath(near), StoreJson.Default.SongProfile) is { Duration: > 0 } profile && Math.Abs(profile.Duration - track.Duration) <= 1.5) return near;
        }
        return track.Key;
    }

    /// <summary>
    /// Vero se un profilo nato prima della 0.6.4 è di questo file. Allora due file con lo stesso inizio lo condividevano: resta a quello
    /// ascoltato per ultimo, anche spostato o rinominato, e l'altro ne avrà uno suo.
    /// </summary>
    static bool IsOf(string? heard, string file, string print)
    {
        if (!File.Exists(heard) || string.Equals(Path.GetFullPath(heard), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase)) return true;
        try { return AudioFile.Fingerprint(heard).Print == print; }
        catch (Exception error) when (error is Native.NativeException or IOException or UnauthorizedAccessException) { return false; }
    }

    public bool HasSong(string key) => File.Exists(SongPath(key));

    /// <summary>Lo stesso brano sotto la sua chiave definitiva: il profilo la segue, così non ne restano due.</summary>
    public void MoveSong(string from, string to)
    {
        if (!HasSong(from) || HasSong(to)) return;
        if (HasKept(from)) File.Move(KeptPath(from), KeptPath(to), true);
        File.Move(SongPath(from), SongPath(to));
        File.Delete(SongPath(from) + ".bak");
        Version++;
    }

    public static Variant NewVariant(string key, Settings settings) => new() { Mode = settings.Mode, Style = settings.Style, Seed = Rng.Hash(key) };
    public void Save(string key, SongProfile profile) { Save(SongPath(key), profile, StoreJson.Default.SongProfile); Version++; }

    // ------------------------------------------------------------ tempi corretti a mano

    const string EditedName = ".modificato", ConservedName = ".conservato-", ConservedDate = "yyyyMMdd-HHmmss";

    /// <summary>Vero se è un file di tempi corretti a mano, scritto da Strofa.</summary>
    public bool IsEdited(string? path) => InCache(path) && Path.GetFileName(path)!.Contains(EditedName) || IsConserved(path);
    /// <summary>Vero se è una copia messa al sicuro: nessuno la riscrive più.</summary>
    public bool IsConserved(string? path) => InCache(path) && Path.GetFileName(path)!.Contains(ConservedName);
    bool InCache(string? path) => path != null && string.Equals(Path.GetDirectoryName(path), LyricsCache, StringComparison.OrdinalIgnoreCase);

    /// <summary>La versione precedente di un file di tempi corretti a mano: serve se quello attuale è vuoto o rovinato.</summary>
    public string? Previous(string? path) => IsEdited(path) ? path + ".bak" : null;

    /// <summary>Dove scrivere i tempi corretti di un brano. Una configurazione eliminata può indicare ancora il suo file: chi la ripristina deve ritrovare i suoi tempi.</summary>
    public string EditedPath(string key)
    {
        var path = Path.Combine(LyricsCache, key + EditedName + ".lrc");
        return Load(DeletedPath(key), StoreJson.Default.SongProfile)?.LyricsPath is { } taken && string.Equals(taken, path, StringComparison.OrdinalIgnoreCase) ? Path.Combine(LyricsCache, key + EditedName + "-2.lrc") : path;
    }

    /// <summary>Mette al sicuro i tempi corretti a mano prima che un altro testo prenda il loro posto.</summary>
    public string Conserve(string key, LyricSheet lyrics)
    {
        var path = Path.Combine(LyricsCache, key + ConservedName + DateTime.Now.ToString(ConservedDate, CultureInfo.InvariantCulture) + ".lrc");
        WriteText(path, Lrc.Write(lyrics));
        Version++;
        return path;
    }

    /// <summary>I tempi messi al sicuro per un brano, dal più recente.</summary>
    public List<(string Path, DateTime At)> Conserved(string key)
    {
        var result = new List<(string, DateTime)>();
        if (Directory.Exists(LyricsCache))
            foreach (var path in Directory.EnumerateFiles(LyricsCache, key + ConservedName + "*.lrc"))
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path)[(key + ConservedName).Length..], ConservedDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) result.Add((path, at));
        result.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        return result;
    }

    // ------------------------------------------------------------ configurazioni salvate con il pulsante

    /// <summary>Mette da parte il profilo com'è adesso su disco: è il punto a cui si può tornare.</summary>
    public void Keep(string key) { File.Copy(SongPath(key), KeptPath(key) + ".tmp", true); File.Move(KeptPath(key) + ".tmp", KeptPath(key), true); }
    public SongProfile? Kept(string key)
    {
        if (Load(KeptPath(key), StoreJson.Default.SongProfile) is not { Variants.Count: > 0 } profile) return null;
        profile.Key = key;
        return profile;
    }
    public bool HasKept(string key) => File.Exists(KeptPath(key));
    /// <summary>Vero se il profilo su disco è quello messo da parte. Il testo non conta: tornando indietro resta quello che si vede.</summary>
    public bool IsKept(string key)
    {
        byte[]? Print(string path)
        {
            if (Load(path, StoreJson.Default.SongProfile) is not { } profile) return null;
            profile.LyricsPath = profile.Key = null;
            // Un preset aggiunto da Strofa, e non toccato, non è una modifica dell'utente.
            var shown = profile.Active;
            profile.Variants.RemoveAll(v => Styles.Score.Find(v.Score)?.Intact(v) == true);
            (profile.Offered, profile.Current) = (null, profile.Variants.IndexOf(shown) is >= 0 and var at ? at : Load(KeptPath(key), StoreJson.Default.SongProfile)?.Current ?? 0);
            return JsonSerializer.SerializeToUtf8Bytes(profile, StoreJson.Default.SongProfile);
        }
        return HasKept(key) && Print(KeptPath(key)) is { } kept && Print(SongPath(key)) is { } now && kept.AsSpan().SequenceEqual(now);
    }

    /// <summary>
    /// Elimina la configurazione di un brano, conservandone una copia da cui ripristinarla: sia le ultime modifiche, sia quella fissata
    /// con il pulsante, che possono essere diverse.
    /// </summary>
    public void DeleteSong(string key)
    {
        if (!File.Exists(SongPath(key))) return;
        Directory.CreateDirectory(DeletedFolder);
        // Prima si copia e poi si toglie: un errore a metà lascia l'originale al suo posto.
        if (HasKept(key)) File.Copy(KeptPath(key), DeletedKeptPath(key), true); else File.Delete(DeletedKeptPath(key));
        File.Move(SongPath(key), DeletedPath(key), true);
        // Anche le copie di riserva: rimaste lì, riporterebbero in vita la configurazione al prossimo ascolto.
        foreach (var copy in new[] { SongPath(key) + ".bak", KeptPath(key) }) File.Delete(copy);
        Version++;
    }

    /// <summary>Ripristina una configurazione eliminata. Se nel frattempo ne è nata un'altra, le due si scambiano: non si perde nulla.</summary>
    public void RestoreSong(string key)
    {
        if (!File.Exists(DeletedPath(key))) return;
        var (draft, kept) = (DeletedPath(key) + ".tmp", DeletedKeptPath(key) + ".tmp");
        File.Delete(kept);
        if (File.Exists(DeletedKeptPath(key))) File.Move(DeletedKeptPath(key), kept);
        File.Move(DeletedPath(key), draft, true);
        try { DeleteSong(key); }
        catch
        {
            File.Move(draft, DeletedPath(key), true);
            if (File.Exists(kept)) File.Move(kept, DeletedKeptPath(key), true);
            throw;
        }
        File.Move(draft, SongPath(key));
        if (File.Exists(kept)) File.Move(kept, KeptPath(key), true);
        // Eliminata con una versione che non metteva da parte le due copie: c'è solo l'ultima, e vale anche come punto a cui tornare.
        else if (Load(SongPath(key), StoreJson.Default.SongProfile) is { Saved: not null }) Keep(key);
        Version++;
    }

    /// <summary>Esporta la configurazione di un brano: solo valori. Restano fuori testo, musica, immagini e i percorsi dei file di questo PC.</summary>
    public static void WriteSong(string path, string key, SongProfile profile)
    {
        var copy = JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(profile, StoreJson.Default.SongProfile), StoreJson.Default.SongProfile)!;
        copy.Key = key;
        Save(path, Private(copy), StoreJson.Default.SongProfile);
    }

    /// <summary>Legge una configurazione esportata. Nullo se il file non lo è. Il contenuto può venire da altri: percorsi e chiavi strane si scartano.</summary>
    public static SongProfile? ReadSong(string path)
    {
        if (Load(path, StoreJson.Default.SongProfile) is not { Variants.Count: > 0, Key: { Length: > 0 and <= 64 } key } profile) return null;
        if (!key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return null;
        // Prima di accettarla la si prova davvero: un file incompleto si scopre qui e non al prossimo ascolto.
        try { foreach (var variant in Private(profile).Variants) _ = new Show(new Track(key, "", "", 0), new LyricSheet(), variant); }
        catch (Exception) { return null; }
        return profile;
    }

    static SongProfile Private(SongProfile profile)
    {
        (profile.LyricsPath, profile.CoverPath, profile.AudioPath, profile.Overlay) = (null, null, null, null);
        foreach (var patch in profile.Variants.SelectMany(v => v.Patches())) patch?.Names.Remove("picture");
        return profile;
    }

    /// <summary>I brani con un profilo salvato, dal più recente.</summary>
    public List<(string Key, SongProfile Profile)> Songs() => List(SongFolder);
    /// <summary>I brani di cui si è eliminata la configurazione.</summary>
    public List<(string Key, SongProfile Profile)> DeletedSongs() => List(DeletedFolder);

    static List<(string Key, SongProfile Profile)> List(string folder)
    {
        var result = new List<(string, SongProfile)>();
        if (!Directory.Exists(folder)) return result;
        foreach (var file in new DirectoryInfo(folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc))
            if (Load(file.FullName, StoreJson.Default.SongProfile) is { Variants.Count: > 0 } profile) result.Add((Path.GetFileNameWithoutExtension(file.Name), profile));
        return result;
    }

    // ------------------------------------------------------------ stili dell'utente

    public List<Style> LoadStyles()
    {
        var styles = new List<Style>();
        if (Directory.Exists(StyleFolder))
            foreach (var file in Directory.EnumerateFiles(StyleFolder, "*.json"))
                if (ReadStyle(file) is { } style) styles.Add(style);
        return styles;
    }

    /// <summary>Legge uno stile esportato. Nullo se il file non è uno stile valido.</summary>
    public static Style? ReadStyle(string path)
    {
        if (Load(path, StoreJson.Default.Style) is not { Name.Length: > 0 } style) return null;
        // Un file altrui può contenere qualsiasi cosa: si tengono solo valori che il programma conosce.
        style.Palettes = [.. style.Palettes.Where(p => p is { Length: 5 } && p.All(c => c is { Length: 6 } && c.All(char.IsAsciiHexDigit)))];
        style.Fonts = [.. style.Fonts.Where(f => f is { Length: 3 } && f.All(name => name != null))];
        style.Layouts = [.. style.Layouts.Where(Composer.Known)];
        style.Entrances = [.. style.Entrances.Where(e => e >= 0 && e < Params.Entrances.Length)];
        style.Look.Effects?.RemoveAll(e => e == null || Effects.Find(e.Kind) == null);
        style.Vary = style.Vary.Where(v => v.Value is { Length: > 0 } && Params.Find(v.Key) != null).ToDictionary();
        return style;
    }

    public void SaveStyle(Style style) => WriteStyle(StylePath(style.Name), style);
    public static void WriteStyle(string path, Style style) => Save(path, style, StoreJson.Default.Style);
    public void DeleteStyle(string name) { if (File.Exists(StylePath(name))) File.Delete(StylePath(name)); }
    string StylePath(string name) => Path.Combine(StyleFolder, string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".json");

    // ------------------------------------------------------------ file

    /// <summary>Perché un file non si è potuto scrivere o leggere, in parole che servono a chi usa il programma.</summary>
    public static string Explain(Exception error) => (error.HResult & 0xFFFF, error) switch
    {
        (112 or 39, _) => "il disco è pieno",
        (32 or 33, _) => "un altro programma sta usando il file",
        (19, _) => "il disco è protetto da scrittura",
        (_, UnauthorizedAccessException) => "Windows non permette di scrivere nella cartella dei dati di Strofa",
        (_, FileNotFoundException) => "il file non c'è più",
        (_, DirectoryNotFoundException or DriveNotFoundException) => "la cartella non è raggiungibile",
        _ => error.Message,
    };

    /// <summary>L'elenco dei font importati. Nullo se non c'è o non si legge.</summary>
    public static FontIndex? LoadFonts(string path) => Load(path, StoreJson.Default.FontIndex);
    public static void Save(string path, FontIndex fonts) => Save(path, fonts, StoreJson.Default.FontIndex);

    // ------------------------------------------------------------ ultima scena del desktop

    string ScenePath => Path.Combine(folder, "sfondo.json");
    string SceneCover => Path.Combine(folder, "sfondo.copertina");

    public LastScene? LoadScene() => Load(ScenePath, StoreJson.Default.LastScene);
    public void SaveScene(LastScene scene) => Save(ScenePath, scene, StoreJson.Default.LastScene);

    /// <summary>La copertina di quella scena. È l'unica che Strofa conserva, e la sostituisce quella del brano dopo.</summary>
    public void SaveSceneCover(PixelImage image)
    {
        using var packed = new MemoryStream();
        using (var pack = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true)) pack.Write(image.Bgra);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(SceneCover + ".tmp", packed.ToArray());
        File.Move(SceneCover + ".tmp", SceneCover, true);
    }

    public PixelImage? LoadSceneCover(int width, int height)
    {
        const int Largest = 4096;
        if (width is < 1 or > Largest || height is < 1 or > Largest || !File.Exists(SceneCover)) return null;
        try
        {
            var pixels = new byte[width * height * 4];
            using var unpack = new System.IO.Compression.DeflateStream(File.OpenRead(SceneCover), System.IO.Compression.CompressionMode.Decompress);
            unpack.ReadExactly(pixels);
            if (unpack.ReadByte() >= 0) return null;      // è di un'altra misura
            return new(pixels, width, height);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    static T? Load<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        // Se il file è illeggibile si prova la copia precedente, senza mai cancellare nulla.
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            try { if (File.Exists(candidate) && JsonSerializer.Deserialize(File.ReadAllBytes(candidate), type) is { } value) { Mend(value); return value; } }
            catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>Un valore nullo dove non può stare rende il file illeggibile; un elemento nullo dentro un elenco si toglie, e il resto si tiene.</summary>
    static void Mend(object value)
    {
        if (value is Settings settings)
        {
            settings.FavouriteStyles.RemoveAll(s => s == null);
            settings.ObsScenes.RemoveAll(s => s == null);
            settings.FavouriteFonts.RemoveAll(s => s == null);
            settings.RecentFonts.RemoveAll(s => s == null);
            settings.Global.Effects?.RemoveAll(e => e == null);
        }
        if (value is FontIndex fonts)
        {
            // Un elenco a metà darebbe font con il nome di altri: se qualcosa non torna si ricomincia dai file, che sono la cosa importante.
            bool sound = fonts.Files.All(f => f is { File.Length: > 0, From: not null, Families: not null } && f.File == Path.GetFileName(f.File) && f.Families.All(n => n is { Length: > 0 }))
                && fonts.Removed.All(r => r is { Length: > 0 }) && fonts.Names.All(n => n is { Key.Length: > 0, Value.Length: > 0 })
                && fonts.Names.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == fonts.Names.Count;
            if (!sound) throw new JsonException("Elenco dei font non valido");
        }
        if (value is not SongProfile profile) return;
        profile.Variants.RemoveAll(v => v == null);
        foreach (var variant in profile.Variants)
        {
            for (var part = variant; part != null; part = part.Shelf) { part.Keys.RemoveAll(k => k == null); Fill(part.Scenes); Fill(part.Lines); Fill(part.Words); }
            foreach (var patch in variant.Patches()) patch?.Effects?.RemoveAll(e => e == null);
            Part(variant);
        }

        static void Fill<K>(SortedDictionary<K, Patch> patches) where K : notnull { foreach (var key in patches.Where(p => p.Value == null).Select(p => p.Key).ToArray()) patches.Remove(key); }
    }

    /// <summary>
    /// Fino alla 0.9.0 l'accento tingeva anche riflessi ed effetti dello sfondo, e la luce principale anche la sfumatura del testo. In ciò che è stato
    /// fissato, con il pulsante o con il lucchetto, quei due colori si scrivono com'erano: deve tornare identico. Nelle bozze no: lì è il difetto che si corregge.
    /// </summary>
    static void Part(Variant variant)
    {
        var under = (Ground: Params.Of(P.Base).Default, Light: Params.Of(P.LightA).Default, Accent: Params.Of(P.Accent).Default);
        if (variant.Kept is { } kept && !kept.Has(P.Spark))
        {
            under = Split(kept, under);
            if (variant.KeptColors is { Length: 5 } c && kept.Values.GetValueOrDefault(Params.Of(P.Palette).Key) == 1) under = (c[0], c[1], c[4]);
            under = Split(variant.KeptFixed, under);
            under = Split(variant.Frozen, under);
            under = Split(variant.Look, under);
            foreach (var patch in variant.Scenes.Values) Split(patch, under);
            foreach (var patch in variant.Lines.Values) Split(patch, under, scene: false);
        }
        else if (!variant.Frozen.Has(P.Spark)) Split(variant.Frozen, under);

        static (float Ground, float Light, float Accent) Split(Patch? patch, (float Ground, float Light, float Accent) under, bool scene = true)
        {
            if (patch == null) return under;
            float Of(P id, float other) => patch.Values.GetValueOrDefault(Params.Of(id).Key, other);
            var now = (Of(P.Base, under.Ground), Of(P.LightA, under.Light), Of(P.Accent, under.Accent));
            if (scene && patch.Has(P.Accent) && !patch.Has(P.Spark)) patch.Set(P.Spark, now.Item3);
            if ((patch.Has(P.Accent) || patch.Has(P.LightA)) && !patch.Has(P.Fade)) patch.Set(P.Fade, Params.Blend((int)now.Item1, (int)now.Item2, (int)now.Item3));
            return now;
        }
    }

    static void Save<T>(string path, T value, JsonTypeInfo<T> type)
        => Write(path, JsonSerializer.SerializeToUtf8Bytes(value, type));

    public static void WriteText(string path, string text) => Write(path, new UTF8Encoding(false).GetBytes(text));

    /// <summary>Il file cambia tutto insieme o per niente, e quello di prima resta accanto come copia di riserva.</summary>
    internal static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = path + ".tmp";
        File.WriteAllBytes(draft, content);
        if (File.Exists(path)) File.Replace(draft, path, path + ".bak"); else File.Move(draft, path);
    }

    /// <summary>Cerca nella cartella dei testi un file che si chiami come il brano. Titolo e artista insieme valgono più del solo titolo, che può essere di un altro.</summary>
    public static string? FindLyrics(string? lyricsFolder, Track track)
    {
        if (!Directory.Exists(lyricsFolder)) return null;
        string title = Track.Normalize(track.Title), artist = Track.Normalize(track.Artist);
        if (title.Length == 0) return null;
        string? alone = null;
        foreach (var path in Directory.EnumerateFiles(lyricsFolder).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!LyricFile.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant())) continue;
            var name = Track.Normalize(Path.GetFileNameWithoutExtension(path));
            if (artist.Length > 0 && (name == $"{artist} {title}" || name == $"{title} {artist}")) return path;
            if (name == title) alone ??= path;
        }
        return alone;
    }
}
