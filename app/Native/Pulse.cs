using System.Runtime.InteropServices;
using Strofa.Sync;

namespace Strofa.Native;

/// <summary>
/// Quando si aggiorna uno schermo. Chi disegna con un orologio suo, anche preciso, comincia in un istante qualunque: se capita proprio a cavallo di un aggiornamento,
/// un fotogramma arriva prima e il successivo dopo, e sullo schermo se ne vedono due uguali e ne manca uno. Basta sapere una volta ogni tanto a che punto è lo schermo.
/// </summary>
sealed unsafe class Pulse
{
    /// <summary>Ogni quanto si richiede. Il ritmo che Windows dichiara è giusto a meno di un centomillesimo: in un minuto si sbaglia di mezzo millesimo di secondo.</summary>
    const double Fresh = 60;

    (Rect Area, double Hertz) _screen;
    double _beat = double.NaN, _asked = double.MinValue;

    /// <summary>
    /// L'istante più vicino a quello voluto che cade a metà tra due aggiornamenti dello schermo, cioè il più lontano dal confine da tutt'e due le parti.
    /// Finché Windows non ha risposto resta quello voluto.
    /// </summary>
    public double Near(double wanted, Rect area, double hertz, double now)
    {
        if (_screen.Hertz != hertz || _screen.Area.Left != area.Left || _screen.Area.Top != area.Top) { _screen = (area, hertz); Volatile.Write(ref _beat, double.NaN); _asked = double.MinValue; }
        if (now - _asked > Fresh)
        {
            _asked = now;
            Task.Run(() => { double at = Read(area); if (!double.IsNaN(at)) Volatile.Write(ref _beat, at); });
        }
        double beat = Volatile.Read(ref _beat);
        return double.IsNaN(beat) || hertz <= 0 ? wanted : beat + (Math.Round((wanted - beat) * hertz - .5) + .5) / hertz;
    }

    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(Guid* iid, void** factory);

    /// <summary>Solo per le prove: finge gli aggiornamenti di uno schermo.</summary>
    internal static Func<Rect, double>? Pretend { get; set; }

    /// <summary>
    /// L'istante di un aggiornamento dello schermo che occupa quest'area; NaN se Windows non lo dice. Aspetta che arrivi, quindi fino a un paio di centesimi di secondo:
    /// mai dal ciclo principale.
    /// </summary>
    public static double Read(Rect area)
    {
        if (Pretend is { } pretend) return pretend(area);
        void* output = Output(area);
        if (output == null) return double.NaN;
        bool told = ((delegate* unmanaged<void*, int>)ComApi.Slot(output, 10))(output) >= 0;
        double at = Qpc.Now;
        ComApi.Release(ref output);
        return told ? at : double.NaN;
    }

    /// <summary>L'uscita della scheda video a cui è collegato lo schermo.</summary>
    internal static void* Output(Rect area)
    {
        void* factory, adapter, output;
        byte* about = stackalloc byte[96];                // nome in 32 lettere, poi il rettangolo sul desktop
        Guid iid = new("770aae78-f26f-4dba-a829-253c83d1b387");
        if (CreateDXGIFactory1(&iid, &factory) < 0) return null;
        void* found = null;
        for (uint a = 0; found == null && ((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(factory, 7))(factory, a, &adapter) >= 0; a++)
        {
            for (uint i = 0; found == null && ((delegate* unmanaged<void*, uint, void**, int>)ComApi.Slot(adapter, 7))(adapter, i, &output) >= 0; i++)
            {
                if (((delegate* unmanaged<void*, byte*, int>)ComApi.Slot(output, 7))(output, about) >= 0 && *(Rect*)(about + 64) is var r && r.Left == area.Left && r.Top == area.Top) found = output;
                else ComApi.Release(ref output);
            }
            ComApi.Release(ref adapter);
        }
        ComApi.Release(ref factory);
        return found;
    }
}
