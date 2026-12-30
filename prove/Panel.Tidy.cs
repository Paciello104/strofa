using Strofa.Profiles;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>La personalizzazione riordinata: schede, ricerca, altre regolazioni, ripristini, e i difetti trovati riordinandola.</summary>
sealed unsafe partial class Panel
{
    void Late(string audio)
    {
        // La prima modifica arriva quando l'analisi dell'audio non ha ancora detto quanto è forte il brano: l'aspetto di quell'ascolto è nato senza saperlo.
        Await(audio);
        var song = _app.Song!;
        _checks.That(song.Features.Loudness == null, "L'analisi dell'audio non è ancora finita");
        song.UseStyle("Notturno"); song.Change(() => song.Active.Look.Set(P.Size, 1.3f)); _app.Refresh();
        for (int i = 0; i < 80 && song.Features.Loudness == null; i++) Step(.1);
        float early = song.Active.Take?.Energy ?? -1;
        song.Reset(); _app.Refresh(); Step(.1);
        float same = song.Active.Take?.Energy ?? -1;
        song.UseStyle("Notturno"); _app.Refresh(); Step(.1);

        song.Active.Look.Set(P.Glitch, .5f); song.Change(() => { }); _app.Refresh(); Step(.1);
        Section("Effetti"); OpenFolds();
        _checks.That(_app.Source?.Playing != true && Control(Params.Of(P.Glitch), EditLevel.Song) != null && _studio.Hint(Params.Of(P.Glitch), EditLevel.Song) is { } said && Reads(said),
            "In pausa il disturbo digitale di solito non si vede: sotto il cursore c'è scritto perché");
        song.Reset(); _app.Refresh(); Step(.1);

        // Annulla, quando l'analisi arriva dopo la modifica e quando arriva subito prima: torna sempre a ciò che c'era in quell'istante.
        foreach (bool first in new[] { false, true })
        {
            Await(Another(audio, first ? "Analisi prima" : "Analisi dopo")); song = _app.Song!;
            for (int i = 0; i < 100 && song.Waiting; i++) Step(.05);          // si annulla ciò che si vedeva, non il buio di prima che si scelga lo sfondo
            bool unknown = song.Features.Loudness == null; float was = song.Active.Take?.Energy ?? -1;
            void Know() { for (int i = 0; i < 80 && song.Features.Loudness == null; i++) Step(.1); }
            if (first) Know();
            var held = Values(); float then = song.Active.Take?.Energy ?? -1;
            song.UseStyle("Neon"); _app.Refresh(); Step(.05);
            if (!first) Know();
            song.Undo(); _app.Refresh(); Step(.05);
            var back = Values(); var lost = held.Where(v => back[v.Key] != v.Value).Select(v => $"{v.Key} {v.Value} → {back[v.Key]}").ToArray();
            _checks.That(unknown && song.Features.Loudness != null && lost.Length == 0, $"Annulla, con l'analisi arrivata {(first ? "prima" : "dopo")} della modifica: tutto com'era (energia {was:0.000}, alla modifica {then:0.000}, dopo Annulla {song.Active.Take?.Energy:0.000})" + (lost.Length > 0 ? ": " + string.Join(", ", lost.Take(8)) : ""));
        }
        Await(audio); song = _app.Song!; song.UseStyle("Notturno"); _app.Refresh(); Step(.1);

        bool Reads(string said)
        {
            Look("Disturbo digitale"); Wheel(-2);
            _studio.Ui.Marks = []; _studio.Dirty = true; Step(.05);
            string read = string.Join(' ', _studio.Ui.Marks.Where(m => !m.Short).Select(m => m.Text)); _studio.Ui.Marks = null;     // una nota lunga va su più righe
            if (!read.Contains(said)) Console.WriteLine("       si legge: " + read);
            return read.Contains(said);
        }

        void Await(string path)
        {
            var old = _app.Song;
            _app.OpenAudio(path);
            for (int i = 0; i < 400 && (_app.Song == null || _app.Song == old); i++) { Step(); Thread.Sleep(5); }
            if (_app.Source?.Playing == true) _app.TogglePlay();
        }

        // In un altro ascolto, "Torna all'aspetto di partenza" deve dare ciò che si vedrebbe se quel brano non fosse mai stato toccato.
        void Listen(string path)
        {
            Await(path);
            for (int i = 0; i < 80 && _app.Song!.Features.Loudness == null; i++) Step(.1);
            Step(.2);
        }
        Listen(Another(audio, "Arrivato nel mezzo")); Listen(audio); song = _app.Song!;
        song.Reset(); _app.Refresh(); Step(.1);
        var reset = Values(); float later = song.Active.Take?.Energy ?? -1; string style = song.Show.StyleName;
        Listen(Another(audio, "Arrivato nel mezzo")); Listen(audio); song = _app.Song!;
        var fresh = Values();
        var off = fresh.Where(v => reset[v.Key] != v.Value && !Shifts(v.Key, song.Roams(false))).Select(v => $"{v.Key} {reset[v.Key]} → {v.Value}").ToArray();
        Console.WriteLine($"       energia: primo ascolto {early:0.000}, ripristino nello stesso ascolto {same:0.000}, ripristino in un altro {later:0.000}, brano mai toccato {song.Active.Take?.Energy:0.000}");
        _checks.That(off.Length == 0 && song.Show.StyleName == style && song.Active.Look.Values.Count == 0, "In un altro ascolto, «Torna all'aspetto di partenza» dà ciò che avrebbe un brano mai toccato" + (off.Length > 0 ? ": " + string.Join(", ", off.Take(10)) : ""));
    }

    void Tidy(string audio)
    {
        Begin(audio);
        var song = _app.Song!;
        Node? Find(string start, int role) => _studio.Ui.Nodes.Where(n => n.Name.StartsWith(start) && n.Role == role && n.Box.W > 0).Select(n => (Node?)n).FirstOrDefault();

        Section("Testo");
        // Le altre regolazioni si aprono con un clic e, una volta cambiate, restano in vista anche da chiuse.
        Wheel(200);
        _checks.That(Control(Params.Of(P.Weight), EditLevel.Song) == null, "Lo spessore sta tra le altre regolazioni"); Wheel(200);
        if (Find("Altre regolazioni: Carattere", Role.Button) is { } more) Press(new(more.Box.X + more.Box.W / 2, more.Box.Y + more.Box.H / 2)); else _checks.That(false, "manca «Altre regolazioni»");
        Slide("Spessore", .8f); Wheel(200); Shot("p151-altre");
        if (Look("Meno regolazioni") is { } less) Press(new(less.X + 20, less.Y + less.H / 2));
        Wheel(200);
        _checks.That(song.Active.Look.Has(P.Weight) && Control(Params.Of(P.Weight), EditLevel.Song) != null, "Cambiato e richiuso il gruppo: lo spessore resta in vista");
        Click("Annulla (Ctrl+Z)");

        // Ogni regolazione sta in una scheda sola.
        var homes = new Dictionary<string, List<string>>();
        foreach (var tab in new[] { "Stile", "Testo", "Colori", "Copertina", "Sfondo", "Effetti" })
        {
            Section(tab);
            if (tab == "Copertina" && Pick(P.Prop) == 0) Click("Mostra la copertina");
            OpenFolds();
            foreach (var p in Params.All) { Wheel(200); if (Control(p, EditLevel.Song) != null) { if (!homes.TryGetValue(p.Key, out var where)) homes[p.Key] = where = []; where.Add(tab); } }
        }
        _checks.That(homes.Count > 50 && homes.All(h => h.Value.Count == 1), $"{homes.Count} regolazioni, ognuna in una scheda sola{string.Concat(homes.Where(h => h.Value.Count > 1).Select(h => $"; {h.Key}: {string.Join(" e ", h.Value)}"))}");
        _checks.That(!homes.Keys.Any(k => k.StartsWith("over")), "Quelle dell'overlay stanno solo nella sezione Overlay");
        while (song.CanUndo) song.Undo();
        _app.Refresh(); Step(.1);

        // Con la linea del tempo nascosta l'editor segue lo stesso la frase in corso.
        bool shown = _app.Settings.Timeline;
        _app.Settings.Timeline = false;
        Section("Editor avanzato"); Click("Aspetto"); Click("Brano"); Click("Segui il brano");
        _app.Player.Seek(song.Lyrics.Lines[5].Start + .3); Step(.2); Pick("Frase", Role.Radio); Step(.1);
        _checks.That(Exists($"Frase 6 di {song.Lyrics.Lines.Length}"), "Linea del tempo nascosta: «Frase» apre quella che si sta vedendo, la sesta");
        _app.Settings.Timeline = shown; Click("Brano"); Click("Segui il brano");
        _app.Player.Seek(song.Lyrics.Lines[2].Words[1].Start + .2); Step(.2);

        // La disposizione già scelta si può riavere intera dopo averne spostato o nascosto una parte.
        Section("Stile"); Click("Foto e brano"); Step(.2);
        _checks.That(!Exists("Rimetti a posto «Foto e brano»"), "Disposizione intatta: nessun pulsante in più");
        Section("Copertina"); Click("Mostra la copertina"); Step(.1);
        Section("Stile"); Click("Rimetti a posto «Foto e brano»"); Step(.2);
        _checks.That(Pick(P.Prop) == Params.Sleeve && !Exists("Rimetti a posto «Foto e brano»"), "Nascosta la copertina, «Rimetti a posto» la riporta");
        Click("Come lo stile"); Step(.2);

        // Per tutti i brani si vedono i valori comuni, non quelli di questo brano.
        song.Change(() => { song.Active.Look.Set(P.Size, 1.7f); song.Active.Look.Set(P.Gradient, .9f); }); _app.Refresh(); Step(.1);
        Section("Testo"); Pick("Tutti i brani", Role.Radio); Step(.1); Wheel(200); Shot("p150-tutti");
        _checks.That(_studio.Resolved(Params.Of(P.Size), EditLevel.Global) < 1.5f && _studio.Resolved(Params.Of(P.Size), EditLevel.Song) == 1.7f, $"«Tutti i brani» mostra il valore comune ({_studio.Resolved(Params.Of(P.Size), EditLevel.Global) * 100:0}%), non quello di questo brano (170%)");
        Pick("Questo brano", Role.Radio); song.Undo(); _app.Refresh();

        // Ripristino di un gruppo.
        _checks.That(Find("Ripristina: ", Role.Button) == null, "Niente di cambiato: nessun ripristino da offrire");
        Slide("Dimensione", .8f); string family = song.Show.Base.TextFont.Family;
        song.Change(() => song.Active.Look.Names["text"] = "Georgia"); _app.Refresh(); Step(.1); Wheel(200);
        if (Find("Ripristina: Carattere", Role.Button) is { } reset) Press(new(reset.Box.X + reset.Box.W / 2, reset.Box.Y + reset.Box.H / 2));
        _checks.That(!song.Active.Look.Has(P.Size) && !song.Active.Look.Names.ContainsKey("text") && song.Show.Base.TextFont.Family == family, "«Ripristina: Carattere» riporta dimensione e font, con un clic");
        Click("Annulla (Ctrl+Z)");
        _checks.That(song.Active.Look.Has(P.Size) && song.Active.Look.Names.ContainsKey("text"), "E si annulla con un passo");
        Click("Annulla (Ctrl+Z)"); Click("Annulla (Ctrl+Z)");

        // Ricerca: per nome, con parole comuni, senza accenti; anche ciò che adesso non agisce, con il perché.
        void Seek(string text) { if (Find("Chiudi la ricerca", Role.Check) is { } open) Press(new(open.Box.X + open.Box.W / 2, open.Box.Y + open.Box.H / 2)); if (Find("Cerca una regolazione", Role.Check) is { } glass) Press(new(glass.Box.X + glass.Box.W / 2, glass.Box.Y + glass.Box.H / 2)); Type(text); Step(.1); Wheel(200); }
        Section("Stile"); Seek("opacita"); Shot("p152-ricerca");
        _checks.That(Exists("Testo  ·  Luce") && Exists("Copertina"), "Cercando «opacita» si trovano quelle di testo e copertina");
        Seek("equalizz"); _checks.That(Exists("Effetti  ·  Barra audio"), "Anche con la parola che userebbe chi non sa come si chiama: «equalizzatore» trova la barra audio");
        bool plays = _app.Source?.Playing == true; int early = song.Profile.OffsetMs;
        Key(0x20); Key(0xBB); Key(0xBD); Key(0x31);
        _checks.That(_app.Source?.Playing == true == plays && song.Profile.OffsetMs == early && !song.Active.Look.Has(P.Layout), "Mentre si scrive nella ricerca, spazio, + e numeri non comandano il brano");
        Seek("font"); _checks.That(Exists("Font del testo"), "«font» trova i font");
        Seek("xyzzy"); _checks.That(_studio.Ui.Nodes.Exists(n => n.Name.StartsWith("Niente che si chiami «xyzzy»")), "Una parola che non c'è: lo dice");
        Seek("sfumatura"); Slide("Sfumatura nel testo", .5f);
        _checks.That(Math.Abs(Value(P.Gradient) - .5f) < .02f, "Dai risultati si regola direttamente");
        Click("Annulla (Ctrl+Z)"); Key(0x1B); Step(.1);

        // Quando il PC non sta al passo gli effetti spariscono: il pannello lo dice, e usare i comandi non lo fa succedere.
        Section("Effetti");
        _checks.That(_app.Reduce < 2 || Exists("Il PC non stava al passo"), "Effetti tolti dalla qualità adattiva: c'è scritto");
    }
}
