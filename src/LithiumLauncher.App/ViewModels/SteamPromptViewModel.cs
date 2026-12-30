using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Steam;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class SteamPromptViewModel : ObservableObject, ISteamInteraction
{
    private TaskCompletionSource<SteamCredentials?>? _credentials;
    private TaskCompletionSource<string?>? _code;
    private SteamMobileWait? _mobileWait;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private bool _isAskingCredentials;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private bool _isAskingCode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private bool _isWaitingForMobile;

    [ObservableProperty]
    private string _reason = "";

    [ObservableProperty]
    private string _codeInstruction = "";

    [ObservableProperty]
    private string _username = "";

    [ObservableProperty]
    private string _password = "";

    [ObservableProperty]
    private string _guardCode = "";

    [ObservableProperty]
    private string? _error;

    public bool IsOpen => IsAskingCredentials || IsAskingCode || IsWaitingForMobile;

    public async Task<SteamCredentials?> RequestCredentialsAsync(string reason, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<SteamCredentials?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Clear();
            _credentials = completion;
            Reason = reason;
            IsAskingCredentials = true;
        });
        return await completion.Task;
    }

    public async Task<string?> RequestGuardCodeAsync(SteamGuardChallenge challenge, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Clear();
            _code = completion;
            CodeInstruction = challenge.Method == SteamGuardMethod.Email
                ? challenge.EmailHint is { } hint
                    ? $"Enter the code Steam sent to {hint}."
                    : "Enter the code Steam sent to your email."
                : "Enter the code from the Steam Mobile App.";
            Error = challenge.PreviousCodeRejected ? "That code was not accepted. Try the newest one." : null;
            IsAskingCode = true;
        });
        return await completion.Task;
    }

    public void NotifyMobileConfirmation(SteamMobileWait? wait) => Dispatcher.UIThread.Post(() =>
    {
        _mobileWait = wait;
        IsWaitingForMobile = wait is not null;
    });

    public void Close()
    {
        _credentials?.TrySetResult(null);
        _code?.TrySetResult(null);
        Clear();
    }

    [RelayCommand]
    private void SubmitCredentials()
    {
        try
        {
            var credentials = new SteamCredentials(Username, Password);
            var completion = _credentials;
            Clear();
            if (completion?.TrySetResult(credentials) != true)
            {
                credentials.Dispose();
            }
        }
        catch (LauncherException exception)
        {
            Error = exception.Message;
        }
    }

    [RelayCommand]
    private void SubmitCode()
    {
        var code = GuardCode.Trim();
        if (code.Length == 0 || !code.All(char.IsAsciiLetterOrDigit))
        {
            Error = "Enter the code exactly as Steam shows it.";
            return;
        }

        var completion = _code;
        Clear();
        completion?.TrySetResult(code);
    }

    [RelayCommand]
    private void Dismiss() => Close();

    [RelayCommand]
    private void TypeCode()
    {
        var wait = _mobileWait;
        Clear();
        wait?.UseCode();
    }

    [RelayCommand]
    private void StopWaiting()
    {
        var wait = _mobileWait;
        Clear();
        wait?.Cancel();
    }

    private void Clear()
    {
        IsAskingCredentials = false;
        IsAskingCode = false;
        IsWaitingForMobile = false;
        Username = "";
        Password = "";
        GuardCode = "";
        Error = null;
        _credentials = null;
        _code = null;
        _mobileWait = null;
    }
}
