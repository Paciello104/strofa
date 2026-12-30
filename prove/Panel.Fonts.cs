using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Il selettore visivo dei font e la libreria privata, usati dal pannello vero.</summary>
sealed unsafe partial class Panel
{
    void Lettering(string audio)
    {
        var source = Path.Combine(_folder, "da importare");
        var files = Fonts.Family(source, "Prova Strofa");
        _app.OpenAudio(audio); Step(1.2);
        _app.TogglePlay(); Step(.7);
        Section("Editor avanzato"); Click("Brano"); Wheel(200);
        var song = _app.Song!;
        var ui = _studio.Ui;
        string start = Font("text");
        _checks.That(Exists("Importa font…") && Exists(start), "Accanto ai font c'è «Importa font…», e il nome del font in uso è scritto con il font stesso");

        // ---- aprire, cercare, scorrere
        var still = Picture();
        Open("text");
        _checks.That(ui.Popup is { } box && Inside(Client(), box) && Rows().Contains(start) && Has("Font del testo") && Has("Cerca per nome…"), $"Il selettore si apre sul font in uso, {start}, con {Rows().Length} righe in vista");
        Settle(); Shot("p110-selettore");
        string first = Print();
        Type("geor"); Settle();
        _checks.That(Rows().Length > 0 && Rows().All(r => r.Contains("geor", StringComparison.OrdinalIgnoreCase)), $"Ricerca per nome mentre si scrive: {string.Join(", ", Rows())}");
        Type("zzz"); _checks.That(Rows().Length == 0 && Has("Nessun font con questo nome"), "Se non c'è nulla lo dice");
        for (int i = 0; i < 7; i++) Type("\b");
        int all = _app.Text.Families().Length;
        Aim(Middle(), 200);
        double worst = 0, sum = 0; int paints = 0; var seen = new HashSet<string>();
        for (int i = 0; i < 400 && seen.Count < all; i++)
        {
            foreach (var row in Rows()) seen.Add(row);
            Aim(Middle(), -2);
            var watch = Stopwatch.StartNew(); _studio.Dirty = true; _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target); double ms = watch.Elapsed.TotalMilliseconds;
            (worst, sum, paints) = (Math.Max(worst, ms), sum + ms, paints + 1);
        }
        _checks.That(seen.Count == all, $"Scorrendo si vedono tutti i {all} font ({seen.Count})");
        _checks.That(sum / paints < 16 && worst < 60, $"Mentre si scorre il pannello si ridisegna in {sum / paints:0.0} ms in media, {worst:0} nel caso peggiore");
        _checks.That(Print() == first, "Aprire, cercare e scorrere non cambia nulla del brano");

        // ---- anteprima al passaggio del mouse
        Type("impact"); Settle();
        Hover("Impact");
        var trial = _studio.TrialOf(song);
        _checks.That(trial?.Base.TextFont.Family == "Impact" && song.Show.Base.TextFont.Family == start && Print() == first, "Con il mouse su Impact la canzone si vede in Impact, ma il brano non è cambiato");
        _checks.That(trial!.Lyrics == song.Lyrics && trial.Base.Colors.SequenceEqual(song.Show.Base.Colors), "L'anteprima usa il testo e i colori della canzone in corso");
        _checks.That(Different(still, Picture()) > 200, $"E l'anteprima al centro è davvero diversa ({Different(still, Picture())} punti)");
        Shot("p111-sopra-un-font");
        Key(0x1B);
        _checks.That(ui.Popup == null && _studio.TrialOf(song) == null && Font("text") == start && Print() == first, "Esc: si torna al font di prima");
        _checks.That(Different(still, Picture()) < 200, $"Anche nell'immagine ({Different(still, Picture())} punti diversi)");
        Open("text"); Type("impact"); Settle(); Hover("Impact");
        Press(new(Client().Width / 2, Client().Height - 8));
        _checks.That(ui.Popup == null && _studio.TrialOf(song) == null && Print() == first, "Clic fuori: lo stesso");
        Open("text"); Type("impact"); Settle(); Hover("Impact"); Click("Chiudi senza cambiare (Esc)");
        _checks.That(ui.Popup == null && _studio.TrialOf(song) == null && Print() == first, "Chiuso con la croce: lo stesso");

        // ---- scelta
        foreach (var (key, label, family) in new[] { ("text", "Font del testo", "Georgia"), ("display", "Font delle parole grandi", "Impact"), ("voice", "Font della voce", "Verdana") })
        {
            Open(key);
            bool titled = Has(label);
            Type(family); Settle(); Hover(family);
            var tried = _studio.TrialOf(song)?.Base;
            bool shown = tried != null && (key == "text" ? tried.TextFont : key == "display" ? tried.DisplayFont : tried.VoiceFont).Family == family;
            Click("font " + family);
            _checks.That(titled && shown && Font(key) == family && ui.Popup == null && _studio.TrialOf(song) == null && song.Active.Look.Names.ContainsKey(key), $"{label}: provato e scelto {family} con un clic");
        }
        _checks.That(_app.Settings.RecentFonts.Take(3).SequenceEqual(["Verdana", "Impact", "Georgia"]), "I font scelti finiscono tra i recenti, dal più nuovo");
        for (int i = 0; i < 3; i++) Click("Annulla (Ctrl+Z)");
        _checks.That(Print() == first && Font("text") == start, "Tre volte Annulla: torna tutto com'era");
        Open("text"); Click("Recenti");
        _checks.That(Rows().Order().SequenceEqual(["Georgia", "Impact", "Verdana"]), "Sezione Recenti");
        Hover("Verdana"); Aim(At("Verdana") + new Vector2(0, 1), 0);
        Press(Star("Verdana"));
        Click("Preferiti");
        _checks.That(Rows().SequenceEqual(["Verdana"]) && new Store(_folder).LoadSettings().FavouriteFonts.SequenceEqual(["Verdana"]), "La stella mette tra i preferiti, e resta su disco");
        Shot("p112-preferiti");
        Press(Star("Verdana")); _checks.That(Rows().Length == 0 && Has("Nessun preferito"), "E la toglie");
        Click("Tutti"); Type("verdana"); Settle();
        for (int i = 0; i < 7; i++) Type("\b");
        Type("geo"); Settle(); var listed = Rows();
        Key(0x28); Wait(.12); string under = _studio.TrialOf(song)?.Base.TextFont.Family ?? "";
        Key(0x0D);
        _checks.That(listed.Contains(under) && Font("text") == under && ui.Popup == null, $"Da tastiera: freccia giù e Invio scelgono {under}");
        Click("Annulla (Ctrl+Z)");

        // ---- importazione
        Open("text");
        Bring(files); Settle();                            // come trascinarli nella finestra
        _checks.That(ui.Popup != null && Rows().SequenceEqual(["Prova Strofa"]) && _studio.TrialOf(song)?.Base.TextFont.Family == "Prova Strofa", "Tre file trascinati: il selettore mostra la famiglia importata, già provata sulla canzone, senza riavviare");
        Shot("p113-importato");
        var mine = Cell("Prova Strofa");
        Click("Tutti"); Type("georgia"); Settle();
        var theirs = Cell("Georgia");
        // Il file importato è Georgia con un altro nome: se la frase è uguale punto per punto, il carattere disegnato è proprio quello del file.
        int apart = mine.Zip(theirs).Count(p => Math.Abs(p.First - p.Second) > 40);
        _checks.That(mine.Count(p => p > 120) > 150 && apart < 12, $"La riga è scritta davvero con il font importato: uguale all'originale ({apart} punti diversi su {mine.Length}, {mine.Count(p => p > 120)} accesi)");
        Click("Importati"); for (int i = 0; i < 7; i++) Type("\b"); Settle();
        Click("font Prova Strofa");
        _checks.That(Font("text") == "Prova Strofa" && Exists("Importa font…"), "Scelto il font importato");
        // Le varianti vere sotto il nome.
        var drawn = song.Show.Base.TextFont;
        _checks.That(_app.Text.Faces("Prova Strofa").Any(f => (f.Weight, f.Italic) == (drawn.Weight, drawn.Italic)), $"La variante è una di quelle vere del file ({drawn.Format()})");
        if (Look("variante text") is { } line) { Press(new(line.X + line.W / 2, line.Y + line.H / 2)); FromList("Italic"); }
        _checks.That(song.Show.Base.TextFont is { Family: "Prova Strofa", Italic: true, Weight: 400 }, $"Sotto il nome si sceglie la variante: Italic ({song.Show.Base.TextFont.Format()})");
        _app.KeepSong(song); Step(.2);
        string kept = new Store(_folder).LoadSong(song.Track, _app.Settings).Active is { Kept: not null } saved ? saved.Look.Names["text"] : "";
        _checks.That(kept == "Prova Strofa 400 i", $"Salvata la configurazione: ricorda il font e la variante ({kept})");
        Bring([.. files, Path.Combine(source, "non è un font.ttf")]);
        _checks.That(_app.Notice?.Text is { } said && said.Contains("già nella libreria", StringComparison.OrdinalIgnoreCase) && said.Contains("non si può usare"), $"Doppioni e file sbagliati si dicono: {_app.Notice?.Text}");
        Key(0x1B);

        // ---- rimozione
        Open("text"); Click("Importati"); Settle();
        Click("Togli dalla libreria di Strofa");
        _checks.That(Has("Togliere «Prova Strofa» da Strofa?") && _app.Text.Has("Prova Strofa"), "Prima di togliere un font si chiede conferma");
        Click("Annulla"); _checks.That(Rows().Length == 1 && _app.Text.Has("Prova Strofa"), "Annulla: resta");
        using (File.Open(Path.Combine(_folder, "caratteri", "elenco.json"), FileMode.Open, FileAccess.Read, FileShare.Read)) { Click("Togli dalla libreria di Strofa"); Click("Togli"); }
        _checks.That(_app.Text.Has("Prova Strofa") && Rows().Length == 1 && _app.Notice?.Text.StartsWith("Font non tolto") == true, $"Se non si riesce a toglierlo lo si dice, e il font resta: {_app.Notice?.Text}");
        Click("Togli dalla libreria di Strofa"); Click("Togli");
        _checks.That(!_app.Text.Has("Prova Strofa") && Rows().Length == 0 && files.All(File.Exists), "Togli: sparisce subito, i file da cui era stato importato restano");
        Key(0x1B);
        _checks.That(Font("text") == "Prova Strofa" && ui.Seen!.Keys.Any(k => k.StartsWith("«Prova Strofa» non è su questo PC")), "Il brano ne tiene il nome, e il pannello avvisa che manca");
        Shot("p114-mancante");
        Bring(files); Key(0x1B);
        _checks.That(_app.Text.Has("Prova Strofa") && !ui.Seen!.Keys.Any(k => k.StartsWith("«Prova Strofa» non è su questo PC")), "Importato di nuovo: l'avviso sparisce e il brano lo usa ancora");

        // ---- che cosa succede se intanto cambia qualcosa
        Open("display"); Type("impact"); Settle(); Hover("Impact");
        song.SetCover(Hues.Paint((_, _) => 0x2E9A48)); Step(.1);
        _checks.That(_studio.TrialOf(song)?.Base is { } later && later.Colors.SequenceEqual(song.Show.Base.Colors) && later.DisplayFont.Family == "Impact", "Copertina arrivata durante l'anteprima: i colori la seguono anche lì");
        _app.OpenAudio(Another(audio, "Altro brano")); Step(.8);
        _checks.That(ui.Popup == null && _studio.TrialOf(song) == null && _studio.TrialOf(_app.Song) == null, "Cambia il brano: il selettore si chiude e l'anteprima sparisce");
        Section("Editor avanzato"); Click("Tutti");
        Open("text"); Type("verdana"); Settle(); Click("font Verdana");
        _checks.That(_app.Settings.Global.Names.GetValueOrDefault("text")?.StartsWith("Verdana") == true && Font("text") == "Verdana", "Scelto per tutti i brani dal livello Tutti");

        void Bring(string[] paths) { _app.Notify(""); _app.OpenAll(paths); for (double until = Qpc.Now + 5; _app.Notice == null && Qpc.Now < until;) Step(.02); Step(.1); }
        string Font(string key) { var look = _studio.Song.Show.Base; return (key == "text" ? look.TextFont : key == "display" ? look.DisplayFont : look.VoiceFont).Family; }
        string Print() => JsonSerializer.Serialize(song.Profile, StoreJson.Default.SongProfile);
        void Open(string key) { Wheel(200); if (Look("carattere " + key) is { } opener) Press(new(opener.X + opener.W * .4f, opener.Y + opener.H / 2)); }
        string[] Rows() => [.. ui.Seen!.Keys.Where(k => k.StartsWith("font ")).Select(k => k[5..]).Where(_app.Text.Has)];
        bool Inside(Native.Rect client, Box popup) => popup.X >= 0 && popup.Y >= 0 && popup.Right <= client.Width && popup.Bottom <= client.Height && popup.H > 400;
        Vector2 Middle() => ui.Popup is { } p ? new(p.X + p.W * .4f, p.Y + p.H * .5f) : default;
        Vector2 At(string family) => ui.Seen!.TryGetValue("font " + family, out var cell) ? new(cell.X + cell.W * .4f, cell.Y + cell.H / 2) : default;
        Vector2 Star(string family) => ui.Seen!.TryGetValue("font " + family, out var cell) ? new(cell.Right - 17 * ui.S, cell.Y + 17 * ui.S) : default;
        void Settle() { for (int i = 0; i < 12; i++) Step(); }
        void Wait(double seconds) { Step(seconds); Step(); }
        void Hover(string family) { Send(0x200, At(family) + new Vector2(3, 0)); Step(); Send(0x200, At(family)); Wait(.15); }
        void Aim(Vector2 at, int wheel)
        {
            Send(0x200, at);
            int* zero = stackalloc int[2]; Native.Win32.ScreenToClient(_studio.Handle, zero);
            if (wheel != 0) _studio.Input(0x20A, wheel * 120 << 16, (nint)(((int)at.Y - zero[1]) << 16 | ((int)at.X - zero[0]) & 0xFFFF));
            Step();
        }
        byte[] Picture() { _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target); var pixels = _app.Gpu.Read(_target); var hole = _studio.Hole; var part = new List<byte>(); for (int y = (int)hole.Y; y < hole.Bottom; y += 2) for (int x = (int)hole.X; x < hole.Right; x += 2) part.Add(pixels[(y * W + x) * 4 + 1]); return [.. part]; }
        static int Different(byte[] a, byte[] b) => a.Zip(b).Count(p => Math.Abs(p.First - p.Second) > 60);
        // La frase di prova della riga: seconda riga di scritte, senza il nome che è diverso. Il fondo dipende da quale riga è evidenziata, quindi contano solo i punti chiari.
        byte[] Cell(string family)
        {
            Send(0x200, new(Client().Width / 2, 200)); Step(); Hover(family);
            var cell = ui.Seen!["font " + family]; var pixels = _app.Gpu.Read(_target); var part = new List<byte>();
            for (int y = (int)(cell.Y + 31 * ui.S); y < cell.Y + 50 * ui.S; y++) for (int x = (int)cell.X + 6; x < cell.X + cell.W * .7f; x++) part.Add(pixels[(y * W + x) * 4 + 1]);
            return [.. part];
        }
    }
}
