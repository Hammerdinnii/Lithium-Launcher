using LithiumLauncher.Core.Launch;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class FirstLaunchTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();

    [Fact]
    public void FreshInstallIsAFirstLaunch() => Assert.True(FirstLaunch.IsPending(_workspace.GameDirectory));

    [Fact]
    public void HalfFinishedModFilesAreStillAFirstLaunch()
    {
        _workspace.Write("game/BepInEx/interop/Assembly-CSharp.dll", "half");
        _workspace.Write("game/BepInEx/interop/MethodXrefScanCache.db", "half");

        Assert.True(FirstLaunch.IsPending(_workspace.GameDirectory));
    }

    [Fact]
    public void FinishedModFilesEndTheFirstLaunchUntilTheyAreCleared()
    {
        _workspace.Write("game/BepInEx/interop/assembly-hash.txt", "0123456789abcdef0123456789abcdef");
        Assert.False(FirstLaunch.IsPending(_workspace.GameDirectory));

        Directory.Delete(Path.Combine(_workspace.GameDirectory, "BepInEx", "interop"), recursive: true);

        Assert.True(FirstLaunch.IsPending(_workspace.GameDirectory));
    }

    public void Dispose() => _workspace.Dispose();
}
