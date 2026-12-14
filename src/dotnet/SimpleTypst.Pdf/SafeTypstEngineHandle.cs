using Microsoft.Win32.SafeHandles;

namespace SimpleTypst.Pdf;

internal sealed class SafeTypstEngineHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    internal SafeTypstEngineHandle(nint handle)
        : base(ownsHandle: true)
    {
        SetHandle(handle);
    }

    protected override bool ReleaseHandle()
    {
        NativeMethods.EngineDestroy(handle);
        return true;
    }
}
