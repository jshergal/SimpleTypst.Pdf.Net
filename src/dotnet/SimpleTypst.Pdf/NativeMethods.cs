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
