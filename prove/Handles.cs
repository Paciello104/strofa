using System.Runtime.InteropServices;

namespace Strofa.Prove;

/// <summary>Gli handle aperti da questo programma, contati per tipo: dice che cosa cresce, quando qualcosa cresce.</summary>
static unsafe class Handles
{
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(nint process, int kind, void* data, int length, int* needed);
    [DllImport("ntdll.dll")] static extern int NtQueryObject(nint handle, int kind, void* data, int length, int* needed);
    [StructLayout(LayoutKind.Sequential)] struct Entry { public nint Handle, Count, Pointers; public uint Access, Type, Attributes, Reserved; }

    public static SortedDictionary<string, int> Now()
    {
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int length = 1 << 20, needed;
        byte* data = (byte*)NativeMemory.Alloc((nuint)length), name = stackalloc byte[2048];
        if (NtQueryInformationProcess(-1, 51, data, length, &needed) == 0)
        {
            var entries = (Entry*)(data + 2 * sizeof(nint));
            for (nint i = 0; i < *(nint*)data; i++)
            {
                // 2 è il nome del tipo: a differenza del nome dell'oggetto, non può restare in attesa.
                if (NtQueryObject(entries[i].Handle, 2, name, 2048, &needed) != 0) continue;
                string kind = new((char*)*(nint*)(name + 8), 0, *(ushort*)name / 2);
                found[kind] = found.GetValueOrDefault(kind) + 1;
            }
        }
        NativeMemory.Free(data);
        return found;
    }
}
