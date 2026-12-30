using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Strofa.Native;
using Strofa.Render;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Lo sfondo del desktop: il posto dietro alle icone, la scena che resta, i passaggi tra i brani, il risparmio.</summary>
static unsafe partial class Walls
{
    [DllImport("user32.dll")] static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint thing);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint thing);
    [StructLayout(LayoutKind.Sequential)] struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important; }
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, Header* info, uint usage, void** bits, nint section, uint offset);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, char* name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string type, string? title);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(long point);

    static string ClassOf(nint window) { char* name = stackalloc char[100]; return new(name, 0, GetClassNameW(window, name, 100)); }

    /// <summary>
    /// Sul desktop vero, per pochi secondi: un rettangolo di un colore solo dietro alle icone. Dell'immagine del desktop si guarda soltanto quanti punti
    /// di quel rettangolo hanno quel colore: non si salva e non si mostra nulla.
    /// </summary>
    public static int Probe(int x, int y, int w, int h, double seconds)
    {
        var checks = new Checks();
        bool lost = false;
        using var layer = new DesktopLayer(() => lost = true);
        nint before = Win32.GetForegroundWindow();
        var area = new Rect { Left = x, Top = y, Right = x + w, Bottom = y + h };
        nint window = Open(layer, [area])?[0] ?? 0;
        checks.That(window != 0, $"il desktop accetta una finestra, al suo posto: {layer.Layout} {layer.Failure}");
        if (window == 0) return checks.Result();
        nint shell = FindWindowW("Progman", null);
        double was = Match(shell, area);
        using (var gpu = new Gpu())
        {
            using var surface = new Surface(gpu, window);
            using var color = gpu.CreateImage([200, 40, 230, 255], 1, 1);
            gpu.SetTarget(surface.Back, surface.Width, surface.Height);
            gpu.SetTexture(5, color);
            gpu.SetConstants(new FrameConstants { Size = new(w, h) });
            gpu.Draw(Pass.Copy);
            surface.Present();
            layer.Show(window);
            Thread.Sleep((int)(seconds * 1000));
            checks.That(layer.Settled, "dietro alle icone e davanti allo sfondo di Windows");
            double now = Match(shell, area);
            checks.That(was < .02 && now > .5, $"il colore si vede nel desktop: prima {was * 100:0}% dei punti, ora {now * 100:0}%");
            nint under = WindowFromPoint((long)(y + h / 2) << 32 | (uint)(x + w / 2));
            Console.WriteLine($"       sotto il mouse in quel punto: {ClassOf(under)}");
            checks.That(under != window, "il mouse non la trova");
            checks.That(Win32.GetForegroundWindow() == before, "la finestra attiva non è cambiata");
        }
        layer.Close([window]);
        Thread.Sleep(150);
        double after = Match(shell, area);
        checks.That(after < .02, $"tolta, torna ciò che c'era: {after * 100:0}% dei punti");
        checks.That(!lost && layer.Repairs == 0, "nessuna correzione necessaria");
        return checks.Result();
    }

    static nint[]? Open(DesktopLayer layer, Rect[] areas)
    {
        nint[]? made = null;
        using var done = new ManualResetEventSlim();
        layer.Open(areas, windows => { made = windows; done.Set(); });
        done.Wait(5000);
        return made;
    }

    /// <summary>Quota dei punti di un'area del desktop che hanno il colore di prova.</summary>
    static double Match(nint shell, Rect area)
    {
        Rect all;
        Win32.GetWindowRect(shell, &all);
        var info = new Header { Size = sizeof(Header), Width = all.Width, Height = -all.Height, Planes = 1, Bits = 32 };
        void* bits;
        nint dc = CreateCompatibleDC(0), image = CreateDIBSection(dc, &info, 0, &bits, 0, 0), old = SelectObject(dc, image);
        PrintWindow(shell, dc, 2);
        int hits = 0, total = 0;
        for (int y = area.Top - all.Top + 2; y < area.Bottom - all.Top - 2; y += 3)
            for (int x = area.Left - all.Left + 2; x < area.Right - all.Left - 2; x += 3)
            {
                byte* p = (byte*)bits + (y * (long)all.Width + x) * 4;
                total++;
                if (Math.Abs(p[0] - 200) < 12 && Math.Abs(p[1] - 40) < 12 && Math.Abs(p[2] - 230) < 12) hits++;
            }
        SelectObject(dc, old); DeleteObject(image); DeleteDC(dc);
        return (double)hits / total;
    }
}
