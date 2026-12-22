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

using System.Reflection;
using iText.IO.Font;
using iText.IO.Source;
using iText.Kernel.Pdf;

namespace SimpleTypst.Pdf.Tests;

public sealed class TypstPdfCompilerTests
{
    private static ReadOnlySpan<byte> PdfSignature => "%PDF-1."u8;

    private readonly ArrayBufferWriter<byte> _destination = new();

    private static void AssertValidPdf(ReadOnlySpan<byte> pdfBytes)
    {
        Assert.False(pdfBytes.IsEmpty);
        Assert.True(pdfBytes.Length > 100, $"Expected non-trivial PDF output, got {pdfBytes.Length} bytes.");

        //Assert.Equal("%PDF-1.", header);
        Assert.Equal(PdfSignature, pdfBytes[..PdfSignature.Length]);

        var tail = Encoding.ASCII.GetString(pdfBytes[^64..]);
        Assert.Contains("%%EOF", tail);
    }

    [Fact]
    public void Compile_SimpleText_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();
        var source = "Hello from SimpleTypst.Pdf!"u8;

        compiler.Compile(source, _destination);

        AssertValidPdf(_destination.WrittenSpan);
    }

    [Fact]
    public void Compile_AllSupportedTypstElements_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();
        const string typstSource = """
                                   #set page(
                                     paper: "a4",
                                     header: [
                                       #text(size: 9pt, fill: rgb("#4b5563"))[Invoice Header — SimpleTypst]
                                       #line(length: 100%, stroke: 0.5pt + gray)
                                     ],
                                     footer: [
                                       #line(length: 100%, stroke: 0.5pt + gray)
                                       #context [
                                         Page #counter(page).display() of #counter(page).final().first()
                                       ]
                                     ],
                                   )

                                   #text(size: 16pt, weight: "bold", fill: rgb("#111827"))[Summary Report]

                                   #line(length: 100%, stroke: 1.5pt + rgb("#2563eb"))

                                   Normal text, *bold markup*, #text(weight: "bold")[explicit bold], and #underline[underlined text].

                                   Colors: #text(fill: red)[Red], #text(fill: rgb("#16a34a"))[Green], #text(fill: blue)[Blue].

                                   #grid(
                                     columns: (1fr, 1fr, 1fr),
                                     gutter: 8pt,
                                     [*Item*], [#underline[Status]], [#text(fill: rgb("#dc2626"))[Amount]],
                                     [Widget A], [Shipped], [€49.99],
                                     [Widget B], [Pending], [€120.00],
                                   )

                                   #pagebreak()

                                   UTF-8 page 2: café, naïve, résumé — © 2026
                                   """;

        compiler.Compile(Encoding.UTF8.GetBytes(typstSource), _destination);

        AssertValidPdf(_destination.WrittenSpan);
    }

    [Fact]
    public void Compile_EmptySource_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();

        compiler.Compile([], _destination);

        AssertValidPdf(_destination.WrittenSpan);
    }

    [Fact]
    public void Compile_ReadOnlySpan_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();
        ReadOnlySpan<byte> source = "Span compilation *works*!"u8;

        compiler.Compile(source, _destination);

        AssertValidPdf(_destination.WrittenSpan);
    }

    [Fact]
    public void Compile_SystemFontsOnly_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler(new TypstPdfOptions
        {
            IncludeSystemFonts = true,
            IncludeEmbeddedFonts = false,
        });

        compiler.Compile("System fonts enabled."u8, _destination);

        AssertValidPdf(_destination.WrittenSpan);
    }

    [Fact]
    public void Compile_CustomFonts_ReturnsValidPdfContainingFonts()
    {
        const string typstSource =
            """
            #set page(
              paper: "a4",
            )

            #text(size: 11pt, font: "Alegreya")[This is line 1]

            #text(size: 11pt, font: "Alegreya", style: "italic")[This is line 2]

            #text(size: 11pt, font: "Inter")[This is line 3]

            #text(size: 11pt, font: "Inter", style: "italic")[This is line 4]

            #text(size: 11pt, font: "Bad Script")[This is line 5]

            """;

        var basePath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
        var fontsPath = Path.Combine(basePath, "Fonts");
        var fonts = Directory.EnumerateFiles(fontsPath, "*.ttf").ToList();

        // Get PS names from the font files
        var expectedNames = new List<string>();
        foreach (var file in fonts)
        {
            var fp = FontProgramFactory.CreateFont(file);
            var fn = fp.GetFontNames();
            var psName = fn.GetFontName();
            expectedNames.Add(psName);
        }

        using var fileCompiler = new TypstPdfCompiler(new TypstPdfOptions()
        {
            FontPaths = fonts,
            IncludeSystemFonts = false,
            IncludeEmbeddedFonts = false,
        });

        fileCompiler.Compile(Encoding.UTF8.GetBytes(typstSource), _destination);
        var result = _destination.WrittenSpan;
        AssertValidPdf(result);

        var fac = new RandomAccessSourceFactory();
        var pdfData = fac.CreateSource([.. result]);
        var reader = new PdfReader(pdfData, new ReaderProperties());
        var document = new PdfDocument(reader);
        var page = document.GetPage(1);
        var resources = page.GetResources();
        Assert.NotNull(resources);

        var documentFonts = resources.GetResource(PdfName.Font);
        Assert.NotNull(documentFonts);

        var foundFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in documentFonts.KeySet())
        {
            var fontDict = documentFonts.GetAsDictionary(key);
            Assert.NotNull(fontDict);

            var name = fontDict.Get(PdfName.BaseFont)?.ToString()?.Trim('/') ?? "Unknown";

            // Strip subset prefix (e.g. "ABC123+ArialMT" → "ArialMT")
            if (name.Length > 7 && name[6] == '+')
                name = name[7..];

            foundFonts.Add(name);
        }

        foreach (var name in expectedNames)
        {
            Assert.Contains(name, foundFonts);
        }
    }

    [Fact]
    public void Constructor_NonExistentFontPath_ThrowsTypstCompilationException()
    {
        var ex = Assert.Throws<TypstCompilationException>(() =>
            new TypstPdfCompiler(new TypstPdfOptions
            {
                IncludeSystemFonts = false,
                IncludeEmbeddedFonts = false,
                FontPaths = ["/nonexistent/font/path/12345"],
            }));

        Assert.Equal(TypstErrorCode.FontPath, ex.ErrorCode);
    }

    [Fact]
    public void Constructor_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new TypstPdfCompiler(null!));
    }

    [Fact]
    public void Constructor_WhitespaceFontPath_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            new TypstPdfCompiler(new TypstPdfOptions
            {
                FontPaths = ["   "],
            }));
    }

    [Fact]
    public void Compile_InvalidUtf8Bytes_ThrowsTypstCompilationException()
    {
        using var compiler = new TypstPdfCompiler();
        byte[] invalidUtf8 = [0xFF, 0xFE, 0xFD];

        var ex = Assert.Throws<TypstCompilationException>(() => compiler.Compile(invalidUtf8, _destination));

        Assert.Equal(TypstErrorCode.InvalidUtf8, ex.ErrorCode);
        Assert.Equal(0, _destination.WrittenCount);
    }

    [Fact]
    public void Compile_InvalidTypstSyntax_ThrowsTypstCompilationException()
    {
        using var compiler = new TypstPdfCompiler();
        byte[] invalidTypst = [.. "#unknown_function_xyz()"u8];

        var ex = Assert.Throws<TypstCompilationException>(() => compiler.Compile(invalidTypst, _destination));

        Assert.Equal(TypstErrorCode.CompilationFailed, ex.ErrorCode);
        Assert.Contains("1:2", ex.Message);
        Assert.Equal(0, _destination.WrittenCount);
    }

    [Fact]
    public void Compile_AfterDispose_ThrowsObjectDisposedException()
    {
        var compiler = new TypstPdfCompiler();
        compiler.Dispose();

        Assert.Throws<ObjectDisposedException>(() => compiler.Compile("hello"u8, _destination));
        Assert.Equal(0, _destination.WrittenCount);
    }

    [Fact]
    public async Task Compile_ConcurrentCalls_AllProduceValidPdfs()
    {
        // ReSharper disable AccessToDisposedClosure
        using var compiler = new TypstPdfCompiler();
        using var locker = new ManualResetEvent(false);

        Task<byte[]>[] tasks =
        [
            .. Enumerable.Range(0, 8)
                .Select(i => Task.Run(() =>
                {
                    locker.WaitOne();

                    var dest = new ArrayBufferWriter<byte>();
                    var source = Encoding.UTF8.GetBytes($"*Document {i}* — #underline[Concurrent]");

                    compiler.Compile(source, dest);

                    return dest.WrittenSpan.ToArray();
                }))
        ];

        locker.Set();
        var pdfs = await Task.WhenAll(tasks);

        foreach (var pdf in pdfs)
        {
            AssertValidPdf(pdf);
        }
        // ReSharper restore AccessToDisposedClosure
    }
}