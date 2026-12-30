using System.Globalization;

namespace Strofa.Styles;

/// <summary>I lati del carattere di un brano che contano quando si sceglie che cosa mostrare. I primi sei sono gli stati d'animo di <see cref="Feeling"/>, nello stesso ordine.</summary>
enum Trait { Sad, Tender, Fierce, Bright, Dark, Dreamy, Electric, Past, Nature, Town, Cosmos, Calm, Lively }

/// <summary>
/// Il carattere di un brano, da 0 a 1 per ogni lato: lo dicono insieme parole, generi, anno, ritmo ed energia. Ciò che non si sa resta a zero, e chi sceglie
/// ne tiene conto: con pochi indizi la scelta è quasi a caso.
/// </summary>
sealed class Traits
{
    readonly float[] _values = new float[Enum.GetValues<Trait>().Length];
    public float this[Trait trait] => _values[(int)trait];
    public Imagery Images { get; private init; } = Imagery.None;
    /// <summary>Quanto se ne sa, da 0 a 1.</summary>
    public float Known { get; private init; }

    /// <summary>Che cosa porta con sé un genere. Vale il primo nome contenuto in quello che scrive l'archivio, quindi i più precisi vengono prima.</summary>
    static readonly (string Genre, (Trait, float)[] Traits)[] Genres = [.. """
        witch house: dark.9 electric.6
        techno: electric1 dark.3 lively.2
        house: electric.8 bright.4
        trance: electric.9 cosmos.6 dreamy.4
        edm: electric1 bright.4
        synthwave: electric.9 past.5 town.6
        retrowave: electric.9 past.5 town.6
        synth: electric.6 past.3
        electropop: electric.7 bright.5
        hyperpop: electric1 bright.5
        drum and bass: electric.9 fierce.4
        breakcore: electric.9 fierce.6
        dubstep: electric.9 dark.4 fierce.4
        industrial: electric.8 dark.7 fierce.5
        ebm: electric.9 dark.5
        phonk: electric.6 dark.6 town.6 fierce.4
        chiptune: electric1 bright.5 past.2
        video game: electric.5 cosmos.3
        chillwave: dreamy.6 electric.4 past.4
        vaporwave: past.7 electric.5 dreamy.6
        electronic: electric.8
        electro: electric.9
        trap: town.8 dark.4 electric.3
        drill: town.9 dark.5
        trip hop: town.5 dark.5 electric.4
        hip hop: town.9
        boom bap: town.9 past.4
        rap: town.8
        neo soul: tender.6 town.4 past.3
        r&b: tender.6 town.5
        soul: tender.6 past.5
        gospel: bright.5 past.4
        jazz: past.7 town.5 tender.3
        swing: past.9 bright.4
        blues: past.7 sad.5
        funk: bright.6 past.5
        disco: bright.7 past.6 electric.3
        city pop: town.7 past.5 bright.3
        lo-fi: past.5 dreamy.4 town.4
        downtempo: dreamy.5 electric.4
        dark ambient: dark.8 dreamy.4 cosmos.3
        space: cosmos1 dreamy.4
        ambient: dreamy.9 cosmos.4 nature.3
        drone: dreamy.6 dark.4 cosmos.4
        new age: nature.7 dreamy.7
        dream pop: dreamy.9 tender.2
        shoegaze: dreamy.8 sad.3
        post-rock: dreamy.6 nature.5 cosmos.4
        psychedelic: dreamy.6 cosmos.5 past.5
        progressive: cosmos.5 past.4
        metal: fierce.8 dark.7
        punk: fierce.8 town.3
        hardcore: fierce.9 dark.4
        grunge: sad.4 dark.4 past.3
        goth: dark.9 sad.4
        darkwave: dark.8 electric.5
        emo: sad.6 fierce.3
        soft rock: tender.4 past.5
        garage: fierce.4 town.4
        k-pop: bright.6 electric.5
        j-pop: bright.4 dreamy.4
        anime: dreamy.4 bright.4 cosmos.2
        reggaeton: bright.6 town.4
        bossa: tender.5 nature.5 past.4
        latin: bright.5 past.2
        samba: bright.7 nature.3
        flamenco: fierce.4 past.4
        reggae: nature.6 bright.6
        dub: nature.4 dreamy.4
        ska: bright.7 past.3
        folk: nature.8 past.3
        country: nature.8 past.4
        americana: nature.8 past.4
        celtic: nature.9 past.2
        world: nature.6
        acoustic: nature.4 tender.4
        songwriter: tender.4 sad.3 nature.2
        cantautor: past.5 tender.3 sad.2
        canzone: past.6 tender.3
        ballad: tender.5 sad.4
        classical: past.4 dreamy.4 nature.3
        piano: sad.3 dreamy.4 tender.3
        soundtrack: cosmos.3 dreamy.3 dark.2
        score: cosmos.3 dreamy.3 dark.2
        opera: past.7
        oldies: past.9
        dance: bright.6 electric.5
        rock: fierce.3 past.1
        indie: dreamy.3 nature.2
        pop: bright.3
        """.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(row => (row[..row.IndexOf(':')], Read<Trait>(row[(row.IndexOf(':') + 1)..])))];

    /// <summary>«sad.4 calm-.2»: un nome e quanto vale.</summary>
    internal static (T, float)[] Read<T>(string text) where T : struct, Enum => [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word =>
    {
        int at = word.AsSpan().IndexOfAnyInRange('-', '9');
        return (Enum.Parse<T>(word[..at], true), float.Parse(word[at..], CultureInfo.InvariantCulture));
    })];

    /// <param name="energy">Quanto è energico, già calcolato con tutto ciò che si sa.</param>
    /// <param name="year">Anno di pubblicazione, zero se non si sa.</param>
    public static Traits Of(Features features, IReadOnlyList<string> genres, int year, float energy)
    {
        var images = features.Images ?? Imagery.None;
        int told = 0;
        var from = new float[Enum.GetValues<Trait>().Length];
        for (int i = 0; i < genres.Count; i++)
        {
            if (Array.Find(Genres, g => genres[i].Contains(g.Genre, StringComparison.OrdinalIgnoreCase)) is not { Genre: not null } genre) continue;
            // Il primo genere è quello su cui sono d'accordo in più; gli altri aggiungono sfumature.
            float weight = 1 / (1 + .35f * told++);
            foreach (var (trait, value) in genre.Traits) from[(int)trait] = Math.Max(from[(int)trait], value * weight);
        }
        float words = (float)Math.Min(1, images.Words / 60), known = Math.Min(1, .6f * words + (told > 0 ? .55f : 0) + (features.Loudness != null ? .25f : 0));
        var traits = new Traits { Images = images, Known = known };
        void Add(Trait trait, float value) => traits._values[(int)trait] = Math.Clamp(traits._values[(int)trait] + value, 0, 1);
        for (int i = 0; i < from.Length; i++) Add((Trait)i, from[i] * (i < 6 ? .75f : 1));
        // Le parole di questo brano contano più di ciò che di solito fa chi lo canta.
        if (features.Mood is { } mood) for (int f = 1; f <= 6; f++) Add((Trait)(f - 1), mood.Weights[f] * (mood.Main == (Feeling)f ? 1 : .6f));
        Add(Trait.Nature, .5f * Math.Max(images[Image.Wood], Math.Max(images[Image.Peaks], Math.Max(images[Image.Wind], images[Image.Sea]))));
        Add(Trait.Town, .7f * images[Image.Town]);
        Add(Trait.Cosmos, Math.Max(.8f * images[Image.Space], .4f * images[Image.Stars]));
        Add(Trait.Electric, .5f * images[Image.Machine]);
        Add(Trait.Past, .7f * images[Image.Past] + year switch { 0 => 0, < 1970 => .7f, < 1985 => .45f, < 1996 => .25f, _ => 0 });
        // Senza niente che lo dica, un'energia media non è un'informazione.
        if (known > 0) { Add(Trait.Calm, Math.Clamp((.48f - energy) / .34f, 0, 1)); Add(Trait.Lively, Math.Clamp((energy - .52f) / .34f, 0, 1)); }
        return traits;
    }

    /// <summary>Quanto una cosa si addice a questo brano: positivo se sì, negativo se stona, zero se non c'entra.</summary>
    public float Suits((Trait, float)[] likes, (Image, float)[] images)
    {
        float sum = 0, seen = 0;
        foreach (var (trait, much) in likes) sum += this[trait] * much;
        foreach (var (image, much) in images) seen += Images[image] * much;
        return sum + Math.Clamp(seen, -.8f, 1.5f);
    }
}
