namespace Strofa.Styles;

/// <summary>
/// Scene pronte che si appoggiano sopra qualsiasi stile, per un brano o per tutti: decidono dove stanno copertina, foto e testo.
/// Caratteri, ingressi ed effetti restano quelli dello stile, quindi ogni brano continua ad avere un aspetto suo.
/// </summary>
static class Templates
{
    public const int Photo = 1, List = 2;
    public static readonly string[] Names = ["Come lo stile", "Foto e brano", "Elenco"];

    static readonly (P Id, float Value)[][] Values =
    [
        [],
        [
            (P.Template, Photo), (P.Prop, Params.Sleeve), (P.PropText, 2), (P.PropBar, 1), (P.PropTilt, 0), (P.PropX, .25f), (P.PropY, .5f), (P.PropBeside, 0), (P.PropSize, .51f), (P.PosX, .71f), (P.PosY, .5f), (P.Width, .52f), (P.Palette, 1),
            (P.Backdrop, Params.BackImage), (P.BackLight, 1.9f), (P.BackBlur, .10f), (P.BackScale, 1), (P.PhotoMove, 1), (P.PhotoForce, 1), (P.Vignette, .45f), (P.Shadow, .45f),
        ],
        [
            (P.Template, List), (P.Prop, Params.Sleeve), (P.PropText, 2), (P.PropBar, 1), (P.PropTilt, 0), (P.PropX, .24f), (P.PropY, .5f), (P.PropBeside, 0), (P.PropSize, .555f), (P.PosX, .69f), (P.PosY, .5f), (P.Width, .56f), (P.Align, 0), (P.Angle, 0), (P.Layout, 7), (P.Case, 1), (P.Palette, 1),
            (P.Backdrop, Params.BackFluid), (P.BackLight, 1.9f), (P.BackScale, 1), (P.Vignette, .25f), (P.Shadow, .25f), (P.MotesAmount, .12f),
        ],
    ];

    /// <summary>Tutto ciò che un modello può decidere: cambiandolo, queste scelte ripartono da capo.</summary>
    public static readonly P[] Owned = [.. Values.SelectMany(v => v).Select(v => v.Id).Distinct()];

    /// <summary>La parte che riguarda lo sfondo: uno stile scelto a mano può sostituirla lasciando ferma la disposizione.</summary>
    public static readonly P[] Ground = [P.Palette, P.Backdrop, P.BackLight, P.BackBlur, P.BackScale, P.Vignette, P.MotesAmount];

    /// <summary>
    /// Il nome, tra quelli di un insieme di modifiche, che dice chi ha scelto lo sfondo. <see cref="Mine"/>: l'utente, anche se è lo stesso del modello.
    /// <see cref="Auto"/>: l'utente vuole che lo scelga Strofa, anche se per tutti i brani ne ha fissato uno. Se manca decidono i valori.
    /// </summary>
    public const string Mark = "ground", Mine = "mine", Auto = "auto";

    /// <summary>Vero se lo sfondo scritto in un insieme di modifiche è soltanto quello di partenza del suo modello: nessuno l'ha scelto.</summary>
    public static bool Assumed(Patch patch) => In(patch) is > 0 and var template && patch.Names.GetValueOrDefault(Mark) != Mine
        && patch.Values.GetValueOrDefault(Params.Of(P.Backdrop).Key) == Array.Find(Values[template], v => v.Id == P.Backdrop).Value;

    /// <summary>Le stesse modifiche senza lo sfondo del modello, per lasciare il posto a quello scelto per l'ascolto. Luce e misure regolate a mano restano.</summary>
    /// <param name="place">Lo sfondo che prende il suo posto.</param>
    public static Patch? Loose(Patch? patch, Patch place)
    {
        if (patch == null || !patch.Has(P.Backdrop) && In(patch) == 0) return patch;
        var loose = patch.Copy();
        loose.Clear(P.Backdrop);
        foreach (var (id, value) in Values[In(patch)]) if (Array.IndexOf(Set, id) >= 0 && place.Has(id) && loose.Values.GetValueOrDefault(Params.Of(id).Key) == value) loose.Clear(id);
        return loose;
    }
    static readonly P[] Set = [P.BackLight, P.BackBlur, P.BackScale];
    /// <summary>Vero per i valori che cambiano insieme allo sfondo quando lo sceglie Strofa.</summary>
    public static bool Placed(P id) => id == P.Backdrop || Array.IndexOf(Set, id) >= 0;

    /// <summary>Toglie da un insieme di modifiche lo sfondo voluto a mano. Se c'è un modello torna il suo, che non conta come una scelta.</summary>
    public static void Release(Patch patch)
    {
        patch.Names.Remove(Mark);
        patch.Names.Remove("picture");
        if (In(patch) is > 0 and var template) patch.Set(P.Backdrop, Array.Find(Values[template], v => v.Id == P.Backdrop).Value); else patch.Clear(P.Backdrop);
    }

    public static void Put(Patch patch, int template)
    {
        foreach (var id in Owned) patch.Clear(id);
        patch.Names.Remove(Mark);
        foreach (var (id, value) in Values[template]) patch.Set(id, value);
    }

    /// <summary>Vero se un aspetto ha ancora copertina, sfondo e testo dove li mette il suo modello.</summary>
    /// <param name="free">Vero se lo sfondo lo sceglie Strofa: quello allora può essere qualunque.</param>
    public static bool Intact(Look look, bool free = false) => Array.TrueForAll(Values[Of(look)], v => free && (v.Id == P.Backdrop || Array.IndexOf(Set, v.Id) >= 0) || Math.Abs(look[v.Id] - v.Value) < .001f);

    /// <summary>Quale modello contiene un insieme di modifiche.</summary>
    public static int In(Patch patch) => (int)patch.Values.GetValueOrDefault(Params.Of(P.Template).Key);
    public static int Of(Look look) => look.Pick(P.Template);
}