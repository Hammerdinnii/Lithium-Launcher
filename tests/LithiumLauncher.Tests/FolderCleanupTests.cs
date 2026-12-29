using LithiumLauncher.Core;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class FolderCleanupTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();

    [Fact]
    public async Task FolderIsDeletedWithEverythingInside()
    {
        _workspace.Write("old/inside/file.txt", "x");
        var folder = Path.Combine(_workspace.Root, "old");

        Assert.Null(await FolderCleanup.TryDeleteAsync(folder));
        Assert.False(Directory.Exists(folder));
        Assert.Null(await FolderCleanup.TryDeleteAsync(folder));
    }

    [Fact]
    public async Task FileThatIsBusyForAMomentIsDeletedAnyway()
    {
        var file = _workspace.Write("old/busy.dll", "x");
        var folder = Path.GetDirectoryName(file)!;
        Task<Exception?> cleanup;
        await using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            cleanup = FolderCleanup.TryDeleteAsync(folder);
            await Task.Delay(400);
        }

        Assert.Null(await cleanup);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task FileThatStaysBusyIsReported()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var file = _workspace.Write("old/busy.dll", "x");
        await using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.IsType<IOException>(await FolderCleanup.TryDeleteAsync(Path.GetDirectoryName(file)!), exactMatch: false);
        }

        Assert.True(File.Exists(file));
    }

    public void Dispose() => _workspace.Dispose();
}
