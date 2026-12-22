# SimpleTypst.Pdf.Net
.NET bindings for Typst created to compile simple Typst documents to PDF directly from .NET

## NuGet package

The `SimpleTypst.Pdf` package targets .NET 10 and .NET 11 and includes the native Typst library for:

| Runtime identifier | Operating system and architecture |
| --- | --- |
| `osx-x64` | macOS x64 |
| `osx-arm64` | macOS ARM64 |
| `win-x64` | Windows x64 |
| `win-arm64` | Windows ARM64 |
| `linux-x64` | Linux x64 |
| `linux-arm64` | Linux ARM64 |

Compile a Typst document into PDF bytes:

```csharp
#package: SimpleTypst.Pdf@*

using System.Buffers;
using System.IO;
using SimpleTypst.Pdf;

var pdf = new ArrayBufferWriter<byte>();
using var compiler = new TypstPdfCompiler();
compiler.Compile("= Hello, Typst!"u8, pdf);
File.WriteAllBytes("document.pdf", pdf.WrittenSpan);
```

When publishing an application, specify its target runtime (for example, `dotnet publish -c Release -r linux-x64`) so NuGet selects the matching native library. Linux binaries are built on Ubuntu 22.04 and require glibc 2.35 or later.

## Building and publishing the NuGet package

Build the Rust library in release mode on a runner matching each target operating system and architecture:

```sh
cargo build --manifest-path src/native/Cargo.toml --release --locked
```

Stage each resulting release library in the following layout (the `artifacts` directory is ignored by Git):

| Runtime identifier | Release filename |
| --- | --- |
| `osx-x64` | `libsimple_typst_pdf.dylib` |
| `osx-arm64` | `libsimple_typst_pdf.dylib` |
| `win-x64` | `simple_typst_pdf.dll` |
| `win-arm64` | `simple_typst_pdf.dll` |
| `linux-x64` | `libsimple_typst_pdf.so` |
| `linux-arm64` | `libsimple_typst_pdf.so` |

For example, the Linux x64 binary goes at `artifacts/native/linux-x64/native/libsimple_typst_pdf.so`. All six native release files are required; `dotnet pack` fails if any is missing and does not package local debug build copies.

Once all six files are staged, create the package:

```sh
dotnet pack src/dotnet/SimpleTypst.Pdf/SimpleTypst.Pdf.csproj --configuration Release --output artifacts/packages
```

The CI workflow builds and tests the native library on each target, assembles one package, and runs an independent NuGet consumer on all six runtimes. To publish a release, push a tag matching `vX.X.X` (for example, `v1.2.3`). The release workflow validates the tag, publishes the versioned NuGet package, and creates a GitHub release with a native archive for each runtime. The package is published using trusted publishing with a short lived API key.
