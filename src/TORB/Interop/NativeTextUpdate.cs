using System.Runtime.InteropServices;

namespace TORB;

internal sealed class NativeTextUpdate : IDisposable
{
    private const int EM_GETOLEINTERFACE = 0x043c;
    private const int FREEZE_SLOT = 18, UNFREEZE_SLOT = 19;
    private static readonly Guid TEXT_DOCUMENT_ID = new("8CC497C0-A1DF-11CE-8098-00AA0047BE5D");
    private IntPtr document;
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UpdateCount(IntPtr instance, out int count);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr GetOleInterface(IntPtr window, int message, IntPtr wparam, ref IntPtr pointer);

    internal NativeTextUpdate(IntPtr window)
    {
        IntPtr ole = IntPtr.Zero;
        GetOleInterface(window, EM_GETOLEINTERFACE, IntPtr.Zero, ref ole);
        if (ole == IntPtr.Zero)
            throw new InvalidOperationException("Native RichEdit text services are unavailable.");
        try
        {
            Guid identifier = TEXT_DOCUMENT_ID;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(ole, ref identifier, out document));
            // TOM freezes native screen updates without hiding the HWND or changing its clipping region.
            Marshal.ThrowExceptionForHR(CallUpdate(FREEZE_SLOT));
        }
        catch
        {
            if (document != IntPtr.Zero)
                Marshal.Release(document);
            document = IntPtr.Zero;
            throw;
        }
        finally { Marshal.Release(ole); }
    }
    private int CallUpdate(int slot)
    {
        var table = Marshal.ReadIntPtr(document);
        var method = Marshal.GetDelegateForFunctionPointer<UpdateCount>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
        return method(document, out _);
    }
    public void Dispose()
    {
        if (document == IntPtr.Zero)
            return;
        try
        {
            Marshal.ThrowExceptionForHR(CallUpdate(UNFREEZE_SLOT));
        }
        finally { Marshal.Release(document); document = IntPtr.Zero; }
    }
}
