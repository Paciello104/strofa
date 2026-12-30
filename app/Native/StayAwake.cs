using System.Runtime.InteropServices;

namespace Strofa.Native;

/// <summary>
/// Chiede a Windows di non sospendere il PC da solo. Il monitor può spegnersi, e la sospensione decisa dall'utente vale sempre.
/// Non cambia nessuna impostazione: se il programma si chiude, anche male, la richiesta sparisce con lui.
/// </summary>
sealed unsafe class StayAwake : IDisposable
{
    const int SystemRequired = 1;
    [StructLayout(LayoutKind.Sequential)] struct Reason { public uint Version, Flags; public char* Text; public nint A, B; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint PowerCreateRequest(Reason* reason);
    [DllImport("kernel32.dll")] static extern bool PowerSetRequest(nint request, int type);
    [DllImport("kernel32.dll")] static extern bool PowerClearRequest(nint request, int type);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);

    nint _request;

    public bool Held { get; private set; }

    public void Hold(bool hold)
    {
        if (hold == Held) return;
        if (_request is 0 or -1)
            fixed (char* text = "Strofa sta mostrando un testo su uno schermo in rete")
            {
                var reason = new Reason { Flags = 1, Text = text };
                _request = PowerCreateRequest(&reason);
                if (_request is 0 or -1) return;
            }
        Held = hold ? PowerSetRequest(_request, SystemRequired) : !PowerClearRequest(_request, SystemRequired) && Held;
    }

    public void Dispose() { Hold(false); if (_request is not (0 or -1)) CloseHandle(_request); _request = 0; }
}