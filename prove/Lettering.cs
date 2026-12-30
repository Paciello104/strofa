using System.Numerics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>La tipografia: nessuna parola persa, spezzata, coperta o sovrapposta, in ogni composizione, misura e lingua. Le frasi sono scritte apposta.</summary>
static class Lettering
{
    static readonly string[] Latin =
    [
        "Resta", "La città respira piano", "conto i passi tra le luci", "oh", "precipitevolissimevolmente", "a b c d e f g", "io e te", "Perché?!", "l'ultima volta che ti ho detto: «torna»", "(piano, piano) non svegliare nessuno…",
        "questa è una frase molto lunga scritta apposta per controllare che nessuna parola esca dallo schermo anche quando il testo supera i centoventi caratteri",
        "Đêm nay thành phố ngủ yên", "Straßenlärm über Öfen", "Пустой город спит", "أغنية المطر في المساء", "we never said the same goodbye twice", "nadie contesta cuando llamo a las tres",
    ];
    static readonly string[] Eastern =
    [
        "夜空に光る星を数えて", "ガラスの窓に、雨が降る。", "「もう少しだけ」って言ったのに", "東京タワーの明かりが消えるまで待っていたかったんだ", "さよならはまだ言わないで", "Hello 僕らの summer time", "ねえ！", "窗外的灯还亮着", "오늘 밤 도시는 조용해",
    ];
    static readonly ViewSpec[] Views = [new(2560, 1440, false), new(3440, 1440, false), new(1366, 768, false), new(1080, 1920, false), new(1178, 230, true), new(420, 90, true)];
    static readonly SceneKind[] Kinds = [SceneKind.Threshold, SceneKind.Drift, SceneKind.Block, SceneKind.Column, SceneKind.Editorial, SceneKind.Karaoke, SceneKind.Vertical, SceneKind.Sequence];

    public static int Run()
    {
        var checks = new Checks();
        using var measure = new TextEngine();
        Everything(checks, measure);
        Eastwards(checks, measure);
        Groups(checks, measure);
        Words(checks);
        Fonts(checks, measure);
        Leftwards(checks, measure);
        Spacing(checks, measure);
        return checks.Result();
    }

    /// <summary>
    /// Molti ingressi muovono le lettere una per una, e ogni lettera è trattenuta nell'area sicura. A frase ferma devono restare accostate come le ha volute
    /// il carattere, anche con il testo spinto contro un bordo: altrimenti le ultime si accavallano.
    /// </summary>
    static void Spacing(Checks checks, TextEngine measure)
    {
        var line = Line("resto ancora nella finestra"); var output = new GpuItem[4096];
        int seen = 0, bad = 0, whole = 0; float worst = 0; string where = "";
        foreach (int entrance in Enumerable.Range(1, Params.Entrances.Length - 1).Where(Plan.Splits))
            foreach (var kind in Kinds)
                foreach (float x in new[] { .05f, .5f, .71f, .95f })
                    foreach (float glow in new[] { 0, 1.4f })
                        foreach (var view in new[] { Views[0], Views[2], Views[4] })
                        {
                            var variant = new Variant { Mode = GenerationMode.Hybrid, Style = "Cinematic", Seed = 11 };
                            foreach (var (id, value) in new[] { (P.Entrance, (float)entrance), (P.PosX, x), (P.OverX, x), (P.Width, .52f), (P.Glow, glow), (P.Camera, 1.5f), (P.Trail, 0), (P.Depth, 0), (P.Ghost, 0) }) variant.Look.Set(id, value);
                            var look = StyleLibrary.Generate(variant, default, null).Look;
                            var plan = Composer.Compose(new Brief(line, kind, entrance, look, 11), view, measure);
                            var cells = new Cell[plan.Items.Length];
                            for (int i = 0; i < cells.Length; i++)
                            {
                                var item = plan.Items[i]; float ink = item.Right - item.Left, pad = item.Size * .3f, wide = ink + 2 * pad; int n = item.Text.Length;
                                cells[i] = new Cell
                                {
                                    Center = new((item.Left + item.Right) / 2, (item.Top + item.Bottom) / 2), Half = new(wide / 2, (item.Bottom - item.Top) / 2 + pad), Uv = new(i, 0, i + 1, 1),
                                    AtFrom = -pad / ink, AtTo = 1 + pad / ink, Cuts = [0, .. Enumerable.Range(1, n - 1).Select(k => (pad + ink * k / n) / wide), 1],
                                };
                            }
                            // Finita l'ultima parola, prima dell'uscita.
                            double still = Math.Max(line.Words[^1].End + .2, plan.ExitAt - .12);
                            var items = output.AsSpan(0, new Motion(plan, cells, look, 11, still, 0, output).Write());
                            // Ferma, una parola può essere di nuovo un pezzo solo: le sue lettere non possono scostarsi.
                            foreach (var item in items) if (item.Uv.X % 1 < 1e-4f && item.Uv.Z == item.Uv.X + 1) whole += plan.Items[(int)item.Uv.X].Text.Length - 1;
                            for (int k = 1; k < items.Length; k++)
                            {
                                var (a, b) = (items[k - 1], items[k]);
                                if (Math.Abs(a.Uv.Z - b.Uv.X) > 1e-4f || a.Uv.Z % 1 < 1e-4f) continue;     // non sono due lettere vicine della stessa parola
                                // Lungo la parola, che può essere inclinata.
                                Vector2 along = new(b.Turn.X, b.Turn.Z), before = new(a.Turn.X, a.Turn.Z); float zoom = along.Length();
                                float size = plan.Items[(int)b.Uv.X].Size * zoom, gap = Vector2.Dot(new Vector2(b.Box.X - a.Box.X, b.Box.Y - a.Box.Y), along / zoom) - b.Box.Z * zoom - a.Box.Z * before.Length();
                                seen++;
                                if (Math.Abs(gap) > .1f * size) bad++;
                                if (Math.Abs(gap) / size > worst) (worst, where) = (Math.Abs(gap) / size, $"{Params.Entrances[entrance]}, {kind}, posizione {x}, {view.Width}x{view.Height}");
                            }
                        }
        checks.That(seen + whole > 5000 && bad == 0, $"A frase ferma le lettere restano accostate: {bad} coppie spostate su {seen}, altre {whole} in parole disegnate intere, al massimo {worst:0.000} del corpo ({where})");
    }

    /// <summary>Una frase con i tempi delle parole, un segno alla volta dove non ci sono spazi: come arriva dai file veri.</summary>
    static LyricLine Line(string text, double step = .4)
    {
        var file = new System.Text.StringBuilder("[00:01.00]"); double at = 1;
        var parts = text.Any(SongNames.Eastern) && !text.Any(c => c is >= '\uAC00' and <= '\uD7A3') ? text.Select(c => c.ToString()).ToArray() : [.. text.Split(' ').SelectMany((w, i) => i == 0 ? new[] { w } : [" ", w])];
        foreach (var part in parts) { if (part != " ") file.Append(FormattableString.Invariant($"<00:{at:00.00}>")); file.Append(part); if (part != " ") at += step; }
        file.Append(FormattableString.Invariant($"<00:{at:00.00}>\n[00:{at + .5:00.00}]"));
        return Lrc.Parse(file.ToString()).Lines[0];
    }

    static Look Dress(string style, bool rich, int mark, Tongue tongue)
    {
        var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = 11 };
        if (rich) foreach (var (id, value) in new[] { (P.Fill, 1f), (P.Weighty, 1), (P.Mark, mark), (P.Leading, .8f), (P.Ghost, 1), (P.Outline, 1) }) variant.Look.Set(id, value);
        return StyleLibrary.Generate(variant, default, null).Look.Speaking(tongue);
    }

    static string Bare(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant().Replace("ß", "SS");

    static void Everything(Checks checks, TextEngine measure)
    {
        int scenes = 0, lost = 0, crossed = 0, covered = 0, outside = 0, touching = 0, tiny = 0;
        var bad = new List<string>();
        var styles = StyleLibrary.All.Where((_, i) => i % 4 == 0).Select(s => s.Name).ToArray();
        foreach (var text in Latin.Concat(Eastern))
        {
            var line = Line(text);
            var tongue = text.Any(c => c is >= '\u3041' and <= '\u30FF') ? Tongue.Japanese : text.Any(SongNames.Eastern) ? text.Any(c => c is >= '\uAC00' and <= '\uD7A3') ? Tongue.Korean : Tongue.Chinese : Tongue.None;
            for (int s = 0; s < styles.Length; s++)
                foreach (bool rich in new[] { false, true })
                {
                    var look = Dress(styles[s], rich, 1 + s % 3, tongue);
                    foreach (var view in Views)
                        foreach (var kind in Kinds)
                        {
                            scenes++;
                            var plan = Composer.Compose(new Brief(line, kind, 0, look, 11) { Before = [line], After = [line] }, view, measure);
                            var main = plan.Items.Where(i => i.Context == 0).ToArray();
                            string name = $"{kind}{(rich ? " ricca" : "")} {view.Width}x{view.Height} {styles[s]} \"{(text.Length > 24 ? text[..24] : text)}\"";
                            if (Bare(string.Concat(main.OrderBy(i => i.Order).Select(i => i.Text))) != Bare(text)) { lost++; bad.Add("testo cambiato: " + name + " " + string.Concat(main.OrderBy(i => i.Order).Select(i => i.Text))); }
                            for (int a = 0; a < main.Length; a++)
                                for (int b = a + 1; b < main.Length; b++)
                                {
                                    var (one, two) = (main[a], main[b]);
                                    if (one.Until <= two.Start || two.Until <= one.Start || one.Angle != 0 || two.Angle != 0) continue;
                                    float x = Math.Min(one.Right, two.Right) - Math.Max(one.Left, two.Left), y = Math.Min(one.Bottom, two.Bottom) - Math.Max(one.Top, two.Top), room = .09f * Math.Min(one.Size, two.Size);
                                    if (x <= 1 || y <= 1) continue;
                                    if (one.Row != two.Row && kind != SceneKind.Vertical && y > room && x > room) { crossed++; bad.Add($"sovrapposte di {x:0}x{y:0}: {name}: {one.Text} / {two.Text}"); }
                                    else if ((one.Row == two.Row || kind == SceneKind.Vertical) && x > room && y > room) { touching++; bad.Add($"attaccate di {x:0}x{y:0}: {name}: {one.Text} / {two.Text}"); }
                                }
                            if (!view.Compact && plan.Zone.To > 0 && main.Any(i => i.Angle == 0 && (i.Left < plan.Zone.From - 1 || i.Right > plan.Zone.To + 1))) { covered++; bad.Add("sulla copertina: " + name); }
                            if (main.Any(i => i.Angle == 0 && (i.Left < -1 || i.Top < -1 || i.Right > view.Width + 1 || i.Bottom > view.Height + 1))) { outside++; bad.Add("fuori: " + name); }
                            if (main.Any(i => i.Size < Math.Min(view.Width, view.Height) * .018f)) { tiny++; bad.Add("piccole: " + name); }
                        }
                }
        }
        foreach (var group in bad.GroupBy(b => b[..Math.Min(8, b.Length)])) foreach (var b in group.Take(Environment.GetEnvironmentVariable("TUTTE") == "1" ? 400 : 6)) Console.WriteLine("       " + b);
        checks.That(lost == 0, $"Il testo resta quello del brano, nello stesso ordine ({lost} su {scenes})");
        checks.That(crossed == 0, $"Nessuna riga sopra un'altra ({crossed} su {scenes})");
        checks.That(touching == 0, $"Nessuna parola addosso alla vicina ({touching} su {scenes})");
        checks.That(covered == 0 && outside == 0, $"Mai sulla copertina ({covered}) né fuori dallo schermo ({outside})");
        checks.That(tiny == 0, $"Nessun testo illeggibile ({tiny} su {scenes})");
    }

    static string Split(string text) { var words = Line(text).Words; var joined = Composer.Joined(words); var result = new System.Text.StringBuilder(); for (int i = 0; i < words.Length; i++) { if (i > 0 && !joined[i]) result.Append('|'); result.Append(words[i].Text); } return result.ToString(); }
    static string Key(string text) { var line = Line(text); var (from, to) = Composer.Leading(line); return string.Concat(line.Words[from..(to + 1)].Select(w => w.Text)); }

    static void Eastwards(Checks checks, TextEngine measure)
    {
        (string Text, string Parts)[] known =
        [
            ("夜空に光る星を数えて", "夜空に|光る|星を|数えて"), ("ガラスの窓に、雨が降る。", "ガラスの|窓に、|雨が|降る。"), ("東京タワー", "東京|タワー"), ("「もう少しだけ」", "「もう|少しだけ」"),
        ];
        var wrong = known.Where(k => Split(k.Text) != k.Parts).Select(k => $"{Split(k.Text)} invece di {k.Parts}").ToArray();
        checks.That(wrong.Length == 0, "In giapponese si va a capo tra una parola e l'altra" + (wrong.Length > 0 ? ": " + string.Join("; ", wrong) : ""));
        (string Text, string Key)[] keys = [("夜空に光る星を数えて", "数えて"), ("ガラスの窓に、雨が降る。", "ガラス"), ("conto i passi tra le luci", "luci"), ("さよならはまだ言わないで", "言わないで")];
        var other = keys.Where(k => Key(k.Text) != k.Key).Select(k => $"{Key(k.Text)} in «{k.Text}»").ToArray();
        checks.That(other.Length == 0, "La parola chiave è una parola intera, senza la particella" + (other.Length > 0 ? ": " + string.Join("; ", other) : ""));

        int broken = 0, heads = 0, columns = 0, order = 0, seen = 0;
        foreach (var text in Eastern.Take(7))
        {
            var line = Line(text); var joined = Composer.Joined(line.Words);
            foreach (var style in new[] { "Cinematic", "Neon", "Foto" })
                foreach (var view in Views)
                {
                    var look = Dress(style, true, 0, Tongue.Japanese);
                    foreach (var kind in new[] { SceneKind.Threshold, SceneKind.Block, SceneKind.Column, SceneKind.Karaoke, SceneKind.Vertical })
                    {
                        var items = Composer.Compose(new Brief(line, kind, 0, look, 5) { Before = [line], After = [line] }, view, measure).Items.Where(i => i.Context == 0).OrderBy(i => i.Order).ToArray();
                        for (int i = 1; i < items.Length; i++)
                            if (items[i].Row != items[i - 1].Row && items[i].Order != items[i - 1].Order) { seen++; if (joined[items[i].Order]) broken++; if ("、。！？」ーっゃゅょ".Contains(items[i].Text[0])) heads++; }
                        if (kind != SceneKind.Vertical) continue;
                        // Da destra a sinistra le colonne, dall'alto in basso i segni.
                        var rows = items.GroupBy(i => i.Row).OrderBy(g => g.Key).ToArray();
                        for (int r = 1; r < rows.Length; r++) if (rows[r].Average(i => i.Left + i.Right) >= rows[r - 1].Average(i => i.Left + i.Right)) columns++;
                        foreach (var row in rows) { var signs = row.Where(i => i.Angle == 0 && !"、。".Contains(i.Text)).ToArray(); for (int i = 1; i < signs.Length; i++) if (signs[i].Top + signs[i].Bottom <= signs[i - 1].Top + signs[i - 1].Bottom) order++; }
                    }
                }
        }
        checks.That(broken == 0 && heads == 0 && seen > 100, $"Nessuna parola spezzata tra due righe ({broken}) e nessuna riga che comincia con un segno di chiusura ({heads}), su {seen} a capo");
        checks.That(columns == 0 && order == 0, $"In verticale si legge dall'alto in basso e da destra a sinistra ({columns} colonne e {order} segni fuori posto)");
    }

    static void Groups(Checks checks, TextEngine measure)
    {
        var look = Dress("Cinematic", true, 1, Tongue.None);
        int early = 0, brief = 0, groups = 0, large = 0; string where = "";
        foreach (var text in Latin.Concat(Eastern).Where(t => t.Contains(' ')))
            foreach (double step in new[] { .12, .22, .4, .9 })
            {
                var line = Line(text, step);
                var plan = Composer.Compose(new Brief(line, SceneKind.Sequence, 0, look, 5), Views[0], measure);
                foreach (var item in plan.Items) if (item.Until <= item.Start + .05 || item.Since > item.Start + 1e-6) { early++; where = $"{item.Text} in «{text}»"; }
                foreach (var row in plan.Items.GroupBy(i => i.Row / 10))
                {
                    groups++;
                    double stays = Math.Min(row.First().Until, plan.VisibleTo) - row.Min(i => i.Start);
                    if (stays < .35 && row.Sum(i => i.Text.Length) < Bare(text).Length) { brief++; where = $"{string.Join(' ', row.Select(i => i.Text))} per {stays:0.00} s"; }
                    if (row.Count() > 6) large++;
                }
            }
        checks.That(early == 0, $"In sequenza ogni parola si vede quando si canta ({early}) {where}");
        checks.That(brief == 0, $"Ogni gruppo resta almeno un terzo di secondo ({brief} su {groups}) {(brief > 0 ? where : "")}");
        checks.That(large == 0, $"E non è mai una frase intera ({large} su {groups})");
    }

    static void Words(Checks checks)
    {
        string[] small = ["di", "the", "Il", "un'", "e,", "and", "de", "les", "und"], big = ["notte", "never", "luce.", "città", "夜", "love"];
        var wrong = small.Where(w => !Composer.Minor(w)).Concat(big.Where(Composer.Minor)).ToArray();
        checks.That(wrong.Length == 0, "Articoli e preposizioni in secondo piano, le altre parole no" + (wrong.Length > 0 ? ": " + string.Join(", ", wrong) : ""));
        // Chi non chiede gerarchia ha le parole tutte uguali, com'era prima.
        using var measure = new TextEngine();
        var plain = Dress("Cinematic", false, 0, Tongue.None).With(new Patch()); 
        var none = new Patch(); none.Set(P.Weighty, 0); none.Set(P.Mark, 0);
        var flat = Composer.Compose(new Brief(Line("la città di notte resta accesa"), SceneKind.Threshold, 0, plain.With(none), 3), Views[0], measure);
        checks.That(flat.Items.Select(i => i.Size).Distinct().Count() == 1, "Senza gerarchia le parole sono tutte della stessa misura");
        var full = new Patch(); full.Set(P.Weighty, 1);
        var cast = Composer.Compose(new Brief(Line("la città di notte resta accesa"), SceneKind.Threshold, 0, plain.With(full), 3), Views[0], measure).Items;
        checks.That(cast.Where(i => i.Key).Min(i => i.Size) > cast.Where(i => !i.Key).Max(i => i.Size) && cast.Where(i => i.Text is "la" or "di").Max(i => i.Size) < cast.Where(i => !i.Key && i.Text.Length > 2).Min(i => i.Size), "Con la gerarchia comanda la parola chiave e le parole di servizio arretrano");
    }

    /// <summary>Arabo ed ebraico: ogni riga comincia a destra, la punteggiatura sta a sinistra, un nome straniero tiene il suo verso.</summary>
    static void Leftwards(Checks checks, TextEngine measure)
    {
        var bad = new List<string>(); int rows = 0;
        var line = Line("أغنية المطر في المساء البعيد"); var hebrew = Line("שיר של גשם בלילה ארוך"); var mixed = Line("المدينة تنام New York بعيدة");
        foreach (var kind in Kinds.Append(SceneKind.List).Where(k => k is not (SceneKind.Vertical or SceneKind.List)))
            foreach (var view in Views)
                foreach (var text in new[] { line, hebrew, mixed })
                {
                    var items = Composer.Compose(new Brief(text, kind, 0, Dress("Cinematic", true, 1, Tongue.None), 5) { Before = [text], After = [text] }, view, measure).Items.Where(i => i.Context == 0).OrderBy(i => i.Order).ToArray();
                    for (int i = 1; i < items.Length; i++)
                    {
                        var (a, b) = (items[i - 1], items[i]);
                        if (a.Row != b.Row || Math.Abs(a.Y + a.Box.Baseline * a.Size - b.Y - b.Box.Baseline * b.Size) > 1) continue;
                        rows++;
                        bool latin = a.Text.Equals("New", StringComparison.OrdinalIgnoreCase);
                        if ((a.X < b.X) != latin) bad.Add($"{kind} {view.Width}x{view.Height}");
                    }
                }
        checks.That(bad.Count == 0 && rows > 50, $"Arabo ed ebraico si leggono da destra ({bad.Count} coppie invertite su {rows}) {string.Join(", ", bad.Distinct().Take(5))}");
        // Il punto dopo l'ultima parola sta a sinistra, quindi la parola senza punto comincia più a destra.
        var font = new FontSpec("Segoe UI", 400);
        float with = measure.Measure("المساء.", font).InkRight, without = measure.Measure("المساء", font).InkRight, dot = measure.Measure(".", font).Advance;
        checks.That(with - without > dot * .5f, "La punteggiatura araba sta dalla parte giusta");
    }

    static void Fonts(Checks checks, TextEngine measure)
    {
        (Tongue Tongue, string Text)[] samples = [(Tongue.Japanese, "夜空に光る星ガラス、。「」ー"), (Tongue.Chinese, "窗外的灯还亮着，"), (Tongue.Korean, "오늘 밤 도시는 조용해")];
        var specs = StyleLibrary.All.SelectMany(s => new[] { Dress(s.Name, false, 0, Tongue.None) }).SelectMany(l => new[] { l.TextFont, l.DisplayFont }).Distinct().ToArray();
        var bad = new List<string>();
        foreach (var spec in specs)
            foreach (var (tongue, text) in samples)
            {
                var font = measure.Local(spec with { Tongue = tongue }, text);
                if (measure.Missing(font.Family, text.Replace(" ", "")).Length > 0 || font.Italic) bad.Add($"{spec.Family} → {font.Family}");
            }
        checks.That(bad.Count == 0, $"{specs.Length} caratteri degli stili per tre lingue orientali: nessun segno mancante né finto corsivo" + (bad.Count > 0 ? ": " + string.Join(", ", bad.Distinct().Take(8)) : ""));
        // Sopra un gioco non c'è lo sfondo di Strofa: un tratto sottile scelto dal programma si irrobustisce, uno scelto dall'utente no.
        var words = LyricFile.Load("esempi/Strofa (brano di prova) - Quasi mattina.lrc");
        int Thinnest(string style, bool clear, bool mine)
        {
            var variant = new Variant { Mode = GenerationMode.Hybrid, Style = style, Seed = 3 };
            if (mine) foreach (var name in SongSession.FontNames) variant.Look.Names[name] = "Segoe UI 300";
            var show = new Show(new Track("peso", "Titolo", "Artista", 100), words, variant);
            var view = clear ? new ViewSpec(900, 230, true, Clear: true) : new ViewSpec(1920, 1080, false);
            return Enumerable.Range(0, words.Lines.Length).SelectMany(i => show.Compose(i, view, measure).Items).Where(i => i.Context == 0).Min(i => i.Font.Weight);
        }
        var worlds = StyleLibrary.All.Where(s => s.World != null).Select(s => s.Name).ToArray();
        checks.That(worlds.Any(w => Thinnest(w, false, false) < 400) && worlds.All(w => Thinnest(w, true, false) >= 400) && Thinnest(worlds[0], true, true) == 300, "Overlay: i tratti sottili scelti dal programma si irrobustiscono, quelli scelti dall'utente restano");
        checks.That(measure.Local(new FontSpec("Sitka Display", 400, true), "testo") == new FontSpec("Sitka Display", 400, true), "Il testo latino tiene il suo carattere");
    }
}
