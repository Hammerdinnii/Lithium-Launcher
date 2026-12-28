using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Status;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class PlayViewModel : ObservableObject
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly AppServices _services;
    private readonly Action _openSetup;
    private readonly Action _openSettings;
    private readonly CancellationTokenSource _polling = new();
    private SetupReport? _setup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel), nameof(StatusMessage), nameof(IsOnline), nameof(IsTroubled), nameof(PlayersText), nameof(PlayersCaption))]
    [NotifyPropertyChangedFor(nameof(HasChallenge), nameof(ChallengeTitle), nameof(ChallengeDescription), nameof(ChallengeReward), nameof(ChallengeEnds), nameof(ChallengeEmptyText))]
    private ServerStatus? _status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayLabel), nameof(PlayHint))]
    private bool _isReady;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayLabel), nameof(PlayHint))]
    private bool _isChecking = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayLabel), nameof(PlayHint))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayHint))]
    private string? _launchError;

    public PlayViewModel(AppServices services, Action openSetup, Action openSettings)
    {
        _services = services;
        _openSetup = openSetup;
        _openSettings = openSettings;
        services.ConfigChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsScreenMode));
            OnPropertyChanged(nameof(IsVrMode));
        };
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

    public string BuildLabel => $"Build {_services.Manifest.Game.Label}";

    public string PlayLabel => IsRunning ? "Playing" : IsReady || IsChecking ? "Play" : "Set up";

    public string PlayHint => LaunchError
        ?? (IsRunning ? "Rec Room is running."
            : IsChecking ? "Checking your files…"
            : IsReady ? "Files verified. Ready to go."
            : _setup?.FirstProblem?.Message ?? "Setup is needed before you can play.");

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
        ServerState.NotConfigured => "Add your server address in Settings to see the current challenge.",
        ServerState.Online => "No challenge is running this week.",
        _ => "The challenge appears here when the server is online."
    };

    public void ApplySetup(SetupReport report)
    {
        _setup = report;
        IsChecking = false;
        IsReady = report.IsReady;
        OnPropertyChanged(nameof(PlayHint));
        PlayCommand.NotifyCanExecuteChanged();
    }

    public async Task StartPollingAsync()
    {
        await RefreshStatusAsync();
        _ = PollAsync();
    }

    public void StopPolling() => _polling.Cancel();

    public async Task RefreshStatusAsync()
    {
        try
        {
            Status = await _services.Status.GetStatusAsync(_services.Config.ServerUrl, _polling.Token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        LaunchError = null;
        if (!IsReady)
        {
            _openSetup();
            return;
        }

        IsChecking = true;
        try
        {
            using var process = await _services.Launcher.StartAsync(_services.Config);
            IsChecking = false;
            IsRunning = true;
            PlayCommand.NotifyCanExecuteChanged();
            await process.WaitForExitAsync(_polling.Token);
            _services.Log.Info($"launch: game closed with code {process.ExitCode}");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _services.Log.Error("launch failed", exception);
            LaunchError = exception is LauncherException ? exception.Message : "The game could not be started. Run Verify & Repair and try again.";
        }
        finally
        {
            IsChecking = false;
            IsRunning = false;
            PlayCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private void OpenSettings() => _openSettings();

    private bool CanPlay() => !IsChecking && !IsRunning;

    private void SelectMode(bool selected, LaunchMode mode)
    {
        if (selected && _services.Config.LaunchMode != mode)
        {
            _services.SaveConfig(_services.Config with { LaunchMode = mode });
        }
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

    private static string DescribeEnd(TimeSpan remaining)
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
