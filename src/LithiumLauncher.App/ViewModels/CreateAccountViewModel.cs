using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core.Accounts;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.App.ViewModels;

public enum AccountPage
{
    Closed,
    Form,
    Browser,
    Codes
}

public sealed partial class CreateAccountViewModel(AppServices services, IShell shell, Func<bool> isUpdating) : ObservableObject
{
    public const string UpdateFirst = "The launcher is updating itself. Make your account when it has restarted.";
    public const string FinishFirst = "Finish making your account and save your recovery codes first. The update closes the launcher.";

    private NewAccount? _account;
    private int _waits;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(IsForm), nameof(IsBrowser), nameof(IsCodes), nameof(ShownCodes), nameof(ReadyTitle))]
    private AccountPage _page;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsernameProblem), nameof(HasUsernameProblem), nameof(PasswordProblem), nameof(HasPasswordProblem))]
    private string _username = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordProblem), nameof(HasPasswordProblem), nameof(ConfirmationProblem), nameof(HasConfirmationProblem))]
    private string _password = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmationProblem), nameof(HasConfirmationProblem))]
    private string _confirmation = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordToggle))]
    private bool _isPasswordShown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmationToggle))]
    private bool _isConfirmationShown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsernameProblem), nameof(HasUsernameProblem), nameof(PasswordProblem), nameof(HasPasswordProblem), nameof(ConfirmationProblem), nameof(HasConfirmationProblem))]
    private bool _hasTried;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsernameProblem), nameof(HasUsernameProblem))]
    private string? _refusedName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordProblem), nameof(HasPasswordProblem))]
    private string? _refusedPassword;

    [ObservableProperty]
    private string? _problem;

    [ObservableProperty]
    private bool _canSignIn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubmitLabel), nameof(IsEditable))]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand), nameof(CloseCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubmitLabel))]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private int _secondsToWait;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownCodes), nameof(CodesToggle))]
    private bool _areCodesShown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDoneLocked))]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand))]
    private bool _hasCodes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CopyLabel))]
    private bool _isCopied;

    [ObservableProperty]
    private string? _saveResult;

    [ObservableProperty]
    private bool _hasSaveFailed;

    public bool IsOpen => Page != AccountPage.Closed;

    public bool IsForm => Page == AccountPage.Form;

    public bool IsBrowser => Page == AccountPage.Browser;

    public bool IsCodes => Page == AccountPage.Codes;

    public bool IsEditable => !IsBusy;

    public string? UpdateBlocker => IsBusy || IsCodes ? FinishFirst : null;

    public string? UsernameProblem =>
        RefusedName ?? (HasTried || Username.Trim().Length >= AccountRules.MinUsername ? AccountRules.FindUsernameProblem(Username) : null);

    public bool HasUsernameProblem => UsernameProblem is not null;

    public string? PasswordProblem =>
        RefusedPassword ?? (HasTried || Password.Length >= AccountRules.MinPassword ? AccountRules.FindPasswordProblem(Password, Username) : null);

    public bool HasPasswordProblem => PasswordProblem is not null;

    public string? ConfirmationProblem =>
        HasTried || (Confirmation.Length > 0 && Confirmation.Length >= Password.Length) ? AccountRules.FindConfirmationProblem(Password, Confirmation) : null;

    public bool HasConfirmationProblem => ConfirmationProblem is not null;

    public string PasswordToggle => IsPasswordShown ? "Hide" : "Show";

    public string ConfirmationToggle => IsConfirmationShown ? "Hide" : "Show";

    public string SubmitLabel => IsBusy ? "Creating…"
        : SecondsToWait > 0 ? $"Try again in {FormatWait(TimeSpan.FromSeconds(SecondsToWait))}"
        : "Create Account";

    public string ReadyTitle => _account is null ? "" : $"Welcome, {_account.Username}!";

    public IReadOnlyList<string> ShownCodes => AreCodesShown && _account is { } account ? account.RecoveryCodes : [];

    public string CodesToggle => AreCodesShown ? "Hide Codes" : "Show Codes";

    public bool IsDoneLocked => !HasCodes;

    public string CopyLabel => IsCopied ? "Copied!" : "Copy All Codes";

    private Uri? Server => ServerUrlPolicy.Evaluate(services.Config.ServerUrl).Address;

    public void Open()
    {
        if (!IsOpen)
        {
            Clear();
            Page = AccountPage.Form;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        HasTried = true;
        Problem = null;
        CanSignIn = false;
        if (HasUsernameProblem || HasPasswordProblem || HasConfirmationProblem)
        {
            return;
        }

        if (isUpdating())
        {
            Problem = UpdateFirst;
            return;
        }

        IsBusy = true;
        try
        {
            Show(await services.CreateAccountAsync(Username, Password));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void Close()
    {
        Clear();
        Page = AccountPage.Closed;
    }

    [RelayCommand(CanExecute = nameof(HasCodes))]
    private void Finish() => Close();

    [RelayCommand]
    private void OpenBrowser() => OpenWebsite("register");

    [RelayCommand]
    private void OpenSignIn() => OpenWebsite("www/login");

    [RelayCommand]
    private void TogglePassword() => IsPasswordShown = !IsPasswordShown;

    [RelayCommand]
    private void ToggleConfirmation() => IsConfirmationShown = !IsConfirmationShown;

    [RelayCommand]
    private void ToggleCodes()
    {
        AreCodesShown = !AreCodesShown;
        HasCodes |= AreCodesShown;
    }

    [RelayCommand]
    private async Task CopyCodesAsync()
    {
        if (_account is not { } account)
        {
            return;
        }

        try
        {
            await shell.CopyTextAsync(RecoveryCodeFile.FormatCodes(account));
            IsCopied = true;
            HasCodes = true;
        }
        catch (Exception exception)
        {
            services.Log.Warn($"create account: the clipboard did not work ({exception.GetType().Name})");
            ShowSaveResult("The codes could not be copied. Save the file instead, or write them down.", hasFailed: true);
        }
    }

    [RelayCommand]
    private async Task SaveCodesAsync()
    {
        if (_account is not { } account)
        {
            return;
        }

        try
        {
            if (await shell.PickSaveFileAsync("Save your recovery codes", RecoveryCodeFile.FindName(account)) is { } path)
            {
                await RecoveryCodeFile.SaveAsync(path, RecoveryCodeFile.Format(account, Server, DateTimeOffset.Now));
                HasCodes = true;
                ShowSaveResult($"Saved as {Path.GetFileName(path)}.", hasFailed: false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            services.Log.Warn($"create account: the backup file could not be saved ({exception.GetType().Name})");
            ShowSaveResult("The file could not be saved there. Try another folder, or copy the codes.", hasFailed: true);
        }
    }

    partial void OnUsernameChanged(string value) => RefusedName = null;

    partial void OnPasswordChanged(string value) => RefusedPassword = null;

    private static string FormatWait(TimeSpan wait) => wait < TimeSpan.FromHours(1)
        ? wait.ToString(@"m\:ss", CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{(int)wait.TotalHours}:{wait.Minutes:00}:{wait.Seconds:00}");

    private bool CanSubmit() => !IsBusy && SecondsToWait == 0;

    private void Show(AccountResult result)
    {
        switch (result.Outcome)
        {
            case AccountOutcome.Created:
                Clear();
                _account = result.Account;
                Page = AccountPage.Codes;
                return;
            case AccountOutcome.NotSupported:
                Clear();
                Problem = result.Message;
                Page = AccountPage.Browser;
                return;
            case AccountOutcome.BadUsername:
                RefusedName = result.Message;
                return;
            case AccountOutcome.BadPassword:
                RefusedPassword = result.Message;
                return;
        }

        Problem = result.Message;
        CanSignIn = result.Outcome == AccountOutcome.Unclear;
        if (result.RetryAfter is { } wait)
        {
            _ = WaitAsync(wait);
        }
    }

    private async Task WaitAsync(TimeSpan wait)
    {
        var (id, clock) = (++_waits, Stopwatch.StartNew());
        while (id == _waits && clock.Elapsed < wait)
        {
            SecondsToWait = (int)Math.Ceiling((wait - clock.Elapsed).TotalSeconds);
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }

        if (id == _waits)
        {
            SecondsToWait = 0;
            Problem = null;
        }
    }

    private void OpenWebsite(string page)
    {
        if (Server is { } server)
        {
            shell.OpenLink(new Uri(server, page));
            Close();
        }
    }

    private void ShowSaveResult(string text, bool hasFailed) => (SaveResult, HasSaveFailed) = (text, hasFailed);

    private void Clear()
    {
        _account = null;
        Username = "";
        Password = "";
        Confirmation = "";
        IsPasswordShown = false;
        IsConfirmationShown = false;
        HasTried = false;
        RefusedName = null;
        RefusedPassword = null;
        Problem = null;
        CanSignIn = false;
        AreCodesShown = false;
        HasCodes = false;
        IsCopied = false;
        SaveResult = null;
        HasSaveFailed = false;
    }
}
