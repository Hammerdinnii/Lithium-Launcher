using LithiumGameplay;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Accounts;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Platform;
using LithiumLauncher.Core.Plugins;
using LithiumLauncher.Core.Status;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Core.Trust;
using LithiumLauncher.Core.Updates;

namespace LithiumLauncher.App.Services;

public sealed record PlatformServices
{
    public IStorageProbe Storage { get; init; } = new SystemStorageProbe();

    public IGameStarter Games { get; init; } = new SystemGameStarter();

    public IRegistryReader Registry { get; init; } = new SystemRegistryReader();

    public VrFolders VrFolders { get; init; } = VrFolders.ForCurrentUser();

    public GameWatchOptions GameWatch { get; init; } = new();

    public IShortcutWriter Shortcuts { get; init; } = new SystemShortcutWriter();

    public Func<bool> IsGameRunning { get; init; } = GameProcesses.IsGameRunning;

    public IUpdateProcesses UpdateProcesses { get; init; } = new SystemUpdateProcesses();

    public string? LauncherPath { get; init; } = Environment.ProcessPath;

    public string DesktopDirectory { get; init; } =
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolderOption.DoNotVerify);
}

public sealed class AppServices
{
    private readonly AppPaths _paths;
    private readonly ConfigStore _configStore;
    private readonly RemoteConfigSource _remoteConfigs;
    private readonly ServerDefaults _defaults;
    private readonly PlatformServices _platform;
    private readonly QuarantineDetector _quarantine;
    private readonly HttpClient _statusClient;
    private (string Server, GameplayConfigClient Client)? _gameplay;
    private RemoteConfig? _remoteConfig;
    private volatile Redactor _redactor;

    public AppServices(
        AppPaths paths,
        ComponentManifest manifest,
        ServerDefaults defaults,
        HttpClient downloadClient,
        HttpClient statusClient,
        PlatformServices? platform = null)
    {
        _paths = paths;
        _platform = platform ?? new PlatformServices();
        _defaults = defaults;
        _statusClient = statusClient;
        Manifest = manifest;
        _configStore = new ConfigStore(paths, defaults);
        var loaded = _configStore.Load();
        Overrides = loaded.Overrides;
        Config = _configStore.Resolve(Overrides, null);
        StartupWarning = loaded.Warning;
        _redactor = new Redactor(CreateRedactionContext());
        Log = new FileLauncherLog(paths, () => _redactor, RecentLog);
        _remoteConfigs = new RemoteConfigSource(statusClient, paths, Log);
        _remoteConfig = _remoteConfigs.LoadCached(Config.ServerUrl);
        ApplyConfig();

        var store = new ComponentStore(downloadClient, paths);
        Components = new ComponentInspector(store);
        _quarantine = new QuarantineDetector(manifest, store);
        Setup = new SetupInspector(manifest, Components, _quarantine);
        Downloader = new DepotDownloaderRunner(manifest.Game, paths, Log);
        Pipeline = new InstallPipeline(
            manifest,
            store,
            Components,
            Setup,
            Downloader,
            new InstallPreflight(manifest.Game, paths, _platform.Storage),
            _quarantine,
            paths,
            Log);
        Launcher = new GameLauncher(manifest, Setup, Log, _platform.Games, new PluginInstaller(statusClient, paths, Log));
        Watcher = new GameWatcher(Log, _platform.GameWatch);
        VrRuntimes = new VrRuntimeDetector(_platform.Registry, _platform.VrFolders);
        Status = new LithiumStatusClient(statusClient);
        SupportBundles = new SupportBundleExporter(paths);
        GameFolder = new GameFolderReset(manifest.Game, paths, Log, _platform.LauncherPath);
        DismissedNotices = new DismissedNotices(paths);
    }

    public event EventHandler? ConfigChanged;

    public bool IsPublicRelease { get; init; } = BuildInfo.IsPublicRelease;

    public string CurrentVersion { get; init; } = BuildInfo.Version;

    public UpdateArguments StartedWith { get; init; } = new();

    public Task UpdateCleanup { get; private set; } = Task.CompletedTask;

    public string? Announcement => _remoteConfig?.Announcement;

    public UpdateAdvice? Update => UpdateAdvice.Find(CurrentVersion, _remoteConfig?.LatestLauncherVersion, _remoteConfig?.MinLauncherVersion);

    public ServerPluginList Plugins =>
        Overrides.ServerUrl.Length == 0 && _remoteConfig is not null ? _remoteConfig.Plugins : ServerPluginList.Empty;

    public ComponentManifest Manifest { get; }

    public LauncherConfig Overrides { get; private set; }

    public LauncherConfig Config { get; private set; }

    public bool HasAskedServer { get; private set; }

    public bool CanConnect => ServerUrlPolicy.Evaluate(Config.ServerUrl).IsUsable && Config.Photon.IsComplete;

    public string? StartupWarning { get; }

    public ILauncherLog Log { get; }

    public LogTail RecentLog { get; } = new();

    public ComponentInspector Components { get; }

    public SetupInspector Setup { get; }

    public DepotDownloaderRunner Downloader { get; }

    public InstallPipeline Pipeline { get; }

    public GameLauncher Launcher { get; }

    public GameWatcher Watcher { get; }

    public GameSessionSummary? LastSession { get; private set; }

    public VrRuntimeDetector VrRuntimes { get; }

    public LithiumStatusClient Status { get; }

    public SupportBundleExporter SupportBundles { get; }

    public GameFolderReset GameFolder { get; }

    public DismissedNotices DismissedNotices { get; }

    public static AppServices CreateDefault(AppPaths? paths = null, UpdateArguments? startedWith = null) => new(
        paths ?? AppPaths.ForCurrentUser(),
        ComponentManifest.LoadEmbedded(),
        ServerDefaults.LoadEmbedded(),
        LauncherHttp.CreateDownloadClient(),
        LauncherHttp.CreateStatusClient())
    {
        StartedWith = startedWith ?? new UpdateArguments()
    };

    public void StartUpdateCleanup() =>
        UpdateCleanup = Task.Run(() => new UpdateCleanup(_paths, Log).RunAsync(_platform.LauncherPath, StartedWith.StagedPath));

    public Task UpdateLauncherAsync(string version, IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        var direct = Overrides.ServerUrl.Length == 0 && version == _remoteConfig?.LatestLauncherVersion ? _remoteConfig : null;
        var request = new UpdateRequest(version)
        {
            DownloadUrl = direct?.LauncherDownloadUrl,
            Sha256 = direct?.LauncherSha256,
            Server = direct is null ? null : ServerUrlPolicy.Evaluate(Config.ServerUrl).Address
        };
        var updater = new LauncherSelfUpdater(_statusClient, _paths, Log, new SelfUpdateOptions
        {
            LauncherPath = _platform.LauncherPath,
            CurrentVersion = CurrentVersion,
            IsGameRunning = _platform.IsGameRunning,
            Storage = _platform.Storage,
            Processes = _platform.UpdateProcesses
        });
        return Task.Run(() => updater.UpdateAsync(request, progress, cancellationToken), cancellationToken);
    }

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
        if (fetched.Plugins.Rejected > 0)
        {
            Log.Warn($"server config: {fetched.Plugins.Rejected} plugin entries were ignored because they break the plugin rules");
        }

        ApplyConfig();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<AccountResult> CreateAccountAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        var result = await new AccountClient(_statusClient).CreateAsync(Config.ServerUrl, username, password, cancellationToken);
        Log.Info($"create account: {result.Outcome}");
        return result;
    }

    public async Task<GameplayConfig?> GetGameplayConfigAsync(CancellationToken cancellationToken = default)
    {
        var server = Config.ServerUrl;
        if (ServerUrlPolicy.Evaluate(server).Address is not { } address)
        {
            return null;
        }

        if (_gameplay?.Server != server)
        {
            _gameplay = (server, new GameplayConfigClient(_statusClient, address));
        }

        var client = _gameplay.Value.Client;
        var refresh = await client.RefreshAsync(cancellationToken);
        return refresh == ConfigRefresh.Unavailable || Config.ServerUrl != server ? null : client.Current;
    }

    public async Task<GameSessionSummary> WatchGameAsync(
        GameSession session,
        IProgress<GameProblem> problems,
        IProgress<TimeSpan>? firstLaunchPrepared = null,
        CancellationToken cancellationToken = default)
    {
        LastSession = null;
        var server = Config.ServerUrl;
        var checks = new GameChecks
        {
            FindMissingFiles = token => _quarantine.DetectAsync(session.InstallDirectory, token),
            IsServerReachable = async token => (await Status.GetStatusAsync(server, token)).State switch
            {
                ServerState.Offline => false,
                ServerState.NotConfigured => null,
                _ => true
            },
            IsSteamVrInstalled = VrRuntimes.IsSteamVrInstalled
        };
        return LastSession = await Watcher.WatchAsync(session, checks, problems, firstLaunchPrepared, cancellationToken);
    }

    public Task<SupportBundle> ExportSupportBundleAsync(SetupReport? setup)
    {
        var privacy = CreateRedactionContext() with { SteamNames = SteamNames.Find(_platform.Registry) };
        var request = new SupportBundleRequest(Config, privacy) { Setup = setup, LastSession = LastSession };
        return Task.Run(() => SupportBundles.ExportAsync(request, _platform.DesktopDirectory));
    }

    public void CreateDesktopShortcut()
    {
        var launcher = _platform.LauncherPath ?? throw new LauncherException("The launcher could not find its own file.");
        Directory.CreateDirectory(_platform.DesktopDirectory);
        _platform.Shortcuts.Write(Path.Combine(_platform.DesktopDirectory, "LithiumRR Launcher.lnk"), launcher, "Play Rec Room on LithiumRR");
    }

    private void ApplyConfig()
    {
        Config = _configStore.Resolve(Overrides, _remoteConfig);
        _redactor = new Redactor(CreateRedactionContext());
    }

    private RedactionContext CreateRedactionContext()
    {
        PhotonSettings?[] photon = [Config.Photon, Overrides.Photon, _remoteConfig?.Photon, _defaults.Photon];
        return RedactionContext.FromEnvironment(
            photon.OfType<PhotonSettings>().SelectMany(settings => settings.Values()),
            [Config.ServerUrl, _defaults.ServerUrl]);
    }
}
