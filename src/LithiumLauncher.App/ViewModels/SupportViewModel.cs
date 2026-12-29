using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class SupportViewModel(AppServices services, IShell shell, Func<SetupReport?> setup) : ObservableObject
{
    [ObservableProperty]
    private string? _result;

    [ObservableProperty]
    private bool _hasFailed;

    public IReadOnlyList<string> ScrubbedItems { get; } =
    [
        "Your Windows user name, PC name, and folder paths",
        "Rec Room and Steam names, Steam IDs, and session tickets",
        "Passwords, sign-in tokens, cookies, and email addresses",
        "Photon App IDs, the server address, and IP addresses"
    ];

    public void Clear() => Result = null;

    [RelayCommand]
    private async Task ExportAsync()
    {
        HasFailed = false;
        Result = null;
        try
        {
            var bundle = await services.ExportSupportBundleAsync(setup());
            var removed = bundle.Redactions.Values.Sum();
            Result = $"Saved {Path.GetFileName(bundle.FilePath)} to your desktop. {removed} private {(removed == 1 ? "detail was" : "details were")} removed.";
            shell.RevealFile(bundle.FilePath);
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException)
        {
            services.Log.Error("support bundle failed", exception);
            HasFailed = true;
            Result = exception is LauncherException ? exception.Message : "The support bundle could not be saved to your desktop.";
        }
    }
}
