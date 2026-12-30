using System.Text.Json;
using LithiumLauncher.Core.Platform;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class VrRuntimeTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();
    private readonly StubRegistry _registry = new();

    [Fact]
    public void NothingIsFoundOnAPlainPc()
    {
        Assert.Empty(Detector.Find());
        Assert.Equal(VrReadiness.NothingFound, Detector.Check());
    }

    [Fact]
    public void NoOpinionWithoutARegistry()
    {
        _registry.IsAvailable = false;

        Assert.Equal(VrReadiness.Unknown, Detector.Check());
        Assert.Null(Detector.IsSteamVrInstalled());
    }

    [Theory]
    [InlineData(@"HKEY_CURRENT_USER\SOFTWARE\Khronos\OpenXR\1")]
    [InlineData(@"HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1")]
    public void ActiveOpenXrRuntimeCounts(string key)
    {
        _registry.Set(key, "ActiveRuntime", _workspace.Write("runtime/openxr.json", "{}"));

        Assert.Equal([VrRuntime.OpenXr], Detector.Find());
        Assert.Equal(VrReadiness.SteamVrMissing, Detector.Check());
        Assert.False(Detector.IsSteamVrInstalled());
    }

    [Fact]
    public void LeftoverOpenXrEntryDoesNotCount()
    {
        _registry.Set(@"HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1", "ActiveRuntime", Path.Combine(_workspace.Root, "removed.json"));

        Assert.Equal(VrReadiness.NothingFound, Detector.Check());
    }

    [Fact]
    public void SteamVrIsFoundThroughItsPathFile()
    {
        _workspace.Write("vr/bin/win64/vrserver.exe", "x");
        _workspace.Write("local/openvr/openvrpaths.vrpath", JsonSerializer.Serialize(new { runtime = new[] { Path.Combine(_workspace.Root, "vr") } }));

        Assert.Equal([VrRuntime.SteamVr], Detector.Find());
        Assert.Equal(VrReadiness.Ready, Detector.Check());
        Assert.True(Detector.IsSteamVrInstalled());
    }

    [Fact]
    public void ReplacementForSteamVrCounts()
    {
        _workspace.Write("other/bin/vrclient_x64.dll", "x");
        _workspace.Write("local/openvr/openvrpaths.vrpath", JsonSerializer.Serialize(new { runtime = new[] { Path.Combine(_workspace.Root, "other") } }));

        Assert.Equal(VrReadiness.Ready, Detector.Check());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"runtime":"text"}""")]
    [InlineData("""{"runtime":[1,null,""]}""")]
    public void DamagedSteamVrPathFileIsIgnored(string content)
    {
        _workspace.Write("local/openvr/openvrpaths.vrpath", content);

        Assert.Equal(VrReadiness.NothingFound, Detector.Check());
    }

    [Fact]
    public void SteamVrIsFoundInTheSteamLibrary()
    {
        _workspace.Write("steam/steamapps/common/SteamVR/bin/win64/vrserver.exe", "x");
        _registry.Set(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", Path.Combine(_workspace.Root, "steam"));

        Assert.Equal([VrRuntime.SteamVr], Detector.Find());
    }

    [Theory]
    [InlineData("programs/Oculus")]
    [InlineData("programs/Meta Horizon")]
    public void MetaSoftwareIsFoundInItsUsualFolder(string folder)
    {
        _workspace.Write($"{folder}/Support/oculus-runtime/OVRServer_x64.exe", "x");

        Assert.Equal([VrRuntime.MetaQuestLink], Detector.Find());
    }

    [Fact]
    public void MetaSoftwareIsFoundThroughTheRegistry()
    {
        _workspace.Write("elsewhere/Support/oculus-runtime/OVRServer_x64.exe", "x");
        _registry.Set(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Oculus VR, LLC\Oculus", "Base", Path.Combine(_workspace.Root, "elsewhere"));

        Assert.Equal([VrRuntime.MetaQuestLink], Detector.Find());
    }

    [Fact]
    public void MetaSoftwareIsFoundThroughItsEnvironmentVariable()
    {
        _workspace.Write("moved/Support/oculus-runtime/OVRServer_x64.exe", "x");
        var folders = new VrFolders("", "", "", Path.Combine(_workspace.Root, "moved"));

        Assert.Equal([VrRuntime.MetaQuestLink], new VrRuntimeDetector(_registry, folders).Find());
    }

    public void Dispose() => _workspace.Dispose();

    private VrRuntimeDetector Detector => new(_registry, new VrFolders(
        Path.Combine(_workspace.Root, "local"),
        Path.Combine(_workspace.Root, "programs"),
        Path.Combine(_workspace.Root, "programs-x86")));
}
