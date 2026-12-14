namespace SimpleTypst.Pdf;

/// <summary>
/// Status codes returned by the native Typst PDF FFI layer.
/// </summary>
public enum TypstErrorCode
{
    Ok = 0,
    NullPointer = 1,
    InvalidUtf8 = 2,
    FontPath = 3,
    CompilationFailed = 4,
    PdfExportFailed = 5,
    InternalPanic = 6,
}
