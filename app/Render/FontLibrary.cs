using System.Security.Cryptography;
using System.Text.Json;
using Strofa.Profiles;

namespace Strofa.Render;

/// <summary>Un file della libreria privata.</summary>
sealed class FontFile
{
    /// <summary>Nome nella cartella: l'impronta del contenuto, così lo stesso font non si copia due volte.</summary>
    public string File { get; set; } = "";
    /// <summary>Come si chiamava il file dell'utente.</summary>
    public string From { get; set; } = "";
    /// <summary>Le famiglie che contiene, con il nome che hanno nel file.</summary>
    public string[] Families { get; set; } = [];
}

sealed class FontIndex
{
    public int Version { get; set; } = 1;
    public List<FontFile> Files { get; set; } = [];
    /// <summary>Nome con cui una famiglia si mostra e si scrive nei preset, e nome che ha nei file. Una volta deciso non cambia più.</summary>
    public SortedDictionary<string, string> Names { get; set; } = [];
    /// <summary>File tolti dalla libreria che Windows teneva ancora aperti: si cancellano appena si può.</summary>
    public List<string> Removed { get; set; } = [];

    public FontIndex Copy() => new() { Version = Version, Files = [.. Files], Names = new(Names), Removed = [.. Removed] };
}

/// <summary>Un file letto, controllato e già copiato nella cartella della libreria, ma non ancora nell'elenco.</summary>
/// <param name="Mark">L'impronta del contenuto. Vuota se il file non si è potuto usare, e <paramref name="Problem"/> dice perché.</param>
sealed record ReadyFont(string From, string File, string Mark, (string Family, FontFace[] Faces)[] Families, string? Problem = null);

/// <summary>Com'è andata un'importazione.</summary>
/// <param name="Added">Famiglie nuove, o con varianti nuove, con il nome da mostrare.</param>
/// <param name="Known">Famiglie dei file che c'erano già.</param>
/// <param name="Failed">File che non si sono potuti usare, e perché.</param>
sealed record FontImport(string[] Added, string[] Known, (string File, string Why)[] Failed);

/// <summary>
/// I font dell'utente, copiati nella cartella dei dati di Strofa. Non si installano in Windows: li vede solo questo programma, subito e dopo il riavvio.
/// I file originali non si toccano mai.
/// </summary>
sealed class FontLibrary
{
    const long Largest = 200L << 20;
    static readonly string[] Extensions = [".ttf", ".otf", ".ttc", ".otc"], Web = [".woff", ".woff2", ".eot", ".pfb", ".pfm", ".fon"];
    public const string Filter = "Font|*.ttf;*.otf;*.ttc;*.otc";

    readonly string _folder;
    readonly TextEngine _text;
    FontIndex _index;

    string IndexPath => Path.Combine(_folder, "elenco.json");
    string PathOf(FontFile file) => Path.Combine(_folder, file.File);

    public static bool IsFont(string file) => Path.GetExtension(file).ToLowerInvariant() is var e && (Extensions.Contains(e) || Web.Contains(e));

    /// <summary>Le famiglie importate, in ordine alfabetico.</summary>
    public IEnumerable<string> Families => _index.Names.Keys;

    public FontLibrary(string folder, TextEngine text)
    {
        (_folder, _text) = (folder, text);
        foreach (var draft in Present("*.tmp")) Erase(draft);      // copie interrotte da una chiusura
        _index = Store.LoadFonts(IndexPath) ?? Rebuild();
        _index.Files.RemoveAll(f => !File.Exists(PathOf(f)));
        Sweep();
        Tidy();
        try { Apply(); } catch (Exception error) when (Expected(error)) { }
    }

    static bool Expected(Exception error) => error is IOException or UnauthorizedAccessException or InvalidDataException or Native.NativeException;
    bool Opens(FontFile file) { try { return _text.Inspect(PathOf(file)).Length > 0; } catch (Exception error) when (Expected(error)) { return false; } }

    void Apply()
    {
        try { Use(); }
        catch (Exception error) when (Expected(error))
        {
            // Un file rovinato non deve togliere gli altri, né impedire di aggiungerne: si usano quelli che si aprono ancora.
            _index.Files.RemoveAll(f => !Opens(f));
            Tidy();
            Use();
        }
    }

    void Use() => _text.UsePrivate([.. _index.Files.Select(PathOf)], new Dictionary<string, string>(_index.Names, StringComparer.OrdinalIgnoreCase));
    void Tidy() { foreach (var (shown, real) in _index.Names.ToArray()) if (!_index.Files.Exists(f => f.Families.Contains(real))) _index.Names.Remove(shown); }

    /// <summary>Rende effettivo l'elenco: prima in uso, poi su disco. Se una delle due cose non riesce torna tutto com'era.</summary>
    void Commit(FontIndex before)
    {
        try { Apply(); Store.Save(IndexPath, _index); }
        catch (Exception error) when (Expected(error))
        {
            _index = before;
            try { Apply(); } catch (Exception again) when (Expected(again)) { }
            throw;
        }
    }

    static bool Erase(string path) { try { File.Delete(path); return true; } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; } }

    /// <summary>I file nella cartella. Nessuno se manca o se Windows non la lascia guardare: il programma deve partire lo stesso.</summary>
    string[] Present(string pattern) { try { return Directory.Exists(_folder) ? Directory.GetFiles(_folder, pattern) : []; } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; } }

    /// <summary>L'elenco non c'è o non si legge: si ricava dai file, che sono la cosa importante.</summary>
    FontIndex Rebuild()
    {
        var index = new FontIndex();
        foreach (var path in Present("*").Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Order())
        {
            try { Enter(index, new() { File = Path.GetFileName(path), From = Path.GetFileName(path), Families = [.. _text.Inspect(path).Select(f => f.Family)] }); }
            catch (Exception error) when (Expected(error)) { }
        }
        return index;
    }

    /// <summary>Aggiunge un file all'elenco e decide come si chiamano le sue famiglie. Restituisce i nomi da mostrare.</summary>
    string[] Enter(FontIndex index, FontFile file)
    {
        index.Files.Add(file);
        return [.. file.Families.Select(real =>
        {
            if (index.Names.FirstOrDefault(n => n.Value == real).Key is { } known) return known;
            // Un nome che Windows usa già sceglierebbe sempre il font di Windows: quello importato si distingue. Gli spazi doppi non passerebbero dai preset.
            string name = string.Join(' ', real.Split(' ', StringSplitOptions.RemoveEmptyEntries)), shown = _text.Installed(name) ? name + " (importato)" : name;
            for (int i = 2; index.Names.Keys.Contains(shown, StringComparer.OrdinalIgnoreCase); i++) shown = $"{name} (importato {i})";
            index.Names[shown] = real;
            return shown;
        })];
    }

    /// <summary>Copia i file nella libreria e li rende disponibili subito. Uno sbagliato non ferma gli altri.</summary>
    public FontImport Import(IEnumerable<string> paths) => Accept(Prepare(paths));

    /// <summary>
    /// La parte lunga: legge i file, li copia e li controlla. Può stare in un altro thread, perché non tocca né l'elenco né ciò che è in uso.
    /// </summary>
    public ReadyFont[] Prepare(IEnumerable<string> paths)
    {
        using var reader = new TextEngine();
        return [.. paths.Select(path => Prepare(path, reader))];
    }

    ReadyFont Prepare(string path, TextEngine reader)
    {
        string from = Path.GetFileName(path), kind = Path.GetExtension(path).ToLowerInvariant(), file = "";
        string? draft = null;
        try
        {
            if (!Extensions.Contains(kind)) throw new InvalidDataException("servono file TTF, OTF o TTC");
            if (new FileInfo(path).Length is var size && (size == 0 || size > Largest)) throw new InvalidDataException(size == 0 ? "il file è vuoto" : "il file è troppo grande");
            Directory.CreateDirectory(_folder);
            draft = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".tmp");
            string mark, place;
            using (var source = File.OpenRead(path))
            using (var copy = new FileStream(draft, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                source.CopyTo(copy);
                copy.Position = 0;
                mark = Mark(copy);
            }
            (file, place) = (mark + kind, Path.Combine(_folder, mark + kind));
            // Se c'è già, il contenuto è lo stesso: a meno che nel frattempo si sia rovinato, e allora questa è l'occasione per rimetterlo a posto.
            if (!Intact(place, mark)) File.Move(draft, place, true);
            return new(from, file, mark, reader.Inspect(place));
        }
        catch (Exception error) when (Expected(error)) { return new(from, file, "", [], error is InvalidDataException ? error.Message : Store.Explain(error)); }
        finally { if (draft != null) Erase(draft); }
    }

    static string Mark(Stream content) => Convert.ToHexString(SHA256.HashData(content))[..24].ToLowerInvariant();
    static bool Intact(string path, string mark) { if (!File.Exists(path)) return false; using var stream = File.OpenRead(path); return Mark(stream) == mark; }

    /// <summary>Mette in elenco i file preparati e li rende disponibili.</summary>
    public FontImport Accept(IEnumerable<ReadyFont> ready)
    {
        var (added, known, failed) = (new List<string>(), new List<string>(), new List<(string, string)>());
        var (before, fresh, spare) = (_index.Copy(), new List<ReadyFont>(), new List<string>());
        foreach (var font in ready)
        {
            if (font.Problem is { } problem) { failed.Add((font.From, problem)); spare.Add(font.File); continue; }
            if (!File.Exists(Path.Combine(_folder, font.File))) { failed.Add((font.From, "l'hai tolto mentre lo si importava: riprova")); continue; }
            if (_index.Files.Find(f => f.File.StartsWith(font.Mark)) is { } same) { known.AddRange(Shown(same)); spare.Add(font.File); continue; }
            // Un'altra copia degli stessi caratteri, magari di un'altra versione.
            if (font.Families.All(f => Complete(f.Family, f.Faces, fresh))) { known.AddRange(font.Families.Select(f => _index.Names.First(n => n.Value == f.Family).Key)); spare.Add(font.File); continue; }
            _index.Removed.Remove(font.File);
            added.AddRange(Enter(_index, new() { File = font.File, From = font.From, Families = [.. font.Families.Select(f => f.Family)] }));
            fresh.Add(font);
        }
        if (fresh.Count > 0)
        {
            try { Commit(before); }
            catch (Exception error) when (Expected(error))
            {
                failed.AddRange(fresh.Select(f => (f.From, error is Native.NativeException ? "Windows non riesce ad aprirlo" : Store.Explain(error))));
                spare.AddRange(fresh.Select(f => f.File)); added.Clear();
            }
        }
        // Le copie che non servono se ne vanno. Quelle ancora aperte si ricordano per la prossima volta; se non ci si riesce restano lì e non danno fastidio.
        _index.Removed.AddRange(spare.Where(f => f.Length > 0).Except(_index.Removed));
        Sweep();
        if (_index.Removed.Count > 0) try { Store.Save(IndexPath, _index); } catch (Exception error) when (Expected(error)) { }
        return new([.. added.Distinct()], [.. known.Distinct().Except(added)], [.. failed]);
    }

    /// <summary>Vero se la libreria, o un file appena aggiunto, ha già tutte queste varianti: due con lo stesso nome non si potrebbero distinguere.</summary>
    bool Complete(string real, FontFace[] faces, List<ReadyFont> fresh) =>
        _index.Names.FirstOrDefault(n => n.Value == real).Key is { } shown
        && !faces.Except(_text.Owns(shown) ? _text.Faces(shown) : []).Except(fresh.SelectMany(f => f.Families).Where(f => f.Family == real).SelectMany(f => f.Faces)).Any();

    IEnumerable<string> Shown(FontFile file) => _index.Names.Where(n => file.Families.Contains(n.Value)).Select(n => n.Key);

    /// <summary>Le altre famiglie che se ne andrebbero insieme a questa, perché stanno negli stessi file.</summary>
    public string[] Together(string shown) => _index.Names.TryGetValue(shown, out var real) ? [.. _index.Files.Where(f => f.Families.Contains(real)).SelectMany(Shown).Distinct().Where(n => n != shown)] : [];

    /// <summary>Toglie una famiglia dalla libreria. I preset che la usano ne tengono il nome: importandola di nuovo, torna.</summary>
    public string[] Remove(string shown)
    {
        if (!_index.Names.TryGetValue(shown, out var real)) return [];
        var before = _index.Copy();
        var gone = _index.Files.FindAll(f => f.Families.Contains(real));
        _index.Files.RemoveAll(gone.Contains);
        _index.Removed.AddRange(gone.Select(f => f.File));
        Tidy();
        Commit(before);                                    // i file si cancellano solo quando l'elenco senza di loro è al sicuro
        Sweep();
        return [.. before.Names.Keys.Except(_index.Names.Keys)];
    }

    /// <summary>Cancella le copie tolte dalla libreria. Windows può tenerle aperte ancora un po': in quel caso ci si riprova più tardi.</summary>
    void Sweep() => _index.Removed.RemoveAll(name =>
    {
        // Solo file che stanno proprio in questa cartella, e che l'elenco non usa.
        if (name != Path.GetFileName(name) || _index.Files.Exists(f => f.File == name)) return true;
        return Erase(Path.Combine(_folder, name));
    });
}
