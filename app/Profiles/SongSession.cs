using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Profiles;

/// <summary>A quale livello vale una modifica. Ogni livello vince su quello precedente senza cancellarlo.</summary>
enum EditLevel { Global, Song, Scene, Line, Word }

/// <summary>Il brano attivo con il suo profilo: applica le modifiche, le annulla e le salva.</summary>
sealed class SongSession
{
    const int MostSteps = 100;
    public static readonly string[] FontNames = ["text", "display", "voice"];

    readonly Store _store;
    readonly Settings _settings;
    readonly List<Step> _undo = [], _redo = [];
    /// <summary>Un punto a cui tornare. Testo, file da cui viene e stato delle correzioni vanno sempre insieme.</summary>
    /// <param name="Global">Le scelte per tutti i brani com'erano prima della modifica.</param>
    /// <param name="After">Com'erano dopo, se la modifica le ha cambiate. Nullo se riguardava solo il brano.</param>
    /// <param name="Listening">In quale ascolto è avvenuta.</param>
    sealed record Step(byte[] Profile, LyricSheet Lyrics, string? LyricsFile, bool LyricsEdited, Patch Global, int Listening, Patch? After = null);
    bool _keeping;                                        // configurazione da mettere da parte appena il profilo è su disco
    int _listening;                                       // quale ascolto è, da quando il brano è aperto; zero se lo si guarda soltanto
    Take? _first;                                         // la composizione con cui l'ascolto è cominciato
    (GenerationMode Mode, string? Style, ulong Seed, int Redone) _from;     // e per quale versione era stata fatta

    public Track Track { get; }
    public string Key => Profile.Key ?? Track.Key;
    public SongProfile Profile { get; private set; }
    public LyricSheet Lyrics { get; private set; }
    public Show Show { get; private set; }
    public Features Features { get; private set; }
    public Variant Active => Profile.Active;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    /// <summary>Istante dell'ultima modifica non ancora salvata, zero se è tutto su disco.</summary>
    public double UnsavedSince { get; private set; }
    /// <summary>Vero se i tempi sono stati modificati a mano: vanno scritti in un file dell'utente, non sull'originale.</summary>
    public bool LyricsEdited { get; private set; }
    /// <summary>Vero se i tempi in uso li ha corretti l'utente, già scritti su disco oppure no.</summary>
    public bool HandMade => LyricsEdited || _store.IsEdited(LyricsFile);
    /// <summary>File da cui viene il testo.</summary>
    public string? LyricsFile { get; set; }
    /// <summary>Vero se dall'ultimo "Salva configurazione brano" qualcosa è cambiato.</summary>
    public bool Drifted { get; private set; }
    public bool CanRevert => Drifted && _store.HasKept(Key);

    public SongSession(Store store, Settings settings, Track track, SongProfile profile, LyricSheet lyrics, Envelope? audio)
    {
        (_store, _settings, Track, Profile, Lyrics) = (store, settings, track, profile, lyrics);
        Features = Features.Of(lyrics, audio?.Loudness, track.Title);
        Show = new Show(track, lyrics, Active, settings.Global, Limits(settings), Features);
        Drifted = profile.Saved != null && !store.IsKept(Key);
    }

    /// <summary>Valori imposti dalle impostazioni di accessibilità: vincono su qualsiasi preset.</summary>
    public static Patch? Limits(Settings settings)
    {
        if (!settings.Calm && !settings.FlashProtection) return null;
        var patch = new Patch();
        patch.Set(P.Flash, 0);
        if (settings.Calm)
            foreach (var (id, value) in new[] { (P.Entrance, 1f), (P.Motion, 0), (P.Camera, 0), (P.Trail, 0), (P.Glitch, 0), (P.Liquid, 0), (P.Beat, 0), (P.Pulse, .4f), (P.BackSpeed, .25f), (P.PhotoMove, 0), (P.MotesSpeed, .25f), (P.PropSpin, .2f), (P.PropEnter, 1), (P.PropLeave, 1), (P.Scanlines, 0), (P.WaveForce, .35f), (P.Rhythm, 0) })
                patch.Set(id, value);
        return patch;
    }

    // ------------------------------------------------------------ modifiche

    /// <summary>Da chiamare prima di una modifica: ne ricorda il punto di partenza.</summary>
    public void Begin()
    {
        Decide();                                             // chi modifica vuole vedere su che cosa: non si aspetta più
        _undo.Add(Snapshot());
        if (_undo.Count > MostSteps) _undo.RemoveAt(0);
        _redo.Clear();
    }

    /// <summary>Da chiamare dopo una modifica: la mostra subito e la salva poco dopo.</summary>
    /// <param name="rebuild">Vero se riguarda singole frasi o parole.</param>
    public void Touch(bool rebuild = false)
    {
        if (_undo.Count > 0) _undo[^1] = _undo[^1] with { After = Same(_settings.Global, _undo[^1].Global) ? null : _settings.Global.Copy() };
        Reshow(rebuild);
    }

    void Reshow(bool rebuild)
    {
        Renew();
        if (rebuild) Show.Rebuild();
        Mark();
    }

    /// <summary>Lo stesso spettacolo con un altro font, per farlo vedere prima di sceglierlo. Non tocca nulla di ciò che verrà salvato.</summary>
    public Show Try(EditLevel level, int line, int word, string key, string font)
    {
        var (variant, global) = (Active.Copy(), _settings.Global);
        if (level == EditLevel.Global) (global = global.Copy()).Names[key] = font;
        else PatchOf(variant, level, line, word).Names[key] = font;
        return new Show(Track, Lyrics, variant, global, Limits(_settings), Features);
    }

    /// <summary>L'aspetto come sarebbe senza le modifiche al brano, oppure senza le scelte per tutti: è lì che torna un valore quando lo si azzera.</summary>
    public Look Without(bool all)
    {
        if (all) return StyleLibrary.Generate(Active, Features, null).Look;
        var bare = Active.Copy();
        bare.Look = new();
        return StyleLibrary.Generate(bare, Features, _settings.Global).Look;
    }

    /// <summary>L'aspetto che verrebbe dalle sole scelte per tutti i brani, senza niente di ciò che si è scelto o salvato qui.</summary>
    public Look General() => Generated(Active, _settings.Global);

    /// <summary>Ricalcola l'aspetto dopo un cambiamento che non riguarda questo brano: impostazioni o scelte per tutti.</summary>
    public void Renew() => Show.Apply(Active, _settings.Global, Limits(_settings), Features);

    void Mark() { UnsavedSince = Touched = Sync.Qpc.Now; Drifted = Profile.Saved != null; }
    /// <summary>Quando l'utente ha modificato qualcosa l'ultima volta; zero se in questa sessione non lo ha fatto.</summary>
    public double Touched { get; private set; }

    /// <summary>Riprende da un'altra sessione dello stesso brano le modifiche non ancora scritte su disco.</summary>
    public void Resume(SongSession draft) { Mark(); Touched = 0; if (draft.Lyrics == Lyrics) (LyricsFile, LyricsEdited) = (draft.LyricsFile, draft.LyricsEdited); _keeping = draft._keeping; }

    public void Change(Action edit, bool rebuild = false) { Begin(); edit(); Touch(rebuild); }

    Step Snapshot() => new(JsonSerializer.SerializeToUtf8Bytes(Profile, StoreJson.Default.SongProfile), Lyrics, LyricsFile, LyricsEdited, _settings.Global.Copy(), _listening);

    /// <summary>Riprende i passi indietro di un'altra sessione dello stesso brano, se qui non si è ancora toccato nulla.</summary>
    public void Inherit(SongSession before)
    {
        if (before == this || before.Key != Key || _undo.Count + _redo.Count > 0) return;
        _undo.AddRange(before._undo);
        _redo.AddRange(before._redo);
    }

    public void Undo() => Restore(_undo, _redo);
    public void Redo() => Restore(_redo, _undo);

    void Restore(List<Step> from, List<Step> to)
    {
        if (from.Count == 0) return;
        var step = from[^1];
        to.Add(Snapshot() with { Global = step.After ?? step.Global, After = step.After == null ? null : step.Global });
        from.RemoveAt(from.Count - 1);
        var (saved, take) = (Profile.Saved, Active.Take); // annullare una modifica non cancella il salvataggio
        Profile = JsonSerializer.Deserialize(step.Profile, StoreJson.Default.SongProfile)!;
        Profile.Saved = saved;
        // Si annulla una modifica, non un ascolto: gli effetti restano quelli che si stanno vedendo.
        if (step.Listening != _listening) { Clean(); if (Renews(Active)) Active.Take = take; Compose(); }
        if (step.After is { } after) Back(_settings.Global, after, step.Global);
        // Le correzioni stanno in un file solo, che nel frattempo può avere ricevuto altri tempi: tornando a questi si riscrive.
        bool edited = step.LyricsEdited || _store.IsEdited(step.LyricsFile) && (step.Lyrics != Lyrics || LyricsEdited);
        // Lo stesso vale se il file di quel testo intanto è stato riscritto, per esempio da una nuova ricerca, o non c'è più.
        edited |= step.Lyrics != Lyrics && step.LyricsFile != null && (!LyricsEdited && step.LyricsFile == LyricsFile || !File.Exists(step.LyricsFile));
        if (step.Lyrics != Lyrics) UseLyrics(step.Lyrics, edited);
        (LyricsFile, LyricsEdited, _keeping) = (step.LyricsFile, edited, false);
        Reshow(true);
    }

    static byte[] Print(Patch patch) => JsonSerializer.SerializeToUtf8Bytes(patch, StoreJson.Default.Patch);
    static bool Same(Patch a, Patch b) => Print(a).AsSpan().SequenceEqual(Print(b));

    /// <summary>Riporta le scelte per tutti com'erano prima di una modifica, ma solo dove quella modifica le aveva cambiate: ciò che è stato scelto dopo, anche da un altro brano, resta.</summary>
    static void Back(Patch now, Patch after, Patch before)
    {
        Each(now.Values, after.Values, before.Values);
        Each(now.Names, after.Names, before.Names);
        static bool Alike(List<Effect>? a, List<Effect>? b) => Same(new() { Effects = a }, new() { Effects = b });
        if (!Alike(after.Effects, before.Effects) && Alike(now.Effects, after.Effects)) now.Effects = before.Effects?.ConvertAll(e => e.Copy());

        static void Each<V>(SortedDictionary<string, V> now, SortedDictionary<string, V> after, SortedDictionary<string, V> before)
        {
            static (bool, V?) In(SortedDictionary<string, V> all, string key) => (all.TryGetValue(key, out var value), value);
            foreach (var key in after.Keys.Union(before.Keys))
            {
                if (In(after, key).Equals(In(before, key)) || !In(now, key).Equals(In(after, key))) continue;
                if (before.TryGetValue(key, out var old)) now[key] = old; else now.Remove(key);
            }
        }
    }

    // Ciò che si scopre sul brano cambia l'aspetto ma non è una modifica dell'utente: non c'è nulla da salvare.
    public void SetLoudness(float loudness) => Learn(Features with { Loudness = loudness });
    public void SetCover(PixelImage? cover)
    {
        var colors = cover == null ? null : CoverColors.From(cover);
        // La copertina può arrivare quando il brano è già sullo schermo: i colori ci passano, non ci saltano.
        bool turns = colors != null && colors != Features.Cover;
        Features = Features with { Cover = colors };
        Show.Apply(Active, _settings.Global, Limits(_settings), Features, turns);
    }
    void Learn(Features features) { Features = features; Renew(); }

    /// <summary>Che cosa dice del brano l'archivio aperto, se ha risposto.</summary>
    public CatalogNote? Facts { get; private set; }
    /// <summary>Vero se dall'archivio non arriverà altro: ha risposto, oppure la ricerca è spenta.</summary>
    public bool Looked { get; private set; }
    /// <summary>Vero se a questo ascolto servono ancora notizie sul suo artista.</summary>
    public bool Wonders => Renews(Active) && !Looked && (Artist is not { Genres: not null } artist || !_settings.FreshLooks && !artist.Settled);

    /// <param name="looked">Vero se dall'archivio non arriverà altro.</param>
    public void SetFacts(CatalogNote? facts, bool looked)
    {
        (Facts, Looked) = (facts, looked);
        if (facts != null) Direction.Learn(_store.Gallery, Track, facts);
    }

    /// <summary>Il carattere del brano, con tutto ciò che se ne sa adesso.</summary>
    public Traits Traits { get { var (genres, year) = Direction.About(_store.Gallery, Track, Facts); return Traits.Of(Features, genres, year, Direction.Energy(Features, genres)); } }

    /// <summary>
    /// Copertina, testo e notizie possono arrivare quando la composizione è già sullo schermo. Finché nessuna parola è ancora comparsa il linguaggio e i colori
    /// possono tenerne conto; da lì in poi restano come sono. Sfondo ed effetti no: una volta scelti non cambiano più fino al prossimo ascolto.
    /// </summary>
    /// <param name="time">A che punto è il brano.</param>
    /// <returns>Vero se l'aspetto è cambiato.</returns>
    public bool Revise(double time)
    {
        if (_listening == 0 || _settings.FreshLooks || !Renews(Active) || Active.Take is not { } take || take != _first || Touched > 0) return false;
        double from = Lyrics.Lines.Length > 0 ? Lyrics.Lines[0].Start - 1.2 : 12;
        if (time > Math.Max(from, 2.5)) return false;
        var spoken = Speak().Take;
        if (Seen(spoken) == Seen(take)) return false;
        // Ciò che si è già visto, senza le scelte dell'utente: quelle stanno per conto loro, e chi le toglie deve ritrovare l'aspetto dell'ascolto.
        var plain = Active.Copy();
        (plain.Look, plain.Take) = (new(), take);
        var fresh = Scenario.Carry(take, spoken, StyleLibrary.Generate(plain, Features, null).Look);
        (Active.Take, _first) = (fresh, fresh);
        Show.Apply(Active, _settings.Global, Limits(_settings), Features, true);
        return true;

        static string Seen(Take take) => $"{take.Style}|{take.Energy:0.0}|{take.Feeling}|{take.Look.Values.GetValueOrDefault("print")}|{string.Join('|', take.Look.Names.Values)}";
    }

    (Take Take, string Sign) Speak(bool other = false) => Direction.Compose(Track, Facts, Looked, Active, Features, _store.Gallery, other);

    /// <summary>Una composizione per la versione attiva: linguaggio, sfondo, effetti.</summary>
    /// <param name="other">Vero se l'utente ha chiesto un altro aspetto.</param>
    /// <param name="settled">Vero se lo stile è stato appena scelto dall'utente.</param>
    Take Direct(bool other = false, bool settled = false)
    {
        if (_settings.FreshLooks) return Atmosphere.Compose(Active, Features, _settings.Global, Recent(), _settings.Calm, settled, Traits, Trace.Sign(Key));
        var (take, sign) = Speak(other);
        return Stage(take, sign);
    }

    Take Stage(Take take, string sign, bool keep = false) => Scenario.Choose(take, StyleLibrary.Find(take.Style)!, Active, Features, Traits, _settings.Global, take.Roots.GetValueOrDefault(Params.Backdrop), sign, Recent(), Trace.Sign(Key), _settings.Calm,
        Active.Mode == GenerationMode.Hybrid, keep);

    /// <summary>Vero mentre sfondo ed effetti di questo ascolto aspettano testo, copertina o notizie per essere scelti.</summary>
    public bool Waiting => Renews(Active) && Active.Take is { Waiting: true };

    /// <summary>Sceglie sfondo ed effetti di un ascolto che li aspettava, con ciò che si sa adesso. Compaiono piano, dal buio.</summary>
    /// <param name="shown">Vero se il brano è già sullo schermo; falso se nessuno l'ha ancora visto.</param>
    public void Decide(bool shown = true)
    {
        if (!Waiting || Active.Take is not { } take) return;
        // Con composizioni sempre nuove lo stile è già stato sorteggiato: resta quello.
        var (spoken, sign) = _settings.FreshLooks ? (take with { Energy = Features.Energy, Theme = Features.Theme, Feeling = Features.Mood?.Main ?? Feeling.Plain }, "") : Speak();
        var made = Stage(spoken with { Seed = take.Seed }, sign);
        if (_first == take) _first = made;
        Active.Take = made;
        Remember();
        Show.Apply(Active, _settings.Global, Limits(_settings), Features, shown, shown);
    }

    /// <summary>Vero se lo sfondo lo sceglie Strofa: nel brano, o per tutti i brani.</summary>
    public bool Roams(bool all) => all ? _settings.RandomLooks && (Scenario.Asks(_settings.Global) ?? true) : Renews(Active) && Scenario.Free(Active, _settings.Global) && Active.Take?.Place?.Has(P.Backdrop) == true;
    /// <summary>Vero se per il brano, o per tutti, si può lasciar scegliere lo sfondo a Strofa.</summary>
    public bool CanRoam(bool all) => all ? _settings.RandomLooks : Renews(Active) && !Active.Frozen.Has(P.Backdrop) && StyleLibrary.Find(Show.StyleName) is not { Custom: true };

    /// <summary>Lascia scegliere lo sfondo a Strofa, togliendo quello voluto a mano. Gli effetti restano. Si può annullare.</summary>
    public void Roam(bool all) => Change(() =>
    {
        var patch = all ? _settings.Global : Active.Look;
        Templates.Release(patch);
        // Se per tutti i brani ne è stato voluto uno, o lo stile ne ha uno suo, per questo va detto apertamente.
        if (!all && (Scenario.Asks(_settings.Global) == false || Active.Mode == GenerationMode.Hybrid)) patch.Names[Templates.Mark] = Templates.Auto;
        if (!Renews(Active) || Active.Take is not { Waiting: false } take || take.Place?.Has(P.Backdrop) == true || !Scenario.Free(Active, _settings.Global)) return;
        Active.Take = Stage(take, "", keep: true);
        if (_first == take) _first = Active.Take;
    });

    /// <summary>L'identità con cui si vedono i brani di questo artista; nulla se non se ne è ancora decisa una.</summary>
    public ArtistIdentity? Artist => _store.Gallery.Find(Direction.KeyOf(Track.Artist));

    /// <summary>Un altro linguaggio visivo per tutti i brani di questo artista che non hanno un aspetto fissato.</summary>
    public void UseWorld(string world) { Direction.Choose(_store.Gallery, Track.Artist, world); Hear(); }
    /// <summary>Toglie la scelta fatta a mano: decide di nuovo la direzione artistica.</summary>
    public void FreeWorld() { Direction.Forget(_store.Gallery, Track.Artist); Hear(); }

    /// <summary>
    /// I colori seguono la copertina, in questo brano o in tutti: quelli fissati a mano a quel livello si tolgono, perché la coprirebbero.
    /// Chi dopo ne sceglie uno, tiene il suo. Si può annullare.
    /// </summary>
    public void FollowCover(bool all) => Change(() => Follow(all));

    void Follow(bool all)
    {
        var patch = all ? _settings.Global : Active.Look;
        foreach (var id in Params.Tones) patch.Clear(id);
        patch.Set(P.Palette, 1);
        if (all) return;
        Unlock(Params.Colors);
        (Active.KeptColors, Active.KeptFollows, Active.KeptFixed) = (null, true, null);
    }

    /// <summary>I colori fissati a mano che impediscono al brano di seguire la copertina.</summary>
    /// <param name="all">Quelli per tutti i brani invece di quelli di questo.</param>
    public P[] Fixed(bool all) => all && (Active.Look.Has(P.Palette) || Active.Kept != null) ? [] : [.. Params.Tones.Where((all ? _settings.Global : Active.Look).Has)];

    /// <summary>Scena pronta per questo brano o per tutti.</summary>
    public void UseTemplate(bool all, int template) => Change(() =>
    {
        Templates.Put(all ? _settings.Global : Active.Look, template);
        if (all) Templates.Put(Active.Look, 0);
        else if (template == 0 && Templates.In(Active.Kept ?? _settings.Global) > 0)
        {
            // Il modello viene da sotto: per uscirne solo qui servono i valori dello stile, scritti nel brano.
            var own = Generated(Active, null);
            // Lo sfondo no, se lo sceglie Strofa: quello che c'è va bene anche con lo stile.
            bool roams = Roams(false);
            foreach (var id in Templates.Owned) if (!roams || !Templates.Placed(id)) Active.Look.Set(id, own[id]);
        }
    });

    /// <summary>L'aspetto che darebbe la generazione, senza la configurazione salvata e senza modifiche al brano.</summary>
    Look Generated(Variant variant, Patch? global)
    {
        var bare = variant.Copy();
        (bare.Kept, bare.Look) = (null, new());
        return StyleLibrary.Generate(bare, Features with { Cover = null }, global).Look;
    }

    /// <summary>Mostra o nasconde la copertina, e nient'altro: stile, posto, dimensione e animazioni del testo restano quelli scelti.</summary>
    public void UseCover(bool on) => Change(() =>
    {
        int now = Show.Base.Pick(P.Prop);
        if (!on) { Active.LastProp = now; Active.Look.Set(P.Prop, 0); return; }
        if (Active.Hidden.Remove(Params.Prop)) { Renew(); if (Show.Base.Pick(P.Prop) > 0) return; }
        // Chi non ne aveva mai avuta una la trova accanto al testo, che si sposta quanto serve per non finirci sopra.
        if (Active.LastProp == 0) Active.Look.Set(P.PropBeside, 1);
        Active.Look.Set(P.Prop, Active.LastProp > 0 ? Active.LastProp : Params.Sleeve);
    });

    // ------------------------------------------------------------ ascolti

    /// <summary>Vero se una versione si compone a ogni ascolto, nell'identità dell'artista o del tutto nuova, perché nessuno ha fissato una configurazione.</summary>
    bool Renews(Variant variant) => _settings.RandomLooks && Profile.Saved == null && variant.Kept == null;
    /// <summary>Vero se il prossimo ascolto avrà altri effetti.</summary>
    public bool Fleeting => Renews(Active);

    /// <summary>
    /// Comincia un ascolto: una composizione nuova, se il brano non ha una configurazione salvata. Non è una modifica, quindi non c'è nulla da salvare
    /// né da annullare. Vale anche quando la casualità si accende o si spegne.
    /// </summary>
    /// <param name="ready">Falso se del brano si aspetta ancora qualcosa: sfondo ed effetti si sceglieranno con <see cref="Decide"/>.</param>
    public void Hear(bool ready = true)
    {
        _listening++;
        Clean();
        Compose(wait: !ready);
        (_first, _from) = (Active.Take, Origin(Active));
        Renew();
    }

    static (GenerationMode, string?, ulong, int) Origin(Variant variant) => (variant.Mode, variant.Style, variant.Seed, variant.Seeds.Count);

    /// <summary>Lo stesso ascolto di prima, in una sessione nuova: di un brano si è saputa la durata, o il lettore era sparito un momento.</summary>
    public void Resume(Take take)
    {
        _listening++;
        if (Renews(Active)) Active.Take = take;
        (_first, _from) = (Active.Take, Origin(Active));
        Renew();
    }

    /// <summary>Toglie ciò che resta degli ascolti passati, senza perdere ciò che si era scelto a mano.</summary>
    void Clean()
    {
        foreach (var variant in Profile.Variants.Where(v => v.Kept == null && Profile.Saved == null))
        {
            // Solo chi vuole effetti nuovi a ogni ascolto perde di vista quelli scelti a mano: con un'identità le scelte restano.
            if (_settings.Looks == LookChoice.Fresh) variant.Shelve(); else if (_settings.Looks == LookChoice.Fixed) variant.Unshelve();
            variant.Take = null;
        }
    }

    /// <summary>Dà una composizione alla versione attiva, se deve averne una e non ce l'ha.</summary>
    /// <param name="settled">Vero se lo stile è stato appena scelto dall'utente: il suo sfondo non va cambiato.</param>
    /// <param name="wait">Vero se per sfondo ed effetti è presto.</param>
    void Compose(bool settled = false, bool wait = false)
    {
        if (_listening == 0 || !Renews(Active) || Active.Take != null) return;
        if (!wait) { Active.Take = Direct(settled: settled); Remember(); return; }
        var take = _settings.FreshLooks ? Direct() : Speak().Take;
        Active.Take = Scenario.Wait(take, StyleLibrary.Find(take.Style)!, Active, _settings.Global);
    }

    Trace[] Recent() => [.. _settings.RecentLooks.Select(Trace.Parse)];

    void Remember()
    {
        var (look, style, _) = StyleLibrary.Generate(Active, Features with { Cover = null }, _settings.Global);
        _settings.RecentLooks.Insert(0, Trace.Of(style.Name, look, Trace.Sign(Key)).Format());
        if (_settings.RecentLooks.Count > Scenario.Remembered) _settings.RecentLooks.RemoveRange(Scenario.Remembered, _settings.RecentLooks.Count - Scenario.Remembered);
    }

    /// <summary>Un'altra combinazione di effetti, senza toccare il resto. Vale come una scelta fatta a mano.</summary>
    public void AnotherAtmosphere() => Change(() =>
    {
        var show = Show.Base;
        Active.Look.Effects = Atmosphere.Another(show, StyleLibrary.Find(Show.StyleName) ?? new(), Traits, Active.Take?.Energy ?? Features.Energy, [Trace.Of(Show.StyleName, show), .. Recent()], _settings.Calm);
    });

    /// <summary>Riprende gli effetti scelti a mano in un ascolto passato.</summary>
    public void TakeBack() => Change(() => Active.Unshelve());

    // ------------------------------------------------------------ livelli di atmosfera

    /// <summary>I livelli visibili a un livello di modifica, propri o ereditati.</summary>
    public IReadOnlyList<Effect> LayersAt(EditLevel level, int scene) => Own(level, scene)?.Effects ?? Inherited(level);

    Patch? Own(EditLevel level, int scene) => level switch { EditLevel.Global => _settings.Global, EditLevel.Scene => Active.Scenes.GetValueOrDefault(scene), _ => Active.Look };

    List<Effect> Inherited(EditLevel level) => level == EditLevel.Global ? []
        : level == EditLevel.Scene && Active.Look.Effects is { } own ? own
        : Active.Kept is { } kept ? kept.Effects ?? [] : Active.Take?.Look.Effects ?? _settings.Global.Effects ?? StyleLibrary.Find(Show.StyleName)?.Look.Effects ?? [];

    /// <summary>Elenco modificabile dei livelli: alla prima modifica quelli ereditati si copiano qui. Va chiamato dopo <see cref="Begin"/>.</summary>
    public List<Effect> OwnLayers(EditLevel level, int line)
    {
        var from = Inherited(level);
        var patch = PatchOf(level, line, 0);
        return patch.Effects ??= from.ConvertAll(e => e.Copy());
    }

    /// <summary>Foto di sottofondo per questo brano o per tutti. Nulla: la copertina del brano. Chi sceglie una foto vuole vederla: lo sfondo diventa quello.</summary>
    public void UsePhoto(bool all, string? path) => Change(() =>
    {
        var patch = all ? _settings.Global : Active.Look;
        var names = patch.Names;
        if (path != null && Show.Base.Pick(P.Backdrop) != Params.BackImage)
        {
            patch.Set(P.Backdrop, Params.BackImage);
            patch.Set(P.BackBlur, .08f);
            patch.Set(P.BackLight, Math.Max(1.9f, Show.Base[P.BackLight]));
        }
        else if (path == null)
        {
            // Dietro va la copertina, ed è una scelta: Strofa non ne mette un altro.
            patch.Set(P.Backdrop, Params.BackImage);
            names[Templates.Mark] = Templates.Mine;
        }
        if (path != null) { names["picture"] = path; names.Remove(Templates.Mark); }
        else if (!all && _settings.Global.Names.ContainsKey("picture")) names["picture"] = "";
        else names.Remove("picture");
        if (all) Active.Look.Names.Remove("picture");
    });

    /// <summary>Un altro testo, scelto dall'utente. Contenuto, file e stato delle correzioni cambiano insieme e insieme si annullano.</summary>
    public void AssignLyrics(string path, LyricSheet lyrics)
    {
        Begin();
        Profile.LyricsPath = LyricsFile = path;
        UseLyrics(lyrics, edited: false);
        Mark();
    }

    /// <param name="edited">Vero se i tempi vengono dall'editor e quindi vanno salvati; falso se il testo è quello di un file, che resta com'è.</param>
    public void UseLyrics(LyricSheet lyrics, bool edited)
    {
        Lyrics = lyrics;
        Features = Features.Of(lyrics, Features.Loudness, Track.Title) with { Cover = Features.Cover };
        Show = new Show(Track, lyrics, Active, _settings.Global, Limits(_settings), Features);
        LyricsEdited = edited;
        if (edited) Mark();
    }

    /// <summary>Il livello di modifiche richiesto; viene creato se manca.</summary>
    public Patch PatchOf(EditLevel level, int line, int word) => level == EditLevel.Global ? _settings.Global : PatchOf(Active, level, line, word);
    Patch PatchOf(Variant variant, EditLevel level, int line, int word) => level switch
    {
        EditLevel.Song => variant.Look,
        EditLevel.Scene => At(variant.Scenes, line < Show.SceneOf.Length ? Show.SceneOf[line] : 0),
        EditLevel.Line => At(variant.Lines, line),
        _ => At(variant.Words, $"{line}:{word}"),
    };

    static Patch At<K>(SortedDictionary<K, Patch> patches, K key) where K : notnull
    {
        if (!patches.TryGetValue(key, out var patch)) patches[key] = patch = new();
        return patch;
    }

    // ------------------------------------------------------------ generazione

    /// <summary>
    /// Chi da un preset scritto per il brano passa a un altro stile comincia una versione nuova: il preset resta tra le versioni, intatto.
    /// </summary>
    void Branch()
    {
        if (Active.Score == null) return;
        var copy = Active.Copy();
        (copy.Score, copy.Name, copy.Favourite) = (null, $"Versione {Profile.Variants.Count + 1}", false);
        Profile.Variants.Add(copy);
        Profile.Current = Profile.Variants.Count - 1;
    }

    /// <summary>Nuovo aspetto. I gruppi bloccati restano com'erano, le modifiche a frasi e parole anche.</summary>
    public void Regenerate()
    {
        Begin();
        Branch();
        Active.Kept = null;
        if (_settings.RandomLooks)
        {
            Active.Shelve();
            Active.Take = Direct(other: true);
            Remember();
            Touch();
            return;
        }
        Active.Take = null;
        string before = Describe();
        // Si evita di ripresentare un risultato indistinguibile da quello attuale.
        for (int attempt = 0; attempt < 12; attempt++)
        {
            Active.Seed = NewSeed();
            foreach (var group in Active.Seeds.Keys.Except(Active.Locked).ToArray()) Active.Seeds.Remove(group);
            if (StyleLibrary.Find(Show.StyleName) is { Custom: true }) foreach (var group in Params.Generated.Except(Active.Locked)) Active.Seeds[group] = NewSeed();
            Touch();
            if (Describe() != before) break;
        }
    }

    public void Regenerate(string group) => Change(() =>
    {
        Branch();
        Unlock(group);
        // I colori possibili sono pochi: si evita di ridare quelli di prima.
        var before = Show.Base.Colors;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            if (Active.Take is { } take)
            {
                // Rigenerare lo sfondo, se lo ha scelto Strofa, vuol dire sceglierne un altro che stia bene con gli stessi effetti.
                bool roams = group == Params.Backdrop && Roams(false) && !take.Waiting;
                Active.Take = take = take.Reseed(group, NewSeed());
                if (roams) { Active.Take = Stage(take, "", keep: true); Remember(); }
            }
            else Active.Seeds[group] = NewSeed();
            if (Active.Kept is { } kept)
            {
                // Il resto della configurazione salvata non si muove.
                var fresh = Generated(Active, _settings.Global);
                foreach (var p in Params.In(group)) kept.Set(p.Id, fresh[p.Id]);
                fresh.CopyNames(group, kept.Names);
                if (group == Params.Colors) (Active.KeptColors, Active.KeptFollows, Active.KeptFixed) = (Shades(Active, null), true, Covering(Active, _settings));
            }
            if (group != Params.Colors) return;
            Renew();
            if (!Show.Base.Colors.AsSpan().SequenceEqual(before)) return;
        }
    });

    /// <summary>
    /// I colori che si vedono in una versione, se seguono la copertina: anche quando non è ancora arrivata, e per ora sono quelli dello stile.
    /// Quelli che l'utente ha scelto per il brano non ci sono, perché restano a parte.
    /// </summary>
    int[]? Shades(Variant variant, Patch? kept)
    {
        var bare = variant.Copy();
        bare.Kept = kept;
        foreach (var id in Params.Tones) bare.Look.Clear(id);
        var look = StyleLibrary.Generate(bare, Features, _settings.Global).Look;
        return look.Pick(P.Palette) == 1 ? look.Colors : null;
    }

    /// <summary>I colori fissati per tutti i brani che in una versione coprono quelli della copertina.</summary>
    static Patch? Covering(Variant variant, Settings settings)
    {
        if (variant.Look.Has(P.Palette) || !Params.Tones.Any(settings.Global.Has)) return null;
        var patch = new Patch();
        foreach (var id in Params.Tones.Where(settings.Global.Has)) patch.Set(id, settings.Global.Values[Params.Of(id).Key]);
        return patch;
    }

    /// <summary>Cambia il modo in cui nasce ciò che non è stato scelto a mano.</summary>
    public void UseMode(GenerationMode mode) => Change(() => { Branch(); Active.Style ??= Show.StyleName; (Active.Mode, Active.Kept, Active.Take) = (mode, null, null); Compose(); });

    string Describe() => $"{Show.StyleName}|{Show.Base[P.LightA]}|{Show.Base[P.Backdrop]}|{Show.Base.DisplayFont}";
    static ulong NewSeed() => Atmosphere.NewSeed();

    public void ToggleLock(string group)
    {
        Begin();
        if (Active.Locked.Contains(group)) Unlock(group);
        else
        {
            Active.Seeds[group] = Active.SeedOf(group);       // prima di bloccarlo: dopo varrebbe già quello scritto qui
            Active.Locked.Add(group);
            foreach (var p in Params.In(group)) Active.Frozen.Set(p.Id, Show.Base[p.Id]);
            Show.Base.CopyNames(group, Active.Frozen.Names);
        }
        Touch();
    }

    void Unlock(string group)
    {
        if (!Active.Locked.Remove(group)) return;
        foreach (var p in Params.In(group)) Active.Frozen.Clear(p.Id);
        foreach (var name in Named(group)) Active.Frozen.Names.Remove(name);
    }

    /// <summary>Usa uno stile preciso. I dettagli si rigenerano entro i suoi limiti.</summary>
    public void UseStyle(string style) => Change(() =>
    {
        Branch();
        (Active.Mode, Active.Style, Active.Kept, Active.Take) = (GenerationMode.Hybrid, style, null, null);
        if (StyleLibrary.Find(style) is { Custom: true }) { Wear(); return; }
        // Le scelte fatte sul vecchio stile lo coprirebbero: restano solo i gruppi bloccati e il modello della scena.
        int template = Templates.In(Active.Look), shown = Templates.Of(Show.Base);
        foreach (var p in Params.All) if (Params.Generated.Contains(p.Group) && !Active.Locked.Contains(p.Group)) Active.Look.Clear(p.Id);
        if (!Active.Locked.Contains(Params.Type)) foreach (var name in FontNames) Active.Look.Names.Remove(name);
        var own = StyleLibrary.Generate(Active, Features, null).Look;
        if (template > 0) Templates.Put(Active.Look, template);
        // La foto resta, perché è il senso di quel modello. Negli altri casi chi sceglie uno stile ne vuole anche lo sfondo.
        if (shown == Templates.List || shown > 0 && StyleLibrary.Find(style)?.Apart == true)
        {
            // Uno stile che dietro ha solo la copertina lascia scegliere lo sfondo a Strofa; gli altri portano il loro.
            bool roams = Renews(Active) && StyleLibrary.Find(style)?.World != null;
            foreach (var id in Templates.Ground) if (!roams || !Templates.Placed(id)) Active.Look.Set(id, own[id]);
        }
        Compose(settled: true);
    });

    /// <summary>
    /// Un preset creato dall'utente si ritrova com'era: overlay, copertina e disposizione compresi. Le scelte per tutti i brani, che di solito coprono lo stile,
    /// qui cedono: dove direbbero altro, il valore del preset diventa una scelta di questo brano. Restano i gruppi bloccati e la foto.
    /// </summary>
    void Wear()
    {
        bool Free(Param p) => !Active.Locked.Contains(p.Group);
        foreach (var p in Params.All) if (Free(p)) Active.Look.Clear(p.Id);
        foreach (var group in new[] { Params.Type, Params.Layout, Params.Motion, Params.Overlay })
            if (!Active.Locked.Contains(group)) foreach (var name in Named(group)) Active.Look.Names.Remove(name);
        Active.Look.Effects = null;
        Active.Hidden.Clear();
        Compose(settled: true);
        var want = StyleLibrary.Generate(new Variant { Mode = GenerationMode.Hybrid, Style = Active.Style, Seed = Active.Seed }, Features, null).Look;
        Renew();
        // Prima da dove vengono i colori: da questo dipende quali valori mancano ancora.
        if (Show.Base.Pick(P.Palette) != want.Pick(P.Palette)) { Active.Look.Set(P.Palette, want[P.Palette]); Renew(); }
        var now = Show.Base;
        foreach (var p in Params.All) if (Free(p) && now[p.Id] != want[p.Id]) Active.Look.Set(p.Id, want[p.Id]);
        if (Free(Params.Of(P.Size)) && (now.TextFont, now.DisplayFont, now.VoiceFont) != (want.TextFont, want.DisplayFont, want.VoiceFont)) want.CopyNames(Params.Type, Active.Look.Names);
        if (now.OverFont != want.OverFont) Active.Look.Names["over"] = want.OverFont?.Format() ?? "";
        if (!now.Effects.Select(e => e.Kind).SequenceEqual(want.Effects.Select(e => e.Kind))) Active.Look.Effects = [.. want.Effects.Select(e => e.Copy())];
    }

    static string[] Named(string group) => group switch { Params.Type => [.. FontNames, "supple"], Params.Layout => ["layouts"], Params.Motion => ["entrances"], Params.Overlay => ["over"], _ => [] };

    /// <summary>L'aspetto attuale come nuovo stile, riutilizzabile su altri brani.</summary>
    public Style ToStyle(string name)
    {
        var look = Show.Base;
        var style = new Style { Name = name, Note = "Creato da " + Show.Title, Energy = StyleLibrary.Find(Show.StyleName)?.Energy ?? .5f, Layouts = look.Layouts, Entrances = look.Entrances };
        style.Palettes = [[.. look.Colors.Select(c => c.ToString("X6"))]];
        style.Fonts = [[look.TextFont.Format(), look.DisplayFont.Format(), look.VoiceFont.Format()]];
        foreach (var p in Params.All) if (p.Kind != ParamKind.Color && look[p.Id] != p.Default) style.Look.Set(p.Id, look[p.Id]);
        // La tavolozza ha cinque colori: riflessi e sfumatura si scrivono a parte, se non sono quelli che ne verrebbero.
        var own = new Patch();
        Params.Paint(own, look.Colors);
        foreach (var id in new[] { P.Spark, P.Fade }) if (own.Values[Params.Of(id).Key] != look[id]) style.Look.Set(id, look[id]);
        // Nella tavolozza non ci sono neppure i colori e il font dell'overlay, né quali font aveva scelto il programma: l'overlay li tratta in modo diverso.
        foreach (var p in Params.In(Params.Overlay)) if (p.Kind == ParamKind.Color && look[p.Id] != p.Default) style.Look.Set(p.Id, look[p.Id]);
        if (look.OverFont is { } over) style.Look.Names["over"] = over.Format();
        var names = new Dictionary<string, string>();
        look.CopyNames(Params.Type, names);
        if (names["supple"].Length > 0) style.Look.Names["supple"] = names["supple"];
        if (look.Effects.Length > 0) style.Look.Effects = [.. look.Effects.Select(e => e.Copy())];
        return style;
    }

    // ------------------------------------------------------------ versioni

    public void Select(int index) => Change(() => { Profile.Current = Math.Clamp(index, 0, Profile.Variants.Count - 1); Compose(); }, true);

    public void Duplicate() => Change(() =>
    {
        var copy = Active.Copy();
        copy.Name = $"Versione {Profile.Variants.Count + 1}";
        copy.Favourite = false;
        Profile.Variants.Add(copy);
        Profile.Current = Profile.Variants.Count - 1;
    }, true);

    public void Delete() { if (Profile.Variants.Count > 1) Change(() => { Profile.Variants.RemoveAt(Profile.Current); Profile.Current = Math.Max(0, Profile.Current - 1); Compose(); }, true); }

    /// <summary>Torna all'aspetto senza modifiche: quello con cui è cominciato l'ascolto, oppure quello generato la prima volta. Si può annullare.</summary>
    public void Reset() => Change(() =>
    {
        var fresh = Score.Find(Active.Score)?.NewVariant() ?? Store.NewVariant(Key, _settings);
        (fresh.Name, fresh.Favourite) = (Active.Name, Active.Favourite);
        Profile.Variants[Math.Clamp(Profile.Current, 0, Profile.Variants.Count - 1)] = fresh;
        // La composizione dell'inizio vale solo se è nata da una versione senza scelte: se lo stile era già stato cambiato in un altro ascolto, se ne fa una nuova.
        if (Renews(fresh) && _from == Origin(fresh)) fresh.Take = _first;
        Compose();
    }, true);

    // ------------------------------------------------------------ preset scritto per il brano

    /// <summary>Il preset scritto per questo brano, se c'è: attivo oppure no.</summary>
    public Score? Written => Score.For(Track);

    /// <summary>Accende o spegne il preset scritto per il brano. Spento, torna la versione di prima; acceso, si ritrova com'era stato lasciato.</summary>
    public void UseWritten(bool on) => Change(() =>
    {
        if (on) { Written?.Add(Profile); return; }
        int other = Profile.Variants.FindIndex(v => v.Score == null && v.Favourite);
        if (other < 0) other = Profile.Variants.FindLastIndex(v => v.Score == null);
        if (other < 0) { Profile.Variants.Insert(0, Store.NewVariant(Key, _settings)); other = 0; }
        Profile.Current = other;
        Compose();
    }, true);

    /// <summary>
    /// Il preset appena aggiunto va scritto nel profilo: è una versione del brano come le altre. Non è una modifica fatta a mano, quindi non c'è nulla da annullare.
    /// </summary>
    /// <returns>Il preset, se è stato aggiunto adesso.</returns>
    public Score? Welcome()
    {
        if (!Profile.Gifted) return null;
        Profile.Gifted = false;
        if (_settings.AutoSave) UnsavedSince = Sync.Qpc.Now;
        return Show.Score;
    }

    /// <summary>Copia l'aspetto di questo brano su un altro. Le modifiche a singole frasi non hanno senso altrove e restano qui.</summary>
    public void CopyTo(string key, SongProfile other)
    {
        Decide();
        var copy = Active.Copy();
        copy.Name = "Da " + Show.Title;
        copy.Detach();
        Anchor(copy, Features);
        other.Variants.Add(copy);
        other.Current = other.Variants.Count - 1;
        _store.Save(key, other);
    }

    /// <summary>Aggiunge a questo brano le versioni di una configurazione importata, e attiva quella che era attiva lì.</summary>
    public void Merge(SongProfile other) => Change(() => Join(Profile, other), true);
    public static void Join(SongProfile profile, SongProfile other)
    {
        int first = profile.Variants.Count;
        profile.Variants.AddRange(other.Variants);
        profile.Current = first + Math.Clamp(other.Current, 0, other.Variants.Count - 1);
        profile.OffsetMs = other.OffsetMs;
    }

    /// <summary>Porta qui l'aspetto attivo di un altro brano, come nuova versione.</summary>
    public void TakeFrom(SongProfile other) => Change(() =>
    {
        var copy = other.Active.Copy();
        copy.Name = "Da " + other.Title;
        copy.Favourite = false;
        copy.Detach();
        Anchor(copy, Features);
        Profile.Variants.Add(copy);
        Profile.Current = Profile.Variants.Count - 1;
    }, true);

    /// <summary>
    /// Un aspetto portato apposta su un altro brano, o in un file, deve restare: con la casualità accesa sparirebbe al primo ascolto.
    /// Lo si scrive quindi per esteso, come fa il salvataggio. I colori seguono la copertina del brano su cui arriva.
    /// </summary>
    void Anchor(Variant variant, Features features) => Anchor(variant, features, _settings);
    public static void Anchor(Variant variant, Features features, Settings settings)
    {
        if (!settings.RandomLooks || variant.Kept != null) return;
        if (variant.Take == null) variant.Unshelve();
        var (look, style) = Whole(variant, features, settings.Global);
        (variant.Kept, variant.KeptFollows, variant.KeptFixed, variant.Style) = (look.ToPatch(), true, Covering(variant, settings), style.Name);
        variant.Settle();
    }

    /// <summary>L'aspetto intero di una versione, da fissare, senza le modifiche fatte a mano, che restano sopra. Tra queste non c'è lo sfondo di partenza di un modello: se se ne vede un altro, è quello che va fissato.</summary>
    static (Look Look, Style Style) Whole(Variant variant, Features features, Patch? global)
    {
        var bare = variant.Copy();
        bare.Look = new();
        if (variant.Look.Names.TryGetValue(Templates.Mark, out var mark)) bare.Look.Names[Templates.Mark] = mark;
        if (variant.Take?.Place is { } place && place.Has(P.Backdrop) && Scenario.Free(variant, global)) variant.Look = Templates.Loose(variant.Look, place)!;
        var (look, style, _) = StyleLibrary.Generate(bare, features with { Cover = null }, global);
        return (look, style);
    }

    /// <summary>Il profilo da scrivere in un file per altri: ciò che si vede adesso, per esteso.</summary>
    public SongProfile ToExport()
    {
        Decide();
        var copy = JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(Profile, StoreJson.Default.SongProfile), StoreJson.Default.SongProfile)!;
        foreach (var variant in copy.Variants) Anchor(variant, Features);
        return copy;
    }

    // ------------------------------------------------------------ salvataggio

    /// <summary>
    /// Salva la configurazione del brano: scrive per esteso tutto ciò che si vede, in ogni versione. Da qui in poi a ogni ascolto torna questa,
    /// qualunque cosa cambi nella generazione, nelle scelte per tutti i brani o nel programma.
    /// </summary>
    /// <param name="overlay">Posto dell'overlay, se è aperto.</param>
    public void Keep(WindowPlace? overlay)
    {
        Decide();
        // I colori non si fissano: seguono la copertina. Si ricordano quelli di adesso, da mostrare finché non arriva. Fanno eccezione le versioni
        // salvate prima della 0.8.0, che li hanno fermi: restano come le si era lasciate.
        foreach (var variant in Profile.Variants.Where(v => v.Kept != null && (v.KeptFollows || v.KeptColors == null))) (variant.KeptColors, variant.KeptFollows) = (Shades(variant, variant.Kept), true);
        foreach (var variant in Profile.Variants.Where(v => v.Kept == null))
        {
            if (variant.Take == null) variant.Unshelve();          // versione non vista in questo ascolto: si fissa con gli effetti che le si erano dati
            var shades = Shades(variant, null);
            var (look, style) = Whole(variant, Features, _settings.Global);
            (variant.Kept, variant.KeptColors, variant.KeptFollows, variant.KeptFixed, variant.Style) = (look.ToPatch(), shades, true, Covering(variant, _settings), style.Name);
            variant.Settle();
        }
        Profile.Overlay = overlay ?? Profile.Overlay;
        Renew();
        Mark();
        _keeping = true;
        Save();
    }

    /// <summary>Torna alla configurazione salvata con il pulsante. Si può annullare. I tempi del testo corretti a mano restano.</summary>
    public void Revert()
    {
        if (_store.Kept(Key) is not { } kept) return;
        Begin();
        kept.LyricsPath = Profile.LyricsPath;             // il testo che si vede resta: il profilo deve continuare a indicare quello
        // Il preset scritto per il brano può essere arrivato dopo: resta tra le versioni, senza diventare quella attiva.
        (int shown, kept.Offered) = (kept.Current, Profile.Offered);
        if (Profile.Variants.Exists(v => v.Score != null) && !kept.Variants.Exists(v => v.Score != null)) { kept.Variants.Add(Profile.Variants.Find(v => v.Score != null)!.Copy()); kept.Current = shown; }
        Profile = kept;
        Touch(true);
        Drifted = false;
    }

    /// <summary>
    /// Scrive tutto su disco, o solleva l'errore che lo impedisce. Le modifiche contano come salvate soltanto quando ogni file è al suo posto:
    /// se qualcosa va storto a metà, qui non è cambiato nulla e si può riprovare.
    /// </summary>
    public void Save()
    {
        var (path, before, saved) = (LyricsFile, Profile.LyricsPath, Profile.Saved);
        if (LyricsEdited)
        {
            // Il file dell'utente e quello scaricato restano intatti: la versione corretta è un file a parte.
            path = _store.EditedPath(Key);
            Store.WriteText(path, Lrc.Write(Lyrics));
            Profile.LyricsPath = path;
        }
        foreach (var patches in new[] { Active.Scenes, Active.Lines })
            foreach (var key in patches.Where(p => p.Value.Empty).Select(p => p.Key).ToArray()) patches.Remove(key);
        foreach (var key in Active.Words.Where(p => p.Value.Empty).Select(p => p.Key).ToArray()) Active.Words.Remove(key);
        if (_keeping) Profile.Saved = DateTime.Now;
        try { _store.Save(Key, Profile); }
        catch { (Profile.LyricsPath, Profile.Saved) = (before, saved); throw; }
        (LyricsFile, LyricsEdited) = (path, false);
        _store.Save(_settings);
        if (_keeping) { _store.Keep(Key); (_keeping, Drifted) = (false, false); }
        UnsavedSince = 0;
    }
}
