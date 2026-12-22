using System.Buffers;
using SimpleTypst.Pdf;

var pdf = new ArrayBufferWriter<byte>();
using (var compiler = new TypstPdfCompiler())
{
    compiler.Compile("= NuGet package smoke test"u8, pdf);
}

if (!pdf.WrittenSpan.StartsWith("%PDF-"u8))
    throw new InvalidOperationException("The NuGet consumer did not produce a valid PDF signature.");

Console.WriteLine("NuGet package consumer produced a PDF.");