/*
MIT License

Copyright (c) 2026 Jeff Shergalis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
*/

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace SimpleTypst.Pdf;

/// <summary>
///     Compiles UTF-8 encoded Typst markup into PDF documents.
///     Thread-safe for concurrent <see cref="Compile(ReadOnlySpan<byte>)"/> calls after construction.
/// </summary>
public sealed class TypstPdfCompiler : IDisposable
{
    private readonly TypstEngine _typstEngine;
    private bool _disposed;

    /// <summary>
    ///     Initializes a new <see cref="TypstPdfCompiler" /> using default options
    ///     (system fonts and embedded fonts enabled).
    /// </summary>
    public TypstPdfCompiler()
        : this(new TypstPdfOptions())
    {
    }

    /// <summary>
    ///     Initializes a new <see cref="TypstPdfCompiler" /> with the specified font and engine options.
    /// </summary>
    public TypstPdfCompiler(TypstPdfOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.FontPaths);

        _typstEngine = CreateEngineHandle(options);
    }

    public void Dispose()
    {
        if (!Interlocked.Exchange(ref _disposed, true)) _typstEngine.Dispose();
    }

    /// <summary>
    ///     Compiles a UTF-8 encoded Typst source span into PDF bytes.
    /// </summary>
    public unsafe void Compile(ReadOnlySpan<byte> utf8Source, IBufferWriter<byte> destination)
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
                var message = ReadUtf8Buffer(result.Error)
                              ?? $"Typst compilation failed with error code {status}.";

                throw new TypstCompilationException((TypstErrorCode)status, message);
            }

            if (result.Pdf.Ptr is not null && result.Pdf.Len > 0)
            {
                var resultSpan = new ReadOnlySpan<byte>(result.Pdf.Ptr, checked((int)result.Pdf.Len));
                destination.Write(resultSpan);
            }
        }
        finally
        {
            NativeMethods.ResultFree(ref result);
        }
    }

    private static unsafe TypstEngine CreateEngineHandle(TypstPdfOptions options)
    {
        var pathCount = options.FontPaths.Count;
        var fontPaths = pathCount <= 128
            ? stackalloc NativeMethods.TypstUtf8Slice[pathCount]
            : new NativeMethods.TypstUtf8Slice[pathCount];

        var pinnedArrays = ProcessFontPaths(options.FontPaths,  fontPaths);

        NativeMethods.TypstBuffer errorBuffer = default;
        try
        {
            int status;
            nint enginePtr;
            fixed (NativeMethods.TypstUtf8Slice* slicesPtr = fontPaths)
            {
                status = NativeMethods.EngineCreate(
                    options.IncludeSystemFonts,
                    options.IncludeEmbeddedFonts,
                    slicesPtr,
                    (nuint)pathCount,
                    out enginePtr,
                    out errorBuffer);
            }
            pinnedArrays.Clear();

            if (status == (int)TypstErrorCode.Ok && enginePtr != 0) return new TypstEngine(enginePtr);

            var message = ReadUtf8Buffer(errorBuffer)
                          ?? $"Failed to initialize Typst engine (error code {status}).";

            throw new TypstCompilationException((TypstErrorCode)status, message);
        }
        finally
        {
            NativeMethods.BufferFree(ref errorBuffer);
        }
    }

    private static unsafe List<byte[]> ProcessFontPaths(IReadOnlyList<string> fontPaths,
        Span<NativeMethods.TypstUtf8Slice> utf8FontPaths)
    {
        var pathCount = fontPaths.Count;
        var pinnedArrays = new List<byte[]>(pathCount);

        for (var i = 0; i < pathCount; i++)
        {
            var path = fontPaths[i].AsSpan();
            if (path.IsWhiteSpace())
                throw new ArgumentException("FontPaths cannot be null, empty or whitespace only entries.",
                    nameof(fontPaths));

            var utf8 = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetMaxByteCount(path.Length), true);
            pinnedArrays.Add(utf8);
            
            var length = (nuint)Encoding.UTF8.GetBytes(path, utf8);
            utf8FontPaths[i] = new NativeMethods.TypstUtf8Slice
            (
                ptr: (byte*)Unsafe.AsPointer(ref utf8[0]),
                len: length
            );
        }
        
        return pinnedArrays;
    }

    private static unsafe string? ReadUtf8Buffer(NativeMethods.TypstBuffer buffer)
    {
        if (buffer.Ptr == null || buffer.Len == 0) return null;

        return Encoding.UTF8.GetString(buffer.Ptr, checked((int)buffer.Len));
    }
}