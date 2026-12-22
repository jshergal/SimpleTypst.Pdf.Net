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
