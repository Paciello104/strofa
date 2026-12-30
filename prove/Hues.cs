using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>I colori presi dalla copertina: se le somigliano, se si leggono, chi vince quando l'utente ne ha scelti altri.</summary>
static class Hues
{
    public static int Run()
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-t" + Environment.ProcessId);
        try { Likeness(checks); Family(checks); Reading(checks); Levels(checks, Path.Combine(folder, "a")); Saved(checks, Path.Combine(folder, "b")); Turning(checks, Path.Combine(folder, "c")); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        return checks.Result();
    }

    /// <summary>Un'immagine quadrata: il colore di ogni punto, date le sue coordinate tra 0 e 1.</summary>
    public static PixelImage Paint(Func<float, float, int> at, int side = 96)
    {
        var pixels = new byte[side * side * 4];
        for (int i = 0; i < side * side; i++)
        {
            int c = at((float)(i % side) / side, (float)(i / side) / side);
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)c, (byte)(c >> 8), (byte)(c >> 16), 255);
        }
        return new(pixels, side, side);
    }

    static int Gray(float v) => (int)(Math.Clamp(v, 0, 1) * 255) * 0x010101;
    /// <summary>Distanza tra due tinte, in gradi.</summary>
    static float Away(int color, float hue) { float d = MathF.Abs(Oklch.Of(color).H - hue) % MathF.Tau; return Math.Min(d, MathF.Tau - d) * 180 / MathF.PI; }

    static void Likeness(Checks checks)
    {
        float text = 0, accent = 0;
        for (int i = 0; i < 72; i++)
        {
            int flat = Oklch.From(.65f, .13f, i * MathF.Tau / 72);
            var colors = CoverColors.From(Paint((_, _) => flat)).Paint(null);
            float hue = Oklch.Of(flat).H;
            (text, accent) = (Math.Max(text, Away(colors[3], hue)), Math.Max(accent, Away(colors[4], hue)));
        }
        checks.That(text < 6 && accent < 6, $"Con 72 copertine di una tinta sola, testo e accento hanno quella tinta: scarto massimo {text:0.0} e {accent:0.0} gradi");

        const int Navy = 0x14286A, Orange = 0xF08A2C, Purple = 0x5B1E8C, Water = 0x12A5A0;
        var night = CoverColors.From(Paint((x, y) => (x - .7f) * (x - .7f) + (y - .3f) * (y - .3f) < .02f ? Orange : Navy)).Paint(null);
        checks.That(Away(night[3], Oklch.Of(Navy).H) < 8 && Away(night[4], Oklch.Of(Orange).H) < 8, $"Notte blu con una luna arancione: testo azzurro {night[3]:X6}, accento arancione {night[4]:X6}");
        var blend = CoverColors.From(Paint((x, _) => Look.ToHex(Vector3.Lerp(Look.ToColor(Purple), Look.ToColor(Water), x)))).Paint(null);
        checks.That(Away(blend[3], Oklch.Of(blend[4]).H) > 60, $"Sfumatura dal viola all'acqua: restano due tinte distinte ({blend[3]:X6}, {blend[4]:X6})");

        const int Wood = 0x24482A, Moon = 0xE6CB5C;
        var forest = CoverColors.From(Paint((x, y) => (x - .5f) * (x - .5f) + (y - .2f) * (y - .2f) < .0055f ? Moon : Wood)).Paint(null);
        checks.That(Away(forest[3], Oklch.Of(Wood).H) < 8 && Away(forest[4], Oklch.Of(Moon).H) < 8, $"Bosco con una luna piccola: testo verde {forest[3]:X6}, accento giallo {forest[4]:X6}");
        var speck = CoverColors.From(Paint((x, y) => x < .04f && y < .1f ? Moon : Wood)).Paint(null);
        checks.That(Away(speck[4], Oklch.Of(Wood).H) < 8, "Un puntino di un altro colore invece non conta");

        var random = new Random(4);
        var mono = CoverColors.From(Paint((x, y) => { int v = Gray(.2f + .6f * y); return v ^ random.Next(0, 4) ^ random.Next(0, 4) << 16; }));
        checks.That(mono.Chroma == 0 && Oklch.Of(mono.Paint(null)[3]).C < .004f, "Bianco e nero, con il rumore di un'immagine compressa: resta senza tinta");
        var stamp = CoverColors.From(Paint((x, y) => x < .32f && y > .88f && y < .93f ? 0xE01020 : Gray(.15f + .7f * y))).Paint(null);
        checks.That(Oklch.Of(stamp[1]).C < .1f && Oklch.Of(stamp[3]).C < .045f && Away(stamp[4], Oklch.Of(0xE01020).H) < 8 && Oklch.Of(stamp[4]).C > .1f, $"Foto in bianco e nero con una scritta rossa: rosso solo l'accento ({stamp[3]:X6}, {stamp[4]:X6})");
        checks.That(CoverColors.From(new(new byte[4], 1, 1)).Chroma == 0, "Un'immagine di un punto solo non dà errori");
        var big = Paint((x, y) => Look.ToHex(new(x, y, .5f)), 640);
        CoverColors.From(big);
        var watch = Stopwatch.StartNew(); for (int i = 0; i < 20; i++) CoverColors.From(big);
        checks.That(watch.Elapsed.TotalMilliseconds / 20 < 8, $"Costa {watch.Elapsed.TotalMilliseconds / 20:0.0} ms per copertina");
    }

    /// <summary>Tutto ciò che la copertina colora le somiglia: nessuna tinta che nell'immagine non c'è, in nessuno stile e con nessun accostamento.</summary>
    static void Family(Checks checks)
    {
        // Rosso e nero, blu e viola, bianco e nero: gli esempi della richiesta.
        var dark = CoverColors.From(Paint((x, y) => x + y < .8f ? 0xC01020 : 0x0A0708));
        var red = dark.Paint(null);
        checks.That(red.All(c => Oklch.Of(c).C < .012f || Away(c, Oklch.Of(0xC01020).H) < 16) && Oklch.Of(red[0]).L < .2f && dark.Count == 1 && dark.Level < .35f, $"Copertina rossa e nera: tutto tra rosso e nero ({string.Join(" ", red.Select(c => c.ToString("X6")))})");
        const int Navy = 0x2038C0, Violet = 0x8A2BD0;
        var cold = CoverColors.From(Paint((x, _) => x < .55f ? Navy : Violet)).Paint(null);
        checks.That(cold.All(c => Math.Min(Away(c, Oklch.Of(Navy).H), Away(c, Oklch.Of(Violet).H)) < 14) && Away(cold[3], Oklch.Of(cold[4]).H) > 15, $"Copertina blu e viola: tutto tra blu e viola ({string.Join(" ", cold.Select(c => c.ToString("X6")))})");
        var random = new Random(9);
        var mono = CoverColors.From(Paint((x, y) => Gray(x * y + .1f)));
        float tint = 0;
        foreach (var palette in StyleLibrary.All.SelectMany(s => s.Palettes).Select(p => p.Select(c => Convert.ToInt32(c, 16)).ToArray()).Append(null))
            for (int turn = 0; turn < 6; turn++) tint = Math.Max(tint, mono.Paint(palette, turn).Max(c => Oklch.Of(c).C));
        checks.That(tint < .004f && mono.Count == 0, $"Copertina in bianco e nero: nessuna tinta in nessuno stile, anche rigenerando i colori (vivacità massima {tint:0.0000})");

        float worst = 0; int count = 0; string from = "";
        for (int i = 0; i < 400; i++)
        {
            // Da una a quattro tinte, in fasce di larghezza diversa, su un fondo più o meno scuro.
            var hues = Enumerable.Range(0, random.Next(1, 5)).Select(_ => random.NextSingle() * MathF.Tau).ToArray();
            var inks = Array.ConvertAll(hues, h => Oklch.From(.3f + .5f * random.NextSingle(), .08f + .14f * random.NextSingle(), h));
            var parts = inks.Select(_ => .15f + random.NextSingle()).ToArray();
            float black = random.NextSingle() * .5f;
            var cover = CoverColors.From(Paint((x, y) => { if (y < black) return 0x080808; float at = x * parts.Sum(); for (int k = 0; k < parts.Length; k++) if ((at -= parts[k]) < 0) return inks[k]; return inks[^1]; }, 48));
            var style = StyleLibrary.All.ElementAt(i % 20);
            var colors = cover.Paint([.. style.Palettes[i % style.Palettes.Length].Select(c => Convert.ToInt32(c, 16))], i % 6);
            // Il giallo scuro diventa ambra e una tinta sola prende profondità da una sfumatura: sono gli unici scarti voluti. Dove due tinte si toccano ne nasce una di mezzo.
            // Fuori dal conto i grigi e ciò che è quasi nero, dove la tinta non si vede e l'arrotondamento a 8 bit basta a spostarla.
            foreach (int c in colors.Where(c => Oklch.Of(c) is { C: > .02f, L: > .22f })) { float away = inks.Min(k => Away(c, Oklch.Of(k).H)); if (away > worst) (worst, from) = (away, $"{c:X6} da {string.Join(" ", inks.Select(k => k.ToString("X6")))}, ruolo {Array.IndexOf(colors, c)}"); count++; }
        }
        checks.That(worst < 36, $"{count} colori ricavati da 400 copertine con una-quattro tinte: il più lontano è a {worst:0} gradi da una tinta dell'immagine ({from})");

        var three = CoverColors.From(Paint((x, _) => x < .5f ? 0x1E4FD0 : x < .8f ? 0xE8A020 : 0xD02060));
        var sample = three.Swatches;
        float rose = Oklch.Of(0xD02060).H;
        checks.That(three.Count == 3 && Away(sample.Main, Azure) < 6 && Math.Min(Away(sample.Second, Gold) + Away(sample.Third, rose), Away(sample.Third, Gold) + Away(sample.Second, rose)) < 24, $"Copertina con tre tinte: si trovano tutte ({sample.Main:X6}, {sample.Second:X6}, {sample.Third:X6})");
        var tones = CoverColors.From(Paint((_, y) => y < .3f ? 0xF6EBD2 : y < .7f ? 0x9A5A30 : 0x101830));
        checks.That(Oklch.Of(tones.Swatches.Pale).L > .9f && Oklch.Of(tones.Swatches.Deep).L < .25f && Away(tones.Paint(null)[0], Oklch.Of(0x101830).H) < 12, $"Tono chiaro {tones.Swatches.Pale:X6} e tono scuro {tones.Swatches.Deep:X6}; il fondo prende la tinta delle zone scure");
        // Righe sottili, larghe quanto il passo con cui si leggono i punti: si devono vedere tutti i colori, in ogni formato.
        bool striped = true;
        foreach (int side in new[] { 64, 96, 200, 300, 301, 500, 640, 1000 })
            for (int period = 2; period <= 60; period++)
            {
                var lines = CoverColors.From(Paint((x, _) => (int)(x * side + .5f) % period == 0 ? 0x808080 : 0xC01020, side));
                striped &= lines.Count == 1 && Away(lines.Swatches.Main, Oklch.Of(0xC01020).H) < 4;
            }
        checks.That(striped, "Copertina a righe sottili, 472 combinazioni di formato e passo: il rosso si trova sempre");
        // Un sole giallo su un bosco: è piccolo e acceso, quindi risalta sulle parole, ma non tinge lo sfondo.
        const int Wood = 0x1E5A34, Sun = 0xF0D76E;
        var forest = CoverColors.From(Paint((x, y) => (x - .7f) * (x - .7f) + (y - .25f) * (y - .25f) < .008f ? Sun : Wood));
        bool green = true, golden = false;
        for (int turn = 0; turn < 6; turn++) { var paint = forest.Paint(null, turn); green &= paint[..3].All(c => Away(c, Oklch.Of(Wood).H) < 16); golden |= Away(paint[4], Oklch.Of(Sun).H) < 12; }
        checks.That(green && golden && Away(forest.Paint(null)[4], Oklch.Of(Sun).H) < 12, $"Bosco con un piccolo sole: fondo e luci restano verdi in tutti gli accostamenti, il giallo va alle parole ({string.Join(" ", forest.Paint(null).Select(c => c.ToString("X6")))}, il sole è il {forest.OtherShare * 100:0}% del verde)");
        checks.That(CoverColors.From(Paint((_, _) => 0x182048)).Paint(null)[1] is var low && CoverColors.From(Paint((_, _) => 0x90A8F0)).Paint(null)[1] is var high && Oklch.Of(low).L < Oklch.Of(high).L, "Una copertina scura dà luci più raccolte di una chiara");
        // Un effetto senza un colore suo usa quelli del brano: con la casualità vale per tutti.
        var variant = new Variant(); variant.Take = Atmosphere.Compose(variant, default, null, [], false);
        checks.That(variant.Take.Look.Effects!.All(e => e.Color == null) && !Params.Shades.Any(variant.Take.Look.Has), "La composizione casuale non decide nessun colore");
    }

    static float Luminance(int color) { static float L(float v) => v <= .04045f ? v / 12.92f : MathF.Pow((v + .055f) / 1.055f, 2.4f); var c = Look.ToColor(color); return .2126f * L(c.X) + .7152f * L(c.Y) + .0722f * L(c.Z); }
    static float Ratio(int color, float ground) { float own = Luminance(color); return (Math.Max(own, ground) + .05f) / (Math.Min(own, ground) + .05f); }

    static void Reading(Checks checks)
    {
        // Il motore non lascia mai il fondo più chiaro, o sulla carta più scuro, di questi limiti: sono gli stessi dell'avviso nel pannello.
        const float Dark = .052f * 1.2f * 1.1f, Paper = .46f;
        float text = 99, accent = 99, clear = 1; int turned = 0, count = 0;
        foreach (var palette in StyleLibrary.All.SelectMany(s => s.Palettes).Select(p => p.Select(c => Convert.ToInt32(c, 16)).ToArray()).Append(null))
            for (int h = 0; h < 48; h++)
                foreach (float chroma in new[] { 0, .03f, .12f, .28f })
                    for (int turn = 0; turn < 6; turn++, count++)
                    {
                        float hue = h * MathF.Tau / 48;
                        var colors = new CoverColors(hue, chroma, hue + (h % 4) * 1.4f, chroma, chroma == 0 ? 0 : 1).Paint(palette, turn);
                        bool paper = Look.Luma(Look.ToColor(colors[0])) >= .5f;
                        if (palette != null && paper != Look.Luma(Look.ToColor(palette[0])) >= .5f) turned++;
                        (text, accent) = (Math.Min(text, Ratio(colors[3], paper ? Paper : Dark)), Math.Min(accent, Ratio(colors[4], paper ? Paper : Dark)));
                        var patch = new Patch(); patch.Set(P.Palette, 1);
                        Params.Paint(patch, colors);
                        var ink = Look.Default.With(patch).Ink(true);
                        clear = Math.Min(clear, Look.Luma(ink.Text));
                    }
        checks.That(text >= 4.5f && accent >= 3, $"{count} tavolozze, tra stili, tinte e accostamenti: testo almeno {text:0.0}:1, accento almeno {accent:0.0}:1 sul fondo peggiore");
        checks.That(turned == 0, "Uno stile su carta chiara resta su carta chiara, uno scuro resta scuro");
        checks.That(clear > .6f, $"Nell'overlay, senza fondo, le lettere restano chiare: minimo {clear:0.00}");
    }

    static LyricSheet Song() => Lrc.Parse(string.Join("\n", Enumerable.Range(0, 30).Select(i => $"[{i / 12:00}:{i % 12 * 5:00}.00]riga numero {i} del brano di prova")));
    static readonly PixelImage Blue = Paint((x, _) => x < .8f ? 0x1E4FD0 : 0xE8A020), Green = Paint((_, _) => 0x2E9A48);
    static SongSession Open(string folder, Settings settings, string name, string? style = "Cinematic", string? keep = null)
    {
        var (store, track) = (new Store(folder), new Track(name, name, "Artista", 200));
        var song = new SongSession(store, settings, track, store.LoadSong(track, settings), Song(), null);
        if (keep == null && style != null) (song.Active.Mode, song.Active.Style) = (GenerationMode.Hybrid, style);
        song.Renew();
        return song;
    }
    static bool Follows(SongSession song, P id, float hue, float within = 10) => Away(song.Show.Base.Pick(id), hue) < within;
    static readonly float Azure = Oklch.Of(0x1E4FD0).H, Gold = Oklch.Of(0xE8A020).H, Leaf = Oklch.Of(0x2E9A48).H;

    static void Levels(Checks checks, string folder)
    {
        int follow = 0, plain = 0;
        foreach (var style in StyleLibrary.All.ToArray())
        {
            var song = Open(folder, new(), "s-" + style.Name, style.Name);
            var before = song.Show.Base.Colors;
            if (style.Palettes.Any(p => p.Select(c => Convert.ToInt32(c, 16)).SequenceEqual(before))) plain++;
            song.SetCover(Blue);
            if (Follows(song, P.Text, Azure, 14) && Follows(song, P.Accent, Gold)) follow++;
        }
        checks.That(plain == StyleLibrary.All.Count(), $"Senza copertina ogni stile ha i suoi colori ({plain} su {StyleLibrary.All.Count()})");
        checks.That(follow == StyleLibrary.All.Count(), $"Con la copertina, senza toccare nulla, tutti gli stili ne prendono i colori ({follow} su {StyleLibrary.All.Count()}), anche pioggia, mare e brace");

        var settings = new Settings();
        settings.Global.Set(P.Text, 0xE4E4E4); settings.Global.Set(P.Accent, 0x0080FF);
        var one = Open(folder, settings, "uno");
        one.SetCover(Blue);
        checks.That(one.Show.Base.Pick(P.Text) == 0xE4E4E4 && Follows(one, P.LightA, Azure, 14) && one.Fixed(true) is [P.Text, P.Accent], "I colori fissati per tutti i brani vincono sul predefinito, e il pannello sa quali sono");
        one.UseTemplate(false, Templates.Photo);
        checks.That(Follows(one, P.Text, Azure) && Follows(one, P.Accent, Gold) && one.Fixed(true).Length == 0, "Se è il brano a chiedere la copertina, vince lui sui colori fissati per tutti");
        one.Change(() => one.Active.Look.Set(P.Text, 0xFF00FF));
        checks.That(one.Show.Base.Pick(P.Text) == 0xFF00FF && Follows(one, P.Accent, Gold) && one.Fixed(false) is [P.Text], "Un colore scelto a mano nel brano vince sempre, gli altri seguono la copertina");
        one.FollowCover(false);
        checks.That(Follows(one, P.Text, Azure) && one.Fixed(false).Length == 0, "Segui la copertina in questo brano: toglie il colore fissato");
        one.Undo();
        checks.That(one.Show.Base.Pick(P.Text) == 0xFF00FF, "Annulla: torna il colore scelto");

        var two = Open(folder, settings, "due");
        two.SetCover(Green);
        two.FollowCover(true);
        checks.That(Follows(two, P.Text, Leaf) && Follows(two, P.Accent, Leaf) && !settings.Global.Has(P.Text), "Segui la copertina in tutti i brani: toglie i colori fissati per tutti");
        two.Undo();
        checks.That(two.Show.Base.Pick(P.Text) == 0xE4E4E4 && settings.Global.Values["accent"] == 0x0080FF && !settings.Global.Has(P.Palette), "Annulla: tornano i colori fissati per tutti");

        var three = Open(folder, new(), "tre");
        three.SetCover(Blue);
        three.ToggleLock(Params.Colors);
        var locked = three.Show.Base.Colors;
        three.SetCover(Green);
        checks.That(three.Show.Base.Colors.SequenceEqual(locked), "Colori bloccati: un'altra copertina non li cambia");
        three.FollowCover(false);
        checks.That(Follows(three, P.Text, Leaf) && !three.Active.Locked.Contains(Params.Colors), "Chi chiede la copertina sblocca i colori");
        three.Change(() => three.Active.Look.Set(P.Palette, 0));
        checks.That(StyleLibrary.Find("Cinematic")!.Palettes.Any(p => p.Select(c => Convert.ToInt32(c, 16)).SequenceEqual(three.Show.Base.Colors)), "Colori dalla copertina su No: tornano quelli dello stile");
        three.SetCover(null);
        checks.That(three.Show.Base.Colors.Length == 5, "Copertina tolta: nessun errore");

        var four = Open(folder, new(), "quattro");
        four.SetCover(Blue);
        int same = 0, strange = 0;
        for (int i = 0; i < 20; i++)
        {
            var before = four.Show.Base.Colors;
            four.Regenerate(Params.Colors);
            var now = four.Show.Base.Colors;
            if (now.SequenceEqual(before)) same++;
            if (Math.Min(Away(now[3], Azure), Away(now[3], Gold)) > 14) strange++;
        }
        checks.That(same == 0 && strange == 0, $"Rigenera i colori: venti volte su venti cambiano, e il testo resta nelle tinte della copertina ({same} uguali, {strange} estranei)");
        var grays = Regenerated(Open(folder, new(), "cinque"));
        checks.That(grays.Select(c => string.Join(" ", c)).Distinct().Count() > 1 && grays.All(c => c.All(x => Oklch.Of(x).C < .004f)), "Anche con una copertina in bianco e nero rigenerare cambia qualcosa, ma resta in bianco e nero");

        // Uno stile personale salvato prima della 0.7.1 non dice nulla della copertina: resta com'è.
        StyleLibrary.SetCustom([new Style { Name = "Mio", Palettes = [["101010", "203040", "302010", "FFEEDD", "88FF88"]], Fonts = [["Georgia", "Georgia", "Georgia"]] }]);
        var six = Open(folder, new(), "sei", "Mio");
        six.SetCover(Blue);
        checks.That(six.Show.Base.Pick(P.Text) == 0xFFEEDD && six.Show.Base.Pick(P.Accent) == 0x88FF88, "Uno stile personale di prima tiene i suoi colori");
        StyleLibrary.SetCustom([]);

        static int[][] Regenerated(SongSession song) { song.SetCover(Paint((_, y) => Gray(y))); return [.. Enumerable.Range(0, 6).Select(_ => { song.Regenerate(Params.Colors); return song.Show.Base.Colors; })]; }
    }

    static void Saved(Checks checks, string folder)
    {
        // Con colori fissati per tutti, con un modello, con un colore del brano, con uno stile su carta: salvare non deve cambiare nulla di ciò che si vede.
        var cases = new (string Name, string Style, Action<SongSession, Settings> Set)[]
        {
            ("predefinito", "Cinematic", (_, _) => { }), ("fissati per tutti", "Neon", (_, s) => { s.Global.Set(P.Text, 0xE4E4E4); s.Global.Set(P.LightA, 0xFFFFFF); }),
            ("modello e fissati per tutti", "Cinematic", (o, s) => { s.Global.Set(P.Text, 0xE4E4E4); o.UseTemplate(false, Templates.Photo); }),
            ("colore del brano", "Ambient", (o, _) => o.Change(() => o.Active.Look.Set(P.Accent, 0xFF0066))), ("carta chiara", "Editorial Typography", (_, _) => { }),
            ("rigenerati", "Abstract", (o, _) => o.Regenerate(Params.Colors)), ("senza copertina", "Neon", (o, _) => o.Change(() => o.Active.Look.Set(P.Palette, 0))),
        };
        foreach (var (name, style, set) in cases)
        {
            var settings = new Settings();
            var song = Open(folder, settings, name, style);
            song.SetCover(Blue);
            set(song, settings); song.Renew();
            var seen = song.Show.Base.Colors;
            song.Keep(null);
            bool still = song.Show.Base.Colors.SequenceEqual(seen);
            var again = Open(folder, new Settings(), name, keep: "sì");
            bool alone = again.Show.Base.Colors.SequenceEqual(seen);           // la copertina non è ancora arrivata
            again.SetCover(Blue);
            bool same = again.Show.Base.Colors.SequenceEqual(seen);
            again.SetCover(Green);
            var other = again.Show.Base;
            // Con un'altra copertina ogni colore la segue, tranne quelli che l'utente ha fissato: nel brano, per tutti, o scegliendo di non seguirla.
            bool follows = name switch
            {
                "senza copertina" => other.Colors.SequenceEqual(seen),
                "fissati per tutti" => other.Pick(P.Text) == 0xE4E4E4 && other.Pick(P.LightA) == 0xFFFFFF && Follows(again, P.Accent, Leaf),
                "colore del brano" => other.Pick(P.Accent) == 0xFF0066 && Follows(again, P.Text, Leaf),
                "carta chiara" => Follows(again, P.Text, Leaf, 16) && Follows(again, P.Accent, Leaf),
                _ => Follows(again, P.Text, Leaf) && Follows(again, P.Accent, Leaf),
            };
            checks.That(still && alone && same && follows, $"Salvata e riaperta: colori identici, e con un'altra copertina la seguono, tranne quelli fissati ({name})");
        }

        // Salvata prima che la copertina arrivi: quando arriva i colori la seguono, ma un colore fissato per tutti al momento del salvataggio resta.
        foreach (bool asked in new[] { false, true })
        {
            var settings = new Settings(); settings.Global.Set(P.Text, 0xE4E4E4);
            string name = "presto" + asked;
            var early = Open(folder, settings, name);
            if (asked) early.UseTemplate(false, Templates.Photo);
            var seen = early.Show.Base.Colors;
            early.Keep(null);
            bool still = early.Show.Base.Colors.SequenceEqual(seen);
            early.SetCover(Blue);
            bool Right(SongSession song, float hue, float second) => (asked ? Follows(song, P.Text, hue) : song.Show.Base.Pick(P.Text) == 0xE4E4E4) && Follows(song, P.Accent, second);
            bool now = Right(early, Azure, Gold);
            var again = Open(folder, new Settings(), name, keep: "sì");
            again.SetCover(Green);
            checks.That(still && now && Right(again, Leaf, Leaf), $"Salvata prima che arrivi la copertina: poi i colori la seguono, quelli fissati restano ({(asked ? "scena con foto" : "testo fissato per tutti")})");
        }

        // Chi, dopo aver salvato, sceglie un'altra immagine vuole i suoi colori, ma non perde quello che aveva fissato per tutti.
        var general = new Settings(); general.Global.Set(P.Text, 0xE4E4E4);
        var chosen = Open(folder, general, "scelta");
        chosen.SetCover(Blue); chosen.Keep(null);
        chosen.Change(() => chosen.Active.KeptColors = null);
        chosen.SetCover(Green);
        checks.That(chosen.Show.Base.Pick(P.Text) == 0xE4E4E4 && Follows(chosen, P.Accent, Leaf), $"Salvata, poi con un'altra immagine scelta a mano: il testo fissato per tutti resta, il resto la segue ({chosen.Show.Base.Pick(P.Text):X6})");
        chosen.FollowCover(false);
        checks.That(Follows(chosen, P.Text, Leaf), "Segui la copertina in questo brano: toglie anche quello");
        chosen.Keep(null);
        chosen.SetCover(Blue);
        checks.That(Follows(chosen, P.Text, Azure) && Follows(chosen, P.Accent, Gold), "Salvata di nuovo: continua a seguirla");

        // Salvata con la 0.7.0: colori della copertina nella forma di allora.
        int[] old = [0x05070E, 0x1F3E9E, 0x945E14, 0xEEF2FA, 0xFFC970];
        var past = Open(folder, new(), "passato");
        past.Active.Kept = Look.Default.ToPatch(); past.Active.Kept.Set(P.Palette, 1); past.Active.KeptColors = old;
        past.SetCover(Green);
        past.Keep(null);
        checks.That(past.Show.Base.Colors.SequenceEqual(old), "Una configurazione salvata con una versione precedente resta identica, anche salvandola di nuovo");
        past.Regenerate(Params.Colors);
        checks.That(!past.Show.Base.Colors.SequenceEqual(old) && Follows(past, P.Text, Leaf, 40) && past.Active.Kept != null, "Rigenerarne i colori li cambia davvero, senza toccare il resto");
        (past.Active.KeptColors, past.Active.KeptFollows) = (old, false); past.Renew();
        past.FollowCover(false);
        checks.That(Follows(past, P.Text, Leaf), "Segui la copertina vale anche in una configurazione salvata");

        var json = JsonSerializer.Serialize(past.Profile, StoreJson.Default.SongProfile);
        checks.That(JsonSerializer.Deserialize(json, StoreJson.Default.SongProfile)!.Active.Look.Has(P.Palette), "Il profilo si scrive e si rilegge");
    }

    static void Turning(Checks checks, string folder)
    {
        var song = Open(folder, new(), "arrivo");
        int before = song.Show.Base.Pick(P.Text), version = song.Show.Version;
        checks.That(!song.Show.Turning, "All'inizio nulla sta cambiando");
        song.SetCover(Green);
        int after = song.Show.Base.Pick(P.Text);
        var start = song.Show.LookAt(12).Color(P.Text);
        checks.That(song.Show.Turning && Vector3.Distance(start, Look.ToColor(before)) < .25f * Vector3.Distance(Look.ToColor(after), Look.ToColor(before)), "Copertina arrivata a brano iniziato: si parte dai colori di prima");
        Thread.Sleep(350);
        var middle = song.Show.LineLook(2, 12).Color(P.Text);
        float way = Vector3.Distance(middle, Look.ToColor(before)) / Vector3.Distance(Look.ToColor(after), Look.ToColor(before));
        checks.That(way is > .3f and < .8f, $"A metà strada i colori sono a metà ({way * 100:0}%)");
        Thread.Sleep(450);
        checks.That(!song.Show.Turning && song.Show.LookAt(12).Pick(P.Text) == song.Show.SceneLook(song.Show.SceneOf[2]).Pick(P.Text) && song.Show.LineLook(2, 12).Pick(P.Text) == after, "Dopo sette decimi sono quelli della copertina, e non cambia più nulla");
        checks.That(song.Show.Version == version, "Le frasi già pronte non si ricompongono: cambiano solo i colori");
        song.SetCover(Green);
        checks.That(!song.Show.Turning, "La stessa copertina una seconda volta non fa ripartire nulla");
    }
}
