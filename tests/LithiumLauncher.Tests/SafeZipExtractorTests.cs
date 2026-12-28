using System.Text;
using LithiumLauncher.Core.Archives;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class SafeZipExtractorTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();

    private string Target => Path.Combine(_workspace.Root, "target");

    [Fact]
    public async Task NormalArchiveIsExtracted()
    {
        var files = await ExtractAsync(TestArchives.Zip(("winhttp.dll", "a"), ("BepInEx/core/BepInEx.Core.dll", "b"), ("BepInEx/plugins/", "")));

        Assert.Equal(["winhttp.dll", "BepInEx/core/BepInEx.Core.dll"], files);
        Assert.Equal("b", await File.ReadAllTextAsync(Path.Combine(Target, "BepInEx", "core", "BepInEx.Core.dll")));
    }

    [Theory]
    [InlineData("../escaped.txt")]
    [InlineData("..\\escaped.txt")]
    [InlineData("BepInEx/../../escaped.txt")]
    [InlineData("BepInEx\\..\\..\\escaped.txt")]
    [InlineData("/escaped.txt")]
    [InlineData("\\\\server\\share\\escaped.txt")]
    [InlineData("C:/escaped.txt")]
    [InlineData("C:\\escaped.txt")]
    [InlineData("./escaped.txt")]
    [InlineData("folder//escaped.txt")]
    [InlineData("file.txt:stream")]
    [InlineData("NUL.txt")]
    [InlineData("folder/com1")]
    [InlineData("trailing. ")]
    public async Task UnsafePathsAreRejectedBeforeAnythingIsWritten(string name)
    {
        var archive = TestArchives.Zip(("innocent.txt", "fine"), (name, "attack"));

        await Assert.ThrowsAsync<UnsafeArchiveException>(() => ExtractAsync(archive));

        Assert.False(Directory.Exists(Target));
        Assert.Empty(Directory.EnumerateFiles(_workspace.Root, "escaped*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task SymbolicLinkEntriesAreRejected()
    {
        var link = unchecked((int)(0xA1FFu << 16));
        var archive = TestArchives.Zip([("link", Encoding.UTF8.GetBytes("/etc"), link)]);

        await Assert.ThrowsAsync<UnsafeArchiveException>(() => ExtractAsync(archive));
    }

    [Fact]
    public async Task DuplicateNamesAreRejected()
    {
        await Assert.ThrowsAsync<UnsafeArchiveException>(() => ExtractAsync(TestArchives.Zip(("a.dll", "1"), ("A.DLL", "2"))));
    }

    [Fact]
    public async Task ExpansionLimitIsEnforced()
    {
        var archive = TestArchives.Zip(("large.bin", new string('x', 4096)));

        await Assert.ThrowsAsync<UnsafeArchiveException>(() => ExtractAsync(archive, new ZipExtractionLimits(10, 1024)));
    }

    [Fact]
    public async Task EntryLimitIsEnforced()
    {
        await Assert.ThrowsAsync<UnsafeArchiveException>(() => ExtractAsync(TestArchives.Zip(("a", "1"), ("b", "2")), new ZipExtractionLimits(1, 1024)));
    }

    [Fact]
    public async Task ExistingLinkInsideTheTargetIsNotFollowed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var outside = Path.Combine(_workspace.Root, "outside");
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(Target);
        Directory.CreateSymbolicLink(Path.Combine(Target, "BepInEx"), outside);

        await Assert.ThrowsAsync<UnsafeArchiveException>(() => ExtractAsync(TestArchives.Zip(("BepInEx/payload.dll", "x"))));

        Assert.Empty(Directory.GetFiles(outside));
    }

    public void Dispose() => _workspace.Dispose();

    private async Task<IReadOnlyList<string>> ExtractAsync(byte[] archive, ZipExtractionLimits? limits = null)
    {
        using var stream = new MemoryStream(archive);
        return await SafeZipExtractor.ExtractAsync(stream, Target, limits: limits);
    }
}
