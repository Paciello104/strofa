using System.Text;
using Strofa.Native;
using Strofa.Scenes;

namespace Strofa.Render;

/// <summary>Una variante che esiste davvero nei file di una famiglia: non una ingrossata o inclinata da Windows.</summary>
/// <param name="Name">Nome dato dal font: Regular, Light, Bold Italic…</param>
readonly record struct FontFace(string Name, int Weight, int Stretch, bool Italic);

/// <summary>
/// Le famiglie disponibili: quelle di Windows e quelle della libreria privata di Strofa, che stanno in una raccolta loro e non si installano.
/// Le due raccolte si aprono una volta sola; varianti e lettere di una famiglia si leggono la prima volta che servono.
/// </summary>
sealed unsafe partial class TextEngine
{
    void* _system, _private;
    IReadOnlyDictionary<string, string> _own = new Dictionary<string, string>();   // nome mostrato, nome nei file
    readonly Dictionary<string, (nint Collection, string Family)> _places = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, FontFace[]> _faces = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<(string Family, string Text), string> _missing = [];
    string[]? _families;

    /// <summary>Cresce quando cambiano i font disponibili: chi conserva testo già composto deve rifarlo.</summary>
    public int Version { get; private set; }

    /// <summary>Tutte le famiglie, in ordine alfabetico. Quelle di Windows si leggono solo quando il pannello le mostra.</summary>
    public string[] Families() => _families ??= [.. Names(System).Concat(_own.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    public bool Has(string family) => Place(family).Collection != 0;
    /// <summary>Vero se la famiglia viene dalla libreria privata.</summary>
    public bool Owns(string family) => _own.ContainsKey(family);
    /// <summary>Vero se Windows ha già una famiglia con questo nome.</summary>
    public bool Installed(string family) => Contains(System, family);

    void* System
    {
        get
        {
            if (_system != null) return _system;
            void* collection;
            ComApi.Check(((delegate* unmanaged<void*, void**, int, int>)ComApi.Slot(_factory, 3))(_factory, &collection, _stale ? 1 : 0), "Elenco dei font");
            _stale = false;
            return _system = collection;
        }
    }
    bool _stale;

    /// <summary>In Windows è stato installato o tolto un font: l'elenco si rilegge.</summary>
    public void Refresh() { _stale = true; ComApi.Release(ref _system); Forget(); }

    void Forget() { _families = null; _places.Clear(); _faces.Clear(); _missing.Clear(); Version++; }

    /// <summary>Usa questi file come libreria privata, al posto di quelli di prima. Se qualcosa non va resta tutto com'era.</summary>
    /// <param name="names">Nome con cui ogni famiglia si mostra e si salva nei preset, e nome che ha nei file.</param>
    public void UsePrivate(IReadOnlyList<string> files, IReadOnlyDictionary<string, string> names)
    {
        void* next = files.Count == 0 ? null : Collect(files);
        ComApi.Release(ref _private);
        _private = next;
        _own = names;
        Forget();
    }

    /// <summary>Dove si trova una famiglia. Raccolta zero: non c'è.</summary>
    (nint Collection, string Family) Place(string family)
    {
        if (_places.TryGetValue(family, out var place)) return place;
        // Un nome della libreria privata vale anche se poi lo stesso font si installa in Windows: i preset non devono cambiare aspetto.
        place = _own.TryGetValue(family, out var real) && Contains(_private, real) ? ((nint)_private, real) : Contains(System, family) ? ((nint)System, family) : (0, family);
        return _places[family] = place;
    }

    /// <summary>
    /// Il font per un testo orientale. Se quello scelto non ha i suoi segni Windows ne prende uno per conto suo, a volte di un'altra lingua e di un altro spessore,
    /// anche a metà di una parola: qui se ne usa uno solo, della lingua giusta e del peso più vicino. Le parole in caratteri latini restano nel font scelto.
    /// </summary>
    internal FontSpec Local(FontSpec font, string text)
    {
        if (font.Tongue == Tongue.None || !text.Any(c => c > '\u2E80') || Has(font.Family) && Missing(font.Family, text).Length == 0) return font;
        string[] wanted = font.Tongue switch
        {
            Tongue.Japanese => Serif(font.Family) ? ["Yu Mincho", "BIZ UDPMincho", "Yu Gothic", "Meiryo", "MS Gothic"] : ["Yu Gothic", "Meiryo", "MS Gothic"],
            Tongue.Korean => Serif(font.Family) ? ["Batang", "Malgun Gothic"] : ["Malgun Gothic"],
            _ => Serif(font.Family) ? ["SimSun", "Microsoft YaHei"] : ["Microsoft YaHei", "SimSun"],
        };
        // Un corsivo ricavato inclinando questi segni è un errore, non uno stile.
        return Array.Find(wanted, Has) is { } family ? Nearest(family, font with { Italic = false }) with { Tongue = font.Tongue, Tracking = font.Tracking } : font with { Italic = false };
    }

    static bool Serif(string family) => Graces.Any(g => family.Contains(g, StringComparison.OrdinalIgnoreCase));
    static readonly string[] Graces = ["Sitka", "Georgia", "Constantia", "Cambria", "Palatino", "Times", "Garamond", "Bodoni", "Didot", "Book", "Sylfaen", "Serif", "Mincho", "Song", "Ming", "Baskerville", "Caslon"];

    /// <summary>La raccolta e il nome da usare per disegnare. Se la famiglia non c'è, DirectWrite mette da sé un font di Windows.</summary>
    (nint Collection, string Family) Source(string family)
    {
        var place = Place(family);
        return place.Collection == (nint)_system ? (0, place.Family) : place;
    }

    /// <summary>Vero per i font fatti di simboli al posto delle lettere.</summary>
    public bool Symbols(string family)
    {
        var (collection, name) = Place(family);
        if (collection == 0 || Find((void*)collection, name) is var found && found == null) return false;
        void* font; bool result = false;
        if (((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(found, 5))(found, 0, &font) >= 0) { result = ((delegate* unmanaged<void*, int>)ComApi.Slot(font, 7))(font) != 0; ComApi.Release(ref font); }
        ComApi.Release(ref found);
        return result;
    }

    /// <summary>Le varianti vere di una famiglia, dalla più leggera alla più pesante.</summary>
    public FontFace[] Faces(string family)
    {
        if (_faces.TryGetValue(family, out var known)) return known;
        var (collection, name) = Place(family);
        FontFace[] faces = [];
        if (collection != 0 && Find((void*)collection, name) is var found && found != null) { faces = Read(found); ComApi.Release(ref found); }
        return _faces[family] = faces;
    }

    /// <summary>La variante vera più vicina a quella richiesta, pronta da usare. È ciò che si vede nell'elenco e ciò che si ottiene scegliendola.</summary>
    public FontSpec Nearest(string family, FontSpec like)
    {
        var faces = Faces(family);
        if (faces.Length == 0) return like with { Family = family, Stretch = 5 };
        var best = faces.MinBy(f => Math.Abs(f.Weight - like.Weight) + (f.Italic != like.Italic ? 2000 : 0) + Math.Abs(f.Stretch - 5) * 400);
        return like with { Family = family, Weight = best.Weight, Italic = best.Italic, Stretch = best.Stretch };
    }

    /// <summary>Le lettere di un testo che la famiglia non ha: al loro posto Windows usa quelle di un altro font.</summary>
    public string Missing(string family, string text)
    {
        if (_missing.TryGetValue((family, text), out var known)) return known;
        if (_missing.Count > 2000) _missing.Clear();
        var result = new StringBuilder();
        var (collection, name) = Place(family);
        if (collection != 0 && Find((void*)collection, name) is var found && found != null)
        {
            void* font;
            if (((delegate* unmanaged<void*, int, int, int, void**, int>)ComApi.Slot(found, 7))(found, 400, 5, 0, &font) >= 0)
            {
                foreach (var letter in text.EnumerateRunes().Distinct())
                {
                    int has = 0;
                    if (Rune.IsWhiteSpace(letter) || Rune.IsControl(letter)) continue;
                    if (((delegate* unmanaged<void*, uint, int*, int>)ComApi.Slot(font, 12))(font, (uint)letter.Value, &has) >= 0 && has == 0) result.Append(letter.ToString());
                }
                ComApi.Release(ref font);
            }
            ComApi.Release(ref found);
        }
        return _missing[(family, text)] = result.ToString();
    }

    // ------------------------------------------------------------ file della libreria privata

    /// <summary>
    /// Apre un file come lo userebbe il programma e ne elenca famiglie e varianti. Ogni variante deve aprirsi davvero: un file con l'estensione giusta
    /// ma rovinato si scopre qui, non a metà di una canzone.
    /// </summary>
    public (string Family, FontFace[] Faces)[] Inspect(string path)
    {
        void* file = Reference(path);
        int supported = 0; uint fileType, faceType, count = 0;
        int code = ((delegate* unmanaged<void*, int*, uint*, uint*, uint*, int>)ComApi.Slot(file, 5))(file, &supported, &fileType, &faceType, &count);
        ComApi.Release(ref file);
        if (code < 0 || supported == 0 || count == 0) throw new InvalidDataException("non è un font valido");
        void* collection = null, family = null, font = null, face = null;
        try
        {
            collection = Collect([path]);
            var result = new List<(string, FontFace[])>();
            foreach (var name in Names(collection))
            {
                family = Find(collection, name);
                if (family == null) continue;
                uint fonts = ((delegate* unmanaged<void*, uint>)ComApi.Slot(family, 4))(family);
                for (uint i = 0; i < fonts; i++)
                {
                    ComApi.Check(((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(family, 5))(family, i, &font), "Font");
                    ComApi.Check(((delegate* unmanaged<void*, void**, int>)ComApi.Slot(font, 13))(font, &face), "Font");
                    ComApi.Release(ref face); ComApi.Release(ref font);
                }
                if (Read(family) is { Length: > 0 } faces) result.Add((name, faces));
                ComApi.Release(ref family);
            }
            return result.Count > 0 ? [.. result] : throw new InvalidDataException("non contiene varianti utilizzabili");
        }
        catch (NativeException) { throw new InvalidDataException("il file è rovinato"); }
        finally { ComApi.Release(ref face); ComApi.Release(ref font); ComApi.Release(ref family); ComApi.Release(ref collection); }
    }

    void* Reference(string path)
    {
        void* file;
        fixed (char* p = path) ComApi.Check(((delegate* unmanaged<void*, char*, void*, void**, int>)ComApi.Slot(_factory, 7))(_factory, p, null, &file), "File del font");
        return file;
    }

    /// <summary>Una raccolta con tutte le famiglie, le varianti e le istanze dei font variabili che ci sono in questi file.</summary>
    void* Collect(IReadOnlyList<string> files)
    {
        void* factory = null, builder = null, file = null, set = null, collection = null;
        try
        {
            factory = ComApi.Query(_factory, new("958DB99A-BE2A-4F09-AF7D-65189803D1D3"));                                                  // IDWriteFactory5
            ComApi.Check(((delegate* unmanaged<void*, void**, int>)ComApi.Slot(factory, 43))(factory, &builder), "Libreria dei font");
            foreach (var path in files)
            {
                file = Reference(path);
                ComApi.Check(((delegate* unmanaged<void*, void*, int>)ComApi.Slot(builder, 7))(builder, file), Path.GetFileName(path));
                ComApi.Release(ref file);
            }
            ComApi.Check(((delegate* unmanaged<void*, void**, int>)ComApi.Slot(builder, 6))(builder, &set), "Libreria dei font");
            ComApi.Check(((delegate* unmanaged<void*, void*, void**, int>)ComApi.Slot(factory, 37))(factory, set, &collection), "Libreria dei font");
            return collection;
        }
        finally { ComApi.Release(ref file); ComApi.Release(ref set); ComApi.Release(ref builder); ComApi.Release(ref factory); }
    }

    // ------------------------------------------------------------ lettura delle raccolte

    static List<string> Names(void* collection)
    {
        var result = new List<string>();
        uint count = ((delegate* unmanaged<void*, uint>)ComApi.Slot(collection, 3))(collection);
        for (uint i = 0; i < count; i++)
        {
            void* family, names;
            if (((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(collection, 4))(collection, i, &family) < 0) continue;
            if (((delegate* unmanaged<void*, void**, int>)ComApi.Slot(family, 6))(family, &names) >= 0) { if (Word(names) is { Length: > 0 } name) result.Add(name); ComApi.Release(ref names); }
            ComApi.Release(ref family);
        }
        return result;
    }

    /// <summary>Il nome inglese, che funziona su qualsiasi Windows: gli stili esportati restano validi altrove.</summary>
    static string Word(void* names)
    {
        uint index = 0, length = 0; int exists = 0;
        fixed (char* locale = "en-us") ((delegate* unmanaged<void*, char*, uint*, int*, int>)ComApi.Slot(names, 4))(names, locale, &index, &exists);
        if (exists == 0) index = 0;
        if (((delegate* unmanaged<void*, uint, uint*, int>)ComApi.Slot(names, 7))(names, index, &length) < 0 || length is 0 or > 400) return "";
        char* buffer = stackalloc char[(int)length + 1];
        return ((delegate* unmanaged<void*, uint, char*, uint, int>)ComApi.Slot(names, 8))(names, index, buffer, length + 1) < 0 ? "" : new string(buffer);
    }

    static bool Contains(void* collection, string family)
    {
        if (collection == null || family.Length == 0) return false;
        uint index; int exists = 0;
        fixed (char* name = family) ((delegate* unmanaged<void*, char*, uint*, int*, int>)ComApi.Slot(collection, 5))(collection, name, &index, &exists);
        return exists != 0;
    }

    static void* Find(void* collection, string name)
    {
        uint index; int exists = 0; void* family;
        fixed (char* n = name) ((delegate* unmanaged<void*, char*, uint*, int*, int>)ComApi.Slot(collection, 5))(collection, n, &index, &exists);
        return exists != 0 && ((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(collection, 4))(collection, index, &family) >= 0 ? family : null;
    }

    static FontFace[] Read(void* family)
    {
        var faces = new List<FontFace>();
        uint count = ((delegate* unmanaged<void*, uint>)ComApi.Slot(family, 4))(family);
        for (uint i = 0; i < count; i++)
        {
            void* font, names;
            if (((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(family, 5))(family, i, &font) < 0) continue;
            // Le versioni ingrossate o inclinate da Windows non sono varianti del font.
            if (((delegate* unmanaged<void*, uint>)ComApi.Slot(font, 10))(font) == 0)
            {
                string name = "";
                if (((delegate* unmanaged<void*, void**, int>)ComApi.Slot(font, 8))(font, &names) >= 0) { name = Word(names); ComApi.Release(ref names); }
                int weight = ((delegate* unmanaged<void*, int>)ComApi.Slot(font, 4))(font), stretch = ((delegate* unmanaged<void*, int>)ComApi.Slot(font, 5))(font), style = ((delegate* unmanaged<void*, int>)ComApi.Slot(font, 6))(font);
                faces.Add(new(name.Length > 0 ? name : "Regular", weight, stretch, style != 0));
            }
            ComApi.Release(ref font);
        }
        return [.. faces.DistinctBy(f => (f.Weight, f.Stretch, f.Italic)).OrderBy(f => Math.Abs(f.Stretch - 5)).ThenBy(f => f.Weight).ThenBy(f => f.Italic)];
    }
}
