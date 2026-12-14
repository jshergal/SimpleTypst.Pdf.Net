namespace SimpleTypst.Pdf;

/// <summary>
/// Configuration options for <see cref="TypstPdfCompiler"/>.
/// </summary>
public sealed class TypstPdfOptions
{
    /// <summary>
    /// Gets or sets whether to discover and load fonts installed on the host operating system.
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool IncludeSystemFonts { get; init; } = true;

    /// <summary>
    /// Gets or sets whether to include Typst's built-in embedded fonts
    /// (Libertinus Serif, New Computer Modern, DejaVu Sans Mono).
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool IncludeEmbeddedFonts { get; init; } = true;

    /// <summary>
    /// Gets or sets additional font file paths or font directory paths (scanned recursively)
    /// to load from the file system.
    /// </summary>
    public IReadOnlyList<string> FontPaths { get; init; } = [];
}
