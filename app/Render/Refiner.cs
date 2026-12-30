using System.Numerics;
using Strofa.Media;

namespace Strofa.Render;

/// <summary>
/// Prepara un'immagine per lo schermo, una volta sola e sulla scheda video. Il risultato ha quattro volte i livelli di colore dell'originale: le sue riduzioni,
/// usate per sfocarla, sfumano senza gradini. Una immagine piccola viene prima ripulita dai quadretti della compressione e poi ingrandita seguendo i contorni:
/// non si aggiunge nessun dettaglio che non ci sia.
/// </summary>
static unsafe class Refiner
{
    /// <summary>Lato sotto il quale un'immagine si ingrandisce prima di usarla.</summary>
    const int Enough = 1000, Blocky = 700;
    enum Way { Clean, Enlarge, Finish, Mix }

    public static Texture Prepare(Gpu gpu, PixelImage image)
    {
        var now = gpu.CreateImage(image.Bgra, image.Width, image.Height);
        int side = Math.Max(image.Width, image.Height);
        bool small = side < Enough;
        // Un'immagine di pochi punti è una macchia di colore, non una copertina: ingrandirla a passi non serve.
        if (side < Blocky && side >= 64) now = Step(gpu, now, Way.Clean, 1);
        for (; side is >= 64 and < Enough; side *= 2) now = Step(gpu, now, Way.Enlarge, 2);
        return Step(gpu, now, Way.Finish, 1, small ? .35f : 0, true);
    }

    static Texture Step(Gpu gpu, Texture from, Way way, int times, float amount = 0, bool last = false)
    {
        var to = gpu.CreateTexture(from.Width * times, from.Height * times, Format.Deep, mips: last);
        Draw(gpu, from, null, to, way, amount);
        from.Dispose();
        return to;
    }

    /// <summary>Passa da un'immagine a un'altra. <paramref name="into"/> ha la misura della seconda.</summary>
    public static void Mix(Gpu gpu, Texture from, Texture to, Texture into, float amount) => Draw(gpu, to, from, into, Way.Mix, amount);

    static void Draw(Gpu gpu, Texture source, Texture? before, Texture into, Way way, float amount)
    {
        gpu.SetConstants(new FrameConstants
        {
            Size = new(into.Width, into.Height), LayerA = new((int)way, amount, source.Width, source.Height),
            Picture = before == null ? default : new((float)before.Width / before.Height, 1, MathF.Log2(Math.Max(before.Width, before.Height)), 0),
        });
        for (int slot = 3; slot <= 8; slot++) gpu.SetTexture(slot, null);
        gpu.SetTarget(into.Target, into.Width, into.Height);     // prima delle letture: ciò da cui si legge era la destinazione del passo precedente
        gpu.SetTexture(5, source);
        gpu.SetTexture(4, before);
        gpu.Draw(Pass.Refine);
        gpu.SetTexture(5, null);
        gpu.SetTexture(4, null);
        gpu.Release();
        if (into.Mips) gpu.Reduce(into);
    }
}
