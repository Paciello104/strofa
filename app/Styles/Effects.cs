using System.Numerics;

namespace Strofa.Styles;

/// <summary>Come si disegna un effetto: luce o vapore steso sull'immagine, vetro bagnato, oppure particelle.</summary>
enum EffectPass { Soft, Glass, Motes }

/// <param name="Key">Nome salvato nei file: non cambia mai.</param>
/// <param name="Index">Numero dell'effetto nello shader del suo passaggio.</param>
/// <param name="Fine">Vero se ha tratti sottili e va disegnato meno piccolo degli altri.</param>
/// <param name="Count">Solo particelle: quante ce ne sono a densità piena.</param>
/// <param name="Start">Valori con cui nasce.</param>
/// <param name="Turns">Falso se una direzione non avrebbe senso.</param>
sealed record EffectKind(string Key, string Name, string Category, EffectPass Pass, int Index, Effect Start, bool Fine = false, int Count = 0, bool Turns = true);

/// <summary>Un livello di atmosfera: un effetto con le sue regolazioni. Lo stesso effetto può comparire in più livelli.</summary>
sealed class Effect
{
    public string Kind { get; set; } = "";
    public bool On { get; set; } = true;
    /// <summary>Vero se passa davanti al testo.</summary>
    public bool Front { get; set; }
    public float Amount { get; set; } = 1;
    public float Density { get; set; } = .5f;
    public float Speed { get; set; } = 1;
    /// <summary>Direzione in gradi. Zero è quella naturale: la pioggia che cade, le nuvole che vanno a destra.</summary>
    public float Angle { get; set; }
    public float Size { get; set; } = 1;
    public float Opacity { get; set; } = 1;
    public float Depth { get; set; } = .5f;
    /// <summary>Colore scelto; nullo, segue quelli del brano.</summary>
    public int? Color { get; set; }

    public Effect Copy() => (Effect)MemberwiseClone();
}

static class Effects
{
    public const int Most = 8;
    public const string Air = "Atmosfera", Particles = "Particelle", Light = "Luce";

    public static readonly EffectKind[] All =
    [
        new("rain", "Pioggia", Air, EffectPass.Motes, 3, new() { Density = .6f }, Count: 1000),
        new("glass", "Gocce sul vetro", Air, EffectPass.Glass, 0, new() { Amount = .6f, Density = .7f }),
        new("storm", "Temporale", Air, EffectPass.Soft, 4, new() { Density = .6f }),
        new("snow", "Neve", Air, EffectPass.Motes, 4, new(), Count: 660),
        new("fog", "Nebbia", Air, EffectPass.Soft, 1, new() { Amount = .8f }),
        new("clouds", "Nuvole in movimento", Air, EffectPass.Soft, 2, new() { Amount = .9f }),
        new("wind", "Vento", Air, EffectPass.Motes, 10, new(), Count: 90),
        new("bubbles", "Bolle", Particles, EffectPass.Motes, 5, new(), Count: 150),
        new("dust", "Polvere", Particles, EffectPass.Motes, 1, new(), Count: 550),
        new("fireflies", "Lucciole", Particles, EffectPass.Motes, 9, new(), Count: 60, Turns: false),
        new("shooting", "Stelle cadenti", Particles, EffectPass.Motes, 11, new() { Density = .4f }, Count: 14),
        new("stars", "Stelle", Particles, EffectPass.Motes, 2, new(), Count: 550, Turns: false),
        new("petals", "Petali", Particles, EffectPass.Motes, 8, new(), Count: 120),
        new("sparks", "Scintille", Particles, EffectPass.Motes, 6, new(), Count: 440),
        new("lights", "Luci sospese", Particles, EffectPass.Motes, 7, new(), Count: 90, Turns: false),
        new("shafts", "Raggi di luce", Light, EffectPass.Soft, 3, new()),
        new("refractions", "Rifrazioni luminose", Light, EffectPass.Soft, 5, new() { Amount = .8f }, Fine: true),
        new("neon", "Bagliori al neon", Light, EffectPass.Soft, 6, new() { Amount = .8f }, Fine: true),
        new("ribbons", "Ondulazioni", Light, EffectPass.Soft, 8, new(), Fine: true),
        new("veil", "Velo d'aurora", Light, EffectPass.Soft, 7, new()),
        new("leaks", "Luce filtrata", Light, EffectPass.Soft, 9, new() { Amount = .8f }),
        new("window", "Finestra bagnata", Air, EffectPass.Glass, 1, new() { Amount = .8f, Density = .6f }),
        new("drizzle", "Pioggia sottile", Air, EffectPass.Motes, 12, new() { Density = .5f }, Count: 900),
    ];

    static readonly Dictionary<string, EffectKind> ByKey = All.ToDictionary(e => e.Key);
    public static EffectKind? Find(string key) => ByKey.GetValueOrDefault(key);

    public static Effect New(string key) { var effect = ByKey[key].Start.Copy(); effect.Kind = key; return effect; }

    /// <summary>Copia pronta da disegnare: solo effetti conosciuti e valori ammessi, anche se il file viene da altri. I livelli spenti non arrivano al disegno.</summary>
    public static Effect[] Usable(List<Effect> layers)
    {
        var result = new List<Effect>();
        foreach (var layer in layers.Take(Most))
        {
            if (layer is null or { On: false } or { Opacity: <= 0 } || !ByKey.ContainsKey(layer.Kind)) continue;
            var e = layer.Copy();
            (e.Amount, e.Density, e.Speed, e.Angle) = (Math.Clamp(e.Amount, 0, 2), Math.Clamp(e.Density, 0, 1), Math.Clamp(e.Speed, 0, 3), Math.Clamp(e.Angle, -180, 180));
            (e.Size, e.Opacity, e.Depth) = (Math.Clamp(e.Size, .3f, 3), Math.Clamp(e.Opacity, 0, 1), Math.Clamp(e.Depth, 0, 1));
            result.Add(e);
        }
        return [.. result];
    }

    /// <summary>Passaggio tra due scene: gli effetti dell'una svaniscono mentre compaiono quelli dell'altra.</summary>
    public static Effect[] Fade(Effect[] from, Effect[] to, float amount)
    {
        return ReferenceEquals(from, to) || from.Length + to.Length == 0 ? from : [.. from.Select(e => Dim(e, 1 - amount)), .. to.Select(e => Dim(e, amount))];
        static Effect Dim(Effect effect, float opacity) { var copy = effect.Copy(); copy.Opacity *= opacity; return copy; }
    }

    /// <summary>
    /// Fulmine in corso: il numero intero dice quale, i decimali quanta luce fa; negativo se la saetta si può vedere.
    /// Con la protezione dai lampi attiva resta un chiarore lento dentro le nuvole.
    /// </summary>
    public static float Bolt(Effect storm, double time, ulong seed, bool flashes)
    {
        double every = double.Lerp(15, 5, storm.Density), at = time * storm.Speed / every, turn = Math.Floor(at);
        var rng = new Scenes.Rng(seed ^ (ulong)(long)turn * 0x9E3779B97F4A7C15);
        double since = (at - turn) * every - rng.Range(0, (float)every - 3);
        int number = 1 + rng.Next(900);
        if (since < 0 || storm.Amount <= 0) return number;
        if (!flashes) return number + (since < 2.4 ? .45f * (float)Math.Pow(Math.Sin(since / 2.4 * Math.PI), 2) : 0);
        double light = Math.Exp(-since * 7) + (since > .16 ? .8 * Math.Exp(-(since - .16) * 4) : 0);
        return -(number + (float)Math.Min(.99, light * Math.Min(1, storm.Amount) * storm.Opacity));
    }

    public static Vector4 Tone(Effect effect) => effect.Color is { } color ? new(Look.ToColor(color), 1) : default;
}
