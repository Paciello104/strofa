using System.Numerics;
using Strofa.Scenes;
using Strofa.Styles;

namespace Strofa.Render;

/// <summary>
/// Una frase pronta da disegnare: tutte le parole e i loro aloni in due texture, costruite una volta sola.
/// Durante la riproduzione ogni frase costa una chiamata di disegno.
/// </summary>
sealed class SceneSheet : IDisposable
{
    const float HaloRadius = .085f;      // rispetto al corpo
    const int HaloScale = 4, MaxWidth = 4096, MostWords = 256;

    readonly Plan _plan;
    readonly Cell[] _cells;
    readonly Texture _sheet, _halo;

    public Plan Plan => _plan;

    public SceneSheet(Gpu gpu, TextEngine text, Plan plan)
    {
        _plan = plan;
        var items = plan.Items;
        _cells = new Cell[items.Length];
        bool letters = plan.Letters;

        // Disposizione a scaffali, dalla parola più alta alla più bassa.
        var order = Enumerable.Range(0, items.Length).OrderByDescending(i => items[i].Box.InkHeight * items[i].Size).ToArray();
        var at = new (int X, int Y, int W, int H)[items.Length];
        int x = 0, y = 0, shelf = 0, width = 4;
        foreach (int i in order)
        {
            var item = items[i];
            float pad = Pad(item);
            int w = Align(item.Right - item.Left + 2 * pad), h = Align(item.Bottom - item.Top + 2 * pad);
            if (x > 0 && x + w > MaxWidth) { x = 0; y += shelf; shelf = 0; }
            at[i] = (x, y, w, h);
            x += w;
            width = Math.Max(width, x);
            shelf = Math.Max(shelf, h);
        }
        int height = y + shelf;

        _sheet = gpu.CreateTexture(width, height, Format.Alpha8);
        using (var painter = text.Paint(gpu, _sheet))
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                var pad = Middle(item, at[i].W, at[i].H);
                painter.Draw(item.Text, item.Font, item.Size, at[i].X + pad.X - item.Box.InkLeft * item.Size, at[i].Y + pad.Y - item.Box.InkTop * item.Size);
            }

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var (cx, cy, w, h) = at[i];
            var (pad, high) = Middle(item, w, h);
            float left = item.Left - pad, ink = Math.Max(1, item.Right - item.Left);
            bool leftward = Lyrics.SongNames.Leftward(item.Text);
            _cells[i] = new Cell
            {
                Center = new(left + w / 2f, item.Top - high + h / 2f), Half = new(w / 2f, h / 2f),
                Uv = new((float)cx / width, (float)cy / height, (float)(cx + w) / width, (float)(cy + h) / height),
                // Una parola che si legge da destra si accende da destra, e resta intera: le sue lettere sono legate.
                AtFrom = leftward ? 1 + pad / ink : -pad / ink, AtTo = leftward ? 1 - (w - pad) / ink : (w - pad) / ink,
                Cuts = letters && leftward ? [0, 1] : letters ? Cuts(text.LetterEdges(item.Text, item.Font, item.Size), pad - item.Box.InkLeft * item.Size, w) : [],
            };
        }

        _halo = gpu.CreateTexture(width / HaloScale, height / HaloScale, Format.Red8);
        using var half = gpu.CreateTexture(_halo.Width, _halo.Height, Format.Red8);
        Blur(gpu, items);
        RunBlur(gpu, Pass.BlurH, 1, _sheet, half);
        RunBlur(gpu, Pass.BlurV, 2, half, _halo);
        gpu.SetTexture(2, null);

        // La parola sta al centro del suo posto: chi la muove o la tiene dentro lo schermo ragiona sul centro. Pixel interi, così le lettere restano nitide.
        static (float X, float Y) Middle(PlanItem item, int w, int h) => (MathF.Floor((w - item.Right + item.Left) / 2), MathF.Floor((h - item.Bottom + item.Top) / 2));
        static float Pad(PlanItem item) => MathF.Ceiling(item.Size * HaloRadius * 2.8f) + 2;
        static int Align(float value) => ((int)MathF.Ceiling(value) + 7) / 8 * 8;
    }

    /// <summary>Tagli tra lettere in ordine da sinistra a destra. Le due estremità comprendono il margine dell'alone.</summary>
    static float[] Cuts(float[] edges, float offset, int width)
    {
        Array.Sort(edges);
        var cuts = new List<float>(edges.Length + 1) { 0 };
        for (int i = 1; i < edges.Length; i++)
        {
            float cut = (edges[i] + offset) / width;
            if (cut > cuts[^1] + .001f && cut < 1) cuts.Add(cut);
        }
        cuts.Add(1);
        return [.. cuts];
    }

    void Blur(Gpu gpu, PlanItem[] items)
    {
        Span<GpuItem> quads = stackalloc GpuItem[Math.Min(items.Length, MostWords)];
        var size = new Vector2(_halo.Width, _halo.Height);
        for (int i = 0; i < quads.Length; i++)
        {
            var uv = _cells[i].Uv;
            Vector2 from = new Vector2(uv.X, uv.Y) * size, to = new Vector2(uv.Z, uv.W) * size;
            quads[i] = new GpuItem
            {
                Box = new((from + to) / 2, (to.X - from.X) / 2, (to.Y - from.Y) / 2), Uv = uv, Turn = new(1, 0, 0, 1),
                Fx = new(items[i].Size * HaloRadius / HaloScale, 0, 0, 0), Clip = new(-1e6f, 1e6f, 0, 1),
            };
        }
        gpu.SetItems(quads);
        gpu.SetConstants(new FrameConstants { Size = size });
    }

    void RunBlur(Gpu gpu, Pass pass, int slot, Texture source, Texture target)
    {
        unsafe
        {
            gpu.SetTarget(target.Target, target.Width, target.Height);
            gpu.Clear(target.Target);
        }
        gpu.SetTexture(slot, source);      // dopo SetTarget: una texture non può essere letta finché è destinazione
        gpu.Draw(pass, Math.Min(_cells.Length, MostWords));
    }

    public void Draw(Gpu gpu, Look look, ulong seed, double time, float beat, Span<GpuItem> scratch)
    {
        var items = Write(look, seed, time, beat, scratch);
        if (items.Length > 0) Paint(gpu, items);
    }

    /// <summary>Dove sta ogni parola in un istante, senza disegnarla.</summary>
    public ReadOnlySpan<GpuItem> Write(Look look, ulong seed, double time, float beat, Span<GpuItem> scratch) => scratch[..new Motion(_plan, _cells, look, seed, time, beat, scratch).Write()];

    public void Paint(Gpu gpu, ReadOnlySpan<GpuItem> items)
    {
        gpu.SetItems(items);
        gpu.SetTexture(1, _sheet);
        gpu.SetTexture(2, _halo);
        gpu.Draw(Pass.Text, items.Length);
    }

    public void Dispose()
    {
        _sheet.Dispose();
        _halo.Dispose();
    }
}
