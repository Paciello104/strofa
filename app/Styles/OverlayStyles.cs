namespace Strofa.Styles;

/// <summary>
/// Aspetti già pronti per l'overlay: un clic li applica, poi ogni valore si ritocca.
/// Non toccano mai che cosa si vede, quanto è grande e dove sta: sono scelte di chi guarda, non di uno stile.
/// </summary>
static class OverlayStyles
{
    /// <summary>Tutto e solo ciò che uno stile decide. Quello che uno stile non nomina torna com'è di solito.</summary>
    public static readonly P[] Touched =
    [
        P.OverOpacity, P.OverGlow, P.OverShadow, P.OverColor, P.OverPlate, P.OverPlateTint, P.OverPlateColor, P.OverPlateAlpha, P.OverPlateAir, P.OverPlateRound, P.OverPlateLine,
        P.OverEdge, P.OverShadowFar, P.OverShadowHard, P.OverText, P.OverAccent, P.OverWeight, P.OverEnter, P.OverMove, P.OverRest,
    ];

    public static readonly (string Name, string Tip, (P Id, float Value)[] Values)[] All =
    [
        ("Naturale", "Com'è il brano, senza aggiunte", []),
        ("Pulito", "Bianco, con un'ombra morbida e movimenti misurati", [(P.OverColor, 1), (P.OverGlow, 0), (P.OverShadow, .75f), (P.OverMove, .6f)]),
        ("Sottotitoli", "Bianco con il contorno, fermo: si legge su qualsiasi cosa", [(P.OverColor, 1), (P.OverGlow, 0), (P.OverShadow, .5f), (P.OverShadowFar, .25f), (P.OverEdge, .45f), (P.OverEnter, 1), (P.OverMove, 0)]),
        ("Discreto", "Sottile e trasparente. In pausa svanisce", [(P.OverColor, 1), (P.OverOpacity, .65f), (P.OverGlow, 0), (P.OverShadow, .5f), (P.OverWeight, -100), (P.OverEnter, 1), (P.OverMove, 0), (P.OverRest, 1)]),
        ("Targa", "Un pannello con i colori della copertina", [(P.OverPlate, 2), (P.OverPlateTint, 1), (P.OverPlateAlpha, .78f), (P.OverPlateLine, .35f), (P.OverGlow, .5f), (P.OverShadow, .3f)]),
        ("Carta", "Scritte scure su un pannello chiaro", [(P.OverPlate, 2), (P.OverPlateTint, 2), (P.OverPlateAlpha, .92f), (P.OverPlateRound, .3f), (P.OverGlow, 0), (P.OverShadow, 0)]),
        ("Velo", "Un'ombra larga dietro alle parole", [(P.OverPlate, 1), (P.OverPlateAlpha, .7f), (P.OverShadow, .4f)]),
        ("Neon", "Tutta luce, con un'ombra profonda che la fa risaltare", [(P.OverGlow, 2), (P.OverShadow, .9f), (P.OverEdge, .12f)]),
    ];

    /// <summary>Il valore che uno stile dà a una regolazione.</summary>
    public static float Of(int style, P id)
    {
        foreach (var (own, value) in All[style].Values) if (own == id) return value;
        return Params.Of(id).Default;
    }

    /// <summary>Quale stile si sta vedendo, o -1 se è stato ritoccato.</summary>
    public static int Match(Look look)
    {
        for (int i = 0; i < All.Length; i++) if (Array.TrueForAll(Touched, id => Math.Abs(look[id] - Of(i, id)) < .002f * (Params.Of(id).Max - Params.Of(id).Min))) return i;
        return -1;
    }

    /// <summary>Scrive uno stile in un livello di modifiche.</summary>
    /// <param name="under">L'aspetto senza quelle modifiche: ciò che lì è già uguale non si scrive, così resta libero di seguire le scelte più generali.</param>
    public static void Put(Patch patch, int style, Look under)
    {
        foreach (var id in Touched) if (Math.Abs(under[id] - Of(style, id)) < .0005f) patch.Clear(id); else patch.Set(id, Of(style, id));
    }
}
