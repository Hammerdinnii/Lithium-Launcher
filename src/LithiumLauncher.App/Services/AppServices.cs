using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Status;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Core.Trust;

namespace LithiumLauncher.App.Services;

public sealed class AppServices
{
    private readonly ConfigStore _configStore;
    private volatile Redactor _redactor;

    public AppServices(
        AppPaths paths,
        ComponentManifest manifest,
        ServerDefaults defaults,
        HttpClient downloadClient,
        HttpClient statusClient)
    {
        Manifest = manifest;
        _configStore = new ConfigStore(paths, defaults);
        var loaded = _configStore.Load();
        Config = loaded.Config;
        StartupWarning = loaded.Warning;
        _redactor = CreateRedactor();
        Log = new FileLauncherLog(paths, () => _redactor);

        var store = new ComponentStore(downloadClient, paths);
        Components = new ComponentInspector(store);
        Setup = new SetupInspector(manifest, Components);
        Downloader = new DepotDownloaderRunner(manifest.Game, paths, Log);
        Pipeline = new InstallPipeline(manifest, store, Components, Setup, Downloader, paths, Log);
        Launcher = new GameLauncher(manifest, Setup, Log);
        Status = new LithiumStatusClient(statusClient);
        SupportBundles = new SupportBundleExporter(paths);
    }

    public event EventHandler? ConfigChanged;

    public bool IsPublicRelease { get; init; } = BuildInfo.IsPublicRelease;

    public ComponentManifest Manifest { get; }

    public LauncherConfig Config { get; private set; }

    public string? StartupWarning { get; }

    public ILauncherLog Log { get; }

    public ComponentInspector Components { get; }

    public SetupInspector Setup { get; }

    public DepotDownloaderRunner Downloader { get; }

    public InstallPipeline Pipeline { get; }

    public GameLauncher Launcher { get; }

    public LithiumStatusClient Status { get; }

    public SupportBundleExporter SupportBundles { get; }

    public static AppServices CreateDefault() => new(
        AppPaths.ForCurrentUser(),
        ComponentManifest.LoadEmbedded(),
        ServerDefaults.LoadEmbedded(),
        LauncherHttp.CreateDownloadClient(),
        LauncherHttp.CreateStatusClient());

    public void SaveConfig(LauncherConfig config)
    {
        Config = _configStore.Save(config);
        _redactor = CreateRedactor();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    private Redactor CreateRedactor() => new(RedactionContext.FromEnvironment(Config.Photon.Values()));
}
