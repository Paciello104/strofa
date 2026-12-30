namespace Strofa.Native;

sealed class NativeException(string what, int code) : Exception($"{what}: errore 0x{code:X8}")
{
    public int Code => code;
}

/// <summary>
/// Chiamate COM dirette attraverso la tabella dei metodi: nessuna libreria esterna e nessuna allocazione per chiamata.
/// I numeri di posizione seguono l'ordine di dichiarazione nelle intestazioni di Windows SDK.
/// </summary>
static unsafe class ComApi
{
    public static void* Slot(void* self, int index) => (*(void***)self)[index];

    public static void Check(int code, string what)
    {
        if (code < 0) throw new NativeException(what, code);
    }

    public static void* Query(void* self, Guid iid)
    {
        void* result;
        Check(((delegate* unmanaged<void*, Guid*, void**, int>)Slot(self, 0))(self, &iid, &result), "QueryInterface");
        return result;
    }

    public static void Release(ref void* self)
    {
        if (self == null) return;
        ((delegate* unmanaged<void*, uint>)Slot(self, 2))(self);
        self = null;
    }
}
