using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Updates;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class SelfUpdateViewModel : ObservableObject
{
    private const double Megabyte = 1024 * 1024;

    private readonly AppServices _services;
    private readonly IShell _shell;
    private readonly Func<string?> _findBlocker;
    private CancellationTokenSource? _running;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private string? _version;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart), nameof(IsIndeterminate), nameof(StatusText))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCancel), nameof(IsIndeterminate), nameof(StatusText), nameof(ProgressValue))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private UpdateProgress _progress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailure), nameof(StartLabel))]
    private string? _failure;

    public SelfUpdateViewModel(AppServices services, IShell shell, Func<string?> findBlocker)
    {
        _services = services;
        _shell = shell;
        _findBlocker = findBlocker;
        _failure = DescribeLastAttempt(services.StartedWith.Failure);
    }

    public bool CanStart => Version is not null && !IsBusy && _services.IsPublicRelease;

    public bool CanCancel => IsBusy && Progress.Stage != UpdateStage.Restarting;

    public bool HasFailure => Failure is not null;

    public string StartLabel => HasFailure ? "Try Again" : "Update Now";

    public bool IsIndeterminate => Progress.Stage != UpdateStage.Downloading || Progress.Download.TotalBytes <= 0;

    public double ProgressValue => Progress.Download.Fraction * 100;

    public string? StatusText => !IsBusy ? null : Progress.Stage switch
    {
        UpdateStage.Downloading when IsIndeterminate => $"Downloading ({Format(Progress.Download.BytesReceived)} MB)…",
        UpdateStage.Downloading =>
            $"Downloading ({ProgressValue.ToString("0", CultureInfo.InvariantCulture)}% / {Format(Progress.Download.BytesReceived)} of {Format(Progress.Download.TotalBytes)} MB)…",
        UpdateStage.Verifying => "Verifying SHA-256…",
        UpdateStage.Restarting => "Restarting to finish update…",
        _ => "Checking release…"
    };

    public void Stop() => _running?.Cancel();

    public void ForgetFailure() => Failure = null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        Failure = null;
        if (_findBlocker() is { } blocker)
        {
            Failure = blocker;
            return;
        }

        using var running = new CancellationTokenSource();
        _running = running;
        Progress = new UpdateProgress(UpdateStage.Checking);
        IsBusy = true;
        try
        {
            await _services.UpdateCleanup.WaitAsync(running.Token);
            var progress = new Progress<UpdateProgress>(update => Progress = _running == running ? update : Progress);
            await _services.UpdateLauncherAsync(Version!, progress, running.Token);
            _shell.CloseLauncher();
        }
        catch (OperationCanceledException)
        {
            IsBusy = false;
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("launcher update failed", exception);
            Failure = exception is LauncherException ? exception.Message : "The update could not be installed. Use the release page instead.";
            IsBusy = false;
        }
        finally
        {
            _running = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _running?.Cancel();

    private static string Format(long bytes) => (bytes / Megabyte).ToString("0.0", CultureInfo.InvariantCulture);

    private static string? DescribeLastAttempt(UpdateFailure? failure) => failure switch
    {
        null => null,
        UpdateFailure.StillRunning => "The update was stopped, because the launcher did not close in time. Nothing was changed.",
        UpdateFailure.DidNotStart => "The new version did not start, so your previous version was put back. Try again later, or use the release page.",
        _ => "The update could not replace the launcher, so your previous version was put back. Try again, or use the release page."
    };
}
