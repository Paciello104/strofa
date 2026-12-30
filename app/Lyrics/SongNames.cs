using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Strofa.Lyrics;

/// <summary>Che esecuzione è, quando il titolo lo dice. Sono registrazioni diverse: il testo di una non vale per l'altra.</summary>
[Flags] enum Version { None = 0, Live = 1, Acoustic = 2, Remix = 4, Slow = 8, Fast = 16, Extended = 32, Short = 64, Voiceless = 128, Demo = 256, Cover = 512, Other = 1024 }

/// <summary>Un titolo diviso in ciò che dice: il nome, gli altri nomi (sottotitolo, traduzione, traslitterazione) e la versione.</summary>
/// <param name="Mixer">Quale remix o quale versione, se il titolo lo dice.</param>
sealed record SongTitle(string Main, string[] Others, Version Version, string Mixer);

/// <summary>
/// Confronta titoli e artisti scritti in modi diversi: accenti, larghezza intera, apostrofi, ospiti, alfabeti. Serve solo a riconoscere:
/// l'identità con cui un brano è salvato resta quella di <see cref="Media.Track.Normalize"/>.
/// </summary>
static partial class SongNames
{
    // ------------------------------------------------------------ forma da confrontare

    // Il programma non porta con sé i dati delle lingue, e senza quelli string.Normalize non fa nulla e non lo dice: la forma la calcola Windows.
    const int Apart = 2, Compatible = 5;
    [DllImport("normaliz.dll", CharSet = CharSet.Unicode)] static extern int NormalizeString(int form, string text, int length, char[]? result, int room);
    static string Formed(string text, int form)
    {
        if (text.Length == 0) return text;
        // Un testo con un carattere spezzato a metà non si può normalizzare: resta com'è.
        int room = NormalizeString(form, text, text.Length, null, 0);
        if (room <= 0) return text;
        var result = new char[room];
        int length = NormalizeString(form, text, text.Length, result, room);
        return length > 0 ? new(result, 0, length) : text;
    }

    /// <summary>Minuscole senza accenti, forme compatte e a larghezza intera unificate, solo lettere e cifre. Niente spazi: «Bling-Bang» e «Bling Bang» sono uguali.</summary>
    public static string Fold(string text)
    {
        var wide = Formed(text, Compatible);
        var result = new StringBuilder(wide.Length);
        for (int i = 0; i < wide.Length; i++)
        {
            char c = char.ToLowerInvariant(wide[i]);
            if (c < 0x590)
            {
                // Segni al posto di lettere, ma solo dentro una parola: «Ke$ha», «P!nk».
                bool inside = i > 0 && i + 1 < wide.Length && char.IsLetter(wide[i - 1]) && char.IsLetter(wide[i + 1]);
                if (Plain(c) is { } letters) { result.Append(letters); continue; }
                if (inside && c is '$' or '!') { result.Append(c == '$' ? 's' : 'i'); continue; }
                if (c < 0x80) { if (char.IsLetterOrDigit(c)) result.Append(c); continue; }
                foreach (char part in Formed(c.ToString(), Apart)) if (char.IsLetterOrDigit(part)) result.Append(part);
            }
            else if (char.IsLetterOrDigit(c) || char.IsSurrogate(c)) result.Append(c);
        }
        return result.ToString();

        static string? Plain(char c) => c switch { 'ß' => "ss", 'æ' => "ae", 'œ' => "oe", 'ø' => "o", 'đ' or 'ð' => "d", 'ł' => "l", 'ı' => "i", 'þ' => "th", _ => null };
    }

    /// <summary>Quanto due forme si somigliano, da 0 a 1: un refuso non deve nascondere un testo.</summary>
    public static double Alike(string a, string b)
    {
        if (a == b) return a.Length == 0 ? 0 : 1;
        int longest = Math.Max(a.Length, b.Length);
        if (longest == 0 || longest > 200 || Math.Abs(a.Length - b.Length) > longest / 3) return 0;
        Span<int> row = stackalloc int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) row[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return 1 - (double)row[b.Length] / longest;
    }

    // ------------------------------------------------------------ alfabeti

    public static bool Eastern(char c) => c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7A3' or >= '\uFF66' and <= '\uFF9D';
    static bool Semitic(char c) => c is >= '\u05BE' and <= '\u085F' or >= '\u08A0' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC';
    /// <summary>Vero se il testo si legge da destra a sinistra, come l'arabo e l'ebraico.</summary>
    public static bool Leftward(string text)
    {
        int left = 0, all = 0;
        foreach (char c in text) if (char.IsLetter(c)) { all++; if (Semitic(c)) left++; }
        return left * 2 > all;
    }

    /// <summary>Vero se il testo è scritto soprattutto in un alfabeto diverso da quello latino.</summary>
    public static bool Foreign(string text)
    {
        int latin = 0, other = 0;
        foreach (char c in text) if (char.IsLetter(c)) { if (c < 0x250) latin++; else other++; }
        return other > latin;
    }

    const string Kana = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわゐゑをんがぎぐげござじずぜぞだぢづでどばびぶべぼぱぴぷぺぽぁぃぅぇぉゃゅょゔ";
    static readonly string[] Sounds = ("a i u e o ka ki ku ke ko sa shi su se so ta chi tsu te to na ni nu ne no ha hi fu he ho ma mi mu me mo ya yu yo ra ri ru re ro wa i e o n "
        + "ga gi gu ge go za ji zu ze zo da ji zu de do ba bi bu be bo pa pi pu pe po a i u e o ya yu yo vu").Split(' ');

    /// <summary>Come si legge in caratteri latini un nome scritto tutto in kana. Vuoto se contiene ideogrammi, che da soli non dicono la pronuncia.</summary>
    public static string Romaji(string text)
    {
        var result = new StringBuilder();
        bool doubled = false, any = false;
        foreach (char raw in Formed(text, Compatible))
        {
            char c = raw is >= 'ァ' and <= 'ヶ' ? (char)(raw - 0x60) : raw;
            if (c == 'っ') { doubled = true; continue; }
            if (c == 'ー' || !char.IsLetterOrDigit(c)) continue;
            int at = Kana.IndexOf(c);
            if (at < 0) { if (c < 0x250) { result.Append(char.ToLowerInvariant(c)); continue; } return ""; }
            var sound = Sounds[at];
            any = true;
            if (c is 'ゃ' or 'ゅ' or 'ょ' or 'ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ' && result.Length > 1 && result[^1] is 'i' or 'u' or 'e')
            {
                // «しょ» è sho, «きょ» è kyo, «ふぁ» è fa.
                char before = result[^1];
                bool soft = result.Length > 2 && result[^2] == 'h' || result[^2] == 'j';
                result.Length--;
                result.Append(before == 'i' && !soft || c is not ('ゃ' or 'ゅ' or 'ょ') ? sound : sound[1..]);
                continue;
            }
            if (doubled) { result.Append(sound.StartsWith("ch") ? 't' : sound[0]); doubled = false; }
            result.Append(sound);
        }
        return any ? result.ToString() : "";
    }

    /// <summary>Le vocali lunghe si scrivono in molti modi: «Yūki», «Yuuki», «Yuki».</summary>
    static string Short(string romaji) => romaji.Replace("ou", "o").Replace("oo", "o").Replace("uu", "u").Replace("aa", "a").Replace("ii", "i").Replace("ee", "e");

    /// <summary>Vero se uno è l'altro scritto in kana.</summary>
    static bool SameSound(string a, string b)
    {
        if (Foreign(a) == Foreign(b)) return false;
        var (kana, latin) = Foreign(a) ? (a, b) : (b, a);
        var sound = Romaji(kana);
        return sound.Length >= 3 && Short(sound) == Short(Fold(latin));
    }

    // ------------------------------------------------------------ titoli

    [GeneratedRegex(@"\b(feat|ft|featuring|with|con|w/|prod|produced by|starring)\b\.?", RegexOptions.IgnoreCase)] private static partial Regex GuestWords();
    [GeneratedRegex(@"re-?master|deluxe|official|\baudio\b|\bvideo\b|lyrics?\b|visuali[sz]er|explicit|\bclean\b|censur|censored|\bhd\b|\bhq\b|\b4k\b|\bmono\b|\bstereo\b|bonus|album version|original (mix|version|song)|anniversary|\bm/?v\b|paused|\btopic\b|soundtrack|\bost\b|^from\b|オリジナル|公式|主題歌|オープニング|^\d{4}$|^\d+:\d+$", RegexOptions.IgnoreCase)] private static partial Regex Harmless();
    [GeneratedRegex(@"\bver(sion)?\b|バージョン|버전", RegexOptions.IgnoreCase)] private static partial Regex OtherWords();
    [GeneratedRegex(@"\blive\b|unplugged|\bin concert\b|ao vivo|en vivo|dal vivo|ライブ|\bat the\b.*\b(arena|stadium|hall)\b|\bon mtv\b", RegexOptions.IgnoreCase)] private static partial Regex LiveWords();
    [GeneratedRegex(@"acoustic|acustic|stripped|piano version|弾き語り|orchestral|a cappella|acapella", RegexOptions.IgnoreCase)] private static partial Regex AcousticWords();
    [GeneratedRegex(@"\bremix|\brmx\b|bootleg|rework|\bflip\b|\bvip\b|mashup|\bmtg\b|(?<!original )\bmix\b", RegexOptions.IgnoreCase)] private static partial Regex RemixWords();
    [GeneratedRegex(@"slowed|reverb|\bslow\b|ultra slow", RegexOptions.IgnoreCase)] private static partial Regex SlowWords();
    [GeneratedRegex(@"sped ?up|speed ?up|nightcore|\bfast\b|spedup", RegexOptions.IgnoreCase)] private static partial Regex FastWords();
    [GeneratedRegex(@"extended|12""|\blong version", RegexOptions.IgnoreCase)] private static partial Regex LongWords();
    [GeneratedRegex(@"radio edit|\bedit\b|single version|tv (size|ver|version|edit)|short ver|movie ver|\(tv\)", RegexOptions.IgnoreCase)] private static partial Regex ShortWords();
    [GeneratedRegex(@"instrumental|strumentale|karaoke|off ?vocal|カラオケ|インスト|オルゴール|backing track", RegexOptions.IgnoreCase)] private static partial Regex VoicelessWords();
    [GeneratedRegex(@"\bdemo\b", RegexOptions.IgnoreCase)] private static partial Regex DemoWords();
    [GeneratedRegex(@"\bcover(ed)?\b|歌ってみた|made popular|originally perform|原曲", RegexOptions.IgnoreCase)] private static partial Regex CoverWords();
    [GeneratedRegex(@"[\(（\[［【〔]([^\)）\]］】〕]*)[\)）\]］】〕]|\s[-–—|~/]\s|\s+[-–—]\s*$")] private static partial Regex Cuts();

    static Version VersionOf(string part) =>
        (LiveWords().IsMatch(part) ? Version.Live : 0) | (AcousticWords().IsMatch(part) ? Version.Acoustic : 0) | (RemixWords().IsMatch(part) ? Version.Remix : 0)
        | (SlowWords().IsMatch(part) ? Version.Slow : 0) | (FastWords().IsMatch(part) ? Version.Fast : 0) | (LongWords().IsMatch(part) ? Version.Extended : 0)
        | (ShortWords().IsMatch(part) ? Version.Short : 0) | (VoicelessWords().IsMatch(part) ? Version.Voiceless : 0) | (DemoWords().IsMatch(part) ? Version.Demo : 0)
        | (CoverWords().IsMatch(part) ? Version.Cover : 0);

    /// <param name="artist">Molte schede scrivono anche l'artista nel titolo: lì non fa parte del nome.</param>
    public static SongTitle Read(string title, string artist = "")
    {
        var parts = new List<string>();
        int at = 0;
        foreach (Match cut in Cuts().Matches(title))
        {
            Add(title[at..cut.Index]);
            if (cut.Groups[1].Success) Add(cut.Groups[1].Value);
            at = cut.Index + cut.Length;
        }
        Add(title[at..]);
        void Add(string part) { part = part.Trim(' ', '-', '–', '—', '"', '「', '」', '『', '』'); if (part.Length > 0) parts.Add(part); }

        string main = "", mixer = "";
        var others = new List<string>();
        var version = Version.None;
        var people = Artists(artist);
        foreach (var part in parts)
        {
            // La prima parte è il nome anche se contiene parole come «Live»: «Live Forever» non è un concerto.
            if (main.Length > 0)
            {
                var kind = VersionOf(part);
                if (kind != Version.None)
                {
                    version |= kind;
                    if (kind.HasFlag(Version.Remix)) mixer = Fold(RemixWords().Replace(part, ""));
                    continue;
                }
                if (GuestWords().Match(part) is { Success: true, Index: 0 } || Harmless().IsMatch(part)) continue;
                // «Taylor's Version», «Japanese ver.»: un'altra registrazione, spesso con un altro testo.
                if (OtherWords().IsMatch(part)) { version |= Version.Other; mixer = Fold(part); continue; }
            }
            if (parts.Count > 1 && people.Contains(Name(part))) continue;
            // Un ospite scritto senza parentesi: «Titolo feat. Altri».
            var name = GuestWords().Match(part) is { Success: true, Index: > 1 } guest && guest.Value.TrimEnd('.').ToLowerInvariant() is "feat" or "ft" or "featuring" ? part[..guest.Index] : part;
            if (Fold(name).Length == 0) continue;
            if (main.Length == 0) main = name.Trim(); else others.Add(name.Trim());
        }
        return new(main.Length > 0 ? main : title.Trim(), [.. others], version, mixer);
    }

    /// <summary>Quanto un titolo corrisponde a quello cercato, da 0 a 1. Zero: è un altro brano.</summary>
    public static double Match(SongTitle wanted, SongTitle got)
    {
        string a = Fold(wanted.Main), b = Fold(got.Main);
        if (a.Length == 0 || b.Length == 0) return wanted.Main.Trim() == got.Main.Trim() ? 1 : 0;       // titoli fatti di soli segni: «!!!»
        string[] others = [.. wanted.Others.Select(Fold)], theirs = [.. got.Others.Select(Fold)];
        string whole = a + string.Concat(others), theirWhole = b + string.Concat(theirs);
        if (a == b) return others.Length == 0 || theirs.Length == 0 || others.Intersect(theirs).Any() ? whole == theirWhole ? 1 : .92 : .7;
        if (whole == theirWhole || whole == b || a == theirWhole) return .95;
        // Il titolo originale e quello tradotto o traslitterato, uno accanto all'altro: «Usseewa (うっせぇわ)».
        if (theirs.Any(t => Same(a, t)) || others.Any(o => Same(o, b))) return .88;
        if (SameSound(wanted.Main, got.Main) || got.Others.Any(o => SameSound(wanted.Main, o)) || wanted.Others.Any(o => SameSound(o, got.Main))) return .86;
        return a.Length >= 6 && Alike(a, b) is >= .88 and var alike ? alike * .85 : 0;

        static bool Same(string one, string two) => one == two && (one.Length >= 4 || one.Length >= 2 && Eastern(one[0]));
    }

    // ------------------------------------------------------------ artisti

    static readonly string[] Guests = [", ", ";", "、", " feat. ", " feat ", " ft. ", " ft ", " (feat", " (ft", " Feat. ", " Feat ", " Ft. ", " • ", " · "];
    static readonly string[] Together = [.. Guests, " & ", "＆", " and ", " e ", " x ", " X ", " × ", " con ", " with ", " + ", " vs ", " vs. ", " / ", "/", ")", "("];

    /// <summary>L'artista principale: il primo nome dell'elenco.</summary>
    public static string First(string artist) => artist.Split(Guests, StringSplitOptions.None)[0].Trim();

    /// <summary>L'artista principale in una forma che non dipende da come lo scrive il lettore: serve a ritrovarlo.</summary>
    public static string Key(string artist) => Name(First(artist));

    static string Name(string artist)
    {
        var name = artist.Trim();
        if (name.StartsWith("the ", StringComparison.OrdinalIgnoreCase)) name = name[4..];
        foreach (var tail in new[] { " - topic", "vevo" }) if (name.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) name = name[..^tail.Length];
        return Fold(name) is { Length: > 0 } folded ? folded : name;                                     // «!!!» è anche il nome di un gruppo
    }

    /// <summary>I singoli nomi; con i gruppi anche le forme non divise, perché una «&amp;» può far parte di un nome solo.</summary>
    static HashSet<string> Artists(string artists, bool groups = true) =>
        [.. artists.Split(Together, StringSplitOptions.TrimEntries).Concat(groups ? [artists, First(artists)] : []).Select(Name).Where(n => n.Length > 0)];

    /// <summary>Quanto un artista corrisponde a quello cercato, da 0 a 1. Zero: è un altro. Vale il nome intero, non un pezzo: «Mario» non è «Mariolina».</summary>
    /// <param name="known">Altri nomi verificati dello stesso artista.</param>
    public static double SameArtist(string wanted, string got, IReadOnlyCollection<string>? known = null)
    {
        if (Name(wanted).Length == 0) return .5;                                                       // il lettore non dice di chi è: non si può escludere nulla
        if (Name(got).Length == 0) return 0;
        HashSet<string> ours = Artists(wanted), theirs = Artists(got);
        string first = Name(First(wanted)), theirFirst = Name(First(got));
        if (Name(wanted) == Name(got) || first == theirFirst || Artists(wanted, false).SetEquals(Artists(got, false))) return 1;
        if (theirs.Contains(first) || ours.Contains(theirFirst)) return .9;
        if (known != null && known.Any(k => theirs.Contains(Name(k)))) return .9;
        if (SameSound(First(wanted), First(got)) || got.Split(Together, StringSplitOptions.TrimEntries).Any(g => SameSound(First(wanted), g))) return .9;
        if (first.Length >= 6 && theirs.Any(t => Alike(first, t) >= .86)) return .7;
        return 0;
    }

    /// <summary>Vero se i due nomi sono in alfabeti diversi: allora non averli riconosciuti uguali non prova che siano diversi.</summary>
    public static bool Unsure(string wanted, string got) => Fold(got).Length > 0 && Foreign(First(wanted)) != Foreign(First(got));

    /// <summary>Un album senza le indicazioni di edizione.</summary>
    public static string Album(string album) => Fold(Read(album).Main);
}
