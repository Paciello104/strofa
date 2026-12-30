using Strofa.Render;
using Strofa.Studio;

namespace Strofa.Prove;

/// <summary>Fotografa una pagina del pannello per intero: la finestra com'è, poi la colonna dall'alto in basso, un tratto accanto all'altro.</summary>
sealed unsafe partial class Panel
{
    /// <param name="stops">Le pagine: "Testo", oppure "Testo:Tutti i brani". Con "+" davanti si aprono prima tutti i gruppi. "=" seguito da un nome preme un comando.</param>
    public static int Album(string audio, string folder, int w, int h, float scale, string[] stops)
    {
        using var panel = new Panel(folder);
        panel._app.Settings.Studio.Width = 0;
        panel.Begin(audio);
        panel.Fit(w, h, scale); panel.Step(.2);
        int n = 0;
        foreach (var stop in stops)
        {
            if (stop.StartsWith('=')) { panel.Click(stop[1..]); continue; }
            if (stop.StartsWith('*')) { panel.Pick(stop[1..], Role.Radio); continue; }
            if (stop.StartsWith('#')) { panel.Pick(stop[1..], Role.Tab); panel.OpenFolds(); panel.Step(.2); panel.Whole($"{++n:00}-scheda-{stop[1..].ToLowerInvariant()}"); continue; }
            var parts = stop.TrimStart('+').Split(':');
            panel.Section(parts[0]);
            foreach (var more in parts[1..]) panel.Pick(more, Role.Radio);
            if (stop.StartsWith('+')) panel.OpenFolds();
            panel.Step(.2);
            panel.Whole($"{++n:00}-{stop.TrimStart('+').Replace(':', '-').Replace(' ', '-').ToLowerInvariant()}");
        }
        return panel._checks.Result();
    }

    byte[] Now(out int w, out int h)
    {
        var client = Client();
        (w, h) = (client.Width, client.Height);
        using var target = _app.Gpu.CreateTexture(w, h, Format.Bgra8);
        _studio.Dirty = true;
        _studio.Compose(_app.Frame(_studio.PreviewTime), target.Target);
        return _app.Gpu.Read(target);
    }

    void Whole(string name)
    {
        Wheel(200);
        var first = Now(out int w, out int h);
        Png.Write(Path.Combine(_photos, name + ".png"), first, w, h);
        float s = _studio.Ui.S;
        var (left, top, right) = Column(w, s);
        int cw = right - left, ch = h - top; var parts = new List<byte[]>();
        for (int i = 0; i < 14; i++)
        {
            var image = Now(out _, out _);
            var part = new byte[cw * ch * 4];
            for (int y = 0; y < ch; y++) Buffer.BlockCopy(image, ((y + top) * w + left) * 4, part, y * cw * 4, cw * 4);
            parts.Add(part);
            float before = _studio.Ui.Offsets.Sum();
            // Tre righe per scatto, trenta punti per riga.
            Wheel(-Math.Max(1, (int)((ch - 60 * s) / (90 * s))));
            if (_studio.Ui.Offsets.Sum() == before) break;
        }
        int gap = 8, across = parts.Count * (cw + gap) - gap;
        var sheet = new byte[across * ch * 4];
        for (int i = 3; i < sheet.Length; i += 4) sheet[i] = 255;
        for (int k = 0; k < parts.Count; k++) for (int y = 0; y < ch; y++) Buffer.BlockCopy(parts[k], y * cw * 4, sheet, (y * across + k * (cw + gap)) * 4, cw * 4);
        Png.Write(Path.Combine(_photos, name + "-colonna.png"), sheet, across, ch);
        Console.WriteLine($"{name}: {parts.Count} tratti, {_studio.Ui.Nodes.Count} controlli in vista");
        Wheel(200);
    }

    (int Left, int Top, int Right) Column(int w, float s)
    {
        if (_studio.Section == Studio.Section.Settings)
        {
            float nav = Math.Min(216 * s, w * .27f), body = w - nav;
            return ((int)nav, (int)(56 * s), (int)(nav + (_studio.Hole.W > 0 ? Math.Clamp(body * .46f, 360 * s, 480 * s) : body)));
        }
        return (w - (int)Math.Clamp(w * .34f, 330 * s, 420 * s), (int)(116 * s), w);
    }
}
