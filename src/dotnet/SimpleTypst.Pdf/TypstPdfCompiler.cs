using System.Runtime.InteropServices;
using System.Text;

namespace SimpleTypst.Pdf;

/// <summary>
/// Compiles UTF-8 encoded Typst markup into PDF documents.
/// Thread-safe for concurrent <see cref="Compile(byte[])"/> calls after construction.
/// </summary>
public sealed class TypstPdfCompiler : IDisposable
{
    private readonly SafeTypstEngineHandle _handle;
    private int _disposed;

    /// <summary>
    /// Initializes a new <see cref="TypstPdfCompiler"/> using default options
    /// (system fonts and embedded fonts enabled).
    /// </summary>
    public TypstPdfCompiler()
        : this(new TypstPdfOptions())
    {
    }

    /// <summary>
    /// Initializes a new <see cref="TypstPdfCompiler"/> with the specified font and engine options.
    /// </summary>
    public TypstPdfCompiler(TypstPdfOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.FontPaths);

        _handle = CreateEngineHandle(options);
    }

    /// <summary>
    /// Compiles a UTF-8 encoded Typst source byte array into PDF bytes.
    /// </summary>
    public byte[] Compile(byte[] utf8Source)
    {
        ArgumentNullException.ThrowIfNull(utf8Source);
        return Compile(utf8Source.AsSpan());
    }

    /// <summary>
    /// Compiles a UTF-8 encoded Typst source span into PDF bytes.
    /// </summary>
    public unsafe byte[] Compile(ReadOnlySpan<byte> utf8Source)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        bool addedRef = false;
        try
        {
            _handle.DangerousAddRef(ref addedRef);

            NativeMethods.TypstPdfResult result = default;
            try
            {
                int status;
                fixed (byte* sourcePtr = utf8Source)
                {
                    status = NativeMethods.CompilePdf(
                        _handle.DangerousGetHandle(),
                        sourcePtr,
                        (nuint)utf8Source.Length,
                        out result);
                }

                if (status != (int)TypstErrorCode.Ok)
                {
                    string message = ReadUtf8Buffer(result.Error)
                        ?? $"Typst compilation failed with error code {status}.";
                    throw new TypstCompilationException((TypstErrorCode)status, message);
                }

                if (result.Pdf.Ptr == null || result.Pdf.Len == 0)
                {
                    return [];
                }

                return new ReadOnlySpan<byte>(result.Pdf.Ptr, checked((int)result.Pdf.Len)).ToArray();
            }
            finally
            {
                NativeMethods.ResultFree(ref result);
            }
        }
        finally
        {
            if (addedRef)
            {
                _handle.DangerousRelease();
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _handle.Dispose();
        }
    }

    private static unsafe SafeTypstEngineHandle CreateEngineHandle(TypstPdfOptions options)
    {
        int pathCount = options.FontPaths.Count;
        var pinnedBuffers = new GCHandle[pathCount];
        var slices = pathCount > 0
            ? new NativeMethods.TypstUtf8Slice[pathCount]
            : [];

        try
        {
            for (int i = 0; i < pathCount; i++)
            {
                string path = options.FontPaths[i];
                if (string.IsNullOrWhiteSpace(path))
                {
                    throw new ArgumentException("FontPaths cannot contain null or whitespace entries.", nameof(options));
                }

                byte[] utf8 = Encoding.UTF8.GetBytes(path);
                pinnedBuffers[i] = GCHandle.Alloc(utf8, GCHandleType.Pinned);
                slices[i] = new NativeMethods.TypstUtf8Slice
                {
                    Ptr = (byte*)pinnedBuffers[i].AddrOfPinnedObject(),
                    Len = (nuint)utf8.Length,
                };
            }

            NativeMethods.TypstBuffer errorBuffer = default;
            try
            {
                int status;
                nint enginePtr;
                fixed (NativeMethods.TypstUtf8Slice* slicesPtr = slices)
                {
                    status = NativeMethods.EngineCreate(
                        options.IncludeSystemFonts,
                        options.IncludeEmbeddedFonts,
                        slicesPtr,
                        (nuint)pathCount,
                        out enginePtr,
                        out errorBuffer);
                }

                if (status != (int)TypstErrorCode.Ok || enginePtr == 0)
                {
                    string message = ReadUtf8Buffer(errorBuffer)
                        ?? $"Failed to initialize Typst engine (error code {status}).";
                    throw new TypstCompilationException((TypstErrorCode)status, message);
                }

                return new SafeTypstEngineHandle(enginePtr);
            }
            finally
            {
                NativeMethods.BufferFree(ref errorBuffer);
            }
        }
        finally
        {
            for (int i = 0; i < pinnedBuffers.Length; i++)
            {
                if (pinnedBuffers[i].IsAllocated)
                {
                    pinnedBuffers[i].Free();
                }
            }
        }
    }

    private static unsafe string? ReadUtf8Buffer(NativeMethods.TypstBuffer buffer)
    {
        if (buffer.Ptr == null || buffer.Len == 0)
        {
            return null;
        }

        return Encoding.UTF8.GetString(buffer.Ptr, checked((int)buffer.Len));
    }
}
