using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly IShell _shell;
    private readonly Func<SetupReport?> _setup;

    [ObservableProperty]
    private string _serverUrl = "";

    [ObservableProperty]
    private string _installDirectory = "";

    [ObservableProperty]
    private string _photonRealtime = "";

    [ObservableProperty]
    private string _photonVoice = "";

    [ObservableProperty]
    private string _photonChat = "";

    [ObservableProperty]
    private string _customLaunchFlags = "";

    [ObservableProperty]
    private bool _isAdvancedOpen;

    [ObservableProperty]
    private bool _hasCustomServer;

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    private string? _notice;

    [ObservableProperty]
    private string? _exportResult;

    [ObservableProperty]
    private bool _exportFailed;

    public SettingsViewModel(AppServices services, IShell shell, Func<SetupReport?> setup)
    {
        _services = services;
        _shell = shell;
        _setup = setup;
        Load();
    }

    public IReadOnlyList<string> ScrubbedItems { get; } =
    [
        "Your Windows user name, PC name, and folder paths",
        "Steam IDs, session tickets, and account names",
        "Passwords, sign-in tokens, cookies, and email addresses",
        "Photon App IDs and IP addresses"
    ];

    [RelayCommand]
    private void Save()
    {
        var serverError = ValidateServer();
        IsAdvancedOpen |= serverError is not null;
        Error = serverError ?? ValidateGame();
        Notice = null;
        if (Error is not null)
        {
            return;
        }

        try
        {
            _services.SaveOverrides(_services.Overrides with
            {
                ServerUrl = ServerUrlPolicy.Evaluate(ServerUrl).Address is { } address ? ServerUrlPolicy.ToOrigin(address) : "",
                InstallDirectory = InstallDirectory,
                CustomLaunchFlags = CustomLaunchFlags,
                Photon = new PhotonSettings { RealtimeAppId = PhotonRealtime, VoiceAppId = PhotonVoice, ChatAppId = PhotonChat }
            });
            Load();
            Notice = "Settings saved.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("settings could not be saved", exception);
            Error = "The settings could not be saved. Check that your disk is not full.";
        }
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await _shell.PickFolderAsync("Choose where to install the game", InstallDirectory) is { } folder)
        {
            InstallDirectory = folder;
        }
    }

    [RelayCommand]
    private void OpenGameFolder()
    {
        if (Directory.Exists(_services.Config.InstallDirectory))
        {
            _shell.OpenFolder(_services.Config.InstallDirectory);
        }
        else
        {
            Notice = null;
            Error = "The game folder does not exist yet. Install LithiumRR on the Play page first.";
        }
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        ExportFailed = false;
        ExportResult = null;
        try
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var config = _services.Config;
            var report = _setup();
            var bundle = await Task.Run(() => _services.SupportBundles.ExportAsync(config, report, folder));
            var removed = bundle.Redactions.Values.Sum();
            ExportResult = $"Saved {Path.GetFileName(bundle.FilePath)} to your desktop. {removed} private {(removed == 1 ? "detail was" : "details were")} removed.";
            _shell.RevealFile(bundle.FilePath);
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("support bundle failed", exception);
            ExportFailed = true;
            ExportResult = exception is LauncherException ? exception.Message : "The support bundle could not be saved to your desktop.";
        }
    }

    private string? ValidateServer()
    {
        if (ServerUrlPolicy.Evaluate(ServerUrl).Error is { } addressError)
        {
            return addressError;
        }

        foreach (var (name, value) in new[] { ("Realtime", PhotonRealtime), ("Voice", PhotonVoice), ("Chat", PhotonChat) })
        {
            if (value.Trim().Length > 0 && !Guid.TryParse(value.Trim(), out _))
            {
                return $"The Photon {name} App ID is not valid. Copy it again from the Photon dashboard.";
            }
        }

        return null;
    }

    private string? ValidateGame()
    {
        if (InstallDirectoryPolicy.Validate(InstallDirectory) is { } folderError)
        {
            return folderError;
        }

        try
        {
            LaunchFlagParser.Parse(CustomLaunchFlags);
            return null;
        }
        catch (LauncherException exception)
        {
            return exception.Message;
        }
    }

    private void Load()
    {
        var overrides = _services.Overrides;
        InstallDirectory = _services.Config.InstallDirectory;
        CustomLaunchFlags = overrides.CustomLaunchFlags;
        ServerUrl = overrides.ServerUrl;
        PhotonRealtime = overrides.Photon.RealtimeAppId;
        PhotonVoice = overrides.Photon.VoiceAppId;
        PhotonChat = overrides.Photon.ChatAppId;
        HasCustomServer = ServerUrl.Length > 0 || overrides.Photon.Values().Any(value => value.Length > 0);
    }
}
