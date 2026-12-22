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
using System.Runtime.InteropServices;

namespace SimpleTypst.Pdf;

internal static unsafe partial class NativeMethods
{
    private const string LibraryName = "simple_typst_pdf";

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct TypstUtf8Slice(byte* ptr, nuint len)
    {
        public readonly byte* Ptr = ptr;
        public readonly nuint Len = len;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TypstBuffer
    {
        public byte* Ptr;
        public nuint Len;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TypstPdfResult
    {
        public TypstBuffer Pdf;
        public TypstBuffer Error;
    }

    [LibraryImport(LibraryName, EntryPoint = "simple_typst_engine_create")]
    internal static partial int EngineCreate(
        [MarshalAs(UnmanagedType.U1)] bool includeSystemFonts,
        [MarshalAs(UnmanagedType.U1)] bool includeEmbeddedFonts,
        TypstUtf8Slice* fontPaths,
        nuint fontPathsLen,
        out nint outEngine,
        out TypstBuffer outError);

    [LibraryImport(LibraryName, EntryPoint = "simple_typst_engine_destroy")]
    internal static partial void EngineDestroy(nint engine);

    [LibraryImport(LibraryName, EntryPoint = "simple_typst_compile_pdf")]
    internal static partial int CompilePdf(
        nint engine,
        byte* sourcePtr,
        nuint sourceLen,
        out TypstPdfResult outResult);

    [LibraryImport(LibraryName, EntryPoint = "simple_typst_result_free")]
    internal static partial void ResultFree(ref TypstPdfResult result);

    [LibraryImport(LibraryName, EntryPoint = "simple_typst_buffer_free")]
    internal static partial void BufferFree(ref TypstBuffer buffer);
}
