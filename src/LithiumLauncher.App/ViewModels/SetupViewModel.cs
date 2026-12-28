using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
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

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RepairCommand), nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private bool _isReady;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private string? _failure;

    public SetupViewModel(AppServices services)
    {
        _services = services;
        Steps =
        [
            new SetupStepViewModel(1, SetupStep.GameFiles, $"Get build {services.Manifest.Game.Label} from Steam"),
            new SetupStepViewModel(2, SetupStep.BepInEx, "Install BepInEx 6"),
            new SetupStepViewModel(3, SetupStep.Redirector, "Install the redirector plugin"),
            new SetupStepViewModel(4, SetupStep.Configuration, "Write your LithiumRR settings"),
            new SetupStepViewModel(5, SetupStep.Ready, "Ready to play")
        ];
    }

    public event EventHandler<SetupReport>? Inspected;

    public IReadOnlyList<SetupStepViewModel> Steps { get; }

    public SteamPromptViewModel SteamPrompt { get; } = new();

    public SetupReport? LastReport { get; private set; }

    public string Summary => Failure
        ?? (IsReady
            ? "Everything is installed and verified."
            : "The launcher downloads the game with your own Steam account, then checks every added file before using it.");

    public async Task InspectAsync()
    {
        if (IsBusy)
        {
            return;
        }

        try
        {
            var config = _services.Config;
            var report = await Task.Run(() => _services.Setup.InspectAsync(config));
            if (IsBusy)
            {
                return;
            }

            LastReport = report;
            foreach (var status in report.Steps)
            {
                Find(status.Step).Apply(status.State, status.Message);
            }

            IsReady = report.IsReady;
            Inspected?.Invoke(this, report);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("setup check failed", exception);
            Failure = "The install folder could not be read. Choose another folder in Settings.";
        }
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

    private bool CanStart() => !IsBusy;

    private async Task RunAsync(bool verifyEverything)
    {
        IsBusy = true;
        Failure = null;
        foreach (var step in Steps)
        {
            step.Apply(SetupState.Pending, "Waiting");
        }

        _running = new CancellationTokenSource();
        try
        {
            var config = _services.Config;
            var token = _running.Token;
            var progress = new Progress<InstallProgress>(update => Find(update.Step).Apply(update.State, update.Message, update.Fraction));
            var result = await Task.Run(() => _services.Pipeline.RunAsync(config, verifyEverything, SteamPrompt, progress, token));
            Failure = result.Succeeded ? null : result.Message;
        }
        finally
        {
            _running.Dispose();
            _running = null;
            SteamPrompt.Close();
            IsBusy = false;
        }

        await InspectAsync();
    }

    private SetupStepViewModel Find(SetupStep step) => Steps.First(item => item.Step == step);
}
