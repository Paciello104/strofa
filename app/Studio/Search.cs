using Strofa.Output;
using Strofa.Styles;

namespace Strofa.Studio;

/// <summary>La ricerca di Personalizza: trova una regolazione dal nome o da come la chiamerebbe chi non lo sa, e la lascia cambiare lì.</summary>
sealed unsafe partial class StudioWindow
{
    /// <summary>Altri modi di chiamare la stessa cosa.</summary>
    static readonly (string Words, P[] Ids)[] Also =
    [
        ("grassetto sottile spesso peso", [P.Weight]), ("trasparenza trasparente", [P.Opacity, P.PropOpacity]), ("grandezza grande piccolo misura", [P.Size, P.PropSize, P.WaveSize]),
        ("equalizzatore spettro onde visualizzatore audio", [P.WaveWhen, P.Wave, P.WaveForce]), ("neon luce glow bagliore", [P.Glow, P.PropGlow, P.Bloom]), ("immagine foto video wallpaper", [P.Backdrop, P.BackBlur, P.PhotoMove]),
        ("animazione entrata comparsa", [P.Entrance, P.Motion, P.Speed, P.PropEnter]), ("disco cd vinile cassetta album", [P.Prop, P.PropSpin]), ("glitch vhs bloom aberrazione", [P.Glitch, P.Scanlines, P.Bloom, P.Aberration]),
        ("sfocato nitido blur", [P.BackBlur, P.EdgeBlur, P.Smear]), ("evidenzia parola importante", [P.Accent, P.KeyScale, P.Mark]), ("tempo durata progresso", [P.PropBar]), ("buio scuro chiaro", [P.BackLight, P.Vignette, P.Base]),
    ];

    /// <summary>La scheda in cui sta una regolazione. Nullo per ciò che si cambia solo nell'editor avanzato.</summary>
    static Part? Home(Param p) => p.Id switch
    {
        P.BackMix => Part.Colors, P.Opacity => Part.Type, _ when OnImage.Contains(p.Id) => Part.Effects,
        _ => p.Group switch
        {
            Params.Colors => Part.Colors, Params.Type or Params.Layout or Params.Motion or Params.Light => Part.Type, Params.Prop => Part.Cover, Params.Backdrop => Part.Ground,
            Params.Motes or Params.Effects or Params.Waves => Part.Effects, _ => null,
        },
    };

    static string Plain(string text) => text.ToLowerInvariant().Replace('à', 'a').Replace('è', 'e').Replace('é', 'e').Replace('ì', 'i').Replace('ò', 'o').Replace('ù', 'u');

    static bool Matches(Param p, string sought)
    {
        if (Plain(p.Label).Contains(sought) || Plain(Params.Title(p.Group)).StartsWith(sought) || p.Options is { } options && sought.Length > 3 && Array.Exists(options, o => Plain(o).Contains(sought))) return true;
        return sought.Length > 2 && Array.Exists(Also, a => a.Ids.Contains(p.Id) && Array.Exists(a.Words.Split(' '), w => w.StartsWith(sought)));
    }

    void Found()
    {
        string sought = Plain(_sought.Trim());
        if (sought.Length < 2) { Note("Scrivi una parola: trovi ogni regolazione, anche quelle che di solito restano chiuse sotto «Altre regolazioni»."); return; }
        var level = Chosen;
        int count = 0;
        _told = null;
        if ("font carattere".Split(' ').Any(w => w.StartsWith(sought)))
        {
            Head("Testo  ·  Carattere");
            foreach (var (key, label) in FontRoles) { FontRow(key, label, level); count++; }
        }
        foreach (var part in Enum.GetValues<Part>())
            foreach (var group in Params.All.Where(p => Home(p) == part && Matches(p, sought)).GroupBy(p => p.Id == P.Opacity ? Params.Light : p.Group))
            {
                string title = Params.Title(group.Key), tab = Parts[(int)part].Name;
                Space(8);
                var row = Row(24, 6);
                _ui.Label(row, tab == title ? tab : $"{tab}  ·  {title}", Ink.Text, Ui.Body, 0, true);
                float wide = _ui.Wide("Apri") + 28 * S;
                if (_ui.Button(new(row.Right - wide, row.Y - 2 * S, wide, 26 * S), "Apri", tip: "Va alla scheda " + tab)) _ui.Do(() => Show_(part));
                foreach (var p in group) { Edit(p, level); count++; }
            }
        var over = Params.In(Params.Overlay).Where(p => Matches(p, sought)).ToArray();
        if (over.Length > 0)
        {
            Head("Overlay");
            foreach (var p in over.Take(6)) Link(p.Label, () => { _over = HomeOver(p.Id); Go(Page.Overlay); });
            count += over.Length;
        }
        if (count == 0) Note($"Niente che si chiami «{_sought.Trim()}». Prova con una parola più generale: testo, colore, luce, foto.");
    }
}
