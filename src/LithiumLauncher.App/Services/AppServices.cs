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
    private readonly RemoteConfigSource _remoteConfigs;
    private RemoteConfig? _remoteConfig;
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
        Overrides = loaded.Overrides;
        Config = _configStore.Resolve(Overrides, null);
        StartupWarning = loaded.Warning;
        _redactor = CreateRedactor();
        Log = new FileLauncherLog(paths, () => _redactor);
        _remoteConfigs = new RemoteConfigSource(statusClient, paths, Log);
        _remoteConfig = _remoteConfigs.LoadCached(Config.ServerUrl);
        ApplyConfig();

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

    public LauncherConfig Overrides { get; private set; }

    public LauncherConfig Config { get; private set; }

    public bool HasAskedServer { get; private set; }

    public bool CanConnect => ServerUrlPolicy.Evaluate(Config.ServerUrl).IsUsable && Config.Photon.IsComplete;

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

    public void SaveOverrides(LauncherConfig overrides)
    {
        var server = Config.ServerUrl;
        Overrides = _configStore.Save(overrides);
        Config = _configStore.Resolve(Overrides, _remoteConfig);
        if (Config.ServerUrl != server)
        {
            HasAskedServer = false;
            _remoteConfig = _remoteConfigs.LoadCached(Config.ServerUrl);
        }

        ApplyConfig();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshRemoteConfigAsync(CancellationToken cancellationToken = default)
    {
        var server = Config.ServerUrl;
        var fetched = await _remoteConfigs.FetchAsync(server, cancellationToken);
        if (Config.ServerUrl != server)
        {
            return;
        }

        HasAskedServer = true;
        if (fetched is null || fetched == _remoteConfig)
        {
            return;
        }

        _remoteConfig = fetched;
        Log.Info(fetched.ReadyForPlay ? "server config: ready for play" : "server config: not ready for play yet");
        ApplyConfig();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyConfig()
    {
        Config = _configStore.Resolve(Overrides, _remoteConfig);
        _redactor = CreateRedactor();
    }

    private Redactor CreateRedactor() => new(RedactionContext.FromEnvironment(Config.Photon.Values()));
}
