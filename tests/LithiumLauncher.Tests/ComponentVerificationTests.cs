using System.Text;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class ComponentVerificationTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();
    private readonly byte[] _content = Encoding.UTF8.GetBytes("trusted component");

    [Fact]
    public async Task MatchingHashIsAccepted()
    {
        var component = Component(_content);
        var store = Store(component, _content);

        await using var stream = await store.OpenAsync(component);
        using var reader = new StreamReader(stream);

        Assert.Equal("trusted component", await reader.ReadToEndAsync());
        Assert.True(File.Exists(store.GetCachePath(component)));
    }

    [Fact]
    public async Task TamperedDownloadIsRejectedAndLeavesNothingBehind()
    {
        var component = Component(_content);
        var store = Store(component, Encoding.UTF8.GetBytes("tampered componen!"[..17]));

        var error = await Assert.ThrowsAsync<ComponentIntegrityException>(() => store.OpenAsync(component));

        Assert.Equal(component.Sha256, error.Expected);
        Assert.NotEqual(error.Expected, error.Actual);
        Assert.Empty(Directory.GetFiles(_workspace.Paths.ComponentCache));
    }

    [Fact]
    public async Task OversizedDownloadIsRejectedAndLeavesNothingBehind()
    {
        var component = Component(_content);
        var store = Store(component, [.. _content, .. new byte[1024]]);

        await Assert.ThrowsAsync<LauncherException>(() => store.OpenAsync(component));

        Assert.Empty(Directory.GetFiles(_workspace.Paths.ComponentCache));
    }

    [Fact]
    public async Task TamperedCacheIsDiscardedAndDownloadedAgain()
    {
        var component = Component(_content);
        var http = new StubHttpHandler().Bytes(component.Url.ToString(), _content);
        var store = new ComponentStore(http.CreateClient(), _workspace.Paths);
        await (await store.OpenAsync(component)).DisposeAsync();
        await File.WriteAllTextAsync(store.GetCachePath(component), "tampered on disk");

        await (await store.OpenAsync(component)).DisposeAsync();

        Assert.Equal(2, http.Requests.Count);
        Assert.Equal(component.Sha256, await Sha256Hash.ComputeFileAsync(store.GetCachePath(component)));
    }

    [Fact]
    public async Task VerifiedCacheIsReusedWithoutDownloading()
    {
        var component = Component(_content);
        var http = new StubHttpHandler().Bytes(component.Url.ToString(), _content);
        var store = new ComponentStore(http.CreateClient(), _workspace.Paths);
        await (await store.OpenAsync(component)).DisposeAsync();
        await (await store.OpenAsync(component)).DisposeAsync();

        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task DownloadReportsCompleteProgress()
    {
        var component = Component(_content);
        var updates = new List<DownloadProgress>();
        await using var stream = await Store(component, _content).OpenAsync(component, new ListProgress(updates));

        Assert.Equal(1, updates[^1].Fraction);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("41c9e9f0")]
    [InlineData("zzc9e9f0df54b3ad02e67a11726756e5c73283bd7c2e1b04acfa5ae4c2ed3767")]
    public void MissingOrPlaceholderPinsAreNeverAccepted(string pin)
    {
        var component = Component(_content) with { Sha256 = pin };

        Assert.Throws<ComponentIntegrityException>(() => ComponentVerifier.Require(component, pin));
    }

    [Fact]
    public void EmbeddedManifestPinsTheAgreedGameAndComponents()
    {
        var manifest = ComponentManifest.LoadEmbedded();

        Assert.Equal(471710u, manifest.Game.AppId);
        Assert.Equal(471711u, manifest.Game.DepotId);
        Assert.Equal(6426603215211043630ul, manifest.Game.ManifestNumber);
        Assert.Equal("20230414", manifest.Game.Label);
        Assert.All(manifest.Components, component => Assert.True(Sha256Hash.IsPinned(component.Sha256)));
        Assert.All(manifest.Components, component => Assert.Equal("https", component.Url.Scheme));
    }

    [Theory]
    [InlineData("2019.4.40")]
    [InlineData("2020.3.33")]
    [InlineData("2021.3.23")]
    public void EmbeddedManifestPinsUnityLibraries(string unityVersion)
    {
        var catalog = ComponentManifest.LoadEmbedded().UnityLibraries;

        var component = catalog.Find(unityVersion);

        Assert.NotNull(component);
        Assert.Equal($"https://unity.bepinex.dev/libraries/{unityVersion}.zip", component.Url.AbsoluteUri);
        Assert.All(catalog.Pins, pin => Assert.True(Sha256Hash.IsPinned(pin.Sha256)));
        Assert.Equal(catalog.Pins.Count, catalog.Pins.Select(pin => pin.Version).Distinct().Count());
        Assert.Null(catalog.Find("1.2.3"));
    }

    [Fact]
    public void ManifestWithoutAPinIsRejected()
    {
        var json = ReadEmbeddedManifest().Replace(ComponentManifest.LoadEmbedded().BepInEx.Sha256, "", StringComparison.Ordinal);

        Assert.Throws<LauncherException>(() => ComponentManifest.Parse(json));
    }

    [Fact]
    public void ManifestWithPlainHttpIsRejected()
    {
        var json = ReadEmbeddedManifest().Replace("https://github.com/SteamRE/DepotDownloader/releases", "http://github.com/SteamRE/DepotDownloader/releases", StringComparison.Ordinal);

        Assert.Throws<LauncherException>(() => ComponentManifest.Parse(json));
    }

    public void Dispose() => _workspace.Dispose();

    private static string ReadEmbeddedManifest()
    {
        using var stream = typeof(ComponentManifest).Assembly.GetManifestResourceStream("components.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ComponentDescriptor Component(byte[] content) =>
        TestComponents.Descriptor("sample", content, ComponentKind.File, "sample.dll");

    private ComponentStore Store(ComponentDescriptor component, byte[] served) =>
        new(new StubHttpHandler().Bytes(component.Url.ToString(), served).CreateClient(), _workspace.Paths);

    private sealed class ListProgress(List<DownloadProgress> updates) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => updates.Add(value);
    }
}
