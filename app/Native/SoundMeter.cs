using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Strofa.Native;

/// <summary>
/// Quanto è forte il suono di un altro programma, da 0 a 1: lo stesso numero che muove la barra nel mixer del volume di Windows.
/// È tutto ciò che si riceve. L'audio non viene letto né registrato.
/// </summary>
/// <param name="programs">Parti del nome dei programmi da seguire, per esempio "Spotify".</param>
sealed unsafe class SoundMeter(string[] programs) : IDisposable
{
    /// <summary>Secondi di silenzio dopo cui si cerca di nuovo: il canale nasce alla prima nota e cambia con l'uscita audio.</summary>
    const double Again = 2;

    [DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* type, void* outer, uint context, Guid* iid, void** result);

    nint[] _meters = [];
    nint[]? _found;                        // risultato di una ricerca, da adottare alla prossima lettura
    bool _searching;
    double _heard = double.MinValue, _searched = double.MinValue;

    /// <summary>Vero se il programma ha un canale audio aperto.</summary>
    public bool Connected => _meters.Length > 0;
    public float Level { get; private set; }
    internal nint Any => _meters.Length > 0 ? _meters[0] : 0;

    public float Read(double now)
    {
        if (Interlocked.Exchange(ref _found, null) is { } found) { Release(_meters); (_meters, _searching) = (found, false); }
        float most = 0;
        foreach (nint meter in _meters)
        {
            float level;
            if (((delegate* unmanaged<void*, float*, int>)ComApi.Slot((void*)meter, 3))((void*)meter, &level) >= 0) most = Math.Max(most, level);
        }
        if (most > 0) _heard = now;
        else if (!_searching && now - Math.Max(_heard, _searched) > Again)
        {
            (_searching, _searched) = (true, now);
            Task.Run(() => Volatile.Write(ref _found, Find(programs)));      // interroga tutte le uscite: non deve rubare tempo a un fotogramma
        }
        return Level = most;
    }

    static nint[] Find(string[] programs)
    {
        var result = new List<nint>();
        void* enumerator = null, devices = null;
        try
        {
            Guid type = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), iid = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
            ComApi.Check(CoCreateInstance(&type, null, 23, &iid, &enumerator), "Dispositivi audio");
            ComApi.Check(((delegate* unmanaged<void*, int, int, void**, int>)ComApi.Slot(enumerator, 3))(enumerator, 0, 1, &devices), "Uscite audio");
            for (int d = 0, count = Count(devices); d < count; d++) Search(devices, d, programs, result);
        }
        catch (NativeException) { }          // senza livello le onde restano calme: non è un errore da mostrare
        finally { ComApi.Release(ref devices); ComApi.Release(ref enumerator); }
        return [.. result];
    }

    static void Search(void* devices, int index, string[] programs, List<nint> result)
    {
        void* device = null, manager = null, sessions = null;
        try
        {
            ComApi.Check(((delegate* unmanaged<void*, int, void**, int>)ComApi.Slot(devices, 4))(devices, index, &device), "Uscita audio");
            Guid iid = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
            ComApi.Check(((delegate* unmanaged<void*, Guid*, uint, void*, void**, int>)ComApi.Slot(device, 3))(device, &iid, 23, null, &manager), "Mixer");
            ComApi.Check(((delegate* unmanaged<void*, void**, int>)ComApi.Slot(manager, 5))(manager, &sessions), "Canali audio");
            for (int s = 0, count = Count(sessions); s < count; s++)
            {
                void* session = null, control = null;
                try
                {
                    ComApi.Check(((delegate* unmanaged<void*, int, void**, int>)ComApi.Slot(sessions, 4))(sessions, s, &session), "Canale audio");
                    control = ComApi.Query(session, new("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"));
                    uint process;
                    if (((delegate* unmanaged<void*, uint*, int>)ComApi.Slot(control, 14))(control, &process) >= 0 && Named(process, programs))
                        result.Add((nint)ComApi.Query(session, new("C02216F6-8C67-4B5B-9D00-D008E73E0064")));
                }
                finally { ComApi.Release(ref control); ComApi.Release(ref session); }
            }
        }
        catch (NativeException) { }          // un'uscita scollegata proprio adesso: si guardano le altre
        finally { ComApi.Release(ref sessions); ComApi.Release(ref manager); ComApi.Release(ref device); }
    }

    static int Count(void* list) { int count; return ((delegate* unmanaged<void*, int*, int>)ComApi.Slot(list, 3))(list, &count) < 0 ? 0 : count; }

    static bool Named(uint id, string[] programs)
    {
        try
        {
            using var process = Process.GetProcessById((int)id);
            return programs.Any(p => process.ProcessName.Contains(p, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException) { return false; }      // chiuso nel frattempo
    }

    static void Release(nint[] meters) { foreach (nint meter in meters) { var pointer = (void*)meter; ComApi.Release(ref pointer); } }

    public void Dispose() { Release(_meters); _meters = []; }
}
