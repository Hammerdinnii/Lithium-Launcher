using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly IShell _shell;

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
    private bool _optionalPlugins;

    [ObservableProperty]
    private bool _isAdvancedOpen;

    [ObservableProperty]
    private bool _hasCustomServer;

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    private string? _notice;

    [ObservableProperty]
    private string? _shortcutResult;

    [ObservableProperty]
    private bool _shortcutFailed;

    public SettingsViewModel(AppServices services, IShell shell, SupportViewModel support)
    {
        _services = services;
        _shell = shell;
        Support = support;
        Load();
    }

    public SupportViewModel Support { get; }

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
                OptionalPlugins = OptionalPlugins,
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
    private void CreateShortcut()
    {
        try
        {
            _services.CreateDesktopShortcut();
            ShortcutFailed = false;
            ShortcutResult = "The shortcut is on your desktop. If you move the launcher file, create it again.";
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException)
        {
            _services.Log.Error("the desktop shortcut could not be created", exception);
            ShortcutFailed = true;
            ShortcutResult = exception is LauncherException ? exception.Message : "The shortcut could not be saved to your desktop.";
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
        OptionalPlugins = overrides.OptionalPlugins;
        ServerUrl = overrides.ServerUrl;
        PhotonRealtime = overrides.Photon.RealtimeAppId;
        PhotonVoice = overrides.Photon.VoiceAppId;
        PhotonChat = overrides.Photon.ChatAppId;
        HasCustomServer = ServerUrl.Length > 0 || overrides.Photon.Values().Any(value => value.Length > 0);
    }
}
