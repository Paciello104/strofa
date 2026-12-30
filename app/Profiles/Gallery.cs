using System.Text.Json;

namespace Strofa.Profiles;

/// <summary>L'aspetto di un album dentro il linguaggio del suo artista. Nasce la prima volta che se ne vede la copertina, poi resta.</summary>
sealed class AlbumIdentity
{
    public string Title { get; set; } = "";
    public ulong Seed { get; set; }
    /// <summary>Come è stampata la foto: numero di <see cref="Styles.Params.Prints"/>, e quanto si nota.</summary>
    public int Print { get; set; }
    public float PrintMix { get; set; } = 1;
    /// <summary>L'effetto che torna in tutto l'album; vuoto se basta la foto.</summary>
    public string Sign { get; set; } = "";
    /// <summary>Quanto si vede da vicino la foto, e quanto è sfocata.</summary>
    public float Zoom { get; set; } = 1;
    public float Blur { get; set; }
    public float Grain { get; set; }
    /// <summary>Anno di pubblicazione, zero se non si sa.</summary>
    public int Year { get; set; }
}

/// <summary>Il linguaggio visivo di un artista: si decide una volta, con ciò che si sa allora, e torna a ogni ascolto di ogni suo brano.</summary>
sealed class ArtistIdentity
{
    public string Name { get; set; } = "";
    /// <summary>Nome dello stile da cui nasce.</summary>
    public string World { get; set; } = "";
    /// <summary>Quale abbinamento di caratteri, tra quelli dello stile.</summary>
    public int Fonts { get; set; }
    public ulong Seed { get; set; }
    /// <summary>Vero se quando è nato si conoscevano i generi, o si sapeva che non ce ne sono: da allora non cambia più da solo.</summary>
    public bool Settled { get; set; }
    /// <summary>Vero se l'ha scelto l'utente.</summary>
    public bool Chosen { get; set; }
    /// <summary>Che musica fa, secondo l'archivio aperto. Nullo se non gliel'abbiamo ancora chiesto; vuoto se non lo sa.</summary>
    public List<string>? Genres { get; set; }
    public SortedDictionary<string, AlbumIdentity> Albums { get; set; } = [];
}

sealed class GalleryFile { public int Version { get; set; } = 1; public SortedDictionary<string, ArtistIdentity> Artists { get; set; } = []; }

/// <summary>Le identità già decise. Stanno in un file solo, che le versioni precedenti ignorano: perderlo costa soltanto rideciderle.</summary>
sealed class Gallery(string path)
{
    GalleryFile? _file;
    GalleryFile Known => _file ??= Read();
    bool _dirty;

    public ArtistIdentity? Find(string key) => key.Length > 0 ? Known.Artists.GetValueOrDefault(key) : null;
    public IEnumerable<ArtistIdentity> All => Known.Artists.Values;

    public void Put(string key, ArtistIdentity artist)
    {
        if (key.Length == 0) return;
        Known.Artists[key] = artist;
        _dirty = true;
    }

    public void Remove(string key) => _dirty |= Known.Artists.Remove(key);

    /// <summary>Scrive ciò che è cambiato. Se il disco non lo permette si riprova la volta dopo: intanto l'identità resta in memoria.</summary>
    public void Save()
    {
        if (!_dirty) return;
        try { Store.Write(path, JsonSerializer.SerializeToUtf8Bytes(Known, StoreJson.Default.GalleryFile)); _dirty = false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    GalleryFile Read()
    {
        foreach (var file in new[] { path, path + ".bak" })
            try { if (File.Exists(file) && JsonSerializer.Deserialize(File.ReadAllBytes(file), StoreJson.Default.GalleryFile) is { } known) return known; }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }
}
