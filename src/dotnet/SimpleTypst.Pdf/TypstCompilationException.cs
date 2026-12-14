namespace SimpleTypst.Pdf;

/// <summary>
/// Exception thrown when Typst engine initialization or PDF compilation fails.
/// </summary>
public sealed class TypstCompilationException : Exception
{
    public TypstErrorCode ErrorCode { get; }

    public TypstCompilationException(TypstErrorCode errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }
}
