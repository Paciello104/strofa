using Strofa.Profiles;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Un preset creato, usato su un altro brano, ritoccato, aggiornato e ritrovato dopo aver riaperto il programma.</summary>
sealed unsafe partial class Panel
{
    void Presets(string audio)
    {
        Begin(audio);
        var song = _app.Song!;
        foreach (var p in Params.All)
        {
            if (p.Id is P.Template or P.Palette or P.WaveWhen or P.Prop) continue;
            _studio.Set(p, p.Kind == ParamKind.Color ? 0x204060 + (int)p.Id * 0x010203 : p.Kind == ParamKind.Choice ? Math.Max(p.Min, (int)(p.Max * .7f)) : p.Min + (p.Max - p.Min) * .7f, EditLevel.Song, true);
        }
        song.Change(() => { song.Active.Look.Names["text"] = "Georgia"; song.Active.Look.Names["over"] = "Verdana"; }); _app.Refresh();
        Section("Effetti"); Add("Atmosfera  ·  Pioggia"); Step(.2);
        var first = Values();
        void Create(string name)
        {
            Section("Preset"); Top();
            if (_studio.Ui.Nodes.Find(n => n.Name == "Nome del preset") is { Name: not null } entry) Press(new(entry.Box.X + entry.Box.W / 2, entry.Box.Y + entry.Box.H / 2)); else _checks.That(false, "manca il nome del preset");
            Type(name); Click("Crea preset"); Step(.2);
        }
        void Use(string name) { Section("Preset"); if (Look(name) == null) return; Pick(name, Role.Radio); Step(.2); }
        Create("Prova mia"); Shot("p160-preset");
        _checks.That(StyleLibrary.Find("Prova mia") is { Custom: true } && Exists("Prova mia"), "Preset creato, e compare tra i tuoi");

        // L'analisi dell'audio può ancora ritoccare un brano mai toccato: qui la si aspetta, i due ordini possibili sono in Late.
        _app.OpenAudio(Another(audio, "Secondo brano")); Step(1);
        for (int i = 0; i < 80 && _app.Song!.Features.Loudness == null; i++) Step(.1);
        var clean = Values();
        Use("Prova mia");
        Differ(first, Values(), "Applicato a un altro brano: l'aspetto è lo stesso");
        Click("Annulla (Ctrl+Z)"); Step(.1);
        Differ(clean, Values(), "Un solo Annulla e il secondo brano torna com'era");

        // Ritoccato e aggiornato.
        Use("Prova mia"); Section("Testo"); Slide("Dimensione", .3f); Section("Overlay"); Pick("Contenuto", Role.Tab); Slide("Dimensione", .4f);
        var second = Values();
        Section("Preset"); Shot("p161-ritoccato");
        Click("Aggiorna «Prova mia»"); Step(.3); Shot("p162-aggiornato");
        Differ(second, Values(), "Aggiornare il preset non cambia ciò che si vede");
        Step(1.4); _keep = true; Dispose(); _keep = false;
        using var again = new Panel(_photos, _folder);
        again.Begin(audio); again._app.OpenAudio(again.Another(audio, "Terzo brano")); again.Step(1);
        again.Section("Preset"); again.Look("Prova mia"); again.Pick("Prova mia", Role.Radio); again.Step(.2);
        Differ(second, again.Values(), "Riaperto il programma, su un terzo brano: il preset è quello aggiornato");
        _checks.That(again._checks.Failed == 0, "Nessun comando mancante dopo la riapertura");

        void Differ(Dictionary<string, string> a, Dictionary<string, string> b, string what)
        {
            var off = a.Where(x => b.GetValueOrDefault(x.Key) != x.Value).Select(x => $"{x.Key} {x.Value} → {b.GetValueOrDefault(x.Key)}").ToArray();
            _checks.That(off.Length == 0, what + (off.Length > 0 ? $"; {off.Length} diversi: " + string.Join(", ", off.Take(30)) : ""));
        }
    }

    /// <summary>L'aspetto del brano, valore per valore.</summary>
    Dictionary<string, string> Values()
    {
        var look = _studio.Song.Show.Base;
        var all = Params.All.Where(p => p.Group != Params.Element && p.Id != P.Template).ToDictionary(p => p.Key, p => look[p.Id].ToString("0.000"));
        (all["font"], all["font grandi"], all["font voce"], all["font overlay"]) = (look.TextFont.ToString(), look.DisplayFont.ToString(), look.VoiceFont.ToString(), $"{look.OverFont}");
        all["effetti"] = string.Join(" ", look.Effects.Select(e => e.Kind));
        return all;
    }
}
