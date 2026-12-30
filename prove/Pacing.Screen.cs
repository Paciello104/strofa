using System.Reflection;
using Strofa.Native;
using Strofa.Render;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Quanto passa tra la consegna di un fotogramma a Windows e l'aggiornamento dello schermo che lo mostra.</summary>
static unsafe partial class Pacing
{
    /// <summary>Un quadratino quasi trasparente in un angolo di ogni schermo per un paio di secondi: non prende il fuoco e non riceve clic.</summary>
    public static int Delivery()
    {
        using var gpu = new Gpu();
        byte* about = stackalloc byte[40]; float* color = stackalloc float[4]; (color[0], color[1], color[2], color[3]) = (0, 0, 0, .02f);
        foreach (var display in Displays.All)
        {
            const uint Quiet = 0x08000000 | 0x00200000 | 0x00000080 | 0x00000020 | 0x00080000 | 0x8;       // senza fuoco, senza copia, senza pulsante, trasparente ai clic, sopra
            nint window = Win32.CreateWindowExW(Quiet, "Static", "", 0x80000000, display.Area.Left + 8, display.Area.Bottom - 40, 32, 32, 0, 0, 0, 0);
            Win32.ShowWindow(window, 4);
            using (var surface = new Surface(gpu, window))
            {
                void* swap = Pointer.Unbox((Pointer)typeof(Surface).GetField("_swap", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!);
                var sent = new Dictionary<uint, double>(); var late = new List<double>(); uint seen = 0; int failed = 0;
                double until = Qpc.Now + 3, step = 1 / Math.Min(82.5, display.Hertz) + .0007, next = Qpc.Now;       // un passo che scorre su tutte le fasi dello schermo
                while (Qpc.Now < until)
                {
                    if (Qpc.Now >= next)
                    {
                        next += step;
                        ((delegate* unmanaged<void*, void*, float*, void>)ComApi.Slot(gpu.Context, 50))(gpu.Context, surface.Back, color);
                        double at = Qpc.Now; surface.Present();
                        uint count; ((delegate* unmanaged<void*, uint*, int>)ComApi.Slot(swap, 17))(swap, &count); sent[count] = at;
                    }
                    if (((delegate* unmanaged<void*, byte*, int>)ComApi.Slot(swap, 16))(swap, about) < 0) { failed++; Thread.Sleep(1); continue; }
                    uint shown = *(uint*)about, refresh = *(uint*)(about + 4), sync = *(uint*)(about + 8); double time = *(long*)(about + 16) / (double)System.Diagnostics.Stopwatch.Frequency;
                    if (shown != seen && time > 0) { seen = shown; if (sent.TryGetValue(shown, out double from)) late.Add(time - (sync - refresh) / display.Hertz - from); }
                    Thread.Sleep(1);
                }
                late.Sort();
                Console.WriteLine(late.Count == 0 ? $"  {display.Name} {display.Hertz:0} Hz: Windows non dichiara quando ha mostrato i fotogrammi ({failed} richieste senza risposta)"
                    : $"  {display.Name} {display.Hertz:0.0} Hz: {late.Count} fotogrammi su {sent.Count} ({failed} risposte mancate), dalla consegna allo schermo mediana {At(late, .5) * 1000:0.0} ms (da {At(late, .05) * 1000:0.0} a {At(late, .95) * 1000:0.0}), cioè {At(late, .5) * display.Hertz:0.00} aggiornamenti");
            }
            Win32.DestroyWindow(window);
        }
        return 0;
    }
}
