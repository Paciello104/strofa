using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>I colori della copertina dal pannello, partendo da chi in passato ne ha fissati alcuni per tutti i brani.</summary>
sealed unsafe partial class Panel
{
    void Colours(string audio)
    {
        const int Gray = 0xE4E4E4, Blue = 0x1E4FD0, Red = 0xC4161C;
        string File_(string name, int color) { var path = Path.Combine(_photos, name + ".png"); var image = Hues.Paint((x, y) => x < .8f ? color : 0x0C0C10, 256); Png.Write(path, image.Bgra, 256, 256); return path; }
        bool Near(P id, int color) { float d = MathF.Abs(Oklch.Of(Pick(id)).H - Oklch.Of(color).H) % MathF.Tau; return Math.Min(d, MathF.Tau - d) < .2f && Oklch.Of(Pick(id)).C > .03f; }
        void Cover(string path) { _app.SetCover(path); Step(1.2); }

        var global = _app.Settings.Global;
        global.Set(P.Text, Gray); global.Set(P.Accent, 0x0080FF); global.Set(P.LightA, 0xFFFFFF);
        _app.OpenAudio(audio); Step(1.2);
        _app.Player.SetPlaying(false); Step(.2);
        Cover(File_("blu", Blue));
        _checks.That(Pick(P.Text) == Gray, "Con i colori fissati per tutti i brani il testo resta quello scelto");
        Section("Colori");
        _checks.That(Look("Segui la copertina in tutti i brani") != null, "La scheda Colori dice che cosa copre i suoi colori e offre di toglierlo");
        Shot("pA0-colori-fissati");
        Click("Segui la copertina in tutti i brani"); Step(.9);
        _checks.That(Near(P.Text, Blue) && Near(P.Accent, Blue) && !global.Has(P.Text), $"Un clic e il testo prende la tinta della copertina: {Pick(P.Text):X6}, accento {Pick(P.Accent):X6}");
        _checks.That(!Has("Segui la copertina in tutti i brani") && !Has("Segui la copertina in questo brano"), "Tolto l'ostacolo, il pulsante sparisce");
        Shot("pA1-colori-copertina");
        Click("Annulla (Ctrl+Z)");
        _checks.That(Pick(P.Text) == Gray && global.Values["accent"] == 0x0080FF, "Annulla: tornano i colori fissati");
        _studio.Song.Redo(); Step();
        _checks.That(Near(P.Text, Blue), "Ripeti: il testo segue di nuovo la copertina");

        // Un'altra copertina mentre il brano è fermo: il programma continua a disegnare finché i colori non sono arrivati, poi si riposa.
        var other = File_("rosso", Red);
        _app.SetCover(other);
        for (double until = Qpc.Now + 3; !_studio.Song.Show.Turning && Qpc.Now < until; Thread.Sleep(5)) _app.Tick();
        _checks.That(_studio.Song.Show.Turning, "Copertina cambiata a brano fermo: i colori cominciano a cambiare");
        double wait = _app.Tick();
        for (double until = Qpc.Now + 3; _studio.Song.Show.Turning && Qpc.Now < until; Thread.Sleep(5)) wait = Math.Max(wait, _app.Tick());
        _checks.That(wait < .1, $"Finché cambiano, il prossimo fotogramma è sempre vicino ({wait * 1000:0} ms)");
        Step(.2);
        _checks.That(Near(P.Text, Red) && Near(P.Accent, Red), $"Arrivati: testo {Pick(P.Text):X6}, accento {Pick(P.Accent):X6}");

        // Dal menu: No torna allo stile, Sì alla copertina, anche sopra un colore scelto a mano in questo brano.
        Choose(P.Palette, "No");
        _checks.That(!Near(P.Accent, Red) && Pick(P.Palette) == 0, "«Colori dalla copertina» su No: tornano quelli dello stile");
        Choose(P.Palette, "Sì");
        _checks.That(Near(P.Text, Red), "Su Sì: di nuovo quelli della copertina");
        _studio.Song.Change(() => _studio.Song.Active.Look.Set(P.Text, 0x00FF00)); Step();
        _checks.That(Look("Segui la copertina in questo brano") != null && Pick(P.Text) == 0x00FF00, "Un colore scelto a mano vince, e il pannello lo dice");
        Click("Segui la copertina in questo brano"); Step(.2);
        _checks.That(Near(P.Text, Red) && !_studio.Song.Active.Look.Has(P.Text), "Il pulsante lì sotto toglie anche quello");

        // Una configurazione salvata segue ancora la copertina. Fanno eccezione quelle salvate prima della 0.8.0: il pannello lo dice e offre di cambiare.
        const string Following = "I colori seguono la copertina.";
        bool Says(string text) { Wheel(200); return _studio.Ui.Seen!.Keys.Any(k => k.StartsWith(text)); }
        Section("Colori");
        _checks.That(Says(Following), "Finché li segue, il pannello lo dice");
        _studio.Song.Keep(null); Step();
        var fixedThen = _studio.Song.Active.KeptColors!.ToArray();
        _studio.Song.SetCover(Hues.Paint((_, _) => Blue)); Step(.9);
        _checks.That(Near(P.Text, Blue) && Says(Following), "Brano salvato e copertina cambiata: i colori la seguono");
        (_studio.Song.Active.KeptFollows, _studio.Song.Active.KeptColors) = (false, fixedThen); _studio.Song.Renew(); Step(.9);
        _checks.That(Near(P.Text, Red) && !Says(Following) && Says("Colori salvati con il brano"), "Salvato con una versione precedente: i colori restano quelli, e il pannello lo dice");
        Shot("pA2-colori-salvati");
        Click("Segui la copertina in questo brano"); Step(.2);
        _checks.That(Near(P.Text, Blue) && Says(Following), "Un clic e tornano a seguirla");

        // Le stesse informazioni stanno nell'Editor, e a livello di scena non c'è una scelta che lì non avrebbe effetto.
        Section("Editor avanzato"); Click("Aspetto"); Click("Brano");
        Choose(P.Palette, "No");
        _checks.That(Pick(P.Palette) == 0, "Anche dall'Editor");
        Click("Tutti"); Choose(P.Palette, "Sì");
        _checks.That(global.Values.GetValueOrDefault("palette") == 1 && Pick(P.Palette) == 0, "Per tutti i brani: questo, che ha una scelta sua, la tiene");
        Click("Scena"); Wheel(200);
        bool seen = false; for (int i = 0; i < 12; i++) { seen |= Has(Params.Of(P.Palette).Label); Wheel(-2); }
        _checks.That(!seen, "Nella scena la scelta non compare");
    }
}
