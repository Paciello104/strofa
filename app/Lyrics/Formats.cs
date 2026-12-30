using System.Globalization;
using System.Net;
using System.Text;

namespace Strofa.Lyrics;

/// <summary>Riga letta da un file, prima di sapere quando finisce. I tempi delle parole sono marche nel testo.</summary>
/// <param name="Guesses">Parole i cui tempi, pur scritti, sono stime.</param>
readonly record struct RawLine(double Start, double? End, string Text, List<(int At, double Time)> Marks, bool Second, int[]? Guesses = null);

/// <summary>Riconosce il formato dal contenuto, non dall'estensione: LRC, SRT, WebVTT, TTML, Lyricsfile o testo semplice.</summary>
static class LyricFile
{
    public const string Filter = "Testi|*.lrc;*.srt;*.vtt;*.ttml;*.xml;*.yaml;*.yml;*.txt|Tutti i file|*.*";
    public static readonly string[] Extensions = [".lrc", ".srt", ".vtt", ".ttml", ".xml", ".yaml", ".yml", ".txt"];

    public static LyricSheet Load(string path) => Parse(Decode(File.ReadAllBytes(path)));

    public static LyricSheet Parse(string text)
    {
        var head = text.AsSpan().TrimStart();
        if (head.StartsWith("WEBVTT")) return Cues(text);
        if (head.StartsWith("<")) return Ttml(text);
        if (head.StartsWith("version:")) return Lyricsfile(text);
        return text.Contains("-->") ? Cues(text) : Lrc.Parse(text);
    }

    static string Decode(byte[] bytes)
    {
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    // ------------------------------------------------------------ SRT e WebVTT

    static LyricSheet Cues(string text)
    {
        var lines = new List<RawLine>();
        var rows = text.Replace("\r", "").Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            int arrow = rows[i].IndexOf("-->", StringComparison.Ordinal);
            if (arrow < 0 || Time(rows[i][..arrow]) is not { } start || Time(rows[i][(arrow + 3)..].Trim().Split(' ')[0]) is not { } end) continue;
            // Più righe nella stessa didascalia sono un'unica frase.
            var body = new StringBuilder();
            while (i + 1 < rows.Length && rows[i + 1].Trim().Length > 0) body.Append(body.Length > 0 ? " " : "").Append(rows[++i].Trim());
            lines.Add(Marked(body.ToString(), start, end, 0));
        }
        return Lrc.Assemble(new LyricSheet(), lines);
    }

    /// <summary>Separa le marche di tempo tra parentesi angolari dal testo; gli altri tag si scartano.</summary>
    public static RawLine Marked(string body, double start, double? end, double offset)
    {
        var (text, run) = (new StringBuilder(body.Length), new StringBuilder());
        var marks = new List<(int, double)>();
        for (int i = 0; i < body.Length;)
        {
            int close = body[i] == '<' ? body.IndexOf('>', i) : -1;
            if (close > 0 && Lrc.TryStamp(body.AsSpan(i), '<', '>', out double time, out _)) { Decode(); marks.Add((text.Length, Math.Max(0, time + offset))); i = close + 1; }
            else if (close > 0 && i + 1 < close && (char.IsAsciiLetter(body[i + 1]) || body[i + 1] == '/')) i = close + 1;
            else run.Append(body[i++]);
        }
        Decode();
        var clean = text.ToString();
        return new(start, end, clean, marks, IsSecond(clean));

        // Un tratto alla volta, tra una marca e l'altra: così le posizioni delle marche valgono già per il testo decodificato.
        void Decode() { text.Append(WebUtility.HtmlDecode(run.ToString())); run.Clear(); }
    }

    /// <summary>Una riga tutta tra parentesi è, per convenzione, una seconda voce.</summary>
    static bool IsSecond(string text) => text.Trim() is ['(', .., ')'] t && t.IndexOf(')') == t.Length - 1;

    // ------------------------------------------------------------ TTML

    static LyricSheet Ttml(string text)
    {
        var lines = new List<RawLine>();
        StringBuilder? main = null, second = null;
        List<(int, double)> mainMarks = [], secondMarks = [];
        double start = 0, end = 0, secondStart = 0, secondEnd = 0;
        var spans = new Stack<(bool Second, double? End)>();
        for (int i = 0; i < text.Length;)
        {
            if (text[i] != '<')
            {
                int next = text.IndexOf('<', i);
                if (next < 0) next = text.Length;
                var content = WebUtility.HtmlDecode(text[i..next]);
                // L'impaginazione del file (a capo e rientri) non fa parte del testo.
                if (main != null && !(content.Contains('\n') && string.IsNullOrWhiteSpace(content))) (spans.Any(s => s.Second) ? second! : main).Append(content);
                i = next;
                continue;
            }
            int close = text.IndexOf('>', i);
            if (close < 0) break;
            var tag = text[(i + 1)..close];
            i = close + 1;
            var name = tag.TrimStart('/').Split(' ', '\n', '\t', '/')[0];
            name = name[(name.IndexOf(':') + 1)..];
            if (name == "p" && tag[0] != '/')
            {
                if (Attribute(tag, "begin") is not { } b) continue;
                (main, second) = (new(), new());
                (mainMarks, secondMarks) = ([], []);
                (start, end) = (b, Attribute(tag, "end") ?? b + (Attribute(tag, "dur") ?? 4));
                spans.Clear();
            }
            else if (name == "p" && main != null)
            {
                lines.Add(new(start, end, main.ToString(), mainMarks, false));
                if (second!.Length > 0) lines.Add(new(secondMarks.Count > 0 ? secondStart : start, secondMarks.Count > 0 ? secondEnd : end, second.ToString(), secondMarks, true));
                main = null;
            }
            else if (name == "br" && main != null) main.Append(' ');
            else if (name == "span" && main != null && tag[0] != '/' && tag[^1] != '/')
            {
                bool back = tag.Contains("x-bg") || spans.Any(s => s.Second);
                double? from = Attribute(tag, "begin"), to = Attribute(tag, "end");
                if (from is { } f)
                {
                    if (back && secondMarks.Count == 0) secondStart = f;
                    (back ? secondMarks : mainMarks).Add(((back ? second! : main).Length, f));
                }
                spans.Push((back, to));
            }
            else if (name == "span" && main != null && tag[0] == '/' && spans.TryPop(out var span) && span.End is { } stop)
            {
                if (span.Second) secondEnd = stop;
                (span.Second ? secondMarks : mainMarks).Add(((span.Second ? second! : main).Length, stop));
            }
        }
        return Lrc.Assemble(new LyricSheet(), lines);
    }

    static double? Attribute(string tag, string name)
    {
        int at = tag.IndexOf(name + "=", StringComparison.Ordinal);
        if (at < 1 || !char.IsWhiteSpace(tag[at - 1]) || (at += name.Length + 1) >= tag.Length || tag[at] is not ('"' or '\'')) return null;
        int end = tag.IndexOf(tag[at], at + 1);
        return end < 0 ? null : Time(tag[(at + 1)..end]);
    }

    /// <summary>"1:02:03.4", "02:03,4", "63.4", "63.4s" oppure "63400ms".</summary>
    static double? Time(string text)
    {
        text = text.Trim().Replace(',', '.');
        double scale = 1;
        if (text.EndsWith("ms")) (text, scale) = (text[..^2], .001); else if (text.EndsWith('s')) text = text[..^1];
        double total = 0;
        foreach (var part in text.Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)) return null;
            total = total * 60 + value;
        }
        return total * scale;
    }

    // ------------------------------------------------------------ Lyricsfile (YAML)

    /// <summary>Legge il sottoinsieme di YAML previsto da Lyricsfile 1.0: elenco di righe, ciascuna con eventuali parole.</summary>
    static LyricSheet Lyricsfile(string text)
    {
        var sheet = new LyricSheet();
        var lines = new List<RawLine>();
        var plain = new StringBuilder();
        string section = "", lineText = "";
        double? start = null, end = null;
        var words = new List<(string Text, double Start, double? End)>();
        int lineIndent = -1;
        bool inWord = false;

        foreach (var row in text.Replace("\r", "").Split('\n'))
        {
            var body = row.TrimStart(' ');
            int indent = row.Length - body.Length;
            if (section == "plain" && (indent > 0 || body.Length == 0)) { plain.Append(body).Append('\n'); continue; }
            if (body.Length == 0 || body[0] == '#') continue;
            if (indent == 0 && body[0] != '-') { Flush(); section = body[..Math.Max(0, body.IndexOf(':'))]; continue; }

            bool item = body.StartsWith("- ");
            if (section == "lines" && item)
            {
                if (lineIndent < 0) lineIndent = indent;
                inWord = indent > lineIndent;
                if (!inWord) Flush(); else words.Add(("", 0, null));
            }
            if (item) body = body[2..].TrimStart();
            int colon = body.IndexOf(':');
            if (colon < 0) continue;
            var (key, value) = (body[..colon].Trim(), Scalar(body[(colon + 1)..].Trim()));
            if (section == "metadata")
            {
                if (key == "title") sheet.Title = value;
                else if (key == "artist") sheet.Artist = value;
                else if (key == "instrumental") sheet.Instrumental = value == "true";
            }
            if (section != "lines") continue;
            double? time = double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double ms) ? ms / 1000 : null;
            if (inWord && words.Count > 0)
            {
                var w = words[^1];
                words[^1] = key switch { "text" => w with { Text = value }, "start_ms" => w with { Start = time ?? 0 }, "end_ms" => w with { End = time }, _ => w };
            }
            else if (key == "text") lineText = value;
            else if (key == "start_ms") start = time;
            else if (key == "end_ms") end = time;
        }
        Flush();
        sheet.Plain = plain.ToString().Trim();
        return Lrc.Assemble(sheet, lines);

        void Flush()
        {
            if (start is { } from)
            {
                var marks = new List<(int, double)>();
                if (words.Count > 0)
                {
                    var joined = new StringBuilder();
                    foreach (var (value, at, to) in words)
                    {
                        marks.Add((joined.Length, at));
                        joined.Append(value);
                        if (to is { } stop) marks.Add((joined.Length - (value.Length - value.TrimEnd().Length), stop));
                    }
                    lineText = joined.ToString();
                }
                lines.Add(new(from, end, lineText, marks, IsSecond(lineText)));
            }
            (start, end, lineText, inWord) = (null, null, "", false);
            words.Clear();
        }
    }

    static string Scalar(string value)
    {
        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'') return value[1..^1].Replace("''", "'");
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') return value[1..^1].Replace("\\\"", "\"").Replace("\\n", " ").Replace("\\\\", "\\");
        return value;
    }
}
