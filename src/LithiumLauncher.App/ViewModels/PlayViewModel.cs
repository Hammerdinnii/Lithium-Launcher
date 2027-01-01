using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Platform;
using LithiumLauncher.Core.Status;
using LithiumLauncher.Core.Trust;
using LithiumLauncher.Core.Updates;

namespace LithiumLauncher.App.ViewModels;

public enum PlayStage
{
    Checking,
    Install,
    Installing,
    Waiting,
    Ready,
    Playing
}

public sealed partial class PlayViewModel : ObservableObject
{
    public const string FirstLaunchNote =
        "The first launch takes about 1 minute while the mod files are set up. Please leave the black console window open.";

    public const string UpdatingHint = "The launcher is updating itself. You can play again when it has restarted.";

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly AppServices _services;
    private readonly SetupViewModel _setup;
    private readonly Action _openDetails;
    private readonly CancellationTokenSource _polling = new();
    private SetupReport? _report;
    private string? _launchError;
    private bool _isLaunching;
    private bool _isRunning;
    private bool _isFirstLaunch;
    private bool _isPreparing;
    private IReadOnlyList<string> _skippedPlugins = [];
    private VrReadiness _vr;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel), nameof(StatusMessage), nameof(IsOnline), nameof(IsTroubled), nameof(PlayersText), nameof(PlayersCaption))]
    [NotifyPropertyChangedFor(nameof(HasChallenge), nameof(ChallengeTitle), nameof(ChallengeDescription), nameof(ChallengeReward), nameof(ChallengeEnds), nameof(ChallengeEmptyText))]
    private ServerStatus? _status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInstalling), nameof(IsReady))]
    private PlayStage _stage;

    [ObservableProperty]
    private string _primaryLabel = "";

    [ObservableProperty]
    private string _hint = "";

    [ObservableProperty]
    private bool _hasProblem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTechnicalDetails))]
    private string? _technicalDetails;

    [ObservableProperty]
    private bool _showModes;

    [ObservableProperty]
    private bool _showVrHint;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGameProblem), nameof(GameProblemTitle), nameof(GameProblemMessage), nameof(ShowFirstLaunchNote))]
    private GameProblem? _gameProblem;

    public PlayViewModel(AppServices services, SetupViewModel setup, SupportViewModel support, NoticesViewModel notices, LiveViewModel live, Action openDetails)
    {
        _services = services;
        _setup = setup;
        Support = support;
        Notices = notices;
        Live = live;
        _openDetails = openDetails;
        setup.Inspected += (_, report) =>
        {
            _report = report;
            Refresh();
        };
        setup.PropertyChanged += OnSetupChanged;
        notices.Updater.PropertyChanged += (_, arguments) =>
        {
            if (arguments.PropertyName == nameof(SelfUpdateViewModel.IsBusy))
            {
                setup.IsPaused = notices.Updater.IsBusy;
                Refresh();
            }
        };
        services.ConfigChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsScreenMode));
            OnPropertyChanged(nameof(IsVrMode));
            Refresh();
            _ = CheckVrAsync();
        };
        Refresh();
    }

    public bool IsScreenMode
    {
        get => _services.Config.LaunchMode == LaunchMode.Screen;
        set => SelectMode(value, LaunchMode.Screen);
    }

    public bool IsVrMode
    {
        get => _services.Config.LaunchMode == LaunchMode.VR;
        set => SelectMode(value, LaunchMode.VR);
    }

    public string? UpdateBlocker =>
        _setup.IsBusy ? "The game is being installed or repaired. Wait until that is done, then update the launcher."
        : _isLaunching || _isRunning ? LauncherSelfUpdater.GameRunning
        : null;

    public string BuildLabel => $"Build {_services.Manifest.Game.Label}";

    public SupportViewModel Support { get; }

    public NoticesViewModel Notices { get; }

    public LiveViewModel Live { get; }

    public string VrHint => _vr == VrReadiness.SteamVrMissing
        ? "SteamVR was not found on this PC. Rec Room needs it for every headset, also for a Meta Quest. Install it from Steam. You can still start in VR, or play on your screen."
        : "No VR software was found on this PC. Install SteamVR from Steam first. You can still start in VR, or play on your screen.";

    public bool HasGameProblem => GameProblem is not null;

    public string? GameProblemTitle => GameProblem?.Title;

    public string? GameProblemMessage => GameProblem?.Message;

    public bool IsInstalling => Stage == PlayStage.Installing;

    public bool IsReady => Stage == PlayStage.Ready;

    public bool ShowFirstLaunchNote => Stage == PlayStage.Playing && _isPreparing && !HasGameProblem;

    public bool HasTechnicalDetails => TechnicalDetails is not null;

    public double ProgressValue => _setup.Overall * 100;

    public string ProgressText => $"{ProgressValue.ToString("0", CultureInfo.InvariantCulture)}%";

    public string ActivityText => _setup.Activity switch
    {
        InstallActivity.SigningIn => "Waiting for you to sign in to Steam…",
        InstallActivity.DownloadingGame => "Downloading Rec Room from Steam…",
        InstallActivity.CheckingGame => "Checking the game files…",
        InstallActivity.AddingFiles => "Adding the LithiumRR files…",
        InstallActivity.Finishing => "Almost done…",
        _ => "Getting ready…"
    };

    public IAsyncRelayCommand InstallCommand => _setup.StartCommand;

    public IRelayCommand CancelCommand => _setup.CancelCommand;

    public string StatusLabel => Status?.State switch
    {
        null => "Checking",
        ServerState.Online => "Online",
        ServerState.Degraded => "Unstable",
        ServerState.Maintenance => "Maintenance",
        ServerState.NotConfigured => "No server set",
        _ => "Offline"
    };

    public string? StatusMessage => Status?.Message;

    public bool IsOnline => Status?.State == ServerState.Online;

    public bool IsTroubled => Status?.State is ServerState.Degraded or ServerState.Maintenance;

    public string PlayersText => Status?.PlayersOnline?.ToString("N0", CultureInfo.InvariantCulture) ?? "–";

    public string PlayersCaption => Status switch
    {
        { PlayersOnline: null } or null => "Player count unavailable",
        { PlayersMax: { } max } => $"players online of {max.ToString("N0", CultureInfo.InvariantCulture)}",
        { PlayersOnline: 1 } => "player online",
        _ => "players online"
    };

    public bool HasChallenge => Status?.WeeklyChallenge is not null;

    public string? ChallengeTitle => Status?.WeeklyChallenge?.Title;

    public string? ChallengeDescription => Status?.WeeklyChallenge?.Description;

    public string? ChallengeReward => Status?.WeeklyChallenge?.Reward is { } reward ? $"Reward: {reward}" : null;

    public string? ChallengeEnds => Status?.WeeklyChallenge?.EndsAt is { } ends ? DescribeEnd(ends - DateTimeOffset.UtcNow) : null;

    public string ChallengeEmptyText => Status?.State switch
    {
        ServerState.Online => "No challenge is running this week.",
        _ => "The challenge appears here when the server is online."
    };

    public async Task StartPollingAsync()
    {
        await RefreshStatusAsync();
        _ = PollAsync();
    }

    public void StopPolling()
    {
        _polling.Cancel();
        Notices.Updater.Stop();
    }

    public async Task RefreshStatusAsync()
    {
        try
        {
            var status = _services.Status.GetStatusAsync(_services.Config.ServerUrl, _polling.Token);
            await Task.WhenAll(
                status,
                _services.RefreshRemoteConfigAsync(_polling.Token),
                Live.RefreshAsync(_polling.Token),
                CheckVrAsync());
            Status = await status;
            Refresh();
        }
        catch (OperationCanceledException)
        {
        }
    }

    [RelayCommand(CanExecute = nameof(CanUsePrimary))]
    private Task PrimaryAsync() => Stage == PlayStage.Install ? InstallCommand.ExecuteAsync(null) : PlayAsync();

    [RelayCommand]
    private void OpenDetails() => _openDetails();

    [RelayCommand(CanExecute = nameof(CanRepairGame))]
    private Task RepairGameAsync()
    {
        DismissGameProblem();
        return _setup.RepairCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void DismissGameProblem()
    {
        GameProblem = null;
        Support.Clear();
    }

    private bool CanRepairGame() => !_isRunning && !_isLaunching && !_setup.IsBusy && !Notices.Updater.IsBusy;

    private bool CanUsePrimary() => Stage is PlayStage.Install or PlayStage.Ready && !Notices.Updater.IsBusy;

    private async Task PlayAsync()
    {
        _launchError = null;
        _setup.ForgetFailure();
        DismissGameProblem();
        _isLaunching = true;
        Refresh();
        try
        {
            var config = _services.Config;
            var plugins = _services.Plugins;
            using var session = await Task.Run(() => _services.Launcher.StartAsync(config, plugins));
            _skippedPlugins = session.SkippedPlugins;
            _isLaunching = false;
            _isRunning = true;
            _isFirstLaunch = _isPreparing = session.IsFirstLaunch;
            Refresh();
            await _services.WatchGameAsync(
                session,
                new Progress<GameProblem>(problem => GameProblem = problem),
                new Progress<TimeSpan>(_ => FinishFirstLaunch()),
                _polling.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            _services.Log.Error("launch failed", exception);
            _launchError = exception is LauncherException ? exception.Message : "The game could not be started. Open Repair & Details and run a repair.";
        }
        finally
        {
            _isLaunching = false;
            _isRunning = false;
            Refresh();
        }

        if (_launchError is not null || GameProblem is not null)
        {
            await _setup.InspectAsync();
        }
    }

    private void FinishFirstLaunch()
    {
        _isPreparing = false;
        Refresh();
    }

    private void OnSetupChanged(object? sender, PropertyChangedEventArgs arguments)
    {
        switch (arguments.PropertyName)
        {
            case nameof(SetupViewModel.Overall):
                OnPropertyChanged(nameof(ProgressValue));
                OnPropertyChanged(nameof(ProgressText));
                break;
            case nameof(SetupViewModel.Activity):
                OnPropertyChanged(nameof(ActivityText));
                break;
            case nameof(SetupViewModel.IsBusy):
                _launchError = null;
                GameProblem = _setup.IsBusy ? null : GameProblem;
                Refresh();
                break;
            case nameof(SetupViewModel.Problem):
                Refresh();
                break;
        }
    }

    private void Refresh()
    {
        Stage = FindStage();
        ShowModes = _report?.IsInstalled == true && Stage != PlayStage.Installing;
        ShowVrHint = ShowModes && IsVrMode && _vr is VrReadiness.SteamVrMissing or VrReadiness.NothingFound && Stage != PlayStage.Playing;
        PrimaryLabel = Stage switch
        {
            PlayStage.Install when _report?.Quarantine is not null => QuarantineReport.RepairLabel,
            PlayStage.Install => _report?.Install.IsValid == true ? "Finish install" : "Install LithiumRR",
            PlayStage.Checking when _report is null => "Checking…",
            PlayStage.Playing => "Playing",
            _ => "Play"
        };
        var failure = Stage is PlayStage.Install or PlayStage.Checking or PlayStage.Ready ? _setup.Problem : null;
        var problem = _launchError ?? failure ?? (Stage == PlayStage.Install ? _report?.Quarantine?.Summary : null);
        HasProblem = problem is not null && (problem != failure || _setup.HasProblem);
        TechnicalDetails = failure is null ? null : _setup.TechnicalDetails;
        Hint = Notices.Updater.IsBusy && Stage != PlayStage.Installing ? UpdatingHint : problem ?? DescribeStage();
        OnPropertyChanged(nameof(ShowFirstLaunchNote));
        PrimaryCommand.NotifyCanExecuteChanged();
        RepairGameCommand.NotifyCanExecuteChanged();
    }

    private PlayStage FindStage()
    {
        if (_setup.IsBusy)
        {
            return PlayStage.Installing;
        }

        if (_isRunning)
        {
            return PlayStage.Playing;
        }

        if (_isLaunching || _report is null)
        {
            return PlayStage.Checking;
        }

        if (!_report.IsInstalled)
        {
            return PlayStage.Install;
        }

        return _services.CanConnect ? PlayStage.Ready
            : _services.HasAskedServer ? PlayStage.Waiting
            : PlayStage.Checking;
    }

    private string DescribeStage() => Stage switch
    {
        PlayStage.Install => DescribeInstall(),
        PlayStage.Waiting => DescribeWaiting(),
        PlayStage.Ready => "Files verified. Ready to go.",
        PlayStage.Playing when _skippedPlugins.Count > 0 =>
            $"Rec Room is running without {string.Join(", ", _skippedPlugins)}, because the add-on could not be checked. The launcher tries again next time.",
        PlayStage.Playing when _isPreparing => "Rec Room is starting for the first time.",
        PlayStage.Playing when _isFirstLaunch => "Rec Room is running. Keep the black window open while you play.",
        PlayStage.Playing => "Rec Room is running.",
        PlayStage.Checking when _report?.IsInstalled == true && !_services.CanConnect => "Asking the server…",
        _ => "Checking your files…"
    };

    private string DescribeInstall()
    {
        var hint = _report!.Install.State switch
        {
            GameInstallState.NotInstalled => "Downloads the game with your own Steam account, then sets up everything for you.",
            GameInstallState.Valid => "The game is downloaded. A few LithiumRR files still need to be added or replaced.",
            _ => _report.Install.Summary
        };
        return _services.HasAskedServer && Status?.State == ServerState.Online && !_services.CanConnect
            ? $"{hint}\n{SetupInspector.MultiplayerPending} You can install now and play once it is ready."
            : hint;
    }

    private string DescribeWaiting()
    {
        if (!ServerUrlPolicy.Evaluate(_services.Config.ServerUrl).IsUsable)
        {
            return SetupInspector.ServerMissing;
        }

        return Status?.State == ServerState.Offline
            ? "The LithiumRR server cannot be reached right now. Play unlocks by itself when it is back."
            : $"{SetupInspector.MultiplayerPending} Play unlocks by itself as soon as it is ready.";
    }

    [RelayCommand]
    private void SwitchToScreen() => SelectMode(true, LaunchMode.Screen);

    private void SelectMode(bool selected, LaunchMode mode)
    {
        if (!selected || _services.Config.LaunchMode == mode)
        {
            return;
        }

        try
        {
            _services.SaveOverrides(_services.Overrides with { LaunchMode = mode });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("the play mode could not be saved", exception);
        }
    }

    private async Task CheckVrAsync()
    {
        _vr = IsVrMode ? await Task.Run(_services.VrRuntimes.Check) : VrReadiness.Unknown;
        OnPropertyChanged(nameof(VrHint));
        Refresh();
    }

    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(_polling.Token))
            {
                await RefreshStatusAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal static string DescribeEnd(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return "Ending now";
        }

        return remaining.TotalDays >= 1
            ? $"Ends in {remaining.Days} {(remaining.Days == 1 ? "day" : "days")}"
            : $"Ends in {Math.Max(1, (int)remaining.TotalHours)} h";
    }
}
