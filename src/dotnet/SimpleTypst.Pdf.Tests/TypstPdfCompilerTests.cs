using System.Reflection;
using System.Text;
using System.Xml.Linq;
using iText.IO.Font;
using iText.IO.Source;
using iText.Kernel.Pdf;
using iText.Layout.Element;
using iText.Layout.Font;
using Xunit;

namespace SimpleTypst.Pdf.Tests;

public sealed class TypstPdfCompilerTests
{
    private static void AssertValidPdf(byte[] pdfBytes)
    {
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 100, $"Expected non-trivial PDF output, got {pdfBytes.Length} bytes.");

        string header = Encoding.ASCII.GetString(pdfBytes, 0, 7);
        Assert.Equal("%PDF-1.", header);

        int tailStart = Math.Max(0, pdfBytes.Length - 64);
        string tail = Encoding.ASCII.GetString(pdfBytes, tailStart, pdfBytes.Length - tailStart);
        Assert.Contains("%%EOF", tail);
    }

    [Fact]
    public void Compile_SimpleText_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();
        var source = "Hello from SimpleTypst.Pdf!"u8;

        byte[] pdf = compiler.Compile(source);

        AssertValidPdf(pdf);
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

        byte[] pdf = compiler.Compile(Encoding.UTF8.GetBytes(typstSource));

        AssertValidPdf(pdf);
    }

    [Fact]
    public void Compile_EmptySource_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();

        byte[] pdf = compiler.Compile([]);

        AssertValidPdf(pdf);
    }

    [Fact]
    public void Compile_ReadOnlySpanOverload_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler();
        ReadOnlySpan<byte> source = "Span compilation *works*!"u8;

        byte[] pdf = compiler.Compile(source);

        AssertValidPdf(pdf);
    }

    [Fact]
    public void Compile_SystemFontsOnly_ReturnsValidPdf()
    {
        using var compiler = new TypstPdfCompiler(new TypstPdfOptions
        {
            IncludeSystemFonts = true,
            IncludeEmbeddedFonts = false,
        });

        byte[] pdf = compiler.Compile("System fonts enabled."u8);

        AssertValidPdf(pdf);
    }

    [Fact]
    public void Compile_CustomFontFromFileAndDirectory_ReturnsValidPdf()
    {
        string? systemFontFile = FindSampleTrueTypeFont();
        if (systemFontFile is null)
        {
            // Environment has no preinstalled .ttf fonts to copy for an isolated filesystem font test.
            return;
        }

        string tempDir = Path.Combine(
            Path.GetTempPath(),
            $"SimpleTypstPdfTests_{Guid.NewGuid():N}");

        Directory.CreateDirectory(tempDir);

        try
        {
            string copiedFontPath = Path.Combine(tempDir, Path.GetFileName(systemFontFile));
            File.Copy(systemFontFile, copiedFontPath);

            byte[] source = "Text rendered using filesystem font."u8.ToArray();

            using (var fileCompiler = new TypstPdfCompiler(new TypstPdfOptions
                   {
                       IncludeSystemFonts = false,
                       IncludeEmbeddedFonts = false,
                       FontPaths = [copiedFontPath],
                   }))
            {
                AssertValidPdf(fileCompiler.Compile(source));
            }

            using (var dirCompiler = new TypstPdfCompiler(new TypstPdfOptions
                   {
                       IncludeSystemFonts = false,
                       IncludeEmbeddedFonts = false,
                       FontPaths = [tempDir],
                   }))
            {
                AssertValidPdf(dirCompiler.Compile(source));
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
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
        
        var result = fileCompiler.Compile(Encoding.UTF8.GetBytes(typstSource));
        AssertValidPdf(result);
        
        var fac = new RandomAccessSourceFactory();
        var pdfData = fac.CreateSource(result);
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
            
            string name = fontDict.Get(PdfName.BaseFont)?.ToString()?.Trim('/') ?? "Unknown";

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
    public void Compile_NullByteArray_ThrowsArgumentNullException()
    {
        using var compiler = new TypstPdfCompiler();

        Assert.Throws<ArgumentNullException>(() => compiler.Compile((byte[])null!));
    }

    [Fact]
    public void Compile_InvalidUtf8Bytes_ThrowsTypstCompilationException()
    {
        using var compiler = new TypstPdfCompiler();
        byte[] invalidUtf8 = [0xFF, 0xFE, 0xFD];

        var ex = Assert.Throws<TypstCompilationException>(() => compiler.Compile(invalidUtf8));

        Assert.Equal(TypstErrorCode.InvalidUtf8, ex.ErrorCode);
    }

    [Fact]
    public void Compile_InvalidTypstSyntax_ThrowsTypstCompilationException()
    {
        using var compiler = new TypstPdfCompiler();
        byte[] invalidTypst = [.. "#unknown_function_xyz()"u8];

        var ex = Assert.Throws<TypstCompilationException>(() => compiler.Compile(invalidTypst));

        Assert.Equal(TypstErrorCode.CompilationFailed, ex.ErrorCode);
        Assert.Contains("1:2", ex.Message);
    }

    [Fact]
    public void Compile_AfterDispose_ThrowsObjectDisposedException()
    {
        var compiler = new TypstPdfCompiler();
        compiler.Dispose();

        Assert.Throws<ObjectDisposedException>(() => compiler.Compile("hello"u8));
    }

    [Fact]
    public async Task Compile_ConcurrentCalls_AllProduceValidPdfs()
    {
        using var compiler = new TypstPdfCompiler();

        Task<byte[]>[] tasks = Enumerable.Range(0, 8)
            .Select(i => Task.Run(() =>
            {
                byte[] source = Encoding.UTF8.GetBytes($"*Document {i}* — #underline[Concurrent]");
                return compiler.Compile(source);
            }))
            .ToArray();

        byte[][] pdfs = await Task.WhenAll(tasks);

        foreach (byte[] pdf in pdfs)
        {
            AssertValidPdf(pdf);
        }
    }

    private static string? FindSampleTrueTypeFont()
    {
        string[] searchRoots =
        [
            "/usr/share/fonts",
            "/Library/Fonts",
            Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
        ];

        foreach (string root in searchRoots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                continue;
            }

            string? match = Directory
                .EnumerateFiles(root, "*.ttf", SearchOption.AllDirectories)
                .FirstOrDefault();

            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }
}