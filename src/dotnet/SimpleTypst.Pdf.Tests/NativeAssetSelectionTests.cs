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

using System.Diagnostics;

namespace SimpleTypst.Pdf.Tests;

public sealed class NativeAssetSelectionTests
{
    private static readonly string HostLibraryName = OperatingSystem.IsWindows()
        ? "simple_typst_pdf.dll"
        : OperatingSystem.IsMacOS()
            ? "libsimple_typst_pdf.dylib"
            : "libsimple_typst_pdf.so";

    private static readonly string[] OtherLibraryNames =
    [
        "libsimple_typst_pdf.so",
        "simple_typst_pdf.dll",
        "libsimple_typst_pdf.dylib"
    ];

    [Fact]
    public void DebugConfiguration_EmptyDebugDirectoryFallsBackToReleaseLibrary()
    {
        using var project = new NativeProjectEvaluation();
        project.CreateTargetDirectory("debug");
        project.AddLibrary("release", HostLibraryName);

        AssertSelectedTarget(project, "Debug", "release");
    }

    [Fact]
    public void ConfigurationWithBothLibraries_PrefersMatchingConfiguration()
    {
        using var project = new NativeProjectEvaluation();
        project.AddLibrary("debug", HostLibraryName);
        project.AddLibrary("release", HostLibraryName);

        AssertSelectedTarget(project, "Debug", "debug");
        AssertSelectedTarget(project, "Release", "release");
    }

    [Fact]
    public void MissingPreferredLibrary_FallsBackToOtherConfiguration()
    {
        using var project = new NativeProjectEvaluation();
        project.AddLibrary("release", HostLibraryName);

        AssertSelectedTarget(project, "Debug", "release");

        File.Delete(project.LibraryPath("release", HostLibraryName));
        project.AddLibrary("debug", HostLibraryName);

        AssertSelectedTarget(project, "Release", "debug");
    }

    [Fact]
    public void NoHostLibrary_ReturnsNoNativeTargetDirectory()
    {
        using var project = new NativeProjectEvaluation();
        project.CreateTargetDirectory("debug");
        project.CreateTargetDirectory("release");

        Assert.Null(project.GetNativeTargetDirectory("Debug"));
    }

    [Fact]
    public void OtherPlatformLibraries_DoNotCountAsHostLibrary()
    {
        using var project = new NativeProjectEvaluation();
        project.CreateTargetDirectory("debug");
        project.CreateTargetDirectory("release");
        foreach (var libraryName in OtherLibraryNames.Where(name => name != HostLibraryName))
        {
            project.AddLibrary("debug", libraryName);
            project.AddLibrary("release", libraryName);
        }

        Assert.Null(project.GetNativeTargetDirectory("Debug"));

        project.AddLibrary("release", HostLibraryName);
        AssertSelectedTarget(project, "Debug", "release");
    }

    private static void AssertSelectedTarget(NativeProjectEvaluation project, string configuration, string target)
    {
        Assert.Equal(project.TargetDirectory(target), project.GetNativeTargetDirectory(configuration));
    }

    private sealed class NativeProjectEvaluation : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"SimpleTypst.Pdf.NativeAssetSelectionTests-{Guid.NewGuid():N}");

        public NativeProjectEvaluation()
        {
            var projectDirectory = Path.Combine(_root, "src", "dotnet", "SimpleTypst.Pdf");
            Directory.CreateDirectory(projectDirectory);
            File.Copy(GetProjectFilePath(), Path.Combine(projectDirectory, "SimpleTypst.Pdf.csproj"));
        }

        public string TargetDirectory(string target) =>
            Path.GetFullPath(Path.Combine(_root, "src", "native", "target", target));

        public string LibraryPath(string target, string libraryName) =>
            Path.Combine(TargetDirectory(target), libraryName);

        public void CreateTargetDirectory(string target) => Directory.CreateDirectory(TargetDirectory(target));

        public void AddLibrary(string target, string libraryName)
        {
            CreateTargetDirectory(target);
            File.WriteAllText(LibraryPath(target, libraryName), string.Empty);
        }

        public string? GetNativeTargetDirectory(string configuration)
        {
            var projectPath = Path.Combine(_root, "src", "dotnet", "SimpleTypst.Pdf", "SimpleTypst.Pdf.csproj");
            var startInfo = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add("msbuild");
            startInfo.ArgumentList.Add(projectPath);
            startInfo.ArgumentList.Add("-getProperty:_NativeTargetDir");
            startInfo.ArgumentList.Add($"-property:Configuration={configuration}");

            using var process = Process.Start(startInfo);
            Assert.NotNull(process);
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            Assert.True(process.ExitCode == 0, $"MSBuild evaluation failed: {error}");
            var targetDirectory = output.Trim();

            return string.IsNullOrEmpty(targetDirectory) ? null : Path.GetFullPath(targetDirectory);
        }

        public void Dispose()
        {
            Directory.Delete(_root, recursive: true);
        }

        private static string GetProjectFilePath() => Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "../../../../SimpleTypst.Pdf/SimpleTypst.Pdf.csproj"));
    }
}