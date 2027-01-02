using CommunityToolkit.Mvvm.ComponentModel;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;

namespace LithiumLauncher.App.ViewModels;

public sealed record NavigationItem(string Title, string Icon, ObservableObject Content)
{
    public override string ToString() => Title;
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly AppServices _services;

    [ObservableProperty]
    private NavigationItem _selectedPage;

    public MainWindowViewModel(AppServices services, IShell shell)
    {
        _services = services;
        Setup = new SetupViewModel(services);
        Support = new SupportViewModel(services, shell, () => Setup.LastReport);
        Settings = new SettingsViewModel(services, shell, Support);
        Trust = new TrustViewModel(services, shell);
        var updater = new SelfUpdateViewModel(services, shell, () => Account!.UpdateBlocker ?? Play!.UpdateBlocker);
        Account = new CreateAccountViewModel(services, shell, () => updater.IsBusy);
        Play = new PlayViewModel(services, Setup, Support, new NoticesViewModel(services, shell, updater), new LiveViewModel(services, shell, Account.Open), () => SelectedPage = Pages!.First(page => page.Content == Setup));
        Pages =
        [
            new NavigationItem("Play", "IconPlay", Play),
            new NavigationItem("Settings", "IconSettings", Settings),
            new NavigationItem("Repair & Details", "IconSetup", Setup),
            new NavigationItem("Verify Trust", "IconTrust", Trust)
        ];
        _selectedPage = Pages[0];
        var server = services.Config.ServerUrl;
        services.ConfigChanged += async (_, _) =>
        {
            await Setup.InspectAsync();
            if (server != services.Config.ServerUrl)
            {
                server = services.Config.ServerUrl;
                await Play.RefreshStatusAsync();
            }
        };
    }

    public IReadOnlyList<NavigationItem> Pages { get; }

    public PlayViewModel Play { get; }

    public CreateAccountViewModel Account { get; }

    public SetupViewModel Setup { get; }

    public SupportViewModel Support { get; }

    public SettingsViewModel Settings { get; }

    public TrustViewModel Trust { get; }

    public SteamPromptViewModel SteamPrompt => Setup.SteamPrompt;

    public string Version => $"Version {BuildInfo.Version}";

    public string? StartupWarning => _services.StartupWarning;

    public async Task StartAsync()
    {
        _services.Log.Info($"launcher {BuildInfo.Version} started");
        _services.StartUpdateCleanup();
        await Task.Run(async () =>
        {
            _services.Downloader.RecoverInterruptedSession();
            await _services.Pipeline.CleanToolSessionsAsync();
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
        switch (value?.Content)
        {
            case TrustViewModel trust:
                trust.RefreshCommand.Execute(null);
                break;
            case SetupViewModel setup:
                _ = setup.InspectAsync();
                break;
        }
    }
}
