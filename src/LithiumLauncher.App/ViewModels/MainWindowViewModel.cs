using CommunityToolkit.Mvvm.ComponentModel;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;

namespace LithiumLauncher.App.ViewModels;

public sealed record NavigationItem(string Title, string Icon, ObservableObject Content);

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly AppServices _services;

    [ObservableProperty]
    private NavigationItem _selectedPage;

    public MainWindowViewModel(AppServices services, IShell shell)
    {
        _services = services;
        Setup = new SetupViewModel(services);
        Play = new PlayViewModel(services, () => Open(1), () => Open(2));
        Settings = new SettingsViewModel(services, shell, () => Setup.LastReport);
        Trust = new TrustViewModel(services, shell);
        Pages =
        [
            new NavigationItem("Play", "IconPlay", Play),
            new NavigationItem("Setup & Repair", "IconSetup", Setup),
            new NavigationItem("Settings", "IconSettings", Settings),
            new NavigationItem("Verify Trust", "IconTrust", Trust)
        ];
        _selectedPage = Pages[0];
        Setup.Inspected += (_, report) => Play.ApplySetup(report);
        services.ConfigChanged += async (_, _) =>
        {
            await Setup.InspectAsync();
            await Play.RefreshStatusAsync();
        };
    }

    public IReadOnlyList<NavigationItem> Pages { get; }

    public PlayViewModel Play { get; }

    public SetupViewModel Setup { get; }

    public SettingsViewModel Settings { get; }

    public TrustViewModel Trust { get; }

    public SteamPromptViewModel SteamPrompt => Setup.SteamPrompt;

    public string Version => $"Version {BuildInfo.Version}";

    public string? StartupWarning => _services.StartupWarning;

    public async Task StartAsync()
    {
        _services.Log.Info($"launcher {BuildInfo.Version} started");
        await Task.Run(() =>
        {
            _services.Downloader.RecoverInterruptedSession();
            _services.Pipeline.CleanToolSessions();
        });
        await Task.WhenAll(Setup.InspectAsync(), Play.StartPollingAsync());
    }

    public void Stop()
    {
        Setup.CancelCommand.Execute(null);
        Play.StopPolling();
    }

    partial void OnSelectedPageChanged(NavigationItem value)
    {
        if (value?.Content is TrustViewModel trust)
        {
            trust.RefreshCommand.Execute(null);
        }
    }

    private void Open(int index) => SelectedPage = Pages[index];
}
