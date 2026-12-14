using Microsoft.Win32.SafeHandles;

namespace SimpleTypst.Pdf;

internal sealed class TypstEngine(nint handle) : IDisposable
{
    private bool _isDisposed;

    public nint Handle { get; init; } = handle;

    public void Dispose() => Dispose(true);

    private void Dispose(bool disposing)
    {
        if (!Interlocked.Exchange(ref _isDisposed, true))
        {
            NativeMethods.EngineDestroy(Handle);
        }

        if (disposing)
        {
            GC.SuppressFinalize(this);
        }
    }

    ~TypstEngine() => Dispose(false);
}
