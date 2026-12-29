using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class SetupStepViewModel(int number, SetupStep step, string title) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCompleted), nameof(IsRunning), nameof(NeedsAttention), nameof(IsPending), nameof(ShowProgress), nameof(StateLabel))]
    private SetupState _state = SetupState.Pending;

    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate), nameof(ProgressValue), nameof(ProgressText))]
    private double? _fraction;

    public SetupStep Step { get; } = step;

    public string Number { get; } = number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string Title { get; } = title;

    public bool IsCompleted => State == SetupState.Completed;

    public bool IsRunning => State == SetupState.Running;

    public bool NeedsAttention => State == SetupState.NeedsAttention;

    public bool IsPending => State == SetupState.Pending;

    public bool ShowProgress => IsRunning;

    public bool IsIndeterminate => Fraction is null;

    public double ProgressValue => (Fraction ?? 0) * 100;

    public string ProgressText => Fraction is { } fraction
        ? $"{(fraction * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture)}%"
        : "";

    public string StateLabel => State switch
    {
        SetupState.Completed => "Done",
        SetupState.Running => "Working",
        SetupState.NeedsAttention => "Needs attention",
        _ => "Not started"
    };

    public void Apply(SetupState state, string message, double? fraction = null)
    {
        State = state;
        Message = message;
        Fraction = fraction;
    }
}

public sealed partial class SetupViewModel : ObservableObject
{
    private readonly AppServices _services;
    private CancellationTokenSource? _running;
    private int _inspections;
    private string? _checkedFolder;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RepairCommand), nameof(CancelCommand), nameof(ResetCommand), nameof(ConfirmResetCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private bool _isReady;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem), nameof(Summary), nameof(HasProblem))]
    private string? _failure;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem), nameof(Summary), nameof(HasProblem))]
    private string? _gameFileProblem;

    [ObservableProperty]
    private string? _technicalDetails;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissingFiles))]
    private string? _missingFiles;

    [ObservableProperty]
    private string? _resetNotice;

    [ObservableProperty]
    private bool _isConfirmingReset;

    [ObservableProperty]
    private string _resetFolder = "";

    [ObservableProperty]
    private InstallActivity _activity;

    [ObservableProperty]
    private double _overall;

    public SetupViewModel(AppServices services)
    {
        _services = services;
        Steps =
        [
            new SetupStepViewModel(1, SetupStep.GameFiles, $"Get build {services.Manifest.Game.Label} from Steam"),
            new SetupStepViewModel(2, SetupStep.BepInEx, "Install BepInEx 6"),
            new SetupStepViewModel(3, SetupStep.Redirector, "Install the redirector plugin"),
            new SetupStepViewModel(4, SetupStep.Configuration, "Connect to the LithiumRR server"),
            new SetupStepViewModel(5, SetupStep.Ready, "Ready to play")
        ];
    }

    public event EventHandler<SetupReport>? Inspected;

    public IReadOnlyList<SetupStepViewModel> Steps { get; }

    public SteamPromptViewModel SteamPrompt { get; } = new();

    public SetupReport? LastReport { get; private set; }

    public bool WasCancelled { get; private set; }

    public bool HasProblem => (Failure is not null && !WasCancelled) || GameFileProblem is not null;

    public string? Problem => GameFileProblem is null
        ? Failure
        : $"{Failure} {GameFileProblem} Run Verify & Repair Files on the Repair & Details page.".TrimStart();

    public string Summary => Problem
        ?? (IsReady
            ? "Everything is installed and verified."
            : "You do not need this page to play. It shows what the launcher installed and checked, and fixes files that are missing or damaged.");

    public bool HasMissingFiles => MissingFiles is not null;

    public Task InspectAsync() => IsBusy ? Task.CompletedTask : ReadReportAsync();

    public void ForgetFailure()
    {
        Failure = null;
        TechnicalDetails = null;
    }

    private async Task ReadReportAsync()
    {
        var inspection = ++_inspections;
        try
        {
            var config = _services.Config;
            var report = await Task.Run(() => SyncAndInspectAsync(config));
            if (inspection != _inspections)
            {
                return;
            }

            if (config.InstallDirectory != _checkedFolder)
            {
                GameFileProblem = null;
            }

            LastReport = report;
            foreach (var status in report.Steps)
            {
                Find(status.Step).Apply(status.State, status.Message);
            }

            if (GameFileProblem is not null && report.Get(SetupStep.GameFiles).State == SetupState.Completed)
            {
                Find(SetupStep.GameFiles).Apply(SetupState.NeedsAttention, GameFileProblem);
                Find(SetupStep.Ready).Apply(SetupState.NeedsAttention, "You can still play, but the game may not work correctly.");
            }

            MissingFiles = report.Quarantine?.Detail;
            if (report.IsReady && !IsReady && !IsBusy)
            {
                ForgetFailure();
            }

            IsReady = report.IsReady;

            Inspected?.Invoke(this, report);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("setup check failed", exception);
            WasCancelled = false;
            IsReady = false;
            Failure = "The install folder could not be read. Choose another folder in Settings.";
        }
    }

    private async Task<SetupReport> SyncAndInspectAsync(LauncherConfig config)
    {
        try
        {
            await _services.Launcher.SyncSettingsAsync(config);
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("server settings could not be written", exception);
        }

        return await _services.Setup.InspectAsync(config);
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => RunAsync(verifyEverything: false);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task RepairAsync() => RunAsync(verifyEverything: true);

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel()
    {
        _running?.Cancel();
        SteamPrompt.Close();
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Reset()
    {
        ResetFolder = _services.Config.InstallDirectory;
        ResetNotice = _services.GameFolder.FindRefusal(ResetFolder);
        IsConfirmingReset = ResetNotice is null;
    }

    [RelayCommand]
    private void CancelReset() => IsConfirmingReset = false;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task ConfirmResetAsync()
    {
        if (!IsConfirmingReset || ResetFolder != _services.Config.InstallDirectory)
        {
            IsConfirmingReset = false;
            return Task.CompletedTask;
        }

        IsConfirmingReset = false;
        return RunAsync(verifyEverything: false, folderToDelete: ResetFolder);
    }

    private bool CanStart() => !IsBusy;

    private async Task RunAsync(bool verifyEverything, string? folderToDelete = null)
    {
        ResetNotice = null;
        _inspections++;
        Failure = null;
        TechnicalDetails = null;
        _services.RecentLog.Clear();
        Activity = InstallActivity.Preparing;
        Overall = 0;
        IsBusy = true;
        foreach (var step in Steps)
        {
            step.Apply(SetupState.Pending, "Waiting");
        }

        try
        {
            if (folderToDelete is null || await DeleteGameFolderAsync(folderToDelete))
            {
                await RunPipelineAsync(verifyEverything);
            }

            await ReadReportAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<bool> DeleteGameFolderAsync(string folder)
    {
        try
        {
            var leftover = await Task.Run(() => _services.GameFolder.DeleteAsync(folder));
            GameFileProblem = null;
            ResetNotice = leftover is null ? null : $"Some old files could not be deleted. You can delete this folder yourself: {leftover}";
            return true;
        }
        catch (LauncherException exception)
        {
            ResetNotice = exception.Message;
            return false;
        }
    }

    private async Task RunPipelineAsync(bool verifyEverything)
    {
        _running = new CancellationTokenSource();
        try
        {
            var config = _services.Config;
            var token = _running.Token;
            var checksEverything = verifyEverything || GameFileProblem is not null;
            var progress = new Progress<InstallProgress>(Apply);
            var result = await Task.Run(() => _services.Pipeline.RunAsync(config, checksEverything, SteamPrompt, progress, token));
            WasCancelled = result.WasCancelled;
            _checkedFolder = config.InstallDirectory;
            GameFileProblem = result.GameFileProblem;
            TechnicalDetails = result.Succeeded || result.WasCancelled ? null : _services.RecentLog.ToString();
            Failure = result.Succeeded ? null : result.Message;
        }
        finally
        {
            _running.Dispose();
            _running = null;
            SteamPrompt.Close();
        }
    }

    private void Apply(InstallProgress update)
    {
        Find(update.Step).Apply(update.State, update.Message, update.Fraction);
        Activity = update.Activity;
        Overall = update.Overall;
    }

    private SetupStepViewModel Find(SetupStep step) => Steps.First(item => item.Step == step);
}
