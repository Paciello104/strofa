using System.Diagnostics;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Native;
using Strofa.Profiles;
using Strofa.Scenes;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Blocco 5: i difetti trovati dalla revisione della 0.6.3 che si vedono senza finestre. Gli altri sono in Panel.Faults.</summary>
static partial class Regressions
{
    /// <summary>Misura finta: ogni lettera è larga mezzo corpo. Come quella vera, un testo vuoto non ha inchiostro.</summary>
    sealed class Ruler : ITextMeasure
    {
        public TextBox Measure(string text, FontSpec font) => new(text.Length * .5f, .8f, 0, .1f, text.Length * .5f, .8f);
    }

    static LyricWord[] Words(int count, Random random) => [.. Enumerable.Range(0, count).Select(i => new LyricWord(new string('a', random.Next(1, 14)), i, i + 1, random.Next(6) > 0))];

    /// <summary>Com'era: prova ogni inizio e ogni fine e ricalcola ogni volta la larghezza da capo. Lento, ma facile da controllare a occhio.</summary>
    static int[] BalanceAsBefore(LyricWord[] words, TextBox[] boxes, int rows, out float widest)
    {
        int n = words.Length;
        var cost = new float[rows + 1, n + 1];
        var from = new int[rows + 1, n + 1];
        for (int r = 0; r <= rows; r++) for (int i = 0; i <= n; i++) cost[r, i] = float.MaxValue;
        cost[0, 0] = 0;
        for (int r = 1; r <= rows; r++) for (int end = r; end <= n; end++) for (int start = r - 1; start < end; start++)
        {
            float width = 0;
            for (int i = start; i < end; i++) width += boxes[i].Advance + (i + 1 < end && words[i].SpaceAfter ? .25f : 0);
            float worst = Math.Max(cost[r - 1, start], width);
            if (worst < cost[r, end]) { cost[r, end] = worst; from[r, end] = start; }
        }
        widest = Math.Max(.01f, cost[rows, n]);
        var breaks = new int[rows - 1];
        for (int r = rows, end = n; r > 1; r--) breaks[r - 2] = end = from[r, end];
        return breaks;
    }

    static void Faults(Checks checks)
    {
        // ------------------------------------------------------------ file incompleti
        foreach (var bad in new[] { "{\"studio\":null}", "{\"global\":null}", "{\"obsScenes\":null}", "null" })
            Case(checks, $"5.04 Impostazioni con {bad}: si riprende la copia buona, e nulla resta nullo", () =>
            {
                var desk = new Desk();
                var file = Path.Combine(desk.Folder, "impostazioni.json");
                desk.Store.Save(new Settings { OffsetMs = 70 });
                File.Copy(file, file + ".bak", true);
                File.WriteAllText(file, bad);
                var read = desk.Store.LoadSettings();
                return read is { OffsetMs: 70, Studio: not null, Global: not null, ObsScenes: not null };
            });
        Case(checks, "5.04 Impostazioni con un elemento nullo in un elenco: si toglie quello, il resto si tiene", () =>
        {
            var desk = new Desk();
            File.WriteAllText(Path.Combine(desk.Folder, "impostazioni.json"), "{\"offsetMs\":70,\"favouriteStyles\":[null,\"Neon\"]}");
            return desk.Store.LoadSettings() is { OffsetMs: 70, FavouriteStyles: ["Neon"] };
        });
        Case(checks, "5.04 Profilo di un brano con versioni ed elenchi nulli: il brano si apre e si modifica", () =>
        {
            var desk = new Desk(Two);
            Directory.CreateDirectory(Path.GetDirectoryName(desk.Profile)!);
            File.WriteAllText(desk.Profile, "{\"variants\":[null,{\"name\":\"Mia\",\"keys\":[null],\"lines\":{\"0\":null}}],\"current\":1}");
            var song = desk.Open();
            song.Change(() => song.Active.Look.Set(P.Size, 1.2f));
            return song.Profile.Variants.All(v => v != null) && song.Active.Name == "Mia" && song.Show.Base[P.Size] == 1.2f;
        });
        foreach (var bad in new[] { "{\"name\":\"Prova\",\"palettes\":null}", "{\"name\":\"Prova\",\"palettes\":[null,[\"ffffff\",null,\"ffffff\",\"ffffff\",\"ffffff\"]],\"fonts\":[null,[null,\"a\",\"b\"]]}" })
            Case(checks, $"5.02 Preset incompleto {bad[16..Math.Min(bad.Length, 40)]}…: rifiutato o ripulito, mai un errore imprevisto", () =>
            {
                var desk = new Desk();
                var file = desk.File("preset.json", bad);
                try { return Store.ReadStyle(file) is not { } style || style.Palettes.All(p => p is { Length: 5 }) && style.Fonts.All(f => f.All(n => n != null)); }
                catch (Exception error) when (error is System.Text.Json.JsonException or InvalidDataException) { return true; }
            });

        // ------------------------------------------------------------ titoli vuoti
        foreach (var (title, artist) in new[] { ("", ""), ("  ", "Artista"), ("Titolo", "") })
            Case(checks, $"5.03 Titolo «{title}» e artista «{artist}»: il cartello del brano si compone", () =>
            {
                var show = new Show(new Track("x", title, artist, 60), Lrc.Parse("[ti:]\n[ar: ]\n[00:01.000]prima riga\n"), new Variant());
                foreach (var view in new[] { new ViewSpec(1920, 1080, false), new ViewSpec(700, 180, true) }) if (show.Compose(Show.CardScene, view, new Ruler()).Items.Length == 0) return false;
                return !string.IsNullOrWhiteSpace(show.Title);
            });

        // ------------------------------------------------------------ nomi dei file da salvare
        foreach (var (typed, final) in new[] { ("concerto", "concerto.lrc"), ("concerto.txt", "concerto.txt.lrc"), ("Vol. 2", "Vol. 2.lrc"), ("concerto.LRC", "concerto.LRC") })
            Case(checks, $"5.08 Salvato come «{typed}»: diventa «{final}», e se c'è già si chiede", () =>
            {
                var desk = new Desk();
                string? asked = null;
                var path = Path.Combine(desk.Folder, typed);
                bool free = Win32.Extended(path, ".lrc", name => { asked = name; return false; }) == Path.Combine(desk.Folder, final) && asked == null;
                desk.File(final, "originale");
                bool same = typed.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase);       // qui ha già chiesto Windows
                var refused = Win32.Extended(path, ".lrc", name => { asked = name; return false; });
                bool right = same ? refused == path && asked == null : refused == null && asked == final;
                return free && right && Win32.Extended(path, ".lrc", _ => true) == Path.Combine(desk.Folder, final);
            });

        // ------------------------------------------------------------ annullare
        Case(checks, "5.09 Annullare su un brano non toglie una scelta per tutti fatta da un altro", () =>
        {
            var desk = new Desk(Two);
            var a = desk.Open();
            a.Change(() => a.Active.Look.Set(P.Size, 1.4f));
            var b = desk.Keeper.Open(new Track("altro", "Altro", "Artista", 100), []);
            b.Change(() => desk.Settings.Global.Set(P.Glow, 1.7f));
            a.Undo();
            return desk.Settings.Global.Has(P.Glow) && !a.Active.Look.Has(P.Size);
        });
        Case(checks, "5.09 Una scelta per tutti si annulla e si ripete da dove è stata fatta, senza toccare quelle venute dopo", () =>
        {
            var desk = new Desk(Two);
            var a = desk.Open();
            var global = desk.Settings.Global;
            global.Set(P.Glow, .5f);
            a.Change(() => { global.Set(P.Glow, 1.7f); global.Set(P.Size, 1.2f); });
            var b = desk.Keeper.Open(new Track("altro", "Altro", "Artista", 100), []);
            b.Change(() => { global.Set(P.Size, .8f); global.Set(P.Tracking, .1f); });
            a.Undo();
            var now = desk.Settings.Global;
            bool undone = now.Values[Params.Of(P.Glow).Key] == .5f && now.Values[Params.Of(P.Size).Key] == .8f && now.Has(P.Tracking);
            a.Redo();
            bool redone = now.Values[Params.Of(P.Glow).Key] == 1.7f && now.Values[Params.Of(P.Size).Key] == .8f;
            b.Undo();
            return undone && redone && now.Values[Params.Of(P.Size).Key] == 1.2f && !now.Has(P.Tracking) && now.Values[Params.Of(P.Glow).Key] == 1.7f;
        });

        // ------------------------------------------------------------ protezioni
        Case(checks, "5.11 Protezione dai lampi e movimento ridotto valgono anche per i punti chiave", () =>
        {
            var desk = new Desk(Two);
            (desk.Settings.FlashProtection, desk.Settings.ReducedMotion) = (true, true);
            var song = desk.Open();
            song.Change(() => { foreach (var p in new[] { P.Flash, P.Camera, P.Size }) song.Active.Keys.Add(new() { Param = Params.Of(p).Key, Time = 1, Value = 1 }); });
            bool held = song.Show.LookAt(5)[P.Flash] == 0 && song.Show.LookAt(5)[P.Camera] == 0 && song.Show.LookAt(5)[P.Size] == 1;
            (desk.Settings.FlashProtection, desk.Settings.ReducedMotion) = (false, false);
            song.Renew();
            return held && song.Show.LookAt(5)[P.Flash] == 1;
        });

        // ------------------------------------------------------------ tempi del brano di prima
        foreach (var (what, again) in new[] { ("gli stessi già letti", false), ("aggiornati ancora una volta", true) })
            Case(checks, $"5.13 Cambio di brano mentre il lettore dà ancora i tempi di prima ({what}): il nuovo parte dall'inizio", () =>
            {
                var player = new FakeSession("Prove.Uno");
                player.Title("A"); player.At(180, 240);
                using var reader = Follow(new(player));
                player.SayTimeline(); Thread.Sleep(100);
                if (again) player.At(180.1, 240);
                player.Title("B"); player.SayMedia(); Thread.Sleep(50);
                bool start = reader.PositionAt(Qpc.Now) < 1;
                player.At(1.2, 210); player.SayTimeline();
                return start && At(reader, 1.2) && reader.Track is { Title: "B", Duration: 210 };
            });
        Case(checks, "5.13 Cambio di brano con tempi nuovi e la stessa durata: valgono subito", () =>
        {
            var player = new FakeSession("Prove.Uno");
            player.Title("A"); player.At(180, 240);
            using var reader = Follow(new(player));
            Thread.Sleep(50);
            player.Title("B"); player.At(12, 240); player.SayMedia();
            return At(reader, 12) && reader.Track is { Title: "B", Duration: 240 };
        });

        // ------------------------------------------------------------ frasi lunghissime
        Case(checks, "5.14 Divisione in righe: 600 frasi a caso danno le stesse righe di prima", () =>
        {
            var random = new Random(7);
            for (int i = 0; i < 600; i++)
            {
                var words = Words(random.Next(1, 40), random);
                var boxes = Array.ConvertAll(words, w => new Ruler().Measure(w.Text, default!));
                int rows = random.Next(1, Math.Min(words.Length, 7) + 1);
                if (!Composer.Balance(words, boxes, rows, out float now).SequenceEqual(BalanceAsBefore(words, boxes, rows, out float before)) || now != before) return false;
            }
            return true;
        });
        Case(checks, "5.14 Mille parole in una sola frase: ogni composizione in meno di un quarto di secondo", () =>
        {
            var sheet = Lrc.Parse("[00:01.00]" + string.Join(' ', Enumerable.Repeat("parola", 1000)) + "\n[00:30.00]fine\n");
            double worst = 0;
            foreach (var kind in Enum.GetValues<SceneKind>())
            {
                var variant = new Variant(); variant.Look.Set(P.Layout, (int)kind + 1);
                var show = new Show(new Track("x", "t", "a", 60), sheet, variant);
                var watch = Stopwatch.StartNew(); show.Compose(0, new(1920, 1080, false), new Ruler());
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"       la più lenta: {worst:0} ms");
            return worst < 250;
        });
    }
}
