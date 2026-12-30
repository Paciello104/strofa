using Strofa.Media;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Studio;

/// <summary>Personalizza: stile, testo, colori, copertina, sfondo ed effetti, per il brano o per tutti. Ogni regolazione sta in una scheda sola.</summary>
sealed unsafe partial class StudioWindow
{
    int _layer = -1;                                      // livello di atmosfera aperto
    internal int Layer => _layer;

    // ------------------------------------------------------------ stile

    void StyleSection()
    {
        var song = Song;
        bool all = _forAll;
        if (!all) StatePart(song);

        Head("Disposizione");
        var laid = LookOf(Chosen);
        int now = all ? Templates.In(_app.Settings.Global) : Templates.Of(laid);
        int pick = _ui.Segments(Row(34), Templates.Names, now, "Come stanno insieme copertina, foto e testo. Caratteri, ingressi ed effetti restano quelli dello stile");
        if (pick >= 0) _ui.Do(() => { song.UseTemplate(all, pick); Changed(); });
        Note(now switch
        {
            Templates.Photo when song.Roams(all) => "Di fianco al testo la copertina con titolo, artista e avanzamento. Dietro, lo sfondo che Strofa sceglie per il brano.",
            Templates.Photo => "Una foto a tutto schermo; di fianco al testo la copertina con titolo, artista e avanzamento.",
            Templates.List => "Copertina a sinistra e tutto il testo a destra, che scorre. La frase in corso si accende parola per parola.",
            _ => "Ogni brano dispone testo e copertina come vuole il suo stile.",
        });
        // Dopo averne spostato o nascosto una parte, la voce accesa non si può premere di nuovo: serve un modo per riaverla intera.
        if (now > 0 && !Templates.Intact(laid, song.Roams(all)) && _ui.Button(Row(32), $"Rimetti a posto «{Templates.Names[now]}»", icon: Icon.Undo, tip: "Copertina, sfondo e testo tornano dove li mette questa disposizione. Si può annullare")) _ui.Do(() => { song.UseTemplate(all, now); Changed(); });
        if (all)
        {
            NewSongs();
            var common = _app.Settings.Global;
            Head("Ricominciare da capo");
            if (_ui.Button(Row(32), "Togli tutte le scelte per tutti i brani", enabled: !common.Empty, icon: Icon.Undo, tip: "Ogni brano torna al suo stile. Ciò che hai scelto per un brano solo resta. Si può annullare")) _ui.Do(() => { song.Change(() => { common.Values.Clear(); common.Names.Clear(); common.Effects = null; }, true); Changed(); });
            if (common.Empty) Note("Non c'è nessuna scelta per tutti i brani: ognuno segue il suo stile.");
            return;
        }

        Head("Stile");
        if (_ui.Button(Row(36), "Prova un altro aspetto", icon: Icon.Refresh, tip: _app.Settings.Looks == LookChoice.Identity ? "Un altro linguaggio visivo, solo per questo ascolto: per tenerlo, salva l'aspetto. Quello dell'artista non cambia. Si può annullare" : _app.Settings.RandomLooks ? "Un'altra composizione, come a un nuovo ascolto. Testo, colori e parti bloccate restano. Si può annullare" : "Un aspetto nuovo. Le parti bloccate e le modifiche a mano restano. Si può annullare")) _ui.Do(() => { song.Regenerate(); _app.Refresh(); });
        StyleGrid();
        Link("Crea, aggiorna o importa un preset", () => { _presets = true; Go(Section.Library); });
        IdentityPart(song);
        LayerSwitches(song);
        VersionsPart(song);
        if (Fold("Rigenera o blocca una parte", false, out _))
        {
            foreach (var group in Params.Generated)
            {
                var line = Row(32, 0);
                _ui.Label(line with { W = line.W - 72 * S }, Params.Title(group), song.Active.Locked.Contains(group) ? Ink.Text : Ink.Dim);
                GroupTools(group, line with { H = 34 * S, Y = line.Y - S });
            }
            Space(8);
            _ui.Label(Row(22, 4), "Da dove viene ciò che non hai scelto tu", Ink.Dim, Ui.Note);
            var mode = _ui.Segments(Row(34), ["A caso", "Dal ritmo", "Dallo stile"], (int)song.Active.Mode, "Vale per le parti che non hai cambiato né bloccato");
            if (mode >= 0) _ui.Do(() => { song.UseMode((GenerationMode)mode); _app.Refresh(); });
            Note(song.Active.Mode switch
            {
                GenerationMode.Random => "Stile e dettagli scelti a caso, ma sempre compatibili tra loro.",
                GenerationMode.Adaptive => song.Features.Loudness is { } level ? $"Stile scelto da ritmo del testo ({song.Features.Pace * 100:0}%) ed energia dell'audio ({level * 100:0}%)." : $"Stile scelto dal ritmo del testo ({song.Features.Pace * 100:0}%). L'energia dell'audio si può misurare solo con i file locali.",
                _ => "Stile scelto da te; i dettagli cambiano quando provi un altro aspetto.",
            });
        }
        Head("Ricominciare da capo");
        if (_ui.Button(Row(32), "Torna all'aspetto di partenza", icon: Icon.Undo, tip: song.Fleeting ? "Toglie le modifiche a mano e torna a come è cominciato questo ascolto. Si può annullare" : "Torna a quello generato la prima volta. Si può annullare")) _ui.Do(() => { song.Reset(); _app.Refresh(); });
    }

    /// <summary>Che cosa succederà a questo aspetto, detto per intero.</summary>
    void StatePart(SongSession song)
    {
        if (IsDemo) { Note("Questo è un esempio: puoi provare tutto, ma non si salva."); return; }
        WrittenPart(song);
        var state = _app.Keeper.StateOf(song);
        string since = song.Profile.Saved is { } at ? $"Aspetto fissato il {at:dd/MM/yyyy} alle {at:HH:mm}. " : "";
        Note(state switch
        {
            DraftState.Draft or DraftState.None or DraftState.Fixed when song.Active.Score != null => "Torna identico a ogni ascolto.",
            DraftState.Unsaved => since + "Ci sono modifiche non salvate.",
            DraftState.Saving => since + "Salvo la bozza…",
            DraftState.Draft when song.Fleeting && _app.Settings.Looks == LookChoice.Identity => "Bozza, salvata da sola. Ciò che non hai scelto tu segue l'artista; sfondo ed effetti cambiano a ogni ascolto.",
            DraftState.None when song.Fleeting && _app.Settings.Looks == LookChoice.Identity => "Caratteri e composizione seguono l'artista; sfondo ed effetti cambiano a ogni ascolto. Se questi ti piacciono, premi «" + SaveText + "».",
            DraftState.Draft when song.Fleeting => "Bozza, salvata da sola: ciò che hai scelto resta. Il resto cambia al prossimo ascolto; per tenerlo, premi «" + SaveText + "».",
            DraftState.None when song.Fleeting => "Al prossimo ascolto sfondo ed effetti saranno altri. Se questi ti piacciono, premi «" + SaveText + "».",
            DraftState.Draft => "Bozza, salvata da sola. Ciò che non hai scelto tu segue ancora le scelte per tutti i brani.",
            DraftState.Fixed => since + "Torna identico a ogni ascolto.",
            DraftState.DraftAfter => since + "Quello che hai cambiato dopo è una bozza, salvata da sola.",
            _ => "Nessuna modifica: l'aspetto segue la generazione e le scelte per tutti i brani.",
        }, state == DraftState.Unsaved ? Ink.Warn : Ink.Dim);
        if (song.CanRevert && _ui.Button(Row(32), "Torna all'aspetto fissato", icon: Icon.Undo, tip: "Si può annullare. I tempi del testo corretti a mano restano")) _ui.Do(() => { song.Revert(); _app.Refresh(); });
    }

    /// <summary>Il preset scritto per questo brano, se ce n'è uno: si accende, si spegne e si riporta com'era. Le altre versioni non cambiano.</summary>
    void WrittenPart(SongSession song)
    {
        if (song.Written is not { } score) return;
        bool on = song.Active.Score == score.Key;
        if (_ui.Toggle(Row(34, 2), $"Preset «{score.Name}»", on, "Scritto per questo brano, con una regia che segue la musica. Spento, torna la tua versione. Si può annullare")) _ui.Do(() => { song.UseWritten(!on); _app.Refresh(); });
        if (!on) { Note("C'è un preset scritto apposta per questo brano. Le tue versioni restano come sono."); return; }
        bool intact = score.Intact(song.Active);
        Note(score.Note + (intact ? " Ogni regolazione si può cambiare: la regia la segue." : " Con le tue modifiche."));
        if (!intact && _ui.Button(Row(32), "Ripristina il preset", icon: Icon.Undo, tip: "Toglie le modifiche fatte a questa versione. Si può annullare")) _ui.Do(() => { song.Reset(); _app.Refresh(); });
    }

    /// <summary>I preset a colpo d'occhio, due per riga: prima i preferiti, poi i propri, poi gli altri.</summary>
    void StyleGrid()
    {
        var favourites = _app.Settings.FavouriteStyles;
        var styles = StyleLibrary.All.OrderBy(s => favourites.Contains(s.Name) ? 0 : s.Custom ? 1 : 2).ToArray();
        // Due per riga, finché i nomi ci stanno per intero.
        int across = styles.Max(s => _ui.Wide(s.Name, Ui.Note, true)) + 50 * S < (_column.W - Near * S) / 2 ? 2 : 1, count = styles.Length;
        // Trentatré stili riempiono due schermate: finché non si chiedono tutti se ne vedono pochi, e quello acceso c'è sempre.
        bool whole = _folds.GetValueOrDefault("stili");
        if (!whole)
        {
            string now = Song.Active.Score == null ? Song.Show.StyleName : "";
            styles = [.. styles.OrderBy(s => s.Name == now ? 0 : 1).Take(Few)];
        }
        for (int i = 0; i < styles.Length; i += across)
        {
            var cells = Split(Row(40, 6), across);
            for (int k = 0; k < across && i + k < styles.Length; k++) StyleChip(styles[i + k], cells[k]);
        }
        _ui.Say("Tutti gli stili", whole ? "aperto" : "chiuso");
        if (_ui.Button(Row(32), whole ? "Mostra meno stili" : $"Tutti i {count} stili", icon: whole ? Icon.Up : Icon.Down)) _ui.Do(() => _folds["stili"] = !whole);
        Space(6);
    }
    const int Few = 8;

    void StyleChip(Style style, Box b)
    {
        var song = Song;
        bool active = song.Show.StyleName == style.Name && song.Active.Score == null;
        int id = Ui.Id("stile", style.Name);
        _ui.Tell(id, Role.Radio, style.Name, b, active, value: style.Note);
        _ui.See("stile " + style.Name, b);
        if (_ui.Click(id, b, style.Note.Length > 0 ? style.Note : null)) _ui.Do(() => { song.UseStyle(style.Name); _app.Refresh(); });
        _painter.Fill(b, active ? Ink.Selected : _ui.Surface(id, b), 6 * S);
        if (active) _painter.Stroke(b, Ink.Accent, 6 * S, 1.5f * S); else _ui.Outline(b, 6);
        float left = b.X + 7 * S + Swatch(style, new(b.X + 7 * S, b.Y + 7 * S, 26 * S, 26 * S));
        _ui.Letter(new(left, b.Y, b.Right - left - 6 * S, b.H), style.Name, active ? Ink.OnSelected : Ink.Text, Ui.Note, 0, active);
    }

    /// <summary>Un'idea dei colori di uno stile. Restituisce quanto spazio ha preso.</summary>
    float Swatch(Style style, Box chip)
    {
        if (style.Palettes.Length == 0) return 0;
        var colors = style.Palettes[0];
        float u = chip.W / 38;
        _painter.Gradient(chip, true, Hex(colors[1]), Hex(colors[0]));
        _painter.Fill(new(chip.X + 7 * u, chip.Y + 13 * u, 24 * u, 4 * u), Hex(colors[3]), 2 * u);
        _painter.Fill(new(chip.X + 7 * u, chip.Y + 21 * u, 15 * u, 4 * u), Hex(colors[4]), 2 * u);
        return chip.W + 8 * S;
        static uint Hex(string hex) => 0xFF000000 | Convert.ToUInt32(hex, 16);
    }

    /// <summary>Che cosa ha deciso la direzione artistica, e il modo di cambiare idea per un artista intero.</summary>
    void IdentityPart(SongSession song)
    {
        if (_app.Settings.Looks != LookChoice.Identity || !song.Fleeting || song.Active.Mode == GenerationMode.Hybrid || song.Artist is not { } artist) return;
        Head("Linguaggio di " + artist.Name);
        var worlds = Direction.Worlds;
        _ui.Say("Linguaggio visivo dell'artista", artist.World);
        _ui.Dropdown(Ui.Id("linguaggio"), Row(34), artist.World + (artist.Chosen ? "" : "  ·  scelto da Strofa"), () => ["Lascia scegliere a Strofa", .. worlds.Select(w => w.Name)],
            i => { if (i > 0) song.UseWorld(worlds[i - 1].Name); else song.FreeWorld(); _app.Refresh(); }, _limits);
        if (Array.Find(worlds, w => w.Name == artist.World) is { Note.Length: > 0 } world) Note(world.Note + ".");
        if (song.Active.Take is { } take) Note(Direction.Tell(take, song.Show.Base.Pick(P.Backdrop), song.Roams(false) ? Scenario.Because(song.Show.Base.Pick(P.Backdrop), song.Traits) : "") + ". Adesso, a giudicare dal testo: " + Arc.Name(song.Show.Arc.PassageAt(PreviewTime)) + ".");
        Note("Vale per tutti i suoi brani, tranne quelli con un aspetto salvato. Per questo brano soltanto, scegli uno degli stili.");
    }

    void VersionsPart(SongSession song)
    {
        int count = song.Profile.Variants.Count;
        if (!Fold("Versioni di questo brano", count > 1, out _)) return;
        for (int i = 0; i < count; i++)
        {
            int index = i, id = Ui.Id("versione", i);
            var variant = song.Profile.Variants[i];
            var line = Row(34, 4);
            bool active = variant == song.Active;
            if (_ui.IconButton(new(line.Right - 32 * S, line.Y + S, 32 * S, 32 * S), variant.Favourite ? Icon.StarOn : Icon.Star, "Preferita: " + variant.Name, variant.Favourite, toggles: true)) _ui.Do(() => { song.Change(() => variant.Favourite = !variant.Favourite); _app.Refresh(); });
            var body = line with { W = line.W - 36 * S };
            _ui.Tell(id, Role.Radio, variant.Name, body, active, value: variant.Score != null ? "Preset scritto per il brano" : "");
            if (_ui.Click(id, body)) _ui.Do(() => { song.Select(index); _app.Refresh(); });
            _painter.Fill(body, active ? Ink.Selected : _ui.Surface(id, body), 6 * S);
            if (active) _painter.Fill(new(body.X, body.Y + 8 * S, 3 * S, body.H - 16 * S), Ink.Accent, S);
            _ui.Letter(body.Inset(12 * S, 0), variant.Name + (variant.Score != null ? "  ·  scritto per il brano" : ""), active ? Ink.OnSelected : Ink.Dim, Ui.Body, 0, active);
        }
        var tools = Split(Row(32), 2);
        if (_ui.Button(tools[0], "Nuova versione", tip: "Copia quella attuale, poi modificala senza perdere l'altra")) _ui.Do(() => { song.Duplicate(); _app.Refresh(); });
        if (_ui.Button(tools[1], "Elimina", enabled: count > 1, tip: "Elimina la versione attiva. Si può annullare")) _ui.Do(() => { song.Delete(); _app.Refresh(); });
        var rename = Row(34);
        if (_ui.Focus != NameBox) _name = song.Active.Name;
        if (_ui.Input(NameBox, rename, ref _name, "Nome della versione")) { var name = _name; _ui.Do(() => { if (name.Length > 0) song.Change(() => song.Active.Name = name); _app.Refresh(); }); }
        Space(6);
    }

    void ForAll() => Note(Song.Active.Kept != null ? "Questo brano ha un aspetto fissato: le scelte per tutti i brani qui non si vedono." : "Vale per tutti i brani, tranne dove un brano ha una scelta sua.", Song.Active.Kept != null ? Ink.Warn : Ink.Dim);

    // ------------------------------------------------------------ testo

    /// <summary>Regolazioni che toccano tutta l'immagine, non le scritte: stanno in Effetti.</summary>
    static readonly P[] OnImage = [P.Arc, P.Flare, P.Vignette, P.Camera, P.Beat];

    void TypeSection()
    {
        bool all = _forAll;
        var level = Chosen;
        Group(Params.Type, level, tools: !all);
        Group(Params.Layout, level, tools: !all, start: false);
        Group(Params.Motion, level, p => !OnImage.Contains(p.Id), !all, false);
        Group(Params.Light, level, p => !OnImage.Contains(p.Id), !all, false, [P.Opacity]);
        if (!all && Fold("Parole e sincronizzazione", Song.Lyrics.Lines.Length == 0, out _)) TextPart();
        Space(4);
        Link("Colori delle scritte", () => Show_(Part.Colors));
        Link("Testo nell'overlay", () => Go(Page.Overlay));
    }

    // ------------------------------------------------------------ colori

    /// <summary>Tutti i colori in un posto: da dove vengono, poi quelli delle scritte e quelli della scena, che non si toccano tra loro.</summary>
    void ColorSection()
    {
        bool all = _forAll;
        var level = Chosen;
        if (Part_("Dalla copertina", true, level, [P.Palette], all ? null : Params.Colors)) { Edits(level, P.Palette); ColorSource(all); Space(4); }
        if (Part_("Colori delle scritte", true, level, [.. Params.Words, P.Gradient])) { Edits(level, P.Text, P.Accent, P.Gradient, P.Fade); Contrast(level); Space(6); }
        if (!Part_("Colori della scena", true, level, [.. Params.Ground, P.BackMix])) return;
        int kind = LookOf(level).Pick(P.Backdrop);
        bool image = kind is Params.BackImage or Params.BackCover or Params.BackFluid;
        if (!image) GradientBar(level);
        Edits(level, P.Base, P.LightA, P.LightB, P.Spark);
        if (image) Note("Con un'immagine come sfondo i colori vengono da lei; qui restano il fondo e i riflessi.");
    }

    // ------------------------------------------------------------ copertina

    void CoverSection()
    {
        var song = Song;
        bool all = _forAll;
        var level = Chosen;
        var look = LookOf(level);
        int kind = look.Pick(P.Prop);
        if (all) Edits(level, P.Prop);
        else
        {
            if (_ui.Toggle(Row(36), "Mostra la copertina", kind > 0, "Aggiunge o toglie solo la copertina: lo stile del testo non cambia")) _ui.Do(() => { song.UseCover(kind == 0); _app.Refresh(); });
            var image = Art.Image;
            Note(image != null ? song.Profile.CoverPath is { } file ? "Immagine: " + Path.GetFileName(file) : song.Track.Path != null ? "Immagine presa dal file audio." : "Immagine che il lettore consegna a Windows insieme al titolo."
                : _open is { Track.Path: null } ? "La copertina arriva dal lettore quando il brano suona. Qui, al suo posto, c'è un disegno con i colori del brano." : "Nessuna immagine: al suo posto c'è un disegno originale con i colori del brano.");
            var art = Split(Row(32), 2);
            if (_ui.Button(art[0], "Scegli immagine…", enabled: !IsDemo, tip: "Usa immagini tue o che puoi usare")) _ui.Do(() => _app.Dialog("Scegli un'immagine", Artwork.Filter, p => _app.SetCover(p), about: song));
            if (_ui.Button(art[1], "Togli la mia", enabled: song.Profile.CoverPath != null, tip: "Torna l'immagine del brano")) _ui.Do(() => _app.SetCover(null));
            if (kind > 0) Edits(level, P.Prop);
            else Link("Colori dalla copertina", () => Show_(Part.Colors));
        }
        if (kind == 0) return;
        if (Block("Posto e dimensione", true, level, P.PropSize, P.PropX, P.PropY, P.PropBeside, P.PropGap, P.PropTurn, P.PropTilt))
        {
            if (look.Pick(P.PropBeside) == 1) Note("Il testo si sposta quanto basta per lasciarle spazio.");
            if (!all) Note("Nell'anteprima: trascinala per spostarla, l'angolo la ingrandisce, il cerchio la ruota.");
        }
        Block("Titolo e avanzamento", true, level, P.PropText, P.PropBar);
        Block("Luce e ombra", false, level, P.PropOpacity, P.PropShadow, P.PropGlow, P.PropRound, P.PropMirror, P.PropShine, P.PropSpin, P.Dusk);
        if (Block("Quando compare", false, level, P.PropWhen, P.PropEnter, P.PropLeave) && _app.Settings.Calm) Note("Con il movimento ridotto entra ed esce solo in dissolvenza.");
        Space(4);
        Link("Colori dalla copertina", () => Show_(Part.Colors));
        Link("Copertina nell'overlay", () => { _over = OverPart.Content; Go(Page.Overlay); });
    }

    /// <summary>Un gruppo fatto delle regolazioni nominate: prima le principali, poi le altre. Restituisce se è aperto.</summary>
    bool Block(string title, bool start, EditLevel level, params P[] ids)
    {
        if (Array.TrueForAll(ids, id => Muted(Params.Of(id), level)) || !Part_(title, start, level, ids)) return false;
        Lines(title, level, ids.Select(Params.Of));
        Space(4);
        return true;
    }

    void Edits(EditLevel level, params ReadOnlySpan<P> ids) { _told = null; foreach (var id in ids) Edit(Params.Of(id), level); }

    // ------------------------------------------------------------ sfondo

    void GroundSection()
    {
        var song = Song;
        bool all = _forAll;
        var level = Chosen;
        var look = LookOf(level);
        Edits(level, P.Backdrop);
        string? back = all ? _app.Settings.Global.Names.GetValueOrDefault("picture") : look.Picture;
        bool chosen = back is { Length: > 0 };
        int kind = look.Pick(P.Backdrop);
        bool roams = song.Roams(all);
        if (roams && all) Note("Ogni brano ne riceve uno adatto a parole, genere, energia e colori della copertina. Al prossimo ascolto sarà un altro.");
        else if (roams)
        {
            if (song.Waiting) Note("Lo sfondo compare appena si sanno testo e copertina.");
            else Note($"Per questo ascolto: {Params.Backdrops[kind]}{(Scenario.Because(kind, song.Traits) is { Length: > 0 } because ? $", perché il testo nomina {because}" : "")}. Al prossimo sarà un altro; per tenerlo premi «{SaveText}».");
            if (_ui.Button(Row(32), "Un altro sfondo", enabled: !song.Waiting, tip: "Ne sceglie un altro adatto al brano, con gli stessi effetti. Si può annullare")) _ui.Do(() => { song.Regenerate(Params.Backdrop); Changed(); });
        }
        var row = Split(Row(32), 2);
        if (_ui.Button(row[0], chosen ? Path.GetFileName(back)! : "Foto o video…", tip: "Va dietro al testo, al posto della copertina. Puoi anche trascinare il file sulla finestra"))
            _ui.Do(() => _app.Dialog("Scegli la foto o il video di sottofondo", "Foto e video|" + Artwork.Filter.Split('|')[1] + ";" + VideoWall.Filter + "|Tutti i file|*.*", path => { _app.SetPhoto(path, all); Changed(); }, about: all ? null : song));
        if (_ui.Button(row[1], "La copertina", enabled: chosen || roams || kind != Params.BackImage, tip: all ? "Dietro al testo va sempre la copertina del brano" : "Dietro al testo va la copertina, a ogni ascolto")) _ui.Do(() => { _app.SetPhoto(null, all); Changed(); });
        bool photo = kind is Params.BackImage or Params.BackCover;
        Space(4);
        if (photo) Block("Foto", true, level, P.PhotoMove, P.PhotoForce, P.BackBlur, P.Print, P.PrintMix, P.PhotoLight, P.Relief);
        if (kind == Params.BackCity) Block("Città", true, level, P.Skyline, P.Lamp, P.Rhythm);
        Block("Luce e movimento", true, level, P.BackLight, P.BackSpeed, P.BackScale, P.Phantom);
        Space(4);
        Link("Colori della scena", () => Show_(Part.Colors));
        Link("Pioggia, nebbia e altri effetti", () => Show_(Part.Effects));
    }

    // ------------------------------------------------------------ effetti

    void EffectSection()
    {
        var song = Song;
        bool all = _forAll;
        var level = Chosen;
        Head("Atmosfera");
        if (_app.Settings.RandomLooks && all)
        {
            Note($"Adesso gli effetti li decide ogni brano. Quelli scelti qui si usano solo con «{LookNames[2]}».", Ink.Warn);
            if (_ui.Button(Row(32), $"Usa «{LookNames[2]}»", tip: "Si può cambiare di nuovo in Stile, per tutti i brani")) _ui.Do(() => _app.SetLooks(LookChoice.Fixed));
        }
        Layers(level);
        if (!all)
        {
            if (_ui.Button(Row(32), "Un'altra combinazione", tip: "Cambia soltanto gli effetti qui sopra. Si può annullare")) _ui.Do(() => { song.AnotherAtmosphere(); _layer = -1; Changed(); });
            if (song.Active.Shelf != null && _ui.Button(Row(32), "Riprendi gli effetti che avevi scelto", tip: "Quelli messi a mano in un ascolto passato, senza salvare l'aspetto")) _ui.Do(() => { song.TakeBack(); _layer = -1; Changed(); });
            if (song.Fleeting) Note(_app.Settings.Looks == LookChoice.Identity ? "Scelti per questo ascolto, adatti al brano e allo sfondo. Al prossimo saranno altri; quelli che scegli tu restano." : "Composti per questo ascolto. Al prossimo saranno altri, a meno che tu non salvi l'aspetto.");
        }
        WavesPart(level);

        Group(Params.Effects, level, null, !all, false, OnImage);
        Group(Params.Motes, level, null, !all, false);
    }

    /// <summary>Che cosa si vede: ogni parte dell'immagine si spegne e si riaccende senza perdere le sue regolazioni.</summary>
    void LayerSwitches(SongSession song)
    {
        var hidden = song.Active.Hidden;
        if (!Fold("Mostra o nascondi", false, out _)) return;
        foreach (var (name, _) in Params.Layers.Reverse())
        {
            bool on = !hidden.Contains(name);
            if (_ui.Toggle(Row(32, 0), Params.Title(name), on)) _ui.Do(() => { song.Change(() => { if (!hidden.Remove(name)) hidden.Add(name); }); _app.Refresh(); });
        }
        Space(4);
        Note("Nascondere una parte non cancella le sue regolazioni.");
        if (_ui.Button(Row(32), "Solo il testo", tip: "Nasconde sfondo, particelle, barra audio, copertina ed effetti")) _ui.Do(() => { song.Change(() => { hidden.Clear(); hidden.AddRange(Params.Layers.Select(l => l.Name).Where(n => n != "Testo")); }); _app.Refresh(); });
    }

    /// <summary>Le onde, che cosa seguono, e un modo per vederle senza aspettare la prossima pausa.</summary>
    static readonly P[] WaveOrder = [P.WaveWhen, P.WavePlace, P.Wave, P.WaveForce, P.WaveSize, P.WaveWide, P.WaveLight, P.WaveMove, P.WaveTint, P.WaveX, P.WaveY];

    void WavesPart(EditLevel level)
    {
        var show = Song.Show;
        bool sung = show.Lyrics.Lines.Length > 0, never = show.Silence(0).From == double.MaxValue, on = Waves.On(show.Base, sung), all = level == EditLevel.Global;
        if (!Part_(Params.Title(Params.Waves), true, level, WaveOrder)) return;
        bool behind = Waves.Behind(show.Base);
        Lines(Params.Title(Params.Waves), level, WaveOrder.Select(Params.Of));
        if (all) Note("Automatica: accesa nei brani senza testo; se sta nello sfondo, in tutti. Accesa: sempre, anche mentre si canta.");
        else if (!on && show.Base.Pick(P.WaveWhen) == 0) Note("Questo brano ha il testo, quindi la barra è spenta. Scegli «Accesa» per vederla sempre, anche insieme al testo, o «Solo senza voce» per vederla nelle pause.");
        if (!on) return;
        Note("Nell'anteprima: trascinala per spostarla, l'angolo la ingrandisce" + (Waves.Round(show.Base.Pick(P.Wave)) ? "." : ", il lato la allarga."));
        bool steady = Waves.Steady(show.Base, false, sung), rests = !steady && (!behind || show.Base.Pick(P.WaveWhen) == Waves.Rests);
        if (behind && !rests) Note("Sta dietro a tutto e resta anche mentre si canta: lì si abbassa, per lasciar leggere.");
        else if (steady) Note(Waves.Strip(show.Base, false) > 0 ? "Resta sempre, anche mentre si canta: il testo le lascia una striscia in basso. Se la sposti più su passa dietro alle parole, e lì la sua luce si abbassa."
            : "Resta sempre, anche mentre si canta. Dove passa dietro alle parole la sua luce si abbassa, per lasciar leggere.");
        else if (_ui.Button(Row(32), "Guarda la barra", enabled: !never && _view != View.Rest, tip: "Ripete nell'anteprima una parte senza voce, anche in pausa. «Segui il brano» torna alla musica"))
            _ui.Do(() => { (_rest, _loopSince, _view) = (show.Silence(PreviewTime).From < double.MaxValue ? PreviewTime : 0, Qpc.Now, View.Rest); _app.Refresh(); });
        if (rests) Note(!sung ? "Brano senza testo: la barra lo accompagna dall'inizio alla fine." : never ? "In questo brano la voce non si ferma mai abbastanza a lungo." : "Compare nell'introduzione, nelle pause lunghe del canto e nel finale.");
        Note(!Hears ? "Adesso l'anteprima usa un ritmo di esempio: non c'è musica in ascolto." : _app.Audio != null ? "Segue bassi, medi e alti del file."
            : "Segue il volume del lettore, lo stesso numero che muove il mixer di Windows. L'audio non viene letto né registrato.");
    }

    /// <summary>I livelli di atmosfera, dal più vicino al più lontano, ognuno con le proprie regolazioni.</summary>
    void Layers(EditLevel level)
    {
        var song = Song;
        var layers = song.LayersAt(level, SceneIndex);
        void Alter(Action<List<Effect>> edit) => _ui.Do(() => { song.Change(() => edit(song.OwnLayers(level, _line))); Changed(); });

        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Effects.Find(layers[i].Kind) is not { } kind) continue;
            int index = i;
            var layer = layers[i];
            bool open = _layer == i;
            var row = Row(34, open ? 6 : 4);
            float x = row.Right, side = 30 * S;
            if (_ui.IconButton(new(x -= side, row.Y + 2 * S, side, side), Icon.Delete, "Togli: " + kind.Name)) Alter(list => { list.RemoveAt(index); _layer = -1; });
            if (_ui.IconButton(new(x -= side, row.Y + 2 * S, side, side), Icon.Down, "Più lontano: " + kind.Name, enabled: i > 0)) Alter(list => { (list[index], list[index - 1]) = (list[index - 1], list[index]); if (open) _layer = index - 1; });
            if (_ui.IconButton(new(x -= side, row.Y + 2 * S, side, side), Icon.Up, "Più vicino: " + kind.Name, enabled: i < layers.Count - 1)) Alter(list => { (list[index], list[index + 1]) = (list[index + 1], list[index]); if (open) _layer = index + 1; });
            var eye = new Box(row.X, row.Y + 2 * S, side, side);
            if (_ui.IconButton(eye, layer.On ? Icon.Eye : Icon.Hidden, (layer.On ? "Spegni: " : "Accendi: ") + kind.Name, layer.On, ink: layer.On ? Ink.Text : null, toggles: true)) Alter(list => list[index].On = !list[index].On);
            var body = new Box(eye.Right + 4 * S, row.Y, x - eye.Right - 8 * S, row.H);
            int id = Ui.Id("livello", i);
            _ui.Say("Regola: " + kind.Name, open ? "aperto" : "chiuso");
            _ui.Tell(id, Role.Button, "", body, open);
            if (_ui.Click(id, body, "Regola: " + kind.Name)) _ui.Do(() => _layer = open ? -1 : index);
            _painter.Fill(body, open ? Ink.Selected : _ui.Surface(id, body), 6 * S);
            _ui.Letter(body.Inset(10 * S, 0), kind.Name + (layer.Front && kind.Pass != EffectPass.Glass ? "  ·  davanti" : ""), open ? Ink.OnSelected : layer.On ? Ink.Text : Ink.Faint, Ui.Body, 0, open);
            if (open) LayerPart(level, index, layer, kind);
        }

        var names = Effects.All.Select(e => $"{e.Category}  ·  {e.Name}").ToArray();
        if (layers.Count >= Effects.Most) Note($"Al massimo {Effects.Most} livelli insieme.");
        else _ui.Dropdown(Ui.Id("aggiungi", level), Row(32), "Aggiungi un effetto…", () => names, i => { song.Change(() => { var list = song.OwnLayers(level, _line); list.Add(Effects.New(Effects.All[i].Key)); _layer = list.Count - 1; }); Changed(); }, _limits);
        if (Peek(level)?.Effects != null && _ui.Button(Row(32), level == EditLevel.Global ? "Togli questa atmosfera da tutti i brani" : "Torna all'atmosfera " + (level == EditLevel.Scene ? "del brano" : song.Active.Take != null ? "di questo ascolto" : "dello stile")))
            _ui.Do(() => { song.Change(() => Peek(level)!.Effects = null); _layer = -1; Changed(); });
    }

    void LayerPart(EditLevel level, int index, Effect layer, EffectKind kind)
    {
        var song = Song;
        void Put(Action<Effect> change) { change(song.OwnLayers(level, _line)[index]); song.Touch(); Changed(); }
        void Bar(string label, float value, float min, float max, float origin, Action<Effect, float> set, bool degrees = false) =>
            Slide(label, value, min, max, origin, v => degrees ? $"{v:0}°" : $"{v * 100:0}%", v => Put(e => set(e, v)), song.Begin);

        var start = kind.Start;
        Bar("Intensità", layer.Amount, 0, 2, start.Amount, (e, v) => e.Amount = v);
        Bar("Densità", layer.Density, 0, 1, start.Density, (e, v) => e.Density = v);
        Bar("Velocità", layer.Speed, 0, 3, start.Speed, (e, v) => e.Speed = v);
        if (kind.Turns) Bar("Direzione", layer.Angle, -180, 180, start.Angle, (e, v) => e.Angle = MathF.Round(v), true);
        Bar("Dimensione", layer.Size, .3f, 3, start.Size, (e, v) => e.Size = v);
        Bar("Opacità", layer.Opacity, 0, 1, start.Opacity, (e, v) => e.Opacity = v);
        Bar("Profondità", layer.Depth, 0, 1, start.Depth, (e, v) => e.Depth = v);

        var line = Row(28, 6);
        _ui.Letter(line, "Colore del livello", Ink.Dim);
        var swatch = new Box(line.Right - 48 * S, line.Y + 2 * S, 48 * S, 24 * S);
        uint now = (uint)(layer.Color ?? Song.Show.Base.Pick(P.Spark));
        if (layer.Color == null) _ui.Letter(line with { W = line.W - 58 * S }, "quello del brano", Ink.Faint, Ui.Small, 1);
        else if (_ui.Button(new(swatch.X - 104 * S, line.Y, 96 * S, 28 * S), "Del brano", tip: "Torna a seguire i colori del brano")) _ui.Do(() => { song.Begin(); Put(e => e.Color = null); });
        _painter.Fill(swatch, 0xFF000000 | now, 5 * S);
        _painter.Stroke(swatch, _ui.Over(swatch) ? Ink.Text : Ink.Edge, 5 * S);
        int id = Ui.Id("colore livello", index);
        _ui.See("colore " + id, swatch);
        _ui.Tell(id, Role.Button, "Colore del livello", swatch);
        if (_ui.Opener(id, swatch, "Scegli il colore del livello")) _ui.Do(() => _ui.OpenColors(id, swatch, _limits, now, Suggested(), song.Begin, c => Put(e => e.Color = c)));
        if (kind.Pass != EffectPass.Glass && _ui.Toggle(Row(32, 10), "Davanti al testo", layer.Front, "Spento: passa dietro al testo e alla copertina")) _ui.Do(() => { song.Begin(); Put(e => e.Front = !e.Front); });
        if (kind.Key == "storm" && _app.Settings.FlashProtection) Note("Con la protezione dai lampi attiva, i fulmini sono un chiarore lento dentro le nuvole.");
    }
}
