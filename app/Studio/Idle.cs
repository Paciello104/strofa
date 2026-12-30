using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Studio;

/// <summary>Quando una regolazione non può cambiare nulla, e perché. Ogni regola è controllata con i pixel: prove/Reach.cs.</summary>
static class Inert
{
    static readonly SceneKind[] Weighted = [SceneKind.Drift, SceneKind.Editorial], Rowed = [SceneKind.Threshold, SceneKind.Column, SceneKind.Sequence], Read = [SceneKind.Karaoke, SceneKind.List];

    /// <summary>Il motivo per cui un valore adesso non si vedrebbe, oppure nullo se agisce.</summary>
    /// <param name="look">Aspetto del punto che si sta modificando.</param>
    /// <param name="kinds">Composizioni delle frasi toccate dalla modifica. Vuoto se non ce ne sono.</param>
    /// <param name="single">Vero se si modifica una frase sola.</param>
    /// <param name="part">Vero se si modifica una parte del brano: una scena o una frase.</param>
    public static string? Why(P id, Look look, IReadOnlyCollection<SceneKind> kinds, bool sung, bool part = false, bool single = false)
    {
        bool Only(params ReadOnlySpan<SceneKind> those) { if (kinds.Count == 0) return false; foreach (var k in kinds) if (!those.Contains(k)) return false; return true; }
        bool None(params ReadOnlySpan<SceneKind> those) { if (kinds.Count == 0) return false; foreach (var k in kinds) if (those.Contains(k)) return false; return true; }
        bool Moves() { foreach (var k in kinds) if (k is not (SceneKind.Karaoke or SceneKind.List)) foreach (int e in look.Pick(P.Entrance) is > 0 and var one ? [one] : look.Entrances) if (Plan.Travels(e, k)) return true; return kinds.Count == 0; }
        var param = Params.Of(id);
        if (param.Group == Params.Overlay) return Over(id, look, Only(SceneKind.List));
        int back = look.Pick(P.Backdrop), prop = look.Pick(P.Prop), wave = look.Pick(P.Wave);
        bool photo = back is Params.BackImage or Params.BackCover, image = photo || back == Params.BackFluid, waves = Waves.On(look, sung);

        // In un elenco le frasi stanno insieme: ciò che riguarda la composizione vale per tutto il brano.
        if (part && Only(SceneKind.List) && id != P.Entrance && (param.Shapes || single && id is not (P.Text or P.Accent) && param.Group != Params.Element)) return "In un elenco si sceglie per tutto il brano.";
        switch (id)
        {
            case P.LightA or P.LightB or P.BackMix when image && !(waves && id != P.BackMix) && !(photo && look.Pick(P.Print) is var print && (print is 1 or 3 && id != P.LightB || print == 5 && id != P.LightA)): return "Con un'immagine come sfondo queste luci non si usano.";
            // Riflessi ed effetti: serve qualcosa che li abbia. Tra gli sfondi alcuni sono fatti solo delle due luci.
            case P.Spark when back is 0 or 1 or 2 or 3 or 5 or 6 or Params.BackCover or Params.BackFluid or Params.BackImage && look[P.PhotoLight] == 0 && look.Pick(P.Motes) == 0 && look.Effects.Length == 0 && !waves && prop == 0 && look[P.Flare] < .3f: return "Adesso non c'è niente che brilla: agisce su particelle, effetti, copertina e barra audio.";
            case P.Duo when look.Pick(P.Palette) == 0: return "Servono i colori presi dalla copertina.";
            case P.Duo when image: return "Con un'immagine come sfondo i colori vengono da lei.";
            case P.Fade when look[P.Gradient] == 0: return "Serve prima un po' di «Sfumatura nel testo».";
            case P.BackBlur or P.PhotoMove or P.PhotoForce or P.PhotoLight or P.Print or P.PrintMix or P.Relief when !photo: return "Serve una foto, un video o la copertina come sfondo.";
            case P.PrintMix when look.Pick(P.Print) == 0: return "Serve prima una stampa diversa da «Naturale».";
            case P.PhotoForce when look.Pick(P.PhotoMove) == 0: return "Serve prima un movimento della foto.";
            case P.BackSpeed when back == 2 || photo && look.Pick(P.PhotoMove) == 0 && look[P.PhotoLight] == 0: return "Questo sfondo sta fermo.";
            case P.Skyline or P.Lamp or P.Rhythm when back != Params.BackCity: return "Serve «Città di notte» come sfondo.";
            case P.Lamp or P.Rhythm when look[P.Skyline] == 0: return "Servono prima un po' di «Palazzi e finestre accese».";
            case P.Phantom when back == Params.BackFluid: return "Con «Fluido» la copertina è già tutto lo sfondo.";
            case P.BackScale when back == 2: return "Una tinta unita non ha una scala.";
            case P.MotesAmount or P.MotesLight or P.MotesSize or P.MotesSpeed when look.Pick(P.Motes) == 0: return "Le particelle sono spente.";
            case P.MotesLight or P.MotesSize or P.MotesSpeed when look[P.MotesAmount] == 0: return "La quantità di particelle è zero.";

            case P.KeyScale when None([.. Weighted, .. look[P.Weighty] > 0 ? Rowed : []]): return "Agisce con le composizioni Deriva ed Editoriale, e dove c'è un po' di «Gerarchia tra le parole».";
            case P.Weighty when None([.. Rowed, SceneKind.Vertical]): return "Agisce dove le parole stanno in riga: Soglia, Colonna, Verticale e In sequenza.";
            case P.Fill when Only(Read): return "Nel karaoke e nell'elenco la misura la decide «Dimensione».";
            case P.Leading when None([.. Rowed, SceneKind.Block, SceneKind.Vertical]): return "Questa composizione distanzia le righe a modo suo.";
            case P.Mark or P.Ghost when Only([.. Read, SceneKind.Vertical]): return "Qui la parola chiave si distingue già da sola: nessun segno.";
            case P.Width when Only(SceneKind.Vertical): return "Le colonne verticali riempiono l'altezza: si regolano con «Dimensione» e «Interlinea».";
            case P.Context when None(SceneKind.Karaoke): return "Agisce con la composizione Karaoke.";
            case P.Align when Only(SceneKind.Drift, SceneKind.Block, SceneKind.Vertical, SceneKind.Sequence): return "Questa composizione allinea le parole a modo suo.";
            case P.Entrance when Only(SceneKind.Karaoke): return "Nel karaoke le parole non entrano una alla volta.";
            case P.Smear when !Moves(): return "Agisce con gli ingressi che spostano le parole: Salita, Scorrimento e Spinta.";
            case P.Steady when Only(SceneKind.Karaoke, SceneKind.List): return "Questa composizione ha già un punto di lettura fisso.";
            case P.Reflection when Only(SceneKind.List): return "In un elenco lo ha solo il titolo iniziale.";

            case P.PropGap when prop > 0 && look.Pick(P.PropBeside) == 0: return "Conta solo con «Accanto al testo».";
            case P.PropRound when prop is not (0 or Params.Sleeve): return "Conta solo per il formato Copertina.";
            case P.PropShadow when prop is 6 or 7: return "Questo oggetto fluttua nel vuoto: non fa ombra.";
            case P.Dusk when prop is 6 or 7: return "Questo oggetto non mostra la copertina.";
            case P.PropSpin when prop == Params.Sleeve: return "La copertina piatta non gira.";
            case P.PropLeave when prop > 0 && look.Pick(P.PropWhen) == 0: return "Si vede sempre, quindi non esce mai.";

            case P.WaveTint when waves && wave is 1 or 2 or 8: return "Questa forma intreccia già i colori a modo suo.";
            case P.WaveWide when waves && Waves.Round(wave): return "Le figure rotonde hanno solo l'altezza.";
        }
        if (param.Group == Params.Prop && id is not P.Prop && prop == 0) return "La copertina è nascosta.";
        if (param.Group == Params.Waves && id != P.WaveWhen && !waves && !(id == P.WavePlace && look.Pick(P.WaveWhen) == 0)) return "La barra è spenta.";
        return null;
    }

    static readonly Patch Bright = new() { Values = { [Params.Of(P.OverGlow).Key] = Params.Of(P.OverGlow).Max } };

    /// <summary>Vero se a renderla muta può essere il brano che si sta guardando. Per tutti i brani va mostrata lo stesso: con un altro agirebbe.</summary>
    public static bool Local(P id) => Params.Of(id).Group != Params.Overlay || id is P.OverGlow or P.OverEnter;

    /// <summary>Lo stesso per l'overlay, che ha composizioni e colori suoi.</summary>
    /// <param name="listed">Vero se il brano è composto a elenco: l'overlay allora mostra più frasi.</param>
    static string? Over(P id, Look look, bool listed)
    {
        int plate = look.Pick(P.OverPlate), rows = look.Pick(P.OverLayout) is > 0 and var chosen ? chosen : listed ? 2 : 0;
        switch (id)
        {
            case P.OverPlateTint or P.OverPlateColor or P.OverPlateAlpha or P.OverPlateAir or P.OverPlateRound or P.OverPlateLine when plate == 0: return "Serve prima qualcosa «Dietro al testo».";
            case P.OverPlateColor when look.Pick(P.OverPlateTint) != 3: return "Conta solo con «Scelto da te» come colore del fondo.";
            case P.OverPlateRound when plate != 2: return "Conta solo per il pannello.";
            case P.OverPlateLine when plate == 1: return "Il velo non ha un bordo.";
            case P.OverShadowFar or P.OverShadowHard when look[P.OverShadow] == 0: return "Serve prima un po' d'ombra.";
            case P.OverText or P.OverAccent when look.Pick(P.OverColor) != 3: return "Conta solo con «Scelti da te» nei colori.";
            case P.OverGlow when look.With(Bright).Over()[P.Glow] == 0: return "Le scritte scure non fanno luce.";
            case P.OverEnter when rows == 2: return "Con più frasi insieme le parole non entrano una alla volta.";
        }
        return null;
    }
}

/// <summary>Che cosa si dice, sotto una regolazione, quando qui non si può vedere o quando altrove è stato scelto altro.</summary>
sealed unsafe partial class StudioWindow
{
    /// <summary>L'aspetto a cui si riferisce un livello. Per tutti i brani è quello che verrebbe senza le scelte del brano che si guarda.</summary>
    Look LookOf(EditLevel level) => level switch { EditLevel.Global => General(), EditLevel.Scene => Song.Show.SceneLook(SceneIndex), EditLevel.Line or EditLevel.Word => Song.Show.LineLook(_line), _ => Song.Show.Base };

    /// <summary>Composizioni delle frasi che una modifica a questo livello tocca.</summary>
    HashSet<SceneKind> KindsAt(EditLevel level)
    {
        var show = Song.Show;
        if (_kinds.Show == show && _kinds.Version == show.Version && _kinds.Level == level && _kinds.Line == (level >= EditLevel.Scene ? _line : -1)) return _kinds.Found;
        var found = new HashSet<SceneKind>();
        for (int i = 0; i < show.Lyrics.Lines.Length; i++)
            if (level < EditLevel.Scene || (level == EditLevel.Scene ? show.SceneOf[i] == SceneIndex : i == _line)) found.Add(show.KindOf(i));
        _kinds = (show, show.Version, level, level >= EditLevel.Scene ? _line : -1, found);
        return found;
    }
    (Show? Show, int Version, EditLevel Level, int Line, HashSet<SceneKind> Found) _kinds = (null, 0, 0, 0, []);

    internal string? IdleAt(Param p, EditLevel level)
    {
        if (p.Id == P.Template) return null;
        if (SongSession.Limits(_app.Settings)?.Has(p.Id) == true)
            return _app.Settings.Calm && p.Id != P.Flash ? "Fermo per «Movimento ridotto», in Impostazioni." : "Fermo per la protezione dai lampi, in Impostazioni.";
        return Inert.Why(p.Id, LookOf(level), KindsAt(level), Song.Lyrics.Lines.Length > 0, level is EditLevel.Scene or EditLevel.Line, level == EditLevel.Line);
    }

    /// <summary>Due parole accanto a una regolazione che agisce, ma non sempre lo si vede da qui. Non dipende dalla frase in corso: la pagina non deve muoversi con la musica.</summary>
    internal string? Hint(Param p, EditLevel level) => p.Id switch
    {
        _ when _app.Reduce > 1 && p.Group == Params.Effects && Params.Layers[^1].Off.Any(o => o.Id == p.Id) => "Il PC non stava al passo e Strofa ha tolto per un po' gli effetti sull'immagine. Si può evitare in Impostazioni, Qualità e movimento.",
        P.Align when KindsAt(level).Contains(SceneKind.Threshold) => "Si nota nelle frasi su più righe. Per spostare tutto c'è «Posizione orizzontale».",
        P.Leading when KindsAt(level).Contains(SceneKind.Threshold) => "Si nota nelle frasi su più righe.",
        P.OverRest when LookOf(level).Pick(P.OverRest) == 1 => "Nell'anteprima il testo resta anche in pausa, per poterlo regolare.",
        P.WaveForce when _view == View.Live && _app.Source?.Playing != true => "In pausa la barra riposa: la reazione si vede con la musica.",
        // Nell'anteprima il tempo degli effetti è quello del brano: in pausa l'immagine è ferma, e quasi sempre tra uno scatto e l'altro.
        P.Glitch when LookOf(level)[P.Glitch] > 0 => "Scatta a tratti, con il brano in ascolto. Più è alto, più spesso succede.",
        P.Flash when LookOf(level)[P.Flash] > 0 => "Segue i colpi della musica: si vede con il brano in ascolto.",
        P.PropEnter when LookOf(level).Pick(P.PropEnter) > 0 => "Si vede quando la copertina compare, di solito all'inizio del brano.",
        _ => null,
    };

    /// <summary>Dove, più nel dettaglio, è stato scelto altro: lì ciò che si cambia a questo livello non si vede. Nullo se da nessuna parte.</summary>
    (string Text, Action Remove)? Covered(Param p, EditLevel level)
    {
        var song = Song.Active;
        var above = new List<Patch>(); var said = new List<string>();
        if (level == EditLevel.Global && song.Kept == null)
        {
            if (song.Look.Has(p.Id)) { above.Add(song.Look); said.Add("in questo brano"); }
            else if (song.Frozen.Has(p.Id)) return ("Parte bloccata in questo brano", () => Song.ToggleLock(p.Group));
        }
        if (level < EditLevel.Scene) Count(song.Scenes.Values, "scena", "scene");
        if (level < EditLevel.Line) Count(song.Lines.Where(l => level < EditLevel.Scene || l.Key < Song.Show.SceneOf.Length && Song.Show.SceneOf[l.Key] == SceneIndex).Select(l => l.Value), "frase", "frasi");
        if (level < EditLevel.Word && p.Id == P.Text) Count(song.Words.Where(w => level < EditLevel.Scene || int.TryParse(w.Key.Split(':')[0], out int line) && (level == EditLevel.Line ? line == _line : line < Song.Show.SceneOf.Length && Song.Show.SceneOf[line] == SceneIndex)).Select(w => w.Value), "parola", "parole");
        if (above.Count == 0) return null;
        return ("Altra scelta " + string.Join(", ", said), () => Song.Change(() => { foreach (var patch in above) patch.Clear(p.Id); }, true));

        void Count(IEnumerable<Patch> patches, string one, string many)
        {
            // Gli spostamenti di frasi e parole si sommano a quelli del brano: non coprono nulla.
            var found = p.Group == Params.Element ? [] : patches.Where(x => x.Has(p.Id)).ToArray();
            if (found.Length == 0) return;
            above.AddRange(found); said.Add(found.Length == 1 ? "in 1 " + one : $"in {found.Length} {many}");
        }
    }

    string? _told;

    /// <summary>Le due righe di spiegazione sotto una regolazione. Quasi sempre non c'è nulla da dire.</summary>
    void Remarks(Param p, EditLevel level, string? idle)
    {
        idle ??= Hint(p, level);
        // Lo stesso motivo per dieci comandi di fila si dice una volta sola, sotto il primo.
        if (idle != null && idle != _told) { Space(-4); Note(idle, Ink.Faint); }
        _told = idle;
        if (Covered(p, level) is not { } covered) return;
        var row = Row(26, 8);
        float w = _ui.Wide("Togli", Ui.Note) + 24 * S;
        _ui.Label(row with { W = row.W - w - 6 * S }, covered.Text, Ink.Warn, Ui.Note);
        if (_ui.Button(new(row.Right - w, row.Y, w, row.H), "Togli", tip: p.Label + ": toglie quella scelta, così vale questa. Si può annullare")) _ui.Do(() => { covered.Remove(); Changed(); });
    }
}
