using System.Runtime.InteropServices;

namespace Strofa.Native;

/// <summary>Una richiesta HTTPS di sola lettura con WinHTTP, già presente in Windows: evita i megabyte di uno stack di rete proprio.</summary>
static unsafe class Http
{
    // Nome generico: non identifica né il programma né chi lo usa.
    const string Agent = "LyricsClient/1.0";
    const int LongestAnswer = 14 << 20;
    /// <summary>Lo stato con cui si segnala una risposta troppo lunga, che non si è letta fino in fondo.</summary>
    public const int TooLong = 413;

    [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint WinHttpOpen(string agent, uint access, nint proxy, nint bypass, uint flags);
    [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint WinHttpConnect(nint session, string host, ushort port, uint reserved);
    [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint WinHttpOpenRequest(nint connection, string verb, string path, nint version, nint referrer, nint accept, uint flags);
    [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpSetTimeouts(nint handle, int resolve, int connect, int send, int receive);
    [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpSendRequest(nint request, nint headers, uint length, nint data, uint size, uint total, nint context);
    [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpReceiveResponse(nint request, nint reserved);
    [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpQueryHeaders(nint request, uint info, nint name, uint* buffer, uint* length, nint index);
    [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpReadData(nint request, byte* buffer, uint size, uint* read);
    [DllImport("winhttp.dll")] static extern bool WinHttpCloseHandle(nint handle);

    public static (int Status, byte[] Body, int RetryAfter) Get(string host, string path)
    {
        const uint AutomaticProxy = 4, Secure = 0x800000, StatusCode = 19 | 0x20000000, RetryAfter = 36 | 0x20000000;
        nint session = 0, connection = 0, request = 0;
        try
        {
            session = Checked(WinHttpOpen(Agent, AutomaticProxy, 0, 0, 0));
            WinHttpSetTimeouts(session, 5000, 5000, 5000, 15000);
            connection = Checked(WinHttpConnect(session, host, 443, 0));
            request = Checked(WinHttpOpenRequest(connection, "GET", path, 0, 0, 0, Secure));
            if (!WinHttpSendRequest(request, 0, 0, 0, 0, 0, 0) || !WinHttpReceiveResponse(request, 0)) Checked(0);
            uint status = 0, wait = 0, size = 4;
            WinHttpQueryHeaders(request, StatusCode, 0, &status, &size, 0);
            size = 4;
            if (!WinHttpQueryHeaders(request, RetryAfter, 0, &wait, &size, 0)) wait = 0;
            using var body = new MemoryStream();
            var buffer = new byte[16384];
            fixed (byte* b = buffer)
                for (uint read; WinHttpReadData(request, b, (uint)buffer.Length, &read) && read > 0 && body.Length < LongestAnswer;) body.Write(buffer, 0, (int)read);
            return body.Length >= LongestAnswer ? (TooLong, [], 0) : ((int)status, body.ToArray(), (int)wait);
        }
        finally
        {
            if (request != 0) WinHttpCloseHandle(request);
            if (connection != 0) WinHttpCloseHandle(connection);
            if (session != 0) WinHttpCloseHandle(session);
        }
    }

    static nint Checked(nint handle) => handle != 0 ? handle : throw new NativeException("Rete non raggiungibile", Marshal.GetLastPInvokeError());
}
