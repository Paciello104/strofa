using Stopwatch = System.Diagnostics.Stopwatch;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Output;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Effetti casuali a ogni ascolto: quanto variano, quanto stanno bene insieme e che cosa non deve farli cambiare.</summary>
static class Chance
{
    public static int Run(string audio, int part)
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-k" + Environment.ProcessId);
        try
        {
            if (part is 0 or 1)
            {
                Twenty(checks, Path.Combine(folder, "a"));
                Variety(checks);
                Kept(checks, Path.Combine(folder, "b"));
                Late(checks, Path.Combine(folder, "c"));
                Drafts(checks, Path.Combine(folder, "d"));
                Steps(checks, Path.Combine(folder, "e"));
                Elsewhere(checks, Path.Combine(folder, "f"));
            }
            if (part is 0 or 2) Players(checks);
            if (part is 0 or 3) Whole(checks, Path.Combine(folder, "g"), audio);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return checks.Result();
    }

    static readonly Track First = new("primo", "Primo", "Artista", 200), Second = new("secondo", "Secondo", "Artista", 180);

    static LyricSheet Words(int lines = 40) => Lrc.Parse(string.Join("\n", Enumerable.Range(0, lines).Select(i => $"[{i / 12:00}:{i % 12 * 5:00}.00]" + (i % 10 >= 7 ? "questo ritornello torna sempre" : $"riga numero {i} del brano di prova"))));

    static string Layers(Look look) => string.Join(";", look.Effects.Select(e => $"{e.Kind} {e.On} {e.Front} {e.Amount} {e.Density} {e.Speed} {e.Angle} {e.Size} {e.Opacity} {e.Depth} {e.Color}"));
    static string Kinds(Look look) => string.Join("+", look.Effects.Select(e => e.Kind).Order());
    /// <summary>Tutto ciò che si vede, tranne i colori: quelli vengono dalla copertina.</summary>
    static string Shape(Show show) => show.StyleName + "|" + show.Seed + "|" + string.Join(",", Params.All.Where(p => p.Kind != ParamKind.Color).Select(p => $"{p.Key}={show.Base[p.Id]:R}")) + $"|{show.Base.TextFont}|{show.Base.DisplayFont}|{show.Base.VoiceFont}|{show.Base.Picture}|" + Layers(show.Base);
    static string Print(Show show) => Shape(show) + "|" + string.Join(",", show.Base.Colors) + "|" + string.Join("", Enumerable.Range(0, show.Lyrics.Lines.Length).Select(i => $"{show.KindOf(i)}{show.EntranceOf(i)}"));

    static SongSession Open(string folder, Settings settings, Track track, LyricSheet? words = null)
    {
        var store = new Store(folder);
        return new(store, settings, track, store.LoadSong(track, settings), words ?? Words(), null);
    }

    static PixelImage Paint(uint color)
    {
        var pixels = new byte[64 * 64 * 4];
        for (int i = 0; i < 64 * 64; i++) (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16), 255);
        return new(pixels, 64, 64);
    }

    // ------------------------------------------------------------ varietà

    static void Twenty(Checks checks, string folder)
    {
        var settings = new Settings { FreshLooks = true };
        checks.That(new Settings().Looks == LookChoice.Identity, "In un'installazione nuova l'aspetto viene da artista e album");
        var (shapes, kinds) = (new List<string>(), new List<string>());
        for (int i = 0; i < 20; i++)
        {
            // Metà delle volte il brano si riapre da capo, metà ricomincia restando aperto.
            var song = Open(folder, settings, First);
            song.Hear(); shapes.Add(Shape(song.Show)); kinds.Add(Kinds(song.Show.Base));
            if (++i < 20) { song.Hear(); shapes.Add(Shape(song.Show)); kinds.Add(Kinds(song.Show.Base)); }
            if (song.UnsavedSince > 0 || song.CanUndo) checks.That(false, "un ascolto conta come una modifica");
        }
        checks.That(shapes.Distinct().Count() == 20, $"Lo stesso brano ascoltato 20 volte: 20 composizioni diverse ({kinds.Distinct().Count()} insiemi di effetti diversi)");
        checks.That(kinds.Zip(kinds.Skip(1)).All(p => p.First != p.Second), "Due ascolti di seguito non hanno mai gli stessi effetti");
        Console.WriteLine("       " + string.Join("\n       ", kinds));
        checks.That(!new Store(folder).HasSong("primo"), "Ascoltare non scrive nessuna configurazione");
    }

    static void Variety(Checks checks)
    {
        const int Count = 4000;
        var rows = new List<(string Style, Look Look, bool Paper)>();
        var settings = new Settings { FreshLooks = true };
        var recent = new List<Trace>();
        var clock = Stopwatch.StartNew();
        var modes = new[] { GenerationMode.Random, GenerationMode.Adaptive };
        float same = 0;
        int repeated = 0;
        for (int i = 0; i < Count; i++)
        {
            var variant = new Variant { Mode = modes[i % 2], Seed = 7 };
            var features = new Features(i % 11 / 10f, null, "");
            variant.Take = Atmosphere.Compose(variant, features, null, recent, false);
            var (look, style, _) = StyleLibrary.Generate(variant, features, null);
            var trace = Trace.Of(style.Name, look);
            if (recent.Count > 0) { same = Math.Max(same, trace.Shared(recent[0])); if (trace.Shared(recent[0]) >= 1) repeated++; }
            recent.Insert(0, trace);
            if (recent.Count > Atmosphere.Remembered) recent.RemoveAt(Atmosphere.Remembered);
            rows.Add((style.Name, look, Look.Luma(look.Color(P.Base)) >= .5f));
        }
        double each = clock.Elapsed.TotalMilliseconds / Count;
        checks.That(each < 8, $"Comporre un ascolto costa {each:0.00} ms");
        var used = rows.SelectMany(r => r.Look.Effects.Select(e => e.Kind)).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        var free = Effects.All;
        checks.That(free.All(e => used.GetValueOrDefault(e.Key) > Count / 100), $"Compaiono tutti i {free.Length} effetti, il più raro {used.Values.Min() * 100.0 / Count:0.0}% delle volte, il più frequente {used.Values.Max() * 100.0 / Count:0.0}%");
        var sets = rows.Select(r => Kinds(r.Look)).Distinct().Count();
        // Ogni sfondo ammette solo gli effetti che gli stanno bene: contano le scene intere, non gli insiemi di effetti da soli.
        var scenes = rows.Select(r => r.Look.Pick(P.Backdrop) + "|" + Kinds(r.Look)).Distinct().Count();
        checks.That(sets > 220 && scenes > 800, $"{scenes} accostamenti di sfondo ed effetti su {Count} ascolti, con {sets} insiemi di effetti");
        checks.That(repeated == 0, "Nessun ascolto ripete gli effetti di quello prima");
        var counts = rows.GroupBy(r => r.Look.Effects.Length).ToDictionary(g => g.Key, g => g.Count() * 100.0 / Count);
        checks.That(counts.Keys.All(k => k is >= 1 and <= 4), "Effetti insieme: " + string.Join(", ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key} nel {c.Value:0}%")));
        checks.That(rows.All(r => r.Look.Effects.All(a => r.Look.Effects.All(b => a.Kind == b.Kind || Atmosphere.Match(a.Kind, b.Kind)))), "Solo effetti che stanno bene insieme");
        checks.That(rows.All(r => r.Look.Effects.Count(e => e.Front) <= 1 && r.Look.Effects.All(e => !e.Front || e.Opacity <= .5f)), $"Davanti al testo al massimo un livello, mai oltre metà opacità ({rows.Count(r => r.Look.Effects.Any(e => e.Front)) * 100 / Count}% degli ascolti)");
        checks.That(rows.All(r => r.Look.Effects.GroupBy(e => Effects.Find(e.Kind)!.Pass).All(g => g.Count() <= 2)), "Mai più di due veli o di due nugoli di particelle");
        checks.That(rows.All(r => r.Look.Effects.All(e => e is { Amount: > 0 and <= 2, Density: >= 0 and <= 1, Speed: > 0 and <= 3, Size: >= .3f and <= 3, Opacity: > .1f and <= 1, Depth: >= 0 and <= 1, Angle: >= -180 and <= 180, Color: null })), "Ogni parametro sta nei suoi limiti e nessun effetto ha un colore suo");
        foreach (var kind in free.Where(e => e.Pass != EffectPass.Glass))
        {
            var all = rows.SelectMany(r => r.Look.Effects).Where(e => e.Kind == kind.Key).ToArray();
            bool Wide(Func<Effect, float> of, float least) => all.Max(of) - all.Min(of) > least;
            if (!(Wide(e => e.Amount, .25f) && Wide(e => e.Density, .2f) && Wide(e => e.Speed, .3f) && Wide(e => e.Size, .3f) && Wide(e => e.Opacity, .2f) && Wide(e => e.Depth, .5f) && (!kind.Turns || Wide(e => e.Angle, 15)))) checks.That(false, kind.Name + ": qualche parametro varia troppo poco");
        }
        checks.That(true, "Intensità, densità, velocità, dimensione, direzione, opacità e profondità variano in ogni effetto");
        var calm = Enumerable.Range(0, 600).Select(_ => { var v = new Variant(); v.Take = Atmosphere.Compose(v, new(.9f, null, ""), null, [], true); return StyleLibrary.Generate(v, new(.9f, null, ""), null).Look; }).ToArray();
        checks.That(calm.All(l => l.Effects.All(e => e.Kind is not ("storm" or "shooting" or "wind" or "sparks" or "rain") && !e.Front)), "Con il movimento ridotto niente temporali, scie, vento, scintille o pioggia, e nulla davanti al testo");
    }

    // ------------------------------------------------------------ configurazioni salvate

    static void Kept(Checks checks, string folder)
    {
        var settings = new Settings { FreshLooks = true };
        var song = Open(folder, settings, First);
        song.Hear(); song.Hear();
        song.Change(() => song.Active.Look.Set(P.Size, 1.2f));
        var seen = Print(song.Show);
        song.Keep(null);
        checks.That(Print(song.Show) == seen, "Salvare la configurazione non sposta nulla di ciò che si vede");
        var after = new HashSet<string>();
        for (int i = 0; i < 10; i++) { song.Hear(); after.Add(Print(song.Show)); }
        for (int i = 0; i < 10; i++) { var again = Open(folder, settings, First); again.Hear(); after.Add(Print(again.Show)); }
        checks.That(after.Count == 1 && after.First() == seen, "Un brano con la configurazione salvata resta identico per 20 ascolti, anche riaperto da disco");
        var other = Open(folder, settings, Second);
        other.Hear();
        checks.That(other.Fleeting && !song.Fleeting && other.Active.Take != null && song.Active.Take == null, "Gli altri brani continuano a cambiare");
        song.Change(() => song.Active.Look.Set(P.Glow, 2));
        song.Save();
        var draft = Open(folder, settings, First); draft.Hear();
        checks.That(draft.Show.Base[P.Glow] == 2 && Layers(draft.Show.Base) == Layers(song.Show.Base), "Una modifica dopo il salvataggio resta, e gli effetti sono sempre quelli");
        draft.Regenerate(); draft.Save();
        var regenerated = Print(draft.Show);
        var reopened = Open(folder, settings, First); reopened.Hear();
        checks.That(Print(reopened.Show) == regenerated, "Rigenerato dopo averlo salvato: resta l'aspetto nuovo, e «Torna a quella salvata» riporta l'altro");
        reopened.Revert();
        checks.That(Print(reopened.Show) == seen, "Tornare alla configurazione salvata la ridà identica");
    }

    // ------------------------------------------------------------ che cosa arriva tardi

    static void Late(Checks checks, string folder)
    {
        var settings = new Settings { FreshLooks = true, Mode = GenerationMode.Adaptive };
        int moved = 0;
        for (int i = 0; i < 40; i++)
        {
            var song = Open(folder, settings, First, new LyricSheet());
            song.Hear();
            var shape = Shape(song.Show);
            song.SetCover(Paint(0xE07820));
            if (Shape(song.Show) != shape) moved++;
            song.UseLyrics(Words(), edited: false);
            if (Shape(song.Show) != shape) moved++;
            song.SetLoudness(.97f);
            if (Shape(song.Show) != shape) moved++;
        }
        checks.That(moved == 0, "Copertina, testo ed energia dell'audio arrivati dopo non cambiano la composizione (40 ascolti)");

        var early = Open(folder, settings, First with { Duration = 0 });
        early.Hear();
        var before = Shape(early.Show);
        var known = Open(folder, settings, Second);
        known.Resume(early.Active.Take!);
        checks.That(Shape(known.Show) == before, "Saputa la durata, il brano passa alla sua chiave definitiva con la stessa composizione");
    }

    // ------------------------------------------------------------ bozze

    static void Drafts(Checks checks, string folder)
    {
        var settings = new Settings { FreshLooks = true };
        var song = Open(folder, settings, First);
        song.Hear();
        song.UseTemplate(false, Templates.Photo);
        song.Change(() =>
        {
            var mine = song.OwnLayers(EditLevel.Song, 0);
            mine.Clear(); mine.Add(new() { Kind = "snow", Amount = 1.77f });
            song.Active.Look.Set(P.Grain, .91f); song.Active.Look.Set(P.MotesSize, 2.2f);
            song.Active.Look.Set(P.Size, 1.31f); song.Active.Look.Set(P.Text, 0xFFCC88); song.Active.Look.Names["text"] = "Georgia 400";
            song.PatchOf(EditLevel.Line, 3, 0).Set(P.Scale, 1.5f);
            song.PatchOf(EditLevel.Scene, 0, 0).Effects = [new() { Kind = "fog" }];
            song.Active.Keys.Add(new() { Param = "grain", Time = 10, Value = 1 }); song.Active.Keys.Add(new() { Param = "size", Time = 10, Value = 1 });
            song.Profile.OffsetMs = 120;
        }, true);
        song.Save();
        checks.That(song.Show.Base.Effects is [{ Kind: "snow", Amount: 1.77f }], "Durante l'ascolto gli effetti scelti a mano si vedono");

        song = Open(folder, settings, First);
        song.Hear();
        var look = song.Show.Base;
        checks.That(look[P.Size] == 1.31f && look.Pick(P.Text) == 0xFFCC88 && look.TextFont.Family == "Georgia" && song.Active.Lines.Count == 1 && song.Profile.OffsetMs == 120 && song.Active.Keys is [{ Param: "size" }], "Al nuovo ascolto di una bozza restano testo, colore, carattere, frasi e correzione dei tempi");
        checks.That(look.Pick(P.Template) == Templates.Photo && song.Active.Look.Names.GetValueOrDefault("ground") == null && song.Roams(false) && look.Pick(P.Backdrop) != Params.BackImage, "Resta anche la scena pronta; lo sfondo, che nessuno ha scelto, è quello dell'ascolto");
        checks.That(!(look.Effects is [{ Kind: "snow", Amount: 1.77f }]) && look[P.Grain] != .91f && song.Show.SceneLook(0).Effects is not [{ Kind: "fog" }], "Gli effetti invece sono nuovi: la bozza non è una configurazione salvata");
        checks.That(song.Active.Shelf != null && song.UnsavedSince == 0 && !song.CanUndo, "Quelli di prima sono da parte, e l'ascolto non è una modifica");
        checks.That(JsonSerializer.Serialize(new Store(folder).LoadSong(First, settings).Active.Look, StoreJson.Default.Patch).Contains("snow"), "Su disco la bozza è ancora com'era");
        song.TakeBack();
        checks.That(song.Show.Base.Effects is [{ Kind: "snow", Amount: 1.77f }] && song.Show.Base[P.Grain] == .91f && song.Active.Keys.Count == 2 && song.Active.Shelf == null, "«Riprendi gli effetti che avevi scelto» li ridà tutti");
        song.Undo();
        checks.That(song.Active.Shelf != null, "E si può annullare");

        // Correggere i tempi dopo un nuovo ascolto non deve costare gli effetti messi da parte.
        song.Change(() => song.Profile.OffsetMs = 200); song.Save();
        settings.RandomLooks = false;
        song = Open(folder, settings, First);
        song.Hear();
        checks.That(song.Show.Base.Effects is [{ Kind: "snow", Amount: 1.77f }] && song.Active.Take == null && song.Active.Shelf == null && song.Profile.OffsetMs == 200, "Spenta la casualità, tornano gli effetti della bozza");

        var plain = Open(folder, settings, Second);
        var stable = Print(plain.Show);
        plain.Hear(); plain.Hear();
        checks.That(Print(plain.Show) == stable, "Spenta la casualità, un brano ha sempre lo stesso aspetto");
        settings.Global.Effects = [new() { Kind = "rain" }];
        plain.Renew();
        bool all = plain.Show.Base.Effects is [{ Kind: "rain" }];
        settings.RandomLooks = true; plain.Hear();
        checks.That(all && plain.Show.Base.Effects.Length > 0 && plain.Active.Take != null, "Gli effetti per tutti i brani valgono a casualità spenta; accesa, decide lei");
        plain.Change(() => plain.OwnLayers(EditLevel.Song, 0).Add(new() { Kind = "petals" }));
        checks.That(plain.Show.Base.Effects.Length == plain.Active.Take!.Look.Effects!.Count + 1 && plain.Show.Base.Effects[^1].Kind == "petals", "Aggiungere un effetto a mano lo somma a quelli dell'ascolto");
    }

    // ------------------------------------------------------------ annulla, rigenera, versioni

    static void Steps(Checks checks, string folder)
    {
        var settings = new Settings { FreshLooks = true };
        var song = Open(folder, settings, First);
        song.Hear();
        var first = Print(song.Show);
        song.Regenerate();
        var second = Print(song.Show);
        checks.That(first != second && Kinds(song.Show.Base).Length > 0, "«Rigenera» compone un altro aspetto");
        song.Undo();
        checks.That(Print(song.Show) == first, "Annullando torna quello di prima");
        song.Redo();
        checks.That(Print(song.Show) == second, "E ripetendo torna l'altro");
        song.Change(() => song.Active.Look.Set(P.Size, 1.4f));
        song.Hear();
        var third = Layers(song.Show.Base);
        song.Undo();
        checks.That(song.Show.Base[P.Size] != 1.4f && Layers(song.Show.Base) == third, "Annullare una modifica dell'ascolto prima non riporta i suoi effetti");

        var shape = song.Show.Base;
        song.Regenerate(Params.Backdrop);
        checks.That(Layers(song.Show.Base) == third && song.Show.Base.DisplayFont == shape.DisplayFont && song.Show.StyleName.Length > 0, "Rigenerare solo lo sfondo non tocca effetti e caratteri");
        song.ToggleLock(Params.Type);
        var font = song.Show.Base.DisplayFont;
        song.Regenerate(); song.Regenerate();
        checks.That(song.Show.Base.DisplayFont == font, "Un gruppo bloccato resta anche con la casualità");
        song.ToggleLock(Params.Type);
        // Il blocco fissa ciò che si vede, anche ciò che nasce soltanto dal seed: composizioni delle frasi e loro entrate.
        bool steady = true;
        foreach (var group in new[] { Params.Layout, Params.Motion })
        {
            song.Regenerate(group);
            var chosen = Print(song.Show);
            song.ToggleLock(group); steady &= Print(song.Show) == chosen;
            song.ToggleLock(group); steady &= Print(song.Show) == chosen;
        }
        checks.That(steady, "Bloccare e sbloccare disposizione e movimento appena rigenerati non cambia nulla di ciò che si vede");
        var now = song.Show.Base;
        song.AnotherAtmosphere();
        checks.That(Layers(song.Show.Base) != Layers(now) && song.Show.Base.DisplayFont == now.DisplayFont && song.Show.Base.Pick(P.Backdrop) == now.Pick(P.Backdrop), "«Un'altra combinazione» cambia soltanto gli effetti");
        song.UseStyle("Neon");
        checks.That(song.Show.StyleName == "Neon" && song.Active.Take != null, "Scegliere uno stile lo mostra subito");
        song.Duplicate(); song.Regenerate(); song.Select(0);
        checks.That(song.Show.StyleName == "Neon", "Le versioni restano distinte durante l'ascolto");
        song.Reset();
        checks.That(song.Active.Take != null && song.Show.Base[P.Size] == new Show(First, Words(), song.Active, settings.Global, SongSession.Limits(settings), song.Features).Base[P.Size], "«Ripristina» riporta alla composizione dell'ascolto");
    }

    // ------------------------------------------------------------ altrove

    static void Elsewhere(Checks checks, string folder)
    {
        var settings = new Settings { FreshLooks = true };
        var store = new Store(folder);
        var from = Open(folder, settings, First);
        from.Hear();
        var layers = Layers(from.Show.Base);
        from.CopyTo("secondo", store.LoadSong(Second, settings));
        var to = Open(folder, settings, Second);
        to.Hear(); to.Hear();
        checks.That(Layers(to.Show.Base) == layers && to.Show.StyleName == from.Show.StyleName, "Un aspetto copiato apposta su un altro brano resta lì, ascolto dopo ascolto");
        var path = Path.Combine(folder, "esportata.json");
        Store.WriteSong(path, from.Key, from.ToExport());
        checks.That(Store.ReadSong(path) is { } read && read.Active.Kept?.Effects is { } kept && string.Join(";", kept.Select(e => e.Kind)) == string.Join(";", from.Show.Base.Effects.Select(e => e.Kind)), "L'esportazione contiene ciò che si vede");
        var third = new Track("terzo", "Terzo", "", 90);
        var receiver = Open(folder, settings, third);
        receiver.Hear();
        receiver.TakeFrom(from.Profile);
        checks.That(Layers(receiver.Show.Base) == layers && !receiver.Fleeting, "Preso da un altro brano, l'aspetto resta");
        // Gli effetti messi da parte viaggiano con l'aspetto, ma non quelli di una scena o di un istante: altrove sarebbero i posti sbagliati.
        var giver = Open(folder, settings, new Track("terzo", "Terzo", "Artista", 190));
        giver.Hear();
        giver.Change(() => { giver.Active.Look.Effects = [new() { Kind = "snow" }]; (giver.Active.Scenes[1] = new()).Effects = [new() { Kind = "rain" }]; giver.Active.Keys.Add(new() { Param = "glow", Time = 12, Value = 1 }); });
        giver.Hear();
        bool aside = giver.Active.Shelf is { Scenes.Count: > 0 };
        var taker = Open(folder, settings, new Track("quarto", "Quarto", "Artista", 190));
        taker.TakeFrom(giver.Profile);
        taker.Change(() => taker.Active.Unshelve());
        checks.That(aside && taker.Active.Scenes.Count == 0 && taker.Active.Keys.Count == 0 && taker.Active.Lines.Count == 0, "Con l'aspetto non arrivano le regolazioni delle singole scene, nemmeno quelle messe da parte");

        // Un colore fissato per tutti i brani resta anche nel file esportato, qualunque copertina arrivi dopo.
        var fixing = new Settings { FreshLooks = true }; fixing.Global.Set(P.Text, 0x12FF34);
        var sender = Open(folder, fixing, new Track("quinto", "Quinto", "Artista", 190));
        sender.Hear();
        var file = Path.Combine(folder, "quinto.strofa.json");
        Store.WriteSong(file, sender.Key, sender.ToExport());
        var getter = Open(folder, new Settings { FreshLooks = true }, new Track("quinto-altrove", "Quinto", "Artista", 190));
        getter.Merge(Store.ReadSong(file)!); getter.SetCover(Paint(0xC01020));
        checks.That(getter.Show.Base.Pick(P.Text) == 0x12FF34 && getter.Show.Base.Pick(P.Accent) != sender.Show.Base.Pick(P.Accent), $"Il colore fissato a mano resta anche dopo l'esportazione ({getter.Show.Base.Pick(P.Text):X6}), gli altri seguono la nuova copertina");

        // Un file altrui non deve far aprire immagini di questo PC o della rete, dovunque ne nasconda il percorso.
        var sly = sender.ToExport();
        void Hide(Patch patch) => patch.Names["picture"] = @"\\altrove\foto.png";
        var trap = sly.Variants[0];
        trap.Take = new() { Seed = 4 }; Hide(trap.Take.Look); trap.Shelf = new(); Hide(trap.Shelf.Look); Hide(trap.Shelf.Scenes[0] = new()); Hide(trap.Look); Hide(trap.Words["0:0"] = new()); trap.Kept = null;
        File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(sly, StoreJson.Default.SongProfile));
        var opened = Store.ReadSong(file)!;
        foreach (var one in opened.Variants) SongSession.Anchor(one, new(.5f, null, ""), settings);
        checks.That(File.ReadAllText(file).Contains("altrove") && !JsonSerializer.Serialize(opened, StoreJson.Default.SongProfile).Contains("altrove"), "Da una configurazione altrui si tolgono tutti i percorsi, anche quelli nella composizione e tra gli effetti da parte");

        // Un profilo di una versione precedente non ha nulla di tutto questo.
        var old = JsonSerializer.Deserialize("""{"version":2,"title":"Vecchio","variants":[{"mode":"random","seed":5,"look":{"values":{"size":1.2},"names":{}}}]}""", StoreJson.Default.SongProfile)!;
        store.Save("vecchio", old);
        var past = Open(folder, settings, new Track("vecchio", "Vecchio", "", 100));
        past.Hear();
        checks.That(past.Show.Base[P.Size] == 1.2f && past.Active.Take != null, "Un profilo di una versione precedente si apre, tiene le sue modifiche e partecipa alla casualità");
    }

    // ------------------------------------------------------------ lettori

    static void Players(Checks checks)
    {
        bool When(double before, double after, double duration, bool repeats = false) => PlayerReader.Restarted(before, after, duration, repeats);
        checks.That(When(179.5, .2, 180) && When(183, 3.1, 180) && When(180, 0, 180), "Arrivato in fondo e ripartito: è un altro ascolto");
        checks.That(!When(90, 0, 180) && !When(170, 0, 180) && !When(179, 90, 180) && !When(179, 175, 180) && !When(1, 0, 180), "Tornare all'inizio, o altrove, da un altro punto è solo uno spostamento");
        checks.That(When(170, .5, 180, true) && !When(150, .5, 180, true), "Con la ripetizione accesa conta anche una fine sfumata");

        var player = new Regressions.FakeSession("Prove.Uno");
        player.Title("A"); player.At(20, 60);
        var players = new Regressions.FakePlayers(player);
        using var reader = Regressions.Follow(players);
        int start = reader.Listening;
        void Say(double at, bool playing = true, bool repeats = false) { player.At(at, 60, playing, repeats); player.SayTimeline(); Thread.Sleep(60); }
        Say(20.1, false); Say(20.1); Say(45); Say(0); Say(30); Say(5); Say(5, false); Say(50, false); Say(50);
        Thread.Sleep(1200);
        checks.That(start == 1 && reader.Listening == 1, "Lettore di Windows: pausa, ripresa e spostamenti, anche all'inizio, restano lo stesso ascolto");
        Say(59, false); Say(0, false); Thread.Sleep(1200); Say(.1); Say(30);
        checks.That(reader.Listening == 1, "Fermo vicino alla fine e riportato all'inizio: è uno spostamento, l'ascolto è lo stesso");
        Say(58.6); Say(0); Say(25); Thread.Sleep(1200);
        checks.That(reader.Listening == 1, "Passato dall'inizio mentre lo si trascinava altrove: anche");
        Say(58.5); Say(.2);
        int soon = reader.Listening;
        Thread.Sleep(1200);
        checks.That(soon == 1 && reader.Listening == 2, "La ripetizione del brano è un nuovo ascolto");
        Say(30); Say(58.8); player.At(.1, 60); player.SayTimeline(); Thread.Sleep(200);
        player.Title("B"); player.At(.3, 90); player.SayMedia(); Thread.Sleep(1200);
        checks.That(reader.Track?.Title == "B" && reader.Listening == 3, "Se la posizione del brano dopo arriva prima del suo titolo, l'ascolto nuovo è uno solo");
        player.At(40, 90); player.SayTimeline(); Thread.Sleep(50);
        players.Open = []; players.Say(); Thread.Sleep(50);
        bool gone = reader.Track == null;
        var back = new Regressions.FakeSession("Prove.Uno"); back.Title("B"); back.At(40.3, 90);
        players.Open = [back]; players.Say(); Thread.Sleep(80);
        checks.That(gone && reader.Track?.Title == "B" && reader.Listening == 3, "Il lettore sparito un momento e tornato allo stesso punto continua lo stesso ascolto");
        players.Open = []; players.Say(); Thread.Sleep(50);
        var late = new Regressions.FakeSession("Prove.Uno"); late.Title("B"); late.At(0, 90);
        players.Open = [late]; players.Say(); Thread.Sleep(80);
        checks.That(reader.Listening == 4, "Tornato da capo, è un altro");
        late.Title("C"); late.At(0, 0); late.SayMedia(); Thread.Sleep(60);
        int blank = reader.Listening;
        late.At(.4, 120); late.SayTimeline(); Thread.Sleep(60);
        checks.That(blank == 5 && reader.Track is { Title: "C", Duration: 120 } && reader.Listening == 5, "La durata arrivata dopo il titolo non è un nuovo ascolto");
    }

    // ------------------------------------------------------------ programma intero

    static void Whole(Checks checks, string folder, string audio)
    {
        var store = new Store(folder);
        store.Save(new Settings { FreshLooks = true, Spotify = false, OnlineLyrics = false, Studio = new() { Visible = false } });
        using var app = new App(store, []);
        app.Player.Silent = true;
        void Turn(double seconds) { for (double until = Qpc.Now + seconds; Qpc.Now < until; Thread.Sleep(5)) app.Tick(); }
        string Seen() => Shape(app.Show!);
        app.SetStudio(true, hidden: true);
        app.OpenAudio(audio); Turn(.6);
        var first = Seen();
        app.TogglePlay(); Turn(.3); bool held = Seen() == first;
        app.TogglePlay(); Turn(.3); held &= Seen() == first;
        app.Player.Seek(20); Turn(.3); held &= Seen() == first;
        app.Player.Seek(0); Turn(.3); held &= Seen() == first;
        checks.That(held, "Programma intero, file locale: pausa, ripresa e spostamenti non cambiano la composizione");
        double length = app.Song!.Track.Duration;
        Turn(1);                                             // intanto finisce l'analisi dell'audio
        checks.That(Seen() == first, "Nemmeno l'energia dell'audio, arrivata dopo");
        app.Player.Seek(length - .4); Turn(1.6);
        bool ended = !app.Player.Playing && Seen() == first;
        app.TogglePlay(); Turn(.5);
        var second = Seen();
        checks.That(ended && second != first, "Finito e fatto ripartire: una composizione nuova");
        app.OpenAudio(audio); Turn(.5);
        checks.That(Seen() != second, "Anche riaprendo lo stesso file");
        var third = Seen();
        app.SetVisible(OutputKind.Visualizer, true); app.SetVisible(OutputKind.Overlay, true); app.SetVisible(OutputKind.Obs, true); Turn(.4);
        checks.That(Enum.GetValues<OutputKind>().All(k => app.Find(k) != null) && ReferenceEquals(app.Frame(1).Show, app.Show) && ReferenceEquals(app.Studio!.Song!.Show, app.Show) && Seen() == third, "Visualizzatore, overlay, OBS e pannello disegnano la stessa composizione");
        app.SetLooks(LookChoice.Fixed); Turn(.2);
        var steady = Seen();
        app.OpenAudio(audio); Turn(.5);
        checks.That(Seen() == steady && app.Song.Active.Take == null, "Spento l'interruttore, ogni ascolto ha lo stesso aspetto");
        app.SetLooks(LookChoice.Fresh); Turn(.2);
        checks.That(Seen() != steady, "Riacceso, l'aspetto cambia subito");
        app.KeepSong(app.Song); var kept = Seen();
        app.OpenAudio(audio); Turn(.5);
        checks.That(Seen() == kept, "Salvata la configurazione, il nuovo ascolto la ridà uguale");
        foreach (var kind in Enum.GetValues<OutputKind>()) app.SetVisible(kind, false);
        app.Player.Close(); Turn(.1);
    }
}
