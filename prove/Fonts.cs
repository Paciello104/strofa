using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Strofa.Lyrics;
using Strofa.Media;
using Strofa.Profiles;
using Strofa.Render;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>La libreria privata dei font: importare, riaprire, togliere, e che cosa succede ai preset. I font di prova sono copie rinominate di quelli di questo PC, solo in una cartella temporanea.</summary>
static class Fonts
{
    static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
    const string Accents = "Perché la città è già più blu: ÀÈÉÌÒÙ àèéìòù ç ñ ß € œ ø ł ő";

    public static int Run()
    {
        var checks = new Checks();
        var folder = Path.Combine(Path.GetTempPath(), "strofa-prove-f" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        try { Library(checks, folder); Presets(checks, folder); }
        finally { try { Directory.Delete(folder, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } }
        return checks.Result();
    }

    /// <summary>Lo stesso font con un altro nome di famiglia: così Windows non lo conosce, e se si vede viene per forza dalla libreria privata.</summary>
    public static byte[] Rename(byte[] font, string family, string style)
    {
        int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < tables; i++)
        {
            int entry = 12 + i * 16;
            if (Encoding.ASCII.GetString(font, entry, 4) != "name") continue;
            string full = style == "Regular" ? family : family + " " + style;
            List<(int Id, string Text)> names = [(1, family), (2, style), (3, full + " prova"), (4, full), (5, "Version 1.0"), (6, full.Replace(' ', '-'))];
            // I nomi delle istanze di un font variabile si tengono: hanno numeri da 256 in su.
            int old = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(entry + 8)), strings = old + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(old + 4));
            for (int k = 0; k < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(old + 2)); k++)
            {
                ushort Field(int n) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(old + 6 + k * 12 + n * 2));
                if (Field(0) == 3 && Field(2) == 0x409 && Field(3) >= 256) names.Add((Field(3), Encoding.BigEndianUnicode.GetString(font, strings + Field(5), Field(4))));
            }
            var text = new List<byte>();
            var table = new byte[6 + names.Count * 12];
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), (ushort)names.Count);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), (ushort)table.Length);
            for (int k = 0; k < names.Count; k++)
            {
                var bytes = Encoding.BigEndianUnicode.GetBytes(names[k].Text);
                ushort[] record = [3, 1, 0x409, (ushort)names[k].Id, (ushort)bytes.Length, (ushort)text.Count];
                for (int j = 0; j < 6; j++) BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6 + k * 12 + j * 2), record[j]);
                text.AddRange(bytes);
            }
            byte[] fresh = [.. table, .. text];
            var result = new byte[(font.Length + 3) / 4 * 4 + (fresh.Length + 3) / 4 * 4];
            font.CopyTo(result, 0);
            int at = (font.Length + 3) / 4 * 4;
            fresh.CopyTo(result, at);
            uint sum = 0;
            for (int j = 0; j < (fresh.Length + 3) / 4 * 4; j += 4) sum += BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(at + j));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 4), sum);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 8), (uint)at);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 12), (uint)fresh.Length);
            return result;
        }
        throw new InvalidDataException("tabella dei nomi non trovata");
    }

    /// <summary>Tre varianti di Georgia con il nome indicato, pronte da importare.</summary>
    public static string[] Family(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        return [.. new[] { ("georgia.ttf", "Regular"), ("georgiab.ttf", "Bold"), ("georgiai.ttf", "Italic") }.Select(f =>
        {
            var path = Path.Combine(folder, $"{name} {f.Item2}.ttf");
            File.WriteAllBytes(path, Rename(File.ReadAllBytes(Path.Combine(Windows, f.Item1)), name, f.Item2));
            return path;
        })];
    }

    /// <summary>Un OTF con contorni CFF già presente su questo PC: Windows non ne ha di suoi. Si legge soltanto.</summary>
    public static string? FindOtf()
    {
        foreach (var root in new[] { @"C:\Program Files\Epic Games\Launcher\Portal\Content\Font", Windows, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts") })
            if (Directory.Exists(root) && Directory.EnumerateFiles(root, "*.otf").OrderBy(f => new FileInfo(f).Length).FirstOrDefault(f => Encoding.ASCII.GetString(File.ReadAllBytes(f), 0, 4) == "OTTO") is { } found) return found;
        return null;
    }

    static bool Same(TextBox a, TextBox b) => Math.Abs(a.Advance - b.Advance) < .001f && Math.Abs(a.InkTop - b.InkTop) < .001f && Math.Abs(a.InkRight - b.InkRight) < .001f;

    static void Library(Checks checks, string folder)
    {
        string source = Path.Combine(folder, "miei"), shelf = Path.Combine(folder, "caratteri");
        using var text = new TextEngine();
        var absent = StyleLibrary.All.SelectMany(s => s.Fonts).SelectMany(f => f).Select(f => FontSpec.Parse(f).Family).Append(Painter.Regular.Family).Append(Painter.Icons.Family).Distinct().Where(f => !text.Has(f)).ToArray();
        checks.That(absent.Length == 0, $"Tutti i font degli stili e del pannello si trovano ancora ({string.Join(", ", absent)})");
        var georgia = text.Faces("Georgia");
        checks.That(georgia.Select(f => f.Name).SequenceEqual(["Regular", "Italic", "Bold", "Bold Italic"]), $"Varianti vere di Georgia: {string.Join(", ", georgia.Select(f => f.Name))}");
        checks.That(text.Faces("Impact").Length == 1 && text.Nearest("Impact", new("Georgia", 700, true)) is { Weight: 400, Italic: false }, "Impact ne ha una sola: chi arriva da un grassetto corsivo ottiene quella vera, non una deformata");

        var watch = Stopwatch.StartNew();
        var library = new FontLibrary(shelf, text);
        checks.That(!Directory.Exists(shelf) && !library.Families.Any(), $"Senza font importati non si crea nulla ({watch.Elapsed.TotalMilliseconds:0.0} ms)");

        var three = Family(source, "Prova Strofa");
        int version = text.Version;
        watch.Restart();
        var result = library.Import(three);
        double took = watch.Elapsed.TotalMilliseconds;
        checks.That(result is { Added: ["Prova Strofa"], Known.Length: 0, Failed.Length: 0 } && text.Version > version && text.Families().Contains("Prova Strofa"), $"Tre file TTF insieme: una famiglia sola, disponibile subito ({took:0} ms)");
        checks.That(text.Faces("Prova Strofa").Select(f => f.Name).SequenceEqual(["Regular", "Italic", "Bold"]), $"Con le sue tre varianti: {string.Join(", ", text.Faces("Prova Strofa").Select(f => f.Name))}");
        bool real = true;
        foreach (var (weight, italic) in new[] { (400, false), (700, false), (400, true) }) real &= Same(text.Measure(Accents, new("Prova Strofa", weight, italic)), text.Measure(Accents, new("Georgia", weight, italic)));
        checks.That(real && !Same(text.Measure(Accents, new("Prova Strofa", 400)), text.Measure(Accents, new("Segoe UI", 400))), "Le misure sono quelle dell'originale in ogni variante: il font che si vede è quello importato");
        checks.That(text.Missing("Prova Strofa", Accents).Length == 0 && text.LetterEdges(Accents, new("Prova Strofa", 400), 40).Length == Accents.Length, "Accenti e segni speciali ci sono tutti");
        checks.That(!text.Installed("Prova Strofa") && three.All(File.Exists), "In Windows non si è installato nulla, e i file originali sono al loro posto");

        result = library.Import([three[0]]);
        File.Copy(three[1], Path.Combine(source, "copia.ttf"));
        var again = library.Import([Path.Combine(source, "copia.ttf")]);
        byte[] other = File.ReadAllBytes(three[2]); File.WriteAllBytes(Path.Combine(source, "altra versione.ttf"), [.. other, 0, 0, 0, 0]);
        var version2 = library.Import([Path.Combine(source, "altra versione.ttf")]);
        checks.That(new[] { result, again, version2 }.All(r => r is { Added.Length: 0, Known: ["Prova Strofa"], Failed.Length: 0 }) && Files(shelf) == 3, $"Doppioni: lo stesso file, una sua copia con un altro nome, le stesse varianti in un altro file: non se ne aggiunge nessuno ({Files(shelf)} file)");

        result = library.Import([Path.Combine(Windows, "georgia.ttf")]);
        checks.That(result.Added is ["Georgia (importato)"] && text.Owns("Georgia (importato)") && !text.Owns("Georgia") && text.Faces("Georgia").Length == 4, "Un font che ha il nome di uno di Windows si distingue, e quello di Windows resta com'era");

        result = library.Import([Path.Combine(Windows, "cambria.ttc")]);
        checks.That(result.Added.Length == 2 && result.Added.All(text.Has) && library.Together(result.Added[0]).SequenceEqual([result.Added[1]]), $"TTC: entrano tutte le famiglie della raccolta ({string.Join(", ", result.Added)})");
        var gone = library.Remove(result.Added[0]);
        checks.That(gone.Length == 2 && !gone.Any(text.Has) && text.Has("Cambria"), "Togliendone una se ne va il file, quindi anche l'altra: si sa prima, e quella di Windows resta");

        File.WriteAllBytes(Path.Combine(source, "variabile.ttf"), Rename(File.ReadAllBytes(Path.Combine(Windows, "bahnschrift.ttf")), "Prova Variabile", "Regular"));
        result = library.Import([Path.Combine(source, "variabile.ttf")]);
        var shapes = result.Added.Length > 0 ? text.Faces(result.Added[0]) : [];
        float thin = text.Measure("Strofa", new(result.Added.FirstOrDefault() ?? "", 300)).InkWidth, thick = text.Measure("Strofa", new(result.Added.FirstOrDefault() ?? "", 700)).InkWidth;
        checks.That(shapes.Length > 4 && Math.Abs(thin - thick) > .01f, $"Font variabile: {shapes.Length} varianti con nome ({string.Join(", ", shapes.Take(5).Select(f => f.Name))}…), larghezze diverse {thin:0.00} e {thick:0.00}");

        if (FindOtf() is { } otf)
        {
            result = library.Import([otf]);
            var added = result.Added.FirstOrDefault() ?? "";
            checks.That(result.Failed.Length == 0 && text.Owns(added) && text.Faces(added).Length > 0 && text.Measure("Strofa", new(added, 400)).InkWidth > 1, $"OTF con contorni CFF: {Path.GetFileName(otf)}, famiglia {added}, {text.Faces(added).Length} variante");
        }
        else checks.That(false, "Nessun file OTF su questo PC: la prova non si è potuta fare");

        int files = Files(shelf);
        byte[] whole = File.ReadAllBytes(three[0]), half = whole[..(whole.Length / 3)], scrambled = [.. whole];
        for (int i = 300; i < scrambled.Length; i++) scrambled[i] = (byte)(i * 31);
        (string, byte[])[] wrong = [("testo.ttf", "non sono un font"u8.ToArray()), ("vuoto.otf", []), ("tagliato.ttf", half), ("rovinato.ttf", scrambled), ("web.woff2", whole)];
        foreach (var (name, bytes) in wrong) File.WriteAllBytes(Path.Combine(source, name), bytes);
        var good = Family(source, "Prova Seconda")[0];
        result = library.Import([.. wrong.Select(w => Path.Combine(source, w.Item1)), Path.Combine(source, "non c'è.ttf"), good]);
        checks.That(result.Failed.Length == 6 && result.Added is ["Prova Seconda"] && Files(shelf) == files + 1, $"Sei file sbagliati e uno buono: entra quello buono. {string.Join("; ", result.Failed.Select(f => $"{f.File}: {f.Why}"))}");

        // Il programma si chiude e si riapre.
        var before = library.Families.ToArray();
        var size = text.Measure(Accents, new("Prova Strofa", 700));
        using (var second = new TextEngine())
        {
            watch.Restart();
            var reopened = new FontLibrary(shelf, second);
            took = watch.Elapsed.TotalMilliseconds;
            checks.That(reopened.Families.SequenceEqual(before) && before.All(second.Has) && Same(second.Measure(Accents, new("Prova Strofa", 700)), size), $"Riaperto: ci sono ancora tutte e {before.Length} le famiglie, uguali ({took:0.0} ms)");
        }
        File.Delete(Path.Combine(shelf, "elenco.json")); File.Delete(Path.Combine(shelf, "elenco.json.bak"));
        using (var third = new TextEngine()) checks.That(new FontLibrary(shelf, third).Families.Order().SequenceEqual(before.Order()) && before.All(third.Has), "Elenco perduto: si ricostruisce dai file");
        library.Import([three[0], good]);
        var index = Path.Combine(shelf, "elenco.json");
        library.Remove("Prova Seconda");
        checks.That(File.Exists(index) && !text.Has("Prova Seconda"), "Tolta una famiglia: sparisce subito");
        var victim = Directory.GetFiles(shelf, "*.ttf").First(f => new FileInfo(f).Length == new FileInfo(three[1]).Length);
        using (var fourth = new TextEngine())
        {
            var last = new FontLibrary(shelf, fourth);
            checks.That(!last.Families.Contains("Prova Seconda") && last.Families.Contains("Prova Strofa"), "E non torna al riavvio");
        }
        using (var fifth = new TextEngine())
        {
            Try(() => File.WriteAllBytes(victim, half));
            var hurt = new FontLibrary(shelf, fifth);
            checks.That(hurt.Families.Contains("Prova Variabile") && fifth.Has("Prova Variabile"), "Un file della libreria rovinato da altri non toglie gli altri font");
        }

        // La stessa cosa a programma aperto, con un font nuovo da aggiungere.
        checks.That(library.Import([good]).Added is ["Prova Seconda"] && text.Has("Prova Variabile") && text.Faces("Prova Strofa").Length == 2, "Neanche a programma aperto: si continua a importare, e della famiglia rovinata restano le varianti buone");
        library.Remove("Prova Seconda"); library.Remove("Prova Strofa"); library.Import(three);

        // L'elenco non si può scrivere: niente deve perdersi, e i font di prima devono restare in uso.
        var held = library.Families.ToArray(); int count = Files(shelf);
        string blocked = "";
        using (File.Open(index, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = library.Import([good]);
            try { library.Remove("Prova Strofa"); } catch (IOException error) { blocked = Store.Explain(error); }
        }
        checks.That(result is { Added.Length: 0, Failed.Length: 1 } && blocked.Length > 0 && library.Families.SequenceEqual(held) && held.All(text.Has) && Files(shelf) == count, $"Elenco occupato: importazione e rimozione non riescono, e la libreria resta com'era ({result.Failed[0].Why}; {blocked})");
        checks.That(library.Import([good]).Added is ["Prova Seconda"] && library.Remove("Prova Seconda").Length == 1, "Appena si libera, tutto riprende");

        // Un elenco che si legge ma non torna: si ricomincia dai file.
        var whole2 = File.ReadAllText(index);
        var broken = new[] { whole2.Replace("\"removed\"", "\"altro\"").TrimEnd().TrimEnd('}') + ",\"removed\":[null]}", """{"version":1,"files":[{"file":"a.ttf","families":["A"]}],"names":{"A":"A","a":"A"},"removed":[]}""", """{"version":1,"files":[null],"names":{}}""", """{"version":1,"files":[{"file":"..\\a.ttf","families":["A"]}],"names":{"A":"A"}}""", "{" };
        int recovered = 0;
        foreach (var bad in broken)
        {
            var twin = Path.Combine(folder, "gemella" + recovered);
            Directory.CreateDirectory(twin);
            foreach (var f in Directory.GetFiles(shelf).Where(FontLibrary.IsFont)) File.Copy(f, Path.Combine(twin, Path.GetFileName(f)));
            File.WriteAllText(Path.Combine(twin, "elenco.json"), bad);
            File.WriteAllText(Path.Combine(twin, "interrotto.tmp"), "a metà");
            using var sixth = new TextEngine();
            if (new FontLibrary(twin, sixth).Families.Contains("Prova Strofa") && sixth.Has("Prova Strofa") && !File.Exists(Path.Combine(twin, "interrotto.tmp"))) recovered++; else break;
        }
        checks.That(recovered == broken.Length, $"Elenco rovinato in {broken.Length} modi: il programma parte e ritrova i font ({recovered}); le copie interrotte si cancellano");

        // Molti file insieme: la parte lunga può stare in un altro thread, quella che ferma il disegno dev'essere breve.
        var many = Enumerable.Range(0, 24).Select(i => { var path = Path.Combine(source, $"molti {i}.ttf"); File.WriteAllBytes(path, Rename(File.ReadAllBytes(three[0]), $"Molti {i}", "Regular")); return path; }).ToArray();
        watch.Restart(); var ready = library.Prepare(many); double prepared = watch.Elapsed.TotalMilliseconds;
        watch.Restart(); result = library.Accept(ready); double accepted = watch.Elapsed.TotalMilliseconds;
        checks.That(result.Added.Length == 24 && result.Failed.Length == 0 && accepted < 60, $"24 file insieme: {prepared:0} ms in un altro thread e {accepted:0} ms nel programma");
        foreach (var name in result.Added) library.Remove(name);
        checks.That(!Directory.GetFiles(shelf, "*.tmp").Any(), "Nessuna copia provvisoria resta nella cartella");

        // Tolto dal pannello mentre un altro thread lo stava ancora importando.
        ready = library.Prepare([three[0], good]);
        library.Remove("Prova Strofa");
        result = library.Accept(ready);
        checks.That(result.Added is ["Prova Seconda"] && result.Failed.Length == 1 && !text.Has("Prova Strofa"), $"Tolto mentre lo si importa: non si dice importato ({result.Failed.FirstOrDefault().Why})");
        library.Import(three);

        // La copia nella libreria si è rovinata: importare di nuovo l'originale la rimette a posto al primo tentativo.
        var clinic = Path.Combine(folder, "clinica");
        using (var first = new TextEngine()) new FontLibrary(clinic, first).Import([good]);
        File.WriteAllBytes(Directory.GetFiles(clinic, "*.ttf").Single(), half);
        using (var seventh = new TextEngine())
        {
            var sick = new FontLibrary(clinic, seventh);
            bool lost = !seventh.Has("Prova Seconda");
            checks.That(lost && sick.Import([good]).Added is ["Prova Seconda"] && seventh.Has("Prova Seconda"), "Copia rovinata: importando di nuovo l'originale il font torna");
        }

        // Windows non lascia guardare nella cartella: il programma parte lo stesso, e i font che si possono leggere ci sono.
        var user = "*" + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        void Rule(bool on) { using var tool = Process.Start(new ProcessStartInfo("icacls.exe", on ? [clinic, "/deny", user + ":(RD)"] : [clinic, "/remove:d", user]) { CreateNoWindow = true, RedirectStandardOutput = true })!; tool.StandardOutput.ReadToEnd(); tool.WaitForExit(); }
        Rule(true);
        try
        {
            bool hidden = false; try { Directory.GetFiles(clinic); } catch (UnauthorizedAccessException) { hidden = true; }
            using var eighth = new TextEngine();
            _ = new FontLibrary(clinic, eighth);
            checks.That(hidden, $"Cartella dei font non consultabile: il programma parte lo stesso (font letto: {eighth.Has("Prova Seconda")})");
        }
        finally { Rule(false); }

        // Togliere un font mentre un preset lo usa.
        var kept = text.Measure("Strofa", new("Prova Strofa", 400));
        library.Remove("Prova Strofa");
        checks.That(!text.Has("Prova Strofa") && Same(text.Measure("Strofa", new("Prova Strofa", 400)), text.Measure("Strofa", new("Un font mai esistito", 400))), "Font tolto: chi lo usa mostra quello di riserva di Windows, senza errori");
        library.Import(three);
        checks.That(Same(text.Measure("Strofa", new("Prova Strofa", 400)), kept), "Importato di nuovo: torna quello di prima, con lo stesso nome");
        checks.That(text.Symbols("Wingdings") && !text.Symbols("Georgia") && text.Missing("Impact", "漢").Length > 0, "I font di simboli si riconoscono, e di ogni font si sanno le lettere che mancano");

        watch.Restart(); var names = text.Families(); double list = watch.Elapsed.TotalMilliseconds;
        watch.Restart(); foreach (var name in names) text.Faces(name); double all = watch.Elapsed.TotalMilliseconds;
        checks.That(names.Length > 50 && list < 200, $"{names.Length} famiglie elencate in {list:0} ms; le varianti di tutte in {all:0} ms, ma si leggono solo quelle in vista");

        static void Try(Action action) { try { action(); } catch (IOException) { } }
        static int Files(string folder) => Directory.GetFiles(folder).Count(f => FontLibrary.IsFont(f));
    }

    static void Presets(Checks checks, string folder)
    {
        bool round = true;
        foreach (var spec in new FontSpec[] { new("Georgia", 400), new("Bahnschrift", 700, false, 3), new("Prova 55 i", 900, true), new("Georgia (importato)", 350, true, 7), new("Nome con 2", 400, false, 1) })
            round &= FontSpec.Parse(spec.Format()) == spec;
        checks.That(round && FontSpec.Parse("Bahnschrift 700 c") is { Family: "Bahnschrift", Stretch: 3 } && FontSpec.Parse("Sitka Display 400 i") is { Italic: true, Stretch: 5 }, "Il nome di un font si scrive e si rilegge uguale, anche dai preset di prima");

        var store = new Store(Path.Combine(folder, "dati"));
        var settings = new Settings();
        var track = new Track("font", "Prova", "Artista", 120);
        var sheet = Lrc.Parse("[00:01.00]Perché la città è già blu\n[00:06.00]e resta così\n");
        var song = new SongSession(store, settings, track, store.LoadSong(track, settings), sheet, null);
        song.Change(() => { song.Active.Look.Names["text"] = "Prova Strofa 700"; song.Active.Look.Names["voice"] = "Prova Strofa 400 i"; });
        song.Keep(null);
        store.Save(song.Key, song.Profile);
        var again = new SongSession(store, settings, track, new Store(Path.Combine(folder, "dati")).LoadSong(track, settings), sheet, null);
        checks.That(again.Show.Base.TextFont == new FontSpec("Prova Strofa", 700) && again.Show.Base.VoiceFont.Italic, "Una configurazione salvata ricorda il font importato e la sua variante");
        var style = song.ToStyle("Con il mio font");
        checks.That(style.Fonts.Length > 0 && style.Fonts[0][0].StartsWith("Prova Strofa 700"), "E anche un preset per altri brani");
        var tried = again.Try(EditLevel.Song, 0, 0, "text", "Georgia 400");
        checks.That(tried.Base.TextFont.Family == "Georgia" && again.Show.Base.TextFont.Family == "Prova Strofa" && again.Active.Look.Names["text"] == "Prova Strofa 700" && tried.Lyrics == again.Lyrics, "L'anteprima di un font mostra il brano vero e non tocca nulla di ciò che si salva");
        checks.That(tried.Base.Colors.SequenceEqual(again.Show.Base.Colors) && tried.Base.Pick(P.Backdrop) == again.Show.Base.Pick(P.Backdrop) && tried.SceneOf.SequenceEqual(again.Show.SceneOf) && tried.Seed == again.Show.Seed, "Cambia soltanto il font: stessi colori, stessi effetti, stesse composizioni");
    }
}
