using FakeDepotDownloader;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class GameFolderResetTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly string _neighbor;

    public GameFolderResetTests() => _neighbor = _workspace.Write("LithiumRR-game/keep.txt", "not ours");

    private string Default => _workspace.Paths.DefaultInstallDirectory;

    [Fact]
    public void ManagedFolderIsDeletedAndNothingElse()
    {
        SyntheticGame.Write(Default);
        var readOnly = _workspace.Write("app/Game/BepInEx/config/locked.cfg", "x");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        var settings = _workspace.Write("app/launcher-config.json", "{}");
        var similar = _workspace.Write("app/Game2/file.txt", "x");

        Assert.Null(Reset().Delete(Default));

        Assert.False(Directory.Exists(Default));
        Assert.True(File.Exists(settings));
        Assert.True(File.Exists(similar));
        Assert.True(File.Exists(_neighbor));
        Assert.Empty(Directory.GetDirectories(_workspace.Paths.Root, "*removing*"));
    }

    [Fact]
    public void FolderCreatedByTheLauncherCanBeDeleted()
    {
        InstallReceipt.ClaimNewFolder(_workspace.GameDirectory);
        SyntheticGame.Write(_workspace.GameDirectory);

        Assert.Null(Reset().Delete(_workspace.GameDirectory));

        Assert.False(Directory.Exists(_workspace.GameDirectory));
        Assert.True(File.Exists(_neighbor));
    }

    [Fact]
    public void ExistingGameFolderIsNeverDeleted()
    {
        var folder = Path.Combine(_workspace.Root, "LithiumRR-game");
        SyntheticGame.Write(folder);
        InstallReceipt.RecordFiles(folder, ["winhttp.dll"]);

        AssertRefused(folder, GameFolderReset.NotOurs);
        Assert.True(File.Exists(_neighbor));
    }

    [Fact]
    public void CopiedReceiptDoesNotGiveAwayAnotherFolder()
    {
        InstallReceipt.ClaimNewFolder(_workspace.GameDirectory);
        var other = Path.GetDirectoryName(_neighbor)!;
        File.Copy(InstallReceipt.GetPath(_workspace.GameDirectory), InstallReceipt.GetPath(other));

        AssertRefused(other, GameFolderReset.NotOurs);
    }

    [Fact]
    public void FoldersAroundTheLauncherAreRefusedEvenWithAReceipt()
    {
        foreach (var folder in new[] { _workspace.Root, _workspace.Paths.Root, _workspace.Paths.LogsDirectory, Path.Combine(_workspace.Root, "tool") })
        {
            Directory.CreateDirectory(folder);
            WriteReceipt(folder);

            AssertRefused(folder, "personal files or the launcher itself");
        }
    }

    [Fact]
    public void PersonalAndSystemFoldersAreRefused()
    {
        string?[] folders =
        [
            null,
            "",
            "Game",
            @"\\?\C:\Windows",
            @"\\.\C:\Games",
            Path.GetPathRoot(_workspace.Root),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
            Path.Combine(_workspace.Root, "steamapps", "common", "RecRoom")
        ];

        Assert.All(folders, folder => Assert.NotNull(Reset().FindRefusal(folder!)));
    }

    [Fact]
    public void RoundaboutPathsAreResolvedFirst()
    {
        SyntheticGame.Write(Default);

        AssertRefused(Path.Combine(Default, "..", "..", "LithiumRR-game"), GameFolderReset.NotOurs);
        Assert.Null(Reset().FindRefusal(Path.Combine(Default, "..", "Game") + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void MissingFolderIsReported() => AssertRefused(Default, "no game files");

    [Fact]
    public void LinkedInstallFolderIsRefused()
    {
        if (!TryLink(Default, Path.GetDirectoryName(_neighbor)!))
        {
            return;
        }

        AssertRefused(Default, "link to another folder");
        Assert.True(File.Exists(_neighbor));
    }

    [Fact]
    public void LinksInsideTheFolderAreRemovedWithoutTheirTargets()
    {
        SyntheticGame.Write(Default);
        if (!TryLink(Path.Combine(Default, "link"), Path.GetDirectoryName(_neighbor)!))
        {
            return;
        }

        File.SetAttributes(_neighbor, FileAttributes.ReadOnly);
        Assert.Null(Reset().Delete(Default));

        Assert.False(Directory.Exists(Default));
        Assert.Equal("not ours", File.ReadAllText(_neighbor));
        Assert.True(File.GetAttributes(_neighbor).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(_neighbor, FileAttributes.Normal);
    }

    [Fact]
    public void OpenFileLeavesTheWholeFolderUntouched()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        SyntheticGame.Write(Default);
        var before = Directory.GetFiles(Default, "*", SearchOption.AllDirectories).Length;
        using (new FileStream(_workspace.Write("app/Game/open.txt", "x"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var exception = Assert.Throws<LauncherException>(() => Reset().Delete(Default));
            Assert.Contains("Nothing was deleted", exception.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before + 1, Directory.GetFiles(Default, "*", SearchOption.AllDirectories).Length);
    }

    public void Dispose() => _workspace.Dispose();

    private static void WriteReceipt(string folder) => File.WriteAllText(
        InstallReceipt.GetPath(folder),
        System.Text.Json.JsonSerializer.Serialize(new { directory = folder, createdByLauncher = true, files = Array.Empty<string>() }));

    private static bool TryLink(string link, string target)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (OperatingSystem.IsWindows() && exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private GameFolderReset Reset() => new(
        TestComponents.CreateCatalog().Manifest.Game,
        _workspace.Paths,
        _log,
        Path.Combine(_workspace.Root, "tool", "LithiumRR-Launcher.exe"));

    private void AssertRefused(string folder, string reason)
    {
        var refusal = Reset().FindRefusal(folder);
        Assert.NotNull(refusal);
        Assert.Contains(reason, refusal, StringComparison.Ordinal);
        Assert.Throws<LauncherException>(() => Reset().Delete(folder));
    }
}
