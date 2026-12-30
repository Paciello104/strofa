using Strofa.Profiles;
using Strofa.Render;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Lo sfondo automatico dal pannello: ciò che si legge e ciò che fanno «Automatico», «Un altro sfondo» e «La copertina», premuti davvero.</summary>
sealed unsafe partial class Panel
{
    /// <summary>Vero per ciò che cambia da sé tra un ascolto e l'altro: particelle, effetti, ultima mano, e lo sfondo con le sue regolazioni quando lo sceglie Strofa.</summary>
    static bool Shifts(string key, bool roams) => key is "effetti" or "duo" || key.StartsWith("motes") || Scenario.Finish.Any(p => Params.Of(p).Key == key)
        || Params.All.Any(p => p.Key == key && p.Group == Params.Backdrop) && (roams || key.StartsWith("back") && key != "backdrop") || roams && key is ("lightA" or "lightB" or "spark");

    bool _all;                                            // le scelte valgono per tutti i brani

    void Automatic(string audio)
    {
        _app.Settings.Looks = LookChoice.Identity; _app.Settings.Mode = GenerationMode.Adaptive;
        Begin(audio);
        if (Environment.GetEnvironmentVariable("STROFA_COP") is { Length: > 0 } cover) { _app.SetCover(cover); Step(1); }
        var song = _app.Song!;
        for (int i = 0; i < 100 && song.Waiting; i++) Step(.05);
        string Ground() => Params.Backdrops[Pick(P.Backdrop)];
        string Scene() => Ground() + "|" + string.Join(",", song.Show.Base.Effects.Select(e => System.Text.Json.JsonSerializer.Serialize(e, StoreJson.Default.Effect)));
        Box Menu() { Top(); return Control(Params.Of(P.Backdrop), _all ? EditLevel.Global : EditLevel.Song) ?? throw new InvalidOperationException("manca il menu dello sfondo"); }
        string Shown() { _studio.Dirty = true; Step(.05); var box = Menu(); return _studio.Ui.Nodes.Find(n => n.Role == Role.Combo && n.Box == box).Value ?? "manca"; }
        void FromMenu(string entry) { var box = Menu(); Press(new(box.X + box.W / 2, box.Y + box.H / 2)); if (!Has(entry)) Wheel(200); FromList(entry); Step(.1); }
        bool Reads(string said)
        {
            Top(); _studio.Ui.Marks = []; _studio.Dirty = true; Step(.05);
            string read = string.Join(' ', _studio.Ui.Marks.Where(m => !m.Short).Select(m => m.Text)); _studio.Ui.Marks = null;
            return read.Contains(said);
        }

        Section("Sfondo"); Shot("s01-automatico");
        string first = Scene(), effects = first.Split('|')[1];
        _checks.That(Shown() == "Automatico" && Reads($"Per questo ascolto: {Ground()}"), $"Il menu dice «Automatico» e sotto c'è scritto quale è uscito ({Ground()})");
        Click("Un altro sfondo"); Step(.1);
        string second = Scene();
        _checks.That(second != first && second.Split('|')[1] == effects && Shown() == "Automatico", $"«Un altro sfondo» cambia solo lo sfondo: {first.Split('|')[0]}, poi {second.Split('|')[0]}");
        Click("Annulla (Ctrl+Z)"); Step(.1);
        _checks.That(Scene() == first, "Annulla lo riprende");
        FromMenu("Mare"); Shot("s02-mare");
        _checks.That(Ground() == "Mare" && Shown() == "Mare" && !song.Roams(false), "Dal menu si sceglie uno sfondo, e resta scelto");
        FromMenu("Automatico");
        _checks.That(song.Roams(false) && Shown() == "Automatico", "Con «Automatico» torna a deciderlo Strofa");
        Click("La copertina"); Step(.1);
        _checks.That(Ground() == "Foto" && !song.Roams(false) && Shown() == "Foto", "«La copertina» la mette dietro al testo e la tiene");
        FromMenu("Automatico"); string kept = Scene();
        Section("Stile"); Section("Testo"); Section("Sfondo"); _app.TogglePlay(); Step(.4); _app.TogglePlay(); Step(.1);
        _checks.That(Scene() == kept, "Girare tra le schede, far ripartire il brano e rimetterlo in pausa non cambia nulla");

        Pick("Tutti i brani", Role.Radio); _all = true; Step(.1); Shot("s03-tutti");
        _checks.That(Shown() == "Automatico" && Reads("Ogni brano ne riceve uno adatto"), "Per tutti i brani il menu dice «Automatico»");
        FromMenu("Montagne");
        _checks.That(Ground() == "Montagne" && !song.Roams(true), "Uno sfondo scelto per tutti vale anche qui");
        Pick("Questo brano", Role.Radio); _all = false; Step(.1); FromMenu("Automatico");
        _checks.That(song.Roams(false) && !song.Roams(true), "Questo brano può restare automatico anche se per tutti ne è stato scelto uno");
        Pick("Tutti i brani", Role.Radio); _all = true; Step(.1); FromMenu("Automatico"); Pick("Questo brano", Role.Radio); _all = false; Step(.1);

        string held = Scene();
        Click(StudioWindow.SaveText); Step(1.2);
        _app.OpenAudio(Another(audio, "Dopo quello salvato")); Step(1.2); _app.OpenAudio(audio); Step(1.2); song = _app.Song!;
        for (int i = 0; i < 100 && song.Waiting; i++) Step(.05);
        _checks.That(Scene() == held && !song.Roams(false), $"Salvato e riascoltato: la stessa scena ({Ground()})");
        Section("Sfondo"); Shot("s04-salvato");
        _checks.That(Shown() == Ground(), "E il menu dice quello sfondo, non più «Automatico»");
    }
}
