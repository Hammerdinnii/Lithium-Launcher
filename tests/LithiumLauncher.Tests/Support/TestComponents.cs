using System.Text;
using FakeDepotDownloader;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.Tests.Support;

public static class TestComponents
{
    public const string PhotonRealtime = "11111111-aaaa-4bbb-8ccc-222222222222";
    public const string PhotonVoice = "33333333-aaaa-4bbb-8ccc-444444444444";
    public const string PhotonChat = "55555555-aaaa-4bbb-8ccc-666666666666";

    public static string FakeToolName => OperatingSystem.IsWindows() ? "FakeDepotDownloader.exe" : "FakeDepotDownloader";

    public static string FakeToolPath => Path.Combine(AppContext.BaseDirectory, FakeToolName);

    public static ComponentDescriptor Descriptor(string id, byte[] content, ComponentKind kind, string entryPoint) => new()
    {
        Id = id,
        DisplayName = id,
        Version = "1.0",
        Kind = kind,
        Url = new Uri($"https://downloads.test/{id}"),
        Sha256 = TestArchives.Sha256(content),
        SizeBytes = content.Length,
        EntryPoint = entryPoint,
        License = "MIT",
        Homepage = new Uri("https://downloads.test/")
    };

    public static byte[] DepotDownloaderArchive() => TestArchives.Zip(Directory
        .EnumerateFiles(AppContext.BaseDirectory, "FakeDepotDownloader*")
        .Select(path => (Path.GetFileName(path), File.ReadAllBytes(path), 0)));

    public static byte[] BepInExArchive() => TestArchives.Zip(
        ("winhttp.dll", "proxy"),
        ("doorstop_config.ini", "enabled = true"),
        ("BepInEx/core/BepInEx.Core.dll", "core"),
        ("dotnet/coreclr.dll", "runtime"));

    public static byte[] UnityLibrariesArchive() => TestArchives.Zip(("UnityEngine.CoreModule.dll", "unity"));

    public static byte[] RedirectorLibrary() => Encoding.UTF8.GetBytes("redirector");

    public static (ComponentManifest Manifest, StubHttpHandler Http) CreateCatalog()
    {
        var steam = DepotDownloaderArchive();
        var bepInEx = BepInExArchive();
        var redirector = RedirectorLibrary();
        var unity = UnityLibrariesArchive();
        var embedded = ComponentManifest.LoadEmbedded();
        var manifest = embedded with
        {
            Components =
            [
                Descriptor(ComponentManifest.DepotDownloaderId, steam, ComponentKind.Zip, FakeToolName),
                Descriptor(ComponentManifest.BepInExId, bepInEx, ComponentKind.Zip, "winhttp.dll"),
                Descriptor(ComponentManifest.RedirectorId, redirector, ComponentKind.File, "BepInEx/plugins/RecNetPlugin.dll") with
                {
                    ConfigFile = "BepInEx/config/net.rec.plugin.cfg"
                }
            ],
            UnityLibraries = new UnityLibraryCatalog
            {
                UrlTemplate = "https://unity.test/{VERSION}.zip",
                Pins = [new UnityLibraryPin(SyntheticGame.UnityVersion, TestArchives.Sha256(unity), unity.Length)]
            }
        };

        var http = new StubHttpHandler()
            .Bytes("https://downloads.test/depotdownloader", steam)
            .Bytes("https://downloads.test/bepinex", bepInEx)
            .Bytes("https://downloads.test/redirector", redirector)
            .Bytes($"https://unity.test/{SyntheticGame.UnityVersion}.zip", unity);
        return (manifest, http);
    }

    public static LauncherConfig Config(string installDirectory) => new()
    {
        InstallDirectory = installDirectory,
        ServerUrl = "https://play.lithium.test",
        LaunchMode = LaunchMode.Screen,
        Photon = new PhotonSettings { RealtimeAppId = PhotonRealtime, VoiceAppId = PhotonVoice, ChatAppId = PhotonChat }
    };
}
