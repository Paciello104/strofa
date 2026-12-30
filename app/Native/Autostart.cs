using static Strofa.Native.ComApi;

namespace Strofa.Native;

/// <summary>
/// L'avvio con Windows: un collegamento nella cartella Esecuzione automatica dell'utente. Nessuna voce nel registro e nessun permesso speciale;
/// si toglie da qui, dalle impostazioni di Windows, o cancellando il collegamento.
/// </summary>
static unsafe partial class Autostart
{
    [System.Runtime.InteropServices.DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* type, void* outer, uint context, Guid* wanted, void** made);

    /// <summary>L'argomento che fa partire Strofa solo accanto all'orologio, senza aprire il pannello.</summary>
    public const string Quietly = "--area-notifica";

    /// <summary>Solo per le prove: un'altra cartella al posto di quella vera.</summary>
    internal static string? Folder { get; set; }
    static string Link => Path.Combine(Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Strofa.lnk");

    public static bool On => File.Exists(Link);

    /// <param name="data">Cartella dei dati, se non è quella predefinita.</param>
    public static void Set(bool on, string? data)
    {
        if (!on) { File.Delete(Link); return; }
        Write(Link, Environment.ProcessPath!, Quietly + (data != null ? $" --dati \"{data}\"" : ""));
    }

    /// <summary>Se l'avvio con Windows è acceso, da adesso fa partire questa versione: di solito è più nuova di quella che lo aveva acceso.</summary>
    public static void Renew() { if (On && !string.Equals(Target(Link), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) Set(true, null); }

    static void* Create()
    {
        Guid type = new("00021401-0000-0000-c000-000000000046"), wanted = new("000214f9-0000-0000-c000-000000000046");
        void* link;
        Check(CoCreateInstance(&type, null, 1, &wanted, &link), "Collegamento");
        return link;
    }

    static void Write(string path, string program, string arguments)
    {
        void* link = Create(), file = null;
        try
        {
            fixed (char* p = program, a = arguments, f = Path.GetDirectoryName(program), t = "Strofa accanto all'orologio, con lo sfondo del desktop se è attivo", to = path)
            {
                Check(((delegate* unmanaged<void*, char*, int>)Slot(link, 20))(link, p), "Collegamento");
                Check(((delegate* unmanaged<void*, char*, int>)Slot(link, 11))(link, a), "Collegamento");
                Check(((delegate* unmanaged<void*, char*, int>)Slot(link, 9))(link, f), "Collegamento");
                Check(((delegate* unmanaged<void*, char*, int>)Slot(link, 7))(link, t), "Collegamento");
                file = Query(link, new("0000010b-0000-0000-c000-000000000046"));
                Check(((delegate* unmanaged<void*, char*, int, int>)Slot(file, 6))(file, to, 1), "Collegamento");
            }
        }
        finally { Release(ref file); Release(ref link); }
    }

    /// <summary>Il programma a cui porta un collegamento.</summary>
    internal static string? Target(string path)
    {
        void* link = Create(), file = null;
        try
        {
            file = Query(link, new("0000010b-0000-0000-c000-000000000046"));
            const int Room = 1024;
            char* program = stackalloc char[Room];
            fixed (char* from = path) if (((delegate* unmanaged<void*, char*, uint, int>)Slot(file, 5))(file, from, 0) != 0) return null;
            return ((delegate* unmanaged<void*, char*, int, void*, uint, int>)Slot(link, 3))(link, program, Room, null, 0) == 0 ? new(program) : null;
        }
        finally { Release(ref file); Release(ref link); }
    }
}
