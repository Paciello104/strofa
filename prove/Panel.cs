using System.Diagnostics;
using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Studio;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Usa il pannello vero come farebbe una persona: preme pulsanti, trascina cursori e controlla che cosa cambia nel programma.
/// La finestra resta nascosta e i dati stanno in una cartella temporanea.
/// </summary>
sealed unsafe partial class Panel : IDisposable
{
    const int W = 1600, H = 960;
    readonly string _folder, _photos;
    readonly App _app;
    readonly StudioWindow _studio;
    readonly Texture _target;
    readonly Checks _checks = new();

    bool _keep;                                           // chiudendo, i dati restano per una seconda apertura

    /// <param name="folder">Una cartella già usata: il programma riparte da ciò che vi ha lasciato.</param>
    Panel(string photos, string? folder = null)
    {
        Directory.CreateDirectory(photos);
        _photos = photos;
        _folder = folder ?? Path.Combine(Path.GetTempPath(), "strofa-prove-p" + Environment.ProcessId);
        var store = new Store(_folder);
        // Con STROFA_DA si parte dalla copia di impostazioni vere invece che da un programma mai usato.
        var start = folder == null && Environment.GetEnvironmentVariable("STROFA_DA") is { Length: > 0 } from ? Given(from) : new Settings { Mode = GenerationMode.Hybrid };
        (start.Spotify, start.OnlineLyrics, start.Studio) = (false, false, new() { Visible = false });
        if (folder == null) store.Save(start);
        _app = new App(store, []);
        _app.SetStudio(true, hidden: true);
        _studio = _app.Studio!;
        _studio.Ui.Seen = [];
        _target = _app.Gpu.CreateTexture(W, H, Format.Bgra8);
        Fit(W, H);
        Step();
    }

    Settings Given(string file)
    {
        Directory.CreateDirectory(_folder);
        File.Copy(file, Path.Combine(_folder, "impostazioni.json"), true);
        return new Store(_folder).LoadSettings();
    }

    /// <summary>Porta la finestra alla misura interna voluta: fuori ci sono i bordi.</summary>
    void Fit(int w, int h, float scale = 1)
    {
        _studio.Pretend = scale;                          // prima della misura: la finestra più piccola consentita dipende dall'ingrandimento
        var (place, _) = _studio.Place;
        var inner = Client();
        Win32.SetWindowPos(_studio.Handle, 0, 0, 0, w + place.Width - inner.Width, h + place.Height - inner.Height, 0x16);
        _studio.Resize();
    }

    Rect Client() { Rect r; Win32.GetClientRect(_studio.Handle, &r); return r; }

    /// <param name="part">Le parti non dipendono l'una dall'altra e si possono provare insieme; 0 le fa tutte.</param>
    public static int Run(string audio, string photos, int part)
    {
        var parts = new Action<Panel>[] { p => { p.Script(audio); p.Cost(); }, p => p.Scene(audio), p => p.Songs(audio), p => p.Safety(audio), p => p.Tapping(audio), p => p.Resting(audio), p => p.Menus(audio), p => p.Faults(audio), p => p.Net(audio), p => p.Colours(audio), p => p.Lettering(audio), p => p.Views(audio), p => p.Moves(audio), p => p.Monitors(audio), p => p.Hands(audio), p => p.Review(audio),
            p => p.Knobs(audio, 1), p => p.Knobs(audio, 2), p => p.Knobs(audio, 3), p => p.Knobs(audio, EditLevel.Song), p => p.Knobs(audio, EditLevel.Scene), p => p.Knobs(audio, EditLevel.Line), p => p.Knobs(audio, EditLevel.Word), p => p.Knobs(audio, EditLevel.Global),
            p => p.Paints(audio), p => p.Bars(audio), p => p.Wall(audio), p => p.Language(audio), p => p.Written(), p => p.OverlayPage(audio),
            p => p.Acting(audio, 0), p => p.Acting(audio, 1), p => p.Acting(audio, 2), p => p.Acting(audio, 3), p => p.Acting(audio, 4), p => p.Acting(audio, 5), p => p.Acting(audio, 6), p => p.Acting(audio, 7), p => p.Acting(audio, 8), p => p.Acting(audio, 9),
            p => p.Smoothness(audio, 0), p => p.Smoothness(audio, 1), p => p.Smoothness(audio, 2), p => p.Smoothness(audio, 3), p => p.Journey(audio), p => p.Paper(audio),
            p => p.Knobs(audio, 4), p => p.Knobs(audio, 5), p => p.Acting(audio, 10), p => p.Acting(audio, 11), p => p.Tidy(audio), p => p.Fits(audio, 1243, 794, 1), p => p.Fits(audio, 880, 560, 1), p => p.Fits(audio, 1100, 700, 1.25f), p => p.Fits(audio, 1320, 840, 1.5f), p => p.Fits(audio, 2560, 1377, 1.25f), p => p.Presets(audio), p => p.Walk(audio), p => p.Late(audio), p => p.Automatic(audio) };
        int failed = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            if (part != 0 && part != i + 1) continue;
            using var panel = new Panel(photos);
            parts[i](panel);
            failed += panel._checks.Result();
        }
        return failed;
    }

    // ------------------------------------------------------------ mani

    bool _moving;
    void Step(double seconds = 0)
    {
        double until = Qpc.Now + seconds;
        // Le prove guardano l'arrivo, non il percorso: scorrimenti e dissolvenze hanno la loro prova a parte.
        _studio.Ui.Calm = !_moving;
        do
        {
            _app.Tick();
            double now = Qpc.Now;
            _studio.Next(now, _app.TimeAt(now), _app.Source?.Playing == true, _app.Source?.Playing == true);
            if (seconds > 0) Thread.Sleep(10);
        } while (Qpc.Now < until);
        _studio.Ui.Seen!.Clear();
        _studio.Dirty = true;
        _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target);
    }

    void Send(uint message, Vector2 at) => _studio.Input(message, 0, (nint)((int)at.Y << 16 | (int)at.X & 0xFFFF));

    /// <summary>Un comando, ovunque sia nella colonna: se non si vede, la si scorre dall'alto come farebbe una persona.</summary>
    Box? Look(string label)
    {
        if (_studio.Ui.Seen!.TryGetValue(label, out var box)) return box;
        Top();
        for (int i = 0; i < 40; i++)
        {
            if (_studio.Ui.Seen.TryGetValue(label, out box)) return box;
            Wheel(-3);
        }
        _checks.That(false, $"nel pannello non c'è \"{label}\"");
        return null;
    }

    /// <summary>Va in una vista come farebbe una persona: prima la destinazione in alto, poi la scheda o la pagina.</summary>
    void Section(string name)
    {
        string tab = name switch { "Stile" or "Testo" or "Colori" or "Copertina" or "Sfondo" or "Effetti" => "Personalizza", "Brani" or "Preset" => "Libreria", "Personalizza" or "Editor avanzato" or "Libreria" or "Impostazioni" => name, _ => "Impostazioni" };
        // Dal pannello iniziale si passa per le sue voci; l'editor è una scheda di Personalizza.
        if (_studio.Section == Studio.Section.Start) Click(tab is "Libreria" or "Impostazioni" ? tab : "Personalizza aspetto");
        Pick(tab, Role.Tab);
        if (tab != name) Pick(name, tab == "Libreria" ? Role.Radio : Role.Tab);
    }

    /// <summary>Preme un controllo di cui si sanno nome e ruolo: lo stesso nome può comparire anche altrove.</summary>
    void Pick(string name, int role)
    {
        if (_studio.Ui.Nodes.Find(n => n.Name == name && n.Role == role) is { Name: not null, Box.W: > 0 } node) Press(new(node.Box.X + node.Box.W / 2, node.Box.Y + node.Box.H / 2));
        else _checks.That(false, $"nel pannello non c'è il controllo \"{name}\"");
    }

    /// <summary>Apre un gruppo di regolazioni, se è chiuso.</summary>
    void Unfold(string title)
    {
        if (Look(title) == null) return;
        if (_studio.Ui.Nodes.Find(n => n.Name == title && n.Role == Role.Button) is { Name: not null, On: false } fold) Press(new(fold.Box.X + fold.Box.W / 2, fold.Box.Y + fold.Box.H / 2));
    }

    /// <summary>Se una scritta c'è, in qualunque punto della colonna.</summary>
    bool Exists(string label)
    {
        Wheel(200);
        for (int i = 0; i < 40; i++) { if (Has(label)) return true; Wheel(-3); }
        return false;
    }

    /// <summary>Torna in cima alla colonna e aspetta che ci sia arrivata: lo scorrimento è morbido.</summary>
    void Top()
    {
        Wheel(200);
        for (int i = 0; i < 60; i++) { float before = _studio.Ui.Offsets.Sum(); Step(); if (_studio.Ui.Offsets.Sum() == before) return; }
    }

    void Wheel(int steps)
    {
        int* zero = stackalloc int[2];
        Win32.ScreenToClient(_studio.Handle, zero);
        _studio.Input(0x20A, steps * 120 << 16, (nint)((Client().Height / 2 - zero[1]) << 16 | ((_studio.Section == Studio.Section.Settings ? Client().Width * 3 / 10 : Client().Width - 120) - zero[0]) & 0xFFFF));
        Step();
    }

    void Click(string label, Vector2? shift = null)
    {
        if (Look(label) is not { } box) return;
        Press(new Vector2(box.X + box.W / 2, box.Y + box.H / 2) + (shift ?? default));
    }

    void Press(Vector2 at) { Send(0x200, at); Send(0x201, at); Send(0x202, at); Step(); }

    void Drag(Vector2 from, Vector2 to)
    {
        Send(0x200, from); Send(0x201, from);
        for (int i = 1; i <= 6; i++) { Send(0x200, Vector2.Lerp(from, to, i / 6f)); Step(); }
        Send(0x202, to); Step();
    }

    /// <summary>Porta un cursore a una frazione della sua corsa.</summary>
    void Slide(string label, float to)
    {
        // Il cursore sta subito sotto la sua etichetta.
        if (Look(label) is not { } title) return;
        Box[] Bars() => [.. _studio.Ui.Seen!.Where(s => s.Key.StartsWith("cursore ")).Select(s => s.Value).Where(b => b.Y >= title.Y && b.Y < title.Y + 40 * _studio.Ui.S)];
        // L'etichetta è l'ultima cosa in vista e il cursore è appena sotto: si scorre ancora un poco.
        for (int i = 0; i < 3 && Bars().Length == 0; i++) { Wheel(-1); if (!_studio.Ui.Seen!.TryGetValue(label, out var now)) return; title = now; }
        var bar = Bars()[0];
        Drag(Knob(bar), new(bar.X + bar.W * to, bar.Y + bar.H / 2));
    }

    /// <summary>Il centro del pomello che sta su una barra: si prende da lì, come fa una persona.</summary>
    Vector2 Knob(Box bar) => _studio.Ui.Seen!.Where(s => s.Key.StartsWith("pomello ") && Math.Abs(s.Value.Y + s.Value.H / 2 - bar.Y - bar.H / 2) < 1).Select(s => new Vector2(s.Value.X + s.Value.W / 2, s.Value.Y + s.Value.H / 2)).First();

    void Key(int key) { _studio.Input(0x100, key, 0); Step(); }
    void Type(string text) { foreach (char c in text) _studio.Input(0x102, c, 0); Step(); }
    (int W, int H) _photoSize;                            // se c'è, si fotografa la finestra alla sua misura
    void Shot(string name) { if (_photoSize.W > 0) Png.Write(Path.Combine(_photos, name + ".png"), Now(out int w, out int h), w, h); else Whole_(name); }
    void Whole_(string name) => Png.Write(Path.Combine(_photos, name + ".png"), _app.Gpu.Read(_target), W, H);
    bool Has(string label) => _studio.Ui.Seen!.ContainsKey(label);

    // ------------------------------------------------------------ copione

    void Script(string audio)
    {
        Step(.3);
        _checks.That(Client() is { Width: W, Height: H }, $"finestra {Client().Width}x{Client().Height}");
        Shot("p01-esempio");
        _checks.That(_studio.Section == Studio.Section.Start && _studio.Current == null && !_studio.Previewing && Has("In attesa di musica") | Has("Collegamento con Spotify spento"), "All'apertura c'è il pannello neutro: nessun brano, nessuna anteprima");
        Click("Personalizza aspetto");
        _checks.That(Has("Nessun brano in ascolto") && _studio.Current == null, "Senza musica Personalizza lo dice, e non inventa un brano");
        Click("Usa un esempio");
        _checks.That(Has("Brano di esempio  ·  Testo originale di Strofa") && _studio.Previewing, "L'esempio originale compare solo quando lo si chiede");

        _app.OpenAudio(audio);
        Step(1.2);
        var song = _app.Song!;
        _checks.That(song != null && song.Lyrics.Lines.Length > 10, $"File audio aperto, {song?.Lyrics.Lines.Length} frasi");
        Shot("p02-personalizza");
        string detail = Params.In(Params.Type).First(p => p.Advanced).Label;
        Section("Testo");
        _checks.That(!Exists(detail), $"In Personalizza le regolazioni di dettaglio non ci sono ({detail})");
        Section("Editor avanzato");
        _app.Player.Seek(song!.Lyrics.Lines[2].Start + .2);
        Step(.4);
        _checks.That(song.Lyrics.Lines[2].Words.Count(w => Has(w.Text)) >= 3, "Durante l'ascolto la riga delle parole segue la frase in corso");
        // Le prove che seguono lavorano sulla prima frase.
        _app.Player.Seek(song.Lyrics.Lines[0].Start + .2);
        Step(.4);
        _app.Player.Seek(1);
        Step(.3);

        Section("Stile");
        string first = Look();
        Click("Prova un altro aspetto");
        _checks.That(Look() != first, "Prova un altro aspetto: cambia");
        Click("Annulla (Ctrl+Z)");
        _checks.That(Look() == first, "Annulla: torna l'aspetto di prima");
        Unfold("Versioni di questo brano");
        Click("Nuova versione");
        _checks.That(song.Profile.Variants.Count == 2 && song.Profile.Current == 1, "Nuova versione creata e attiva");
        Click("Originale");
        _checks.That(song.Profile.Current == 0, "Si torna alla versione originale con un clic");

        Section("Preset");
        Shot("p03-libreria");
        Click("Neon");
        _checks.That(song.Show.StyleName == "Neon" && song.Active.Style == "Neon", "Preset applicato al brano");
        Click("Nome del preset");
        Type("Prova mia");
        Click("Crea preset");
        _checks.That(StyleLibrary.Find("Prova mia") is { Custom: true }, "Preset personale salvato dal pannello");
        Step();
        Wheel(200);
        _checks.That(Has("Prova mia") && Has("I tuoi preset"), "Il preset personale compare nella libreria, tra i propri");

        Section("Editor avanzato");
        Shot("p04-editor-brano");
        _checks.That(Exists(detail) && Exists("Sfumatura nel testo"), "Nell'editor avanzato le regolazioni ci sono tutte");
        Slide("Sfumatura nel testo", .9f);
        _checks.That(song.Active.Look.Has(P.Gradient) && song.Show.Base[P.Gradient] > .8f, $"Cursore trascinato: sfumatura {song.Show.Base[P.Gradient]:0.00}");
        int steps = 0;
        while (song.CanUndo && song.Active.Look.Has(P.Gradient) && steps < 20) { song.Undo(); steps++; }
        _checks.That(steps == 1, "Un trascinamento intero è un solo passo da annullare");
        Step();

        Click("Cerca una regolazione");
        Type("bagliore");
        _checks.That(Has("Bagliore") && !Has("Fondo"), "Ricerca di una regolazione");
        for (int i = 0; i < 8; i++) _studio.Input(0x102, '\b', 0);
        Step();

        _app.TogglePlay(); Step(.1);
        Click("Frase");
        Step(.2);
        Shot("p05-editor-frase");
        var before = song.Active.Lines.Count;
        Slide("Scala", .75f);
        _checks.That(song.Active.Lines.Count == before + 1 && song.Active.Lines.First().Value.Has(P.Scale), "Frase: scala cambiata solo per quella frase");
        Slide("Scala", .25f);
        Click("Parola");
        var word = song.Lyrics.Lines[song.Active.Lines.First().Key].Words[1].Text;
        Click(word);
        Slide("Rotazione", .55f);
        _checks.That(song.Active.Words.Count == 1 && song.Active.Words.First().Value.Has(P.Turn), $"Parola: ruotata solo \"{word}\"");
        // La frase si ripete: si aspetta il momento in cui la parola è dentro il quadro, poi la si trascina nell'anteprima.
        Box? place = null;
        for (int i = 0; i < 160 && place == null; i++) { Step(.04); if (_studio.WordBox(1) is { } seen && _studio.Hole.Has(new(seen.X + seen.W / 2, seen.Y + seen.H / 2))) place = seen; }
        Shot("p06-editor-parola");
        _checks.That(place != null, "La parola scelta ha una posizione nell'anteprima");
        if (place is { } at)
        {
            var from = new Vector2(at.X + at.W / 2, at.Y + at.H / 2);
            Drag(from, from + new Vector2(80, -60));
            var moved = song.Active.Words.First().Value;
            _checks.That(moved.Has(P.MoveX) && Math.Abs(moved.Values[Name(P.MoveX)] - 80f / _studio.Hole.W) < .02f && moved.Values[Name(P.MoveY)] < 0, $"Parola trascinata nell'anteprima: {moved.Values.GetValueOrDefault(Name(P.MoveX)) * 100:0.0}% a destra");
        }
        Click("Scegli il colore");
        Shot("p06b-colore");
        if (_studio.Ui.Nodes.Find(n => n.Name == "Saturazione e luminosità") is { Name: not null } square) Press(new(square.Box.X + square.Box.W * .8f, square.Box.Y + square.Box.H * .2f));
        _checks.That(song.Active.Words.First().Value.Has(P.Text), $"Colore scelto dal selettore: {(int)song.Active.Words.First().Value.Values.GetValueOrDefault(Name(P.Text)):X6}");
        Press(new(700, 900));
        Click("Automatico"); Shot("p06c-elenco"); Press(new(700, 900));

        Click("Brano");
        Click("Aggiungi un punto chiave in questo istante");
        _checks.That(song.Active.Keys.Count == 1, "Punto chiave creato");
        Shot("p07-punto-chiave");
        double keyAt = song.Active.Keys[0].Time;
        var lanes = _studio.Lanes; float x = _studio.X(keyAt), y = lanes.Bottom - 20;
        for (float probe = lanes.Bottom - 6; probe > lanes.Y && Math.Abs(song.Active.Keys[0].Time - keyAt) < .01; probe -= 8) Drag(new(x, probe), new(x + 60, probe));
        _checks.That(song.Active.Keys[0].Time > keyAt + .5, $"Punto chiave trascinato da {keyAt:0.00} a {song.Active.Keys[0].Time:0.00} s");
        Key(0x2E);
        _checks.That(song.Active.Keys.Count == 0, "Punto chiave eliminato con Canc");

        Click("Testo e tempi");
        Shot("p08-tempi");
        double start = song.Lyrics.Lines[Line()].Start;
        Click("+100 ms");
        _checks.That(Math.Abs(song.Lyrics.Lines[Line()].Start - start - .1) < 1e-6, "Tempi: frase spostata di 100 ms");
        _checks.That(song.Lyrics.Lines[Line()].Words.All(w => w.Start >= song.Lyrics.Lines[Line()].Start - 1e-9), "Tempi: le parole seguono la frase");
        Click("Annulla (Ctrl+Z)");
        _checks.That(Math.Abs(song.Lyrics.Lines[Line()].Start - start) < 1e-9, "Tempi: annullati");

        var line = song.Lyrics.Lines[Line()];
        double edge = line.Words[1].End;
        if (_studio.Ui.Seen!.TryGetValue(line.Words[1].Text, out var chip))
        {
            float right = _studio.X(edge) - 4;
            Drag(new(right, chip.Y + chip.H / 2), new(right + 12, chip.Y + chip.H / 2));
            _checks.That(song.Lyrics.Lines[Line()].Words[1].End > edge + .1 && song.LyricsEdited, $"Tempi: fine di una parola trascinata di {(song.Lyrics.Lines[Line()].Words[1].End - edge) * 1000:0} ms");
            Click("Annulla (Ctrl+Z)");
        }
        else _checks.That(false, "parola non trovata nella fascia dei tempi");

        Click("Rifai i tempi ascoltando");
        Step(.3); Key(0x0D); Step(.4); Key(0x0D); Step(.4);
        Shot("p09-batti-il-tempo");
        double gap = Tapped();
        _checks.That(gap is > .35 and < .6, $"Battere il tempo: due pressioni a {gap * 1000:0} ms");
        Key(0x1B);
        _checks.That(Math.Abs(song.Lyrics.Lines[0].Start - 11.429) < .001, "Esc: i tempi di prima restano");

        Section("Overlay"); Shot("p12-overlay");
        Section("OBS"); Click("9:16");
        _checks.That(_app.Settings.Obs is { Width: 1080, Height: 1920 }, "OBS: formato verticale");
        Shot("p13-obs");
        Click("16:9");
        Section("Qualità e movimento"); Shot("p14-impostazioni");
        Click("Movimento ridotto");
        _checks.That(_app.Settings.ReducedMotion && song.Show.Base[P.Camera] == 0, "Movimento ridotto: camera ferma subito");
        Click("Movimento ridotto");
        Section("Avanzate"); Shot("p15-diagnostica");

        _app.SaveSong();
        var saved = new Store(_folder).LoadSong(song.Track, _app.Settings);
        _checks.That(saved.Variants.Count == 2 && saved.Active.Lines.Count == 1 && saved.Active.Words.Count == 1, "Tutto salvato nel profilo del brano");

        static string Name(P id) => Params.Of(id).Key;
        string Look() => string.Join(",", Params.All.Select(p => song!.Show.Base[p.Id])) + song!.Show.Base.DisplayFont;
        int Line() => song!.Active.Lines.First().Key;
        double Tapped() => _studio.Taps is { Count: 2 } taps ? taps[1] - taps[0] : 0;
    }

    // ------------------------------------------------------------ copertina, scene pronte, livelli

    float Value(P id) => _studio.Song.Show.Base[id];
    int Pick(P id) => _studio.Song.Show.Base.Pick(id);
    /// <summary>Tutto ciò che decide l'aspetto del testo, copertina e sfondo esclusi.</summary>
    string TextLook() => string.Join(",", Params.All.Where(p => p.Group is not (Params.Prop or Params.Backdrop or Params.Motes or Params.Atmosphere)).Select(p => Value(p.Id))) + _studio.Song.Show.Base.DisplayFont;

    void Scene(string audio)
    {
        // Qui si contano i livelli aggiunti a mano: quelli casuali di ogni ascolto si provano con "casuali".
        _app.SetLooks(LookChoice.Fixed);
        _app.OpenAudio(audio);
        Step(1);
        var song = _studio.Song;
        _app.Player.Seek(song.Lyrics.Lines[4].Start + .8);
        Step(.3);

        Section("Copertina");
        if (Pick(P.Prop) > 0) Click("Mostra la copertina");
        string text = TextLook();
        Click("Mostra la copertina");
        _checks.That(Pick(P.Prop) == Params.Sleeve && TextLook() == text, "Copertina accesa con un clic, il testo non cambia stile");
        Step(.6);
        Shot("p20-copertina");
        var cover = _studio.CoverPlace;
        _checks.That(cover != null, "La copertina ha una posizione nell'anteprima");
        if (cover != null)
        {
            Vector2 At() => new Vector2(_studio.Hole.X, _studio.Hole.Y) + _studio.CoverPlace!.Value.Center;
            float x = Value(P.PropX), y = Value(P.PropY), size = Value(P.PropSize);
            var from = At();
            Drag(from, from + new Vector2(60, -40));
            _checks.That(Math.Abs(Value(P.PropX) - x - 60 / _studio.Hole.W) < .012f && Math.Abs(Value(P.PropY) - y + 40 / _studio.Hole.H) < .012f && Vector2.Distance(At(), from + new Vector2(60, -40)) < 8, $"Copertina trascinata: la segue nell'anteprima, scarto {Vector2.Distance(At(), from + new Vector2(60, -40)):0.0} px");
            var half = _studio.CoverPlace!.Value.Half;
            var corner = At() + half + new Vector2(6);
            Drag(corner, corner + new Vector2(40));
            _checks.That(Value(P.PropSize) > size * 1.1f, $"Copertina ingrandita dall'angolo: da {size:0.00} a {Value(P.PropSize):0.00}");
            half = _studio.CoverPlace!.Value.Half;
            var knob = At() + new Vector2(0, -half.Y - 25);
            Drag(knob, At() + new Vector2(half.Y, -half.Y));
            _checks.That(Math.Abs(Value(P.PropTurn) - 45) < 4, $"Copertina ruotata dal cerchio: {Value(P.PropTurn):0} gradi");
            Shot("p21-copertina-ruotata");
            int steps = 0;
            while (Value(P.PropTurn) != 0 && steps < 5) { Click("Annulla (Ctrl+Z)"); steps++; }
            Click("Annulla (Ctrl+Z)"); Click("Annulla (Ctrl+Z)");
            _checks.That(steps == 1 && Value(P.PropX) == x && Value(P.PropSize) == size, "Ogni trascinamento è un solo passo da annullare");
        }
        Section("Copertina"); OpenFolds();
        foreach (var (label, id, to) in new[] { ("Opacità", P.PropOpacity, .5f), ("Angoli", P.PropRound, .8f), ("Ombra", P.PropShadow, .9f), ("Riflesso", P.PropMirror, .7f), ("Bagliore", P.PropGlow, .7f), ("Distanza dal testo", P.PropGap, .8f) })
        {
            var param = Params.Of(id);
            Slide(param.Label, to);
            _checks.That(Math.Abs(Value(id) - (param.Min + (param.Max - param.Min) * to)) < (param.Max - param.Min) * .02f, $"Copertina, {param.Label.ToLowerInvariant()}: {Value(id):0.00}");
        }
        Shot("p22-copertina-regolata");
        Choose(P.Prop, "Vinile"); _checks.That(Pick(P.Prop) == 1 || Params.Of(P.Prop).Options![Pick(P.Prop)].StartsWith("Vinile"), "Copertina: formato vinile");
        Shot("p23-vinile");
        Click("Mostra la copertina");
        _checks.That(Pick(P.Prop) == 0 && TextLook() == text, "Copertina spenta: il testo torna dov'era, stile intatto");

        Section("Stile");
        Click("Foto e brano"); Step(.3);
        _checks.That(Pick(P.Template) == Templates.Photo && Pick(P.Backdrop) == Params.BackImage && Pick(P.Prop) == Params.Sleeve, "Scena «Foto e brano» dal pannello");
        Shot("p24-foto-e-brano");
        Click("Elenco"); Step(.3);
        _checks.That(Pick(P.Template) == Templates.List && song.Show.Lists, "Scena «Elenco» dal pannello");
        Shot("p25-elenco");
        Click("Come lo stile");
        _checks.That(Pick(P.Template) == 0 && Pick(P.Prop) == 0, "Scena «Come lo stile»: torna quella di prima");

        Section("Sfondo"); Shot("p26-sfondo");
        Section("Effetti");
        text = TextLook();
        Add("Atmosfera  ·  Pioggia"); Add("Atmosfera  ·  Nebbia"); Add("Luce  ·  Raggi di luce"); Add("Particelle  ·  Lucciole");
        _checks.That(song.Show.Base.Effects.Select(e => e.Kind).SequenceEqual(["rain", "fog", "shafts", "fireflies"]) && TextLook() == text, "Quattro effetti sovrapposti dal pannello, il testo non cambia stile");
        Click("Regola: Lucciole");
        Click("Regola: Pioggia");
        foreach (var (label, value, to, min, max) in new (string, Func<Effect, float>, float, float, float)[] { ("Intensità", e => e.Amount, .8f, 0, 2), ("Densità", e => e.Density, .9f, 0, 1), ("Velocità", e => e.Speed, .5f, 0, 3), ("Direzione", e => e.Angle, .55f, -180, 180), ("Dimensione", e => e.Size, .4f, .3f, 3), ("Opacità", e => e.Opacity, .7f, 0, 1), ("Profondità", e => e.Depth, .9f, 0, 1) })
        {
            Slide(label, to);
            float now = value(song.Active.Look.Effects![0]);
            _checks.That(Math.Abs(now - (min + (max - min) * to)) < (max - min) * .02f, $"Pioggia, {label.ToLowerInvariant()}: {now:0.00}");
        }
        Click("Davanti al testo");
        _checks.That(song.Active.Look.Effects![0].Front, "Pioggia davanti al testo");
        Step(.5);
        Shot("p27-livelli");
        Click("Più vicino: Pioggia");
        _checks.That(song.Active.Look.Effects![1].Kind == "rain", "Livelli riordinati");
        Click("Spegni: Nebbia");
        _checks.That(song.Show.Base.Effects.Length == 3 && song.Active.Look.Effects!.Count == 4, "Livello spento: non si disegna, le sue regolazioni restano");
        Click("Togli: Raggi di luce");
        _checks.That(song.Active.Look.Effects!.Count == 3, "Livello tolto");
        Click("Annulla (Ctrl+Z)");
        _checks.That(song.Active.Look.Effects!.Count == 4, "Livello tolto per sbaglio: torna con Annulla");
        Section("Sfondo"); Choose(P.Backdrop, "Mare");
        _checks.That(Pick(P.Backdrop) == 10, "Ambiente animato scelto dal pannello: " + Params.Of(P.Backdrop).Options![Pick(P.Backdrop)]);
        Step(.4); Shot("p28-ambiente");
        Section("Effetti");
        Unfold(Params.Title(Params.Waves));
        _checks.That(!Waves.On(song.Show.Base, true) && !Has("Reazione al suono"), "Barra audio: in un brano con il testo parte spenta");
        Choose(P.WaveWhen, "Accesa");
        _checks.That(Waves.On(song.Show.Base, true) && Pick(P.Wave) == 3, "Barra audio: accesa per questo brano, a barre");
        OpenFolds();
        Choose(P.Wave, "Linee");
        _checks.That(Pick(P.Wave) == 2, "Barra audio: forma scelta dal pannello");
        foreach (var (label, id, to) in new[] { ("Reazione al suono", P.WaveForce, .7f), ("Altezza", P.WaveSize, .6f), ("Posizione verticale", P.WaveY, .55f) })
        {
            var param = Params.Of(id);
            Slide(label, to);
            _checks.That(Math.Abs(Value(id) - (param.Min + (param.Max - param.Min) * to)) < (param.Max - param.Min) * .02f, $"Barra audio, {label.ToLowerInvariant()}: {Value(id):0.00}");
        }
        _app.TogglePlay(); Step(.1);
        _checks.That(!Has("Guarda la barra"), "Barra audio accesa: si vede sempre, quindi non serve cercare una pausa");
        Choose(P.WaveWhen, "Solo senza voce");
        Click("Guarda la barra"); Step(1.4);
        var silence = song.Show.Silence(_studio.PreviewTime);
        _checks.That(_studio.PreviewTime > silence.From + 1 && _studio.PreviewTime < silence.To && song.Lyrics.Lines.All(l => _studio.PreviewTime < l.Start || _studio.PreviewTime > l.Words[^1].End), $"Anteprima portata in una parte senza voce: {_studio.PreviewTime:0.0} s, tra {silence.From:0.0} e {silence.To:0.0}");
        Shot("p28b-onde");
        Click("Segui il brano"); _app.TogglePlay(); Step(.2);
        _checks.That(Math.Abs(_studio.PreviewTime - _app.TimeAt(Qpc.Now)) < .1, "«Segui il brano» torna alla musica");
        Section("Stile"); Unfold("Mostra o nascondi");
        Click("Solo il testo");
        _checks.That(!Waves.On(song.Show.Base, true) && song.Active.Hidden.Count == Params.Layers.Length - 1 && Pick(P.Motes) == 0 && song.Show.Base.Effects.Length == 0, "Solo il testo: nascosti gli altri livelli");
        Click("Annulla (Ctrl+Z)");
        Section("Effetti"); Click("Tutti i brani"); Add("Particelle  ·  Bolle");
        _checks.That(_app.Settings.Global.Effects is [{ Kind: "bubbles" }] && song.Show.Base.Effects.Length == 3, "Effetto per tutti i brani: questo, che ha i suoi, non cambia");
        Click("Annulla (Ctrl+Z)"); Click("Questo brano");
        _checks.That(_app.Settings.Global.Effects == null, "Annullato anche per tutti i brani");
    }

    /// <summary>Apre un elenco a discesa e sceglie una voce, scorrendolo se serve.</summary>
    void Add(string option) { Click("Aggiungi un effetto…"); FromList(option); }

    /// <summary>Le schede della sezione Overlay.</summary>
    static readonly string[] OverCards = ["Stile", "Contenuto", "Testo", "Fondo", "Effetti", "Altro"];

    void Choose(P id, string option)
    {
        var param = Params.Of(id);
        // Il menu mostra il valore attuale, alla destra dell'etichetta. Si parte dall'alto: più sotto può esserci un'altra voce con lo stesso nome.
        Wheel(200);
        if (Look(param.Label) is not { } label) return;
        string wanted = param.Options!.First(o => o.StartsWith(option));
        // Due voci, spento e acceso, sono un interruttore; tre voci corte stanno affiancate sotto l'etichetta; le altre sono in un menu alla sua destra.
        if (StudioWindow.Flips(param)) { if (_studio.Ui.Nodes.Find(n => n.Role == Role.Check && n.Name == param.Label) is { Name: not null } flip && flip.On != (wanted == param.Options![1])) Press(new(label.X + label.W / 2, label.Y + label.H / 2)); return; }
        if (_studio.Spreads(param)) { if (_studio.Ui.Nodes.Find(n => n.Role == Role.Radio && n.Name == wanted && n.Box.Y > label.Y && n.Box.Y < label.Y + 60 * _studio.Ui.S) is { Name: not null } cell) Press(new(cell.Box.X + cell.Box.W / 2, cell.Box.Y + cell.Box.H / 2)); return; }
        Press(new(label.X + label.W * 1.6f, label.Y + label.H / 2));
        FromList(wanted);
    }

    void FromList(string option)
    {
        for (int i = 0; i < 30 && !Has(option); i++) Wheel(-1);
        if (_studio.Ui.Seen!.TryGetValue(option, out var box)) Press(new(box.X + 20, box.Y + box.H / 2)); else { _checks.That(false, $"nell'elenco non c'è \"{option}\""); Shot("x-elenco"); }
    }

    // ------------------------------------------------------------ menu a comparsa

    /// <summary>
    /// Apre ogni menu e ogni selettore di colore di ogni sezione, come farebbe una persona: deve comparire per intero dentro la finestra, con le sue voci,
    /// senza coprire il comando che l'ha aperto. Si ripete con la finestra più piccola consentita e con altri ingrandimenti.
    /// </summary>
    void Menus(string audio)
    {
        _app.OpenAudio(audio); Step(1.2);
        _app.TogglePlay(); Step(.7);
        foreach (var (w, h, scale, name) in new[] { (W, H, 1f, "finestra normale"), (880, 560, 1f, "finestra più piccola"), (W, H, 1.25f, "ingrandimento 125%") })
        {
            Fit(w, h, scale); Step();
            var bad = new List<string>();
            int lists = 0, colors = 0;
            Section("Copertina"); if (Pick(P.Prop) == 0) Click("Mostra la copertina");
            foreach (var section in new[] { "Stile", "Testo", "Colori", "Copertina", "Sfondo", "Effetti" })
                foreach (var scope in new[] { "Tutti i brani", "Questo brano" }) { Section(section); Pick(scope, Role.Radio); Try($"{section}, {scope}"); }
            Section("Overlay"); Pick("Stile", Role.Tab); Pick("Questo brano", Role.Radio);
            foreach (var card in OverCards) { Pick(card, Role.Tab); Try("Overlay, " + card); }
            foreach (var section in new[] { "OBS", "Musica e testi", "Brani e salvataggio", "Qualità e movimento", "Rete locale" }) { Section(section); Try(section); }
            Section("Editor avanzato");
            foreach (var level in new[] { "Tutti", "Brano", "Scena", "Frase", "Parola" }) { Pick(level, Role.Radio); Try("Editor " + level); }
            void Try(string where) { var (l, c) = OpenAll(where, bad); (lists, colors) = (lists + l, colors + c); }
            _checks.That(bad.Count == 0 && lists > 60 && colors > 15, $"Menu, {name}: {lists} elenchi e {colors} selettori di colore, tutti aperti e leggibili" + (bad.Count > 0 ? $"; {bad.Count} NO: " + string.Join(" | ", bad.Take(6)) : ""));
        }
        Fit(W, H); Step();

        // I font: scelti davvero, uno diverso per ogni riga.
        Section("Editor avanzato"); Pick("Brano", Role.Radio);
        var families = _app.Text.Families();
        _checks.That(families.Length > 20, $"Font installati letti da Windows: {families.Length}");
        var song = _app.Song!;
        foreach (var (key, label, family) in new[] { ("text", "Font del testo", "Georgia"), ("display", "Font delle parole grandi", "Impact"), ("voice", "Font della voce", "Verdana") })
        {
            if (Look(label) is not { } row) { Shot("x-font"); continue; }
            string now = Font(key);
            Press(new(row.X + row.W * 1.5f, row.Y + row.H / 2));
            _checks.That(_studio.Ui.Popup is { } open && open.H > 200 * _studio.Ui.S && Has("font " + now), $"{label}: l'elenco si apre sul font attuale, {now}");
            Type(family); FromList("font " + family);
            _checks.That(Font(key) == family && song.Active.Look.Names.ContainsKey(key) && _studio.Ui.Popup == null, $"{label}: scelto {family}, il brano lo usa");
        }
        Step(.3); Shot("p71-font-scelti");
        for (int i = 0; i < 3; i++) Click("Annulla (Ctrl+Z)");
        _checks.That(!song.Active.Look.Names.ContainsKey("text") && !song.Active.Look.Names.ContainsKey("voice"), "Font: annullati uno alla volta");

        // Mani veloci: doppio clic, un menu dopo l'altro, clic fuori.
        Wheel(200);
        Vector2 Menu(P id) => _studio.Ui.Seen!.Where(s => s.Key == "menu " + Ui.Id("p", Params.Of(id).Key, EditLevel.Song)).Select(s => new Vector2(s.Value.X + s.Value.W / 2, s.Value.Y + s.Value.H / 2)).FirstOrDefault();
        for (int i = 0; i < 30 && !(Menu(P.Layout).Y > 0 && Menu(P.Case).Y > 0 && Has("Dimensione")); i++) { Wheel(-1); Step(.1); }
        var first = Menu(P.Case); var second = Menu(P.Layout);
        Send(0x200, first); Send(0x201, first); Send(0x202, first); Send(0x203, first); Send(0x202, first); Step();
        _checks.That(_studio.Ui.Popup != null && Has("Tutto maiuscolo"), "Doppio clic su un menu: resta aperto");
        Press(second);
        _checks.That(_studio.Ui.Popup != null && second.Y > 0 && Has("Editoriale") && !Has("Tutto maiuscolo"), "Da un menu aperto a un altro con un clic solo");
        Press(second);
        _checks.That(_studio.Ui.Popup == null, "Un altro clic sullo stesso menu lo chiude");
        Press(first); float size = Value(P.Size); int steps = song.CanUndo ? 1 : 0;
        if (Look("Dimensione") is { } slider) Press(new(slider.X + slider.W * .9f, slider.Y + slider.H * 1.5f));
        _checks.That(_studio.Ui.Popup == null && Value(P.Size) == size && (song.CanUndo ? 1 : 0) == steps, "Clic fuori: chiude il menu e non tocca il cursore che c'è sotto");
        Press(first);
        _app.OpenAudio(Another(audio, "Altro brano")); Step(.6);
        _checks.That(_studio.Ui.Popup == null, "Cambia il brano: il menu aperto su quello di prima si chiude");

        string Font(string key) { var look = _studio.Song.Show.Base; return (key == "text" ? look.TextFont : key == "display" ? look.DisplayFont : look.VoiceFont).Family; }
    }

    /// <summary>Le scritte che stanno dentro un riquadro.</summary>
    string[] Inside(Box box) => [.. _studio.Ui.Seen!.Where(s => !s.Key.StartsWith("menu ") && box.Has(new(s.Value.X + s.Value.W / 2, s.Value.Y + s.Value.H / 2)) && s.Value.X >= box.X && s.Value.Right <= box.Right).Select(s => s.Key)];

    /// <summary>Scorre la colonna dall'alto in basso e apre tutto ciò che si apre. Restituisce quanti elenchi e quanti selettori di colore ha trovato.</summary>
    (int Lists, int Colors) OpenAll(string where, List<string> bad)
    {
        var client = Client();
        var done = new HashSet<string>();
        int lists = 0, colors = 0;
        Wheel(200);
        for (int still = 0; still < 2;)
        {
            // Un gruppo chiuso si apre, per vedere che cosa contiene.
            while (_studio.Ui.Nodes.Find(n => n.Value == "chiuso" && !n.Name.StartsWith("Regola: ") && n.Box.W > 0) is { Name: not null } fold) Press(new(fold.Box.X + fold.Box.W / 2, fold.Box.Y + fold.Box.H / 2));
            var todo = _studio.Ui.Seen!.Where(s => (s.Key.StartsWith("menu ") || s.Key.StartsWith("colore ")) && !done.Contains(s.Key)).Select(s => (s.Key, s.Value)).ToArray();
            foreach (var (key, opener) in todo)
            {
                done.Add(key);
                bool list = key.StartsWith("menu ");
                if (list) lists++; else colors++;
                Press(new(opener.X + opener.W / 2, opener.Y + opener.H / 2));
                string wrong = "";
                if (_studio.Ui.Popup is not { } open) wrong = "non si apre";
                else if (open.X < 0 || open.Y < 0 || open.Right > client.Width || open.Bottom > client.Height) wrong = "esce dalla finestra";
                else if (list ? Inside(open).Length < 2 : !_studio.Ui.Nodes.Exists(n => n.Name == "Codice del colore")) wrong = "vuoto";
                else if (open.Y < opener.Bottom - 1 && open.Bottom > opener.Y + 1 && open.X < opener.Right - 1 && open.Right > opener.X + 1) wrong = "copre il suo comando";
                if (wrong.Length > 0) bad.Add($"{where}: {string.Join(' ', _studio.Ui.Seen!.Where(s => s.Value.X < opener.X - 40 && Math.Abs(s.Value.Y + s.Value.H / 2 - opener.Y - opener.H / 2) < 6 && s.Value.X > client.Width * .6f).Select(s => s.Key).Take(1))} {wrong}");
                Key(0x1B);
                if (_studio.Ui.Popup != null) { bad.Add($"{where}: Esc non lo chiude"); Press(new(client.Width / 2, client.Height - 8)); }
            }
            float before = _studio.Ui.Seen!.Values.Sum(b => b.Y);
            Wheel(-3);
            still = _studio.Ui.Seen!.Values.Sum(b => b.Y) == before ? still + 1 : 0;
        }
        return (lists, colors);
    }

    // ------------------------------------------------------------ configurazioni salvate, cambio di brano, libreria

    void Songs(string audio)
    {
        string Print() { var look = _studio.Song.Show.Base; return _studio.Song.Show.StyleName + string.Join(",", Params.All.Select(p => look[p.Id])) + look.DisplayFont + string.Join(",", look.Effects.Select(e => e.Kind + e.Angle + e.Density)); }
        void Listen(string path) { _app.OpenAudio(path); Step(.8); }

        string other = Another(audio, "Seconda prova");

        Listen(audio);
        Section("Preset"); Click("Neon");
        Section("Effetti"); Add("Atmosfera  ·  Pioggia");
        Section("Stile");
        Click(StudioWindow.SaveText);
        _checks.That(_app.Song!.Profile.Saved != null && _app.Song.Active.Kept != null && !_app.Song.Drifted, "Pulsante «Salva aspetto per questo brano»");
        Shot("p30-salvata");
        string first = Print(), firstKey = _app.Song.Key;
        Click("Prova un altro aspetto");
        _checks.That(Print() != first, "Un altro aspetto, dopo averne fissato uno");
        Click("Torna all'aspetto fissato");
        _checks.That(Print() == first, "«Torna all'aspetto fissato» riporta la configurazione");

        Listen(other);
        string free = Print(), otherKey = _app.Song!.Key;
        _checks.That(otherKey != firstKey && free != first && _app.Song.Active.Kept == null, "Altro brano: aspetto suo, generato");
        Section("Copertina"); if (Pick(P.Prop) == 0) Click("Mostra la copertina");
        Section("Stile"); Click(StudioWindow.SaveText);
        string second = Print();
        for (int i = 0; i < 3; i++)
        {
            Listen(audio); bool one = Print() == first;
            Listen(other); bool two = Print() == second;
            if (!one || !two || i == 2) { _checks.That(one && two, $"Cambio di brano, {i + 1} volte avanti e indietro: ognuno ritrova la sua configurazione"); break; }
        }

        // Riavvio: un altro programma che legge gli stessi dati.
        using (var again = new Restarted(_folder, audio, other)) _checks.That(again.Is(audio, first) && again.Is(other, second), "Dopo la chiusura e il riavvio entrambi i brani ritrovano la configurazione");

        // Libreria: ricerca, apertura senza ascoltare, copia, eliminazione e ripristino.
        Section("Brani");
        Shot("p31-brani");
        Click("Cerca per titolo, artista o album"); Type("seconda");
        _checks.That(Has("Seconda prova") && !Has("Quasi mattina"), "Libreria: ricerca");
        for (int i = 0; i < 10; i++) _studio.Input(0x102, '\b', 0);
        Step();
        Click("Quasi mattina");
        Step(.5);
        _checks.That(_studio.Opened?.Key == firstKey && _app.Song!.Key == otherKey && Print() == first, "Libreria: la configurazione di un altro brano si apre senza ascoltarlo");
        Shot("p32-aperta");
        // Quello in ascolto si confronta con sé stesso: la neve può esserci già, uscita a caso in questo ascolto.
        string Heard() { var look = _app.Song!.Show.Base; return _app.Song.Show.StyleName + string.Join(",", Params.All.Select(p => look[p.Id])) + look.DisplayFont + string.Join(",", look.Effects.Select(e => e.Kind + e.Angle + e.Density)); }
        string heard = Heard(); bool snowing = _app.Song!.Show.Base.Effects.Any(e => e.Kind == "snow");
        Section("Effetti"); Add("Atmosfera  ·  Neve");
        string changed = Print();
        _checks.That(_studio.Song.Show.Base.Effects.Any(e => e.Kind == "snow") && Heard() == heard, $"Modifica del brano aperto: quello in ascolto non cambia (neve già presente per caso: {(snowing ? "sì" : "no")})");
        Click("Torna al brano in ascolto");
        _checks.That(_studio.Opened == null && Print() == second, "Chiuso: si torna al brano in ascolto");
        Listen(audio);
        _checks.That(Print() == changed, "La modifica fatta dalla libreria c'è al primo ascolto");
        Section("Brani");
        Click("Usa questo aspetto per «Quasi mattina»");
        _checks.That(Print() == second && _app.Song!.Profile.Variants.Count == 2, "Aspetto di un altro brano copiato qui, in una versione nuova");
        Click("Annulla (Ctrl+Z)");
        Click("Elimina le modifiche a Quasi mattina");
        _checks.That(_app.Store.DeletedSongs().Count == 0 && _app.Notice?.Text.StartsWith("Premi ancora per eliminare") == true, "Un solo clic non elimina nulla, e il pannello lo spiega");
        Click("Premi ancora per eliminare le modifiche a Quasi mattina");
        Step(.2);
        var gone = _app.Store.DeletedSongs();
        _checks.That(gone.Count == 1, "Eliminata con il secondo clic");
        Unfold("Eliminati  ·  1"); Click("Ripristina"); Step(.4);
        Listen(other); Listen(audio);
        _checks.That(_app.Store.DeletedSongs().Count == 0 && Print() == changed, "Ripristinata: al prossimo ascolto è quella di prima");

        // Senza salvataggio automatico.
        _app.Settings.AutoSave = false;
        // Il file si confronta con sé stesso: il vento può esserci già, uscito a caso in questo ascolto.
        string disk() => File.ReadAllText(Path.Combine(_folder, "brani", firstKey + ".json"));
        string written = disk();
        Section("Effetti"); Add("Atmosfera  ·  Vento");
        string draft = Print();
        Step(1.2);
        _checks.That(_app.Song!.UnsavedSince > 0 && disk() == written, $"Salvataggio automatico spento: la modifica non arriva su disco da sola (vento già presente per caso: {(written.Contains("wind") ? "sì" : "no")})");
        Listen(other); Listen(audio);
        _checks.That(Print() == draft && _app.Song!.UnsavedSince > 0, "Cambiando brano e tornando la modifica in sospeso c'è ancora");
        Section("Stile");
        Shot("p33-da-salvare");
        Click(StudioWindow.SaveText);
        _checks.That(_app.Song!.UnsavedSince == 0 && File.ReadAllText(Path.Combine(_folder, "brani", firstKey + ".json")).Contains("wind"), "Salvata con il pulsante: ora è su disco");
        _app.Settings.AutoSave = true;

        // Esportazione e importazione, comprese quelle di un brano mai sentito qui.
        var file = Path.Combine(_folder, "esportata.json");
        Store.WriteSong(file, "brano-altrui", _app.Song.Profile);
        _app.OpenAny(file);
        _checks.That(_app.Store.Songs().Exists(s => s.Key == "brano-altrui"), "Configurazione di un altro brano importata trascinando il file");
        int versions = _app.Song.Profile.Variants.Count;
        Store.WriteSong(file, firstKey, _app.Song.Profile);
        _app.OpenAny(file); Step();
        _checks.That(_app.Song.Profile.Variants.Count == versions * 2, "Importata sullo stesso brano: le versioni si aggiungono, nessuna si perde");
        Click("Annulla (Ctrl+Z)");
        Section("Brani"); Shot("p34-libreria-piena");
    }

    // ------------------------------------------------------------ testo sostituito, disco che non risponde

    /// <summary>La stessa musica sintetica con qualche campione diverso: per il programma è un'altra registrazione.</summary>
    string Another(string audio, string title)
    {
        var other = Path.Combine(_folder, $"Strofa (brano di prova) - {title}.wav");
        var bytes = File.ReadAllBytes(audio);
        for (int i = 20000; i < 24000; i += 2) bytes[i] ^= (byte)(title.Length | 1);
        File.WriteAllBytes(other, bytes);
        File.WriteAllText(Path.ChangeExtension(other, ".lrc"), File.ReadAllText(Path.ChangeExtension(audio, ".lrc")).Replace("Quasi mattina", title));
        return other;
    }

    void Safety(string audio)
    {
        string other = Another(audio, "Seconda prova");
        void Listen(string path) { _app.OpenAudio(path); Step(.4); }
        string Blocked(string key) => Path.Combine(_folder, "brani", key + ".json.tmp");
        double Start() => _app.Song!.Lyrics.Lines[0].Start;

        Listen(audio);
        _app.TogglePlay(); Step(.1);
        var song = _app.Song!;
        double first = Start();
        Section("Editor avanzato"); Click("Testo e tempi"); Click("+100 ms");
        _checks.That(Math.Abs(Start() - first - .1) < 1e-6 && song.HandMade, "Tempo corretto a mano");

        // Un altro testo al posto di quello corretto.
        var text = Path.Combine(_folder, "altro.txt");
        File.WriteAllText(text, "prima riga senza tempi\nseconda riga senza tempi\n");
        _app.OpenAny(text); Step();
        _checks.That(Has("Conserva e sostituisci") && Has("Lascia com'è") && Math.Abs(Start() - first - .1) < 1e-6, "Prima di sostituire i tempi corretti il pannello chiede che cosa farne");
        Shot("p40-domanda");
        Click("Lascia com'è");
        _checks.That(!Has("Conserva e sostituisci") && Math.Abs(Start() - first - .1) < 1e-6, "«Lascia com'è»: nulla è cambiato");
        _app.OpenAny(text); Step(); Click("Conserva e sostituisci");
        _checks.That(song.Lyrics.Unsynced && !song.LyricsEdited && song.LyricsFile == text, "«Conserva e sostituisci»: c'è il testo nuovo");
        Step(1);
        _checks.That(_app.Keeper.Open(song.Track, []).Lyrics is { Unsynced: true, Plain.Length: > 0 }, "Il testo nuovo si rilegge dal disco");
        var again = _studio.Ui.Seen!.Keys.FirstOrDefault(k => k.StartsWith("Riprendi i tuoi tempi"));
        _checks.That(again != null, "I tempi di prima si ritrovano accanto a quelli nuovi");
        Shot("p41-tempi-conservati");
        if (again != null) Click(again);
        _checks.That(Math.Abs(Start() - first - .1) < .001 && Has("tempi tuoi, in un file di Strofa") && Has("frasi e parole a tempo"), "Ripresi con un clic, e il pannello dice che sono i tuoi");
        Step(1);

        // Il disco non risponde: la striscia resta, i tentativi no.
        Directory.CreateDirectory(Blocked(song.Key));
        Section("Stile"); Unfold("Versioni di questo brano"); Click("Nuova versione"); Step(1.2);
        _checks.That(_app.Keeper.Problem == "Windows non permette di scrivere nella cartella dei dati di Strofa" && Has("Riprova") && song.UnsavedSince > 0, "Salvataggio non riuscito: errore visibile con «Riprova», modifica ancora in sospeso");
        Shot("p42-errore");
        var stamp = _app.Keeper.Due(song);
        Step(1.5);
        _checks.That(_app.Keeper.Due(song) == stamp && Has("Riprova"), "Nessun nuovo tentativo nel frattempo, l'errore resta visibile");
        Listen(other);
        _checks.That(_app.Song!.Key != song.Key && _app.Keeper.Drafts.Any(d => d.Key == song.Key), "Cambio di brano: la modifica non salvata resta da parte");
        Listen(audio);
        song = _app.Song!;
        _checks.That(song.Profile.Variants.Count == 2 && song.UnsavedSince > 0, "Tornando al brano c'è ancora");
        Directory.Delete(Blocked(song.Key));
        Click("Riprova");
        _checks.That(_app.Keeper.Problem == null && !Has("Riprova") && new Store(_folder).LoadSong(song.Track, _app.Settings).Variants.Count == 2, "«Riprova»: tutto su disco, l'errore sparisce");

        // Pannello chiuso mentre un brano aperto dalla libreria ha modifiche che non si possono scrivere.
        Listen(other); Step(1);
        Section("Brani"); Click("Quasi mattina"); Step(.3);
        var open = _studio.Opened!;
        Directory.CreateDirectory(Blocked(open.Key));
        Section("Stile"); Unfold("Versioni di questo brano"); Click("Nuova versione");
        _app.SetStudio(false);
        _checks.That(_app.Keeper.Drafts.Any(d => d.Key == open.Key && d.Profile.Variants.Count == 3), "Pannello chiuso con il disco che non risponde: la modifica resta in memoria");
        Directory.Delete(Blocked(open.Key));
        _checks.That(_app.Keeper.Retry(_app.Song) && new Store(_folder).LoadSong(open.Track, _app.Settings).Variants.Count == 3, "Appena il disco risponde arriva a destinazione");
    }

    // ------------------------------------------------------------ battere il tempo mentre cambia il brano

    void Tapping(string audio)
    {
        string third = Another(audio, "Terza prova");
        File.Delete(Path.ChangeExtension(third, ".lrc"));
        File.WriteAllText(Path.ChangeExtension(third, ".txt"), "uno due\ntre quattro\ncinque sei\nsette otto\n");
        void Listen(string path) { _app.OpenAudio(path); Step(.4); }

        Listen(third);
        Section("Editor avanzato"); Click("Testo e tempi"); Click("Crea i tempi ascoltando");
        Step(.4); _studio.Input(0x100, 0x0D, 0); Step(.4); _studio.Input(0x100, 0x0D, 0); Step();
        _checks.That(_studio.Taps is { Count: 2 }, "Battute due frasi su quattro");
        var before = Lrc.Parse(File.ReadAllText(Path.ChangeExtension(audio, ".lrc")));
        Listen(audio);
        _checks.That(_studio.Taps == null && _app.Song!.Lyrics.Lines.Length == before.Lines.Length && _app.Song.Lyrics.Lines[0].Text == before.Lines[0].Text && !_app.Song.LyricsEdited, "Parte un altro brano: si smette di battere, e il suo testo resta il suo");
        Shot("p50-altro-brano");
        Listen(third);
        _checks.That(_app.Song!.Lyrics is { Lines: [{ Text: "uno due" }, { Text: "tre quattro" }], Pending: ["cinque sei", "sette otto"] }, "Tornando al primo ci sono i due tempi battuti e le due frasi in attesa");
        Section("Editor avanzato"); Click("Testo e tempi");
        _checks.That(_studio.Ui.Seen!.Keys.Any(k => k.StartsWith("2 frasi aspettano ancora un tempo")), "Il pannello dice quante frasi aspettano");
        Shot("p51-in-attesa");
        Click("Continua con le frasi senza tempo");
        Step(1.2); _studio.Input(0x100, 0x0D, 0); Step(.4); _studio.Input(0x100, 0x0D, 0); Step();
        _checks.That(_studio.Taps == null && _app.Song!.Lyrics is { Lines.Length: 4, Pending.Length: 0 }, "Ripreso da lì: quattro frasi a tempo");

        // Una parola corretta a mano: le altre restano stimate, e si legge.
        _app.TogglePlay(); Step(.1);
        Press(new Vector2(_studio.X(_app.Song!.Lyrics.Lines[^1].Start) + 40, _studio.Lanes.Y + 65 * _studio.Ui.S));
        var word = _app.Song.Lyrics.Lines[^1].Words[1];
        float y = _studio.Lanes.Y + 95 * _studio.Ui.S;
        Drag(new(_studio.X(word.Start) + 2, y), new(_studio.X(word.Start + .3) + 2, y));
        var line = _app.Song.Lyrics.Lines[^1];
        _checks.That(line.WordTiming == Timing.Mixed && !line.Words[1].Guess && line.Words[0].Guess && _studio.Ui.Seen!.Keys.Any(k => k.Contains("tempi misti")), $"Trascinato il bordo di una parola: tempi misti, detto a chiare lettere ({line.WordTiming})");
        Shot("p52-tempi-misti");
    }

    // ------------------------------------------------------------ pannello a riposo, stato delle modifiche, ingrandimenti

    void Resting(string audio)
    {
        string named = Another(audio, "Perché però così è già l'ultimo treno della sera, e andrà più lento di com'è stato finora (registrazione dal vivo di città)");
        void Shown(uint how) { Win32.ShowWindow(_studio.Handle, (int)how); Win32.SetWindowPos(_studio.Handle, 0, -6000, 0, 0, 0, 0x15); }
        double Settled() { double wait = 0; for (int i = 0; i < 12; i++) { wait = _app.Tick(); if (wait > 60) break; Thread.Sleep((int)Math.Min(600, wait * 1000) + 1); } return wait; }

        _app.OpenAudio(audio); Step(1.2);
        _app.TogglePlay(); Step(.2);
        // Fuori dai monitor, perché la prova non copra ciò che si sta facendo.
        const uint Quietly = 4, Minimized = 7;
        Shown(Quietly);
        double open = Settled();
        Win32.ShowWindow(_studio.Handle, (int)Minimized);
        _app.Refresh();
        double wait = Settled();
        _checks.That(_studio.Hidden && _studio.Dirty && wait > 60, $"Pannello ridotto a icona con qualcosa da ridisegnare, brano in pausa: nessun risveglio (attesa {(wait > 1e6 ? "senza fine" : $"{wait:0.000} s")}; da visibile {(open > 1e6 ? "senza fine" : $"{open:0.000} s")})");
        Win32.ShowWindow(_studio.Handle, (int)Quietly);
        double soon = _app.Tick();
        if (!_studio.Dirty) soon = 0;                     // il fotogramma era già dovuto: si è ridisegnato in questo giro
        Thread.Sleep((int)(Math.Min(1, soon) * 1000) + 2);
        _app.Tick();
        _checks.That(!_studio.Hidden && !_studio.Dirty && soon < .02, $"Tornato visibile si ridisegna entro un fotogramma ({soon * 1000:0.0} ms)");
        Win32.ShowWindow(_studio.Handle, 0);
        _studio.Resize();

        // Provenienza, sincronizzazione e stato delle modifiche.
        Section("Testo"); Unfold("Parole e sincronizzazione"); Wheel(-60);
        _checks.That(Has("Provenienza") && Has("accanto all'audio: " + Path.GetFileName(Path.ChangeExtension(audio, ".lrc"))) && Has("frasi e parole a tempo") && Has("Nessuna modifica"), "Personalizza dice da dove viene il testo, che cosa segue e che non ci sono modifiche");
        Section("Stile"); Unfold("Versioni di questo brano"); Click("Nuova versione"); Step(1.2);
        _checks.That(_studio.Ui.Seen!.Keys.Any(k => k.Contains("bozza salvata da sola")) && _app.Keeper.StateOf(_app.Song!) == DraftState.Draft, "Dopo una modifica: bozza salvata da sola");
        Shot("p60-bozza");
        _studio.Ui.Control = false;
        Click(StudioWindow.SaveText); Step(.2); Wheel(200);
        _checks.That(_studio.Ui.Seen!.Keys.Any(k => k.StartsWith("Aspetto fissato il")) && _app.Keeper.StateOf(_app.Song!) == DraftState.Fixed, "Dopo «Salva aspetto per questo brano»: fissata, con la data");
        Click("Nuova versione"); Step(1.2); Wheel(200);
        _checks.That(_app.Keeper.StateOf(_app.Song!) == DraftState.DraftAfter && Has("Torna all'aspetto fissato"), "Cambiata ancora: bozza diversa da quella fissata, e si può tornare indietro");

        // Un titolo lungo e accentato, a tre ingrandimenti.
        _app.OpenAudio(named); Step(1);
        foreach (float scale in new[] { 1, 1.25f, 1.5f })
        {
            _studio.Pretend = scale; _studio.Resize();
            foreach (var section in new[] { "Stile", "Brani", "Editor avanzato" }) { Section(section); Step(.1); Shot($"p61-{scale * 100:0}-{section.ToLowerInvariant()}"); }
            _checks.That(_studio.Hole is { W: > 300, H: > 150 } && _studio.Lanes.W > 300, $"Ingrandimento {scale * 100:0}%: anteprima di {_studio.Hole.W:0}×{_studio.Hole.H:0} punti");
        }
    }

    /// <summary>Un secondo avvio sugli stessi dati, senza finestre.</summary>
    sealed class Restarted : IDisposable
    {
        readonly string _copy = Path.Combine(Path.GetTempPath(), "strofa-prove-r" + Environment.ProcessId);
        readonly Settings _settings;
        readonly Store _store;

        public Restarted(string folder, params string[] _)
        {
            Directory.CreateDirectory(Path.Combine(_copy, "brani"));
            File.Copy(Path.Combine(folder, "impostazioni.json"), Path.Combine(_copy, "impostazioni.json"), true);
            foreach (var file in Directory.GetFiles(Path.Combine(folder, "brani"))) File.Copy(file, Path.Combine(_copy, "brani", Path.GetFileName(file)), true);
            _store = new Store(_copy);
            _settings = _store.LoadSettings();
            // Altre scelte generali: le configurazioni salvate non devono risentirne.
            _settings.Mode = GenerationMode.Random; _settings.Global.Set(P.Glow, 2);
        }

        public bool Is(string audio, string print)
        {
            using var player = new AudioPlayer(() => { });
            player.Open(audio);
            var track = player.Track!;
            var song = new SongSession(_store, _settings, track, _store.LoadSong(track, _settings), LyricFile.Load(Path.ChangeExtension(audio, ".lrc")), null);
            var look = song.Show.Base;
            return song.Show.StyleName + string.Join(",", Params.All.Select(p => look[p.Id])) + look.DisplayFont + string.Join(",", look.Effects.Select(e => e.Kind + e.Angle + e.Density)) == print;
        }

        public void Dispose() { if (Directory.Exists(_copy)) Directory.Delete(_copy, true); }
    }

    void Cost()
    {
        // Costo: interfaccia da ridisegnare e fotogramma normale.
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 60; i++) { _studio.Dirty = true; _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target); }
        double paint = watch.Elapsed.TotalMilliseconds / 60;
        watch.Restart();
        for (int i = 0; i < 200; i++) _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target);
        double frame = watch.Elapsed.TotalMilliseconds / 200, gpu = Enumerable.Range(0, 30).Select(_ => _app.Gpu.Measure(() => _studio.Compose(_app.Frame(_studio.PreviewTime), _target.Target))).Where(x => !double.IsNaN(x)).Order().ElementAt(10);
        _checks.That(paint < 12 && frame < 2, $"Costo: ridisegno dell'interfaccia {paint:0.0} ms, fotogramma dell'anteprima {frame:0.00} ms di CPU e {gpu:0.00} ms di GPU");
    }

    bool _gone;
    public void Dispose()
    {
        if (!_gone) { _gone = true; _target.Dispose(); _app.Dispose(); StyleLibrary.SetCustom([]); }
        if (!_keep && Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
