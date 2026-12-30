using Strofa.Output;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>30: la pagina dell'overlay, usata come farebbe una persona: stili pronti, ritocchi, font, tutti i brani, annulla.</summary>
sealed unsafe partial class Panel
{
    void OverlayPage(string audio)
    {
        _app.OpenAudio(audio); Step(1); _app.Player.Seek(14); Step(.2);
        var song = _app.Song!;
        Look Now() => _studio.Song.Show.Base;
        bool Tile(string name) { if (Look(name) == null) return false; Pick(name, Role.Radio); Step(.05); return OverlayStyles.Match(Now()) is >= 0 and var i && OverlayStyles.All[i].Name == name; }
        bool On(string name) => _studio.Ui.Nodes.Exists(n => n.Role == Role.Radio && n.Name == name && n.On);

        void Card(string name) { Pick(name, Role.Tab); Step(.05); }
        Section("Overlay"); Card("Stile"); Shot("p140-overlay");
        _checks.That(OverlayStyles.Match(Now()) == 0 && On("Naturale"), "Di solito l'overlay è quello di sempre: lo stile acceso è «Naturale»");
        _checks.That(Shows("Fondo", "Dietro al testo") && !Shows("Fondo", "Opacità del fondo") && !Shows("Testo", "Colore del testo") && Shows("Effetti", "Ombra"), "Le regolazioni che ora non servono non occupano la pagina");
        Card("Stile");
        song.Change(() => { song.Active.Look.Set(P.OverSize, .8f); song.Active.Look.Set(P.OverLayout, 1); song.Active.Look.Set(P.OverX, .2f); }); Step(.1);
        foreach (var (name, _, _) in OverlayStyles.All.Skip(1)) _checks.That(Tile(name) && On(name), $"Un clic applica lo stile «{name}», che resta acceso");
        _checks.That(Now()[P.OverSize] == .8f && Now().Pick(P.OverLayout) == 1 && Now()[P.OverX] == .2f, "Gli stili non toccano contenuto, dimensione e posizione");
        Card("Stile"); Tile("Targa"); Shot("p141-targa"); Card("Fondo");
        _checks.That(Exists("Opacità del fondo") && Exists("Angoli arrotondati") && !Exists("Il tuo colore"), "Con un pannello compaiono le sue regolazioni, non il colore che non si sta usando");
        Slide("Opacità del fondo", .2f);
        _checks.That(Now()[P.OverPlateAlpha] < .4f && OverlayStyles.Match(Now()) == -1, "Ritoccato: nessuno stile risulta acceso");
        song.Undo(); _app.Refresh(); Step(.1); Card("Stile");
        _checks.That(On("Targa") || Look("Targa") != null && On("Targa"), "Annulla: si torna allo stile intero");
        Card("Fondo"); Choose(P.OverPlateTint, "Scelto da te"); _checks.That(Exists("Il tuo colore"), "«Scelto da te» mostra il colore da scegliere"); Shot("p142-fondo");
        Card("Testo"); Choose(P.OverColor, "Scelti da te"); _checks.That(Exists("Colore del testo") && Exists("Colore delle parole in risalto"), "Colori propri per il testo e per le parole in risalto"); Shot("p143-colori");
        Card("Stile"); Tile("Naturale");
        _checks.That(OverlayStyles.Touched.All(id => !song.Active.Look.Has(id)), "«Naturale» toglie le scelte, non ne aggiunge altre");

        // Il font del solo overlay, con lo stesso selettore degli altri.
        Card("Testo"); _checks.That(Exists("Quelli del brano"), "Finché non se ne sceglie uno, l'overlay usa i font del brano");
        string before = Now().TextFont.Family;
        if (Look("carattere over") is { } box) Press(new(box.X + box.W / 2, box.Y + box.H / 2));
        Type("Georgia"); Step(.3); Key(0x0D); Step(.2);
        _checks.That(Now().OverFont?.Family == "Georgia" && Now().TextFont.Family == before && Now().Over().TextFont.Family == "Georgia", $"Il font scelto vale nell'overlay e non nel brano ({Now().OverFont?.Family}, {Now().TextFont.Family})");
        Shot("p144-font");
        song.Undo(); _app.Refresh(); Step(.1);
        _checks.That(Now().OverFont == null, "Annulla: tornano i font del brano");

        // Per tutti i brani, e di nuovo per questo.
        Card("Stile"); Click("Tutti i brani"); Step(.1); Tile("Pulito");
        _checks.That(_app.Settings.Global.Has(P.OverColor) && !song.Active.Look.Has(P.OverColor) && Now().Pick(P.OverColor) == 1, "Per tutti i brani lo stile finisce nelle scelte generali");
        Click("Questo brano"); Step(.1); Tile("Naturale");
        _checks.That(Now().Pick(P.OverColor) == 0 && song.Active.Look.Has(P.OverColor), "Questo brano può tornare a «Naturale» anche se gli altri sono cambiati");

        Card("Altro");
        foreach (var (name, pace) in new[] { ("Leggero", OverlayPace.Light), ("Fluido", OverlayPace.Full), ("Automatico", OverlayPace.Auto) })
        {
            Click(name); Step(.05);
            _checks.That(_app.Settings.OverlayPace == pace, $"Quanto lavora: «{name}»");
        }
        Shot("p145-lavoro");
        // La finestra più piccola consentita: gli stili non si tagliano e non si sovrappongono.
        Fit(880, 560); Card("Stile"); Step(.1); Wheel(200); Look("Neon"); Shot("p146-piccola");
        Fit(W, H); Step();

        // Una sola scelta tra questo brano e tutti: passando a Personalizza non cambia di nascosto.
        Click("Tutti i brani"); Section("Testo");
        _checks.That(_studio.Ui.Nodes.Exists(n => n.Role == Role.Radio && n.Name == "Tutti i brani" && n.On), "«Tutti i brani» scelto nell'overlay vale anche in Personalizza, e si vede");
        Click("Questo brano");

        // La barra audio: anche in un brano dove è spenta, solo nell'overlay.
        Section("Overlay"); Card("Contenuto");
        _checks.That(!Waves.In(Now(), true, true) && Exists("Barra audio"), "In un brano cantato la barra dell'overlay di solito non c'è");
        Choose(P.OverWave, "Sempre accesa"); Step(.1); Shot("p147-barra");
        _checks.That(Waves.In(Now(), true, true) && !Waves.On(Now(), true), "«Sempre accesa»: c'è nell'overlay e non nel visualizzatore");
        Card("Stile"); Click("Torna all'overlay di partenza"); Step(.1);
        _checks.That(Params.In(Params.Overlay).All(p => !song.Active.Look.Has(p.Id)), "«Torna all'overlay di partenza» toglie ogni scelta sull'overlay di questo brano");

        // Senza un brano: si dice, e si offre l'esempio.
        _app.Player.Close(); Step(.3);
        if (_studio.Current == null)
        {
            Shot("p148-senza-brano"); Click("Usa un esempio"); Step(.3);
            _checks.That(_studio.Previewing && Tile("Neon"), "Senza musica l'overlay si prova sull'esempio, senza cambiare pagina");
            Shot("p149-esempio");
        }

        bool Shows(string card, string label) { Card(card); return Exists(label); }
    }
}
