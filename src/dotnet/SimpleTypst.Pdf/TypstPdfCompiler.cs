using System.Runtime.CompilerServices;
using System.Text;

namespace SimpleTypst.Pdf;

/// <summary>
/// Compiles UTF-8 encoded Typst markup into PDF documents.
/// Thread-safe for concurrent <see cref="Compile(byte[])"/> calls after construction.
/// </summary>
public sealed class TypstPdfCompiler : IDisposable
{
    private readonly TypstEngine _typstEngine;
    private bool _disposed;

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

        _typstEngine = CreateEngineHandle(options);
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
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);

        NativeMethods.TypstPdfResult result = default;
        try
        {
            int status;
            fixed (byte* sourcePtr = utf8Source)
            {
                status = NativeMethods.CompilePdf(
                    _typstEngine.Handle,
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

    public void Dispose()
    {
        if (!Interlocked.Exchange(ref _disposed, true))
        {
            _typstEngine.Dispose();
        }
    }

    private static unsafe TypstEngine CreateEngineHandle(TypstPdfOptions options)
    {
        int pathCount = options.FontPaths.Count;
        Span<NativeMethods.TypstUtf8Slice> slices = pathCount <= 128
            ? stackalloc NativeMethods.TypstUtf8Slice[pathCount]
            : new NativeMethods.TypstUtf8Slice[pathCount];

            for (int i = 0; i < pathCount; i++)
            {
                var path = options.FontPaths[i].AsSpan();
                if (path.IsWhiteSpace())
                {
                    throw new ArgumentException("FontPaths cannot be null, empty or whitespace only entries.", nameof(options));
                }

                var utf8 = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetMaxByteCount(path.Length), true);
                var len = (nuint)Encoding.UTF8.GetBytes(path, utf8);
                slices[i] = new NativeMethods.TypstUtf8Slice
                (
                    ptr: (byte*)Unsafe.AsPointer(ref utf8[0]),
                    len: len
                );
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

                return new TypstEngine(enginePtr);
            }
            finally
            {
                NativeMethods.BufferFree(ref errorBuffer);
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
