using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FakeDepotDownloader;
using LithiumLauncher.App.Services;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.App.Views;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Platform;
using LithiumLauncher.Core.Updates;

namespace LithiumLauncher.Tests.Support;

public sealed class HeadlessApp : IDisposable
{
    private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>()
        .UseSkia()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public Task RunAsync(Func<Task> action) => _session.Dispatch(
        async () =>
        {
            await action();
            return true;
        },
        CancellationToken.None);

    public void Dispose() => _session.Dispose();
}

[CollectionDefinition("App")]
public sealed class AppCollection : ICollectionFixture<HeadlessApp>;

public sealed class StubShell : IShell
{
    public string? Copied { get; private set; }

    public string? Revealed { get; private set; }

    public string? FolderToPick { get; set; }

    public Task<string?> PickFolderAsync(string title, string? startFolder) => Task.FromResult(FolderToPick);

    public string? FileToSave { get; set; }

    public string? SuggestedFileName { get; private set; }

    public Task<string?> PickSaveFileAsync(string title, string fileName)
    {
        SuggestedFileName = fileName;
        return Task.FromResult(FileToSave);
    }

    public bool IsClipboardBroken { get; set; }

    public Task CopyTextAsync(string text)
    {
        if (IsClipboardBroken)
        {
            throw new InvalidOperationException("The clipboard is busy.");
        }

        Copied = text;
        return Task.CompletedTask;
    }

    public void OpenFolder(string path)
    {
    }

    public void RevealFile(string path) => Revealed = path;

    public Uri? Opened { get; private set; }

    public void OpenLink(Uri address) => Opened = address;

    public bool IsClosed { get; private set; }

    public void CloseLauncher() => IsClosed = true;
}

public sealed class AppHarness : IDisposable
{
    private const string Server = "https://play.lithium.test";

    public const string ReadyConfig = $$"""
        {
          "baseUrl": "https://play.lithium.test",
          "multiplayerMode": "photon",
          "photon": {
            "realtimeAppId": "{{TestComponents.PhotonRealtime}}",
            "voiceAppId": "{{TestComponents.PhotonVoice}}",
            "chatAppId": "{{TestComponents.PhotonChat}}"
          },
          "readyForPlay": true
        }
        """;

    public const string NotReadyConfig = """{"baseUrl":"https://play.lithium.test","multiplayerMode":"photon","photon":{"realtimeAppId":"","voiceAppId":"","chatAppId":""},"readyForPlay":false}""";

    public AppHarness(
        bool configured = true,
        bool online = true,
        bool gameInstalled = false,
        bool publicRelease = false,
        ServerDefaults? defaults = null,
        string? remoteConfig = null,
        string version = "0.1.0",
        UpdateArguments? startedWith = null)
    {
        var (manifest, http) = TestComponents.CreateCatalog();
        Http = http;
        if (remoteConfig is not null)
        {
            SetRemoteConfig(remoteConfig);
        }

        if (online)
        {
            http.Json($"{Server}/status.json", """
                {
                  "status": "ok",
                  "summary": "All 3 checks passed",
                  "players": { "online": 128, "registered": 900 },
                  "weekly": {
                    "theme": "Golden Trophy",
                    "challenges": [
                      "Complete The Quest for the Golden Trophy",
                      "Defeat 25 enemies in The Quest for the Golden Trophy",
                      "Complete 2 games in The Quest for the Golden Trophy"
                    ],
                    "reward": "Maker Pen (Gold)",
                    "endsAt": "2099-01-04T00:00:00Z"
                  }
                }
                """).Json($"{Server}/health", """{"status":"ok"}""");
        }

        if (gameInstalled)
        {
            SyntheticGame.Write(configured ? Workspace.GameDirectory : Workspace.Paths.DefaultInstallDirectory);
        }

        Services = new AppServices(
            Workspace.Paths,
            manifest,
            defaults ?? ServerDefaults.Empty,
            http.CreateClient(),
            http.CreateClient(),
            new PlatformServices
            {
                Storage = Storage,
                Games = Games,
                Registry = Registry,
                VrFolders = new VrFolders(
                    Path.Combine(Workspace.Root, "local"),
                    Path.Combine(Workspace.Root, "programs"),
                    Path.Combine(Workspace.Root, "programs-x86")),
                GameWatch = new GameWatchOptions { PollInterval = TimeSpan.FromMilliseconds(20) },
                DesktopDirectory = DesktopDirectory,
                Shortcuts = Shortcuts,
                IsGameRunning = () => IsGameRunning,
                UpdateProcesses = UpdateProcesses,
                LauncherPath = LauncherPath
            })
        {
            StartedWith = startedWith ?? new UpdateArguments(),
            IsPublicRelease = publicRelease,
            CurrentVersion = version
        };
        if (configured)
        {
            Services.SaveOverrides(TestComponents.Config(Workspace.GameDirectory));
        }

        Main = new MainWindowViewModel(Services, Shell);
        Main.Play.Notices.Refresh();
        Window = new MainWindow { DataContext = Main };
    }

    public TestWorkspace Workspace { get; } = new();

    public StubHttpHandler Http { get; }

    public StubStorage Storage { get; } = new();

    public StubGames Games { get; } = new();

    public StubRegistry Registry { get; } = new();

    public StubShortcuts Shortcuts { get; } = new();

    public StubUpdateProcesses UpdateProcesses { get; } = new();

    public bool IsGameRunning { get; set; }

    public string LauncherPath => Path.Combine(Workspace.Root, "launcher", "LithiumRR-Launcher.exe");

    public string DesktopDirectory => Path.Combine(Workspace.Root, "desktop");

    public StubShell Shell { get; } = new();

    public AppServices Services { get; }

    public MainWindowViewModel Main { get; }

    public Window Window { get; }

    public string VisibleText
    {
        get
        {
            Dispatcher.UIThread.RunJobs();
            return string.Join('\n', Window.GetVisualDescendants()
                .OfType<TextBlock>()
                .Where(block => block.IsEffectivelyVisible)
                .Select(block => block.Text));
        }
    }

    public static AppHarness ForPlayer(string? remoteConfig, bool gameInstalled = false, bool online = true) => new(
        configured: false,
        online: online,
        gameInstalled: gameInstalled,
        defaults: new ServerDefaults(Server, new PhotonSettings()),
        remoteConfig: remoteConfig);

    public async Task InstallAsync()
    {
        await StartAsync();
        await Main.Setup.StartCommand.ExecuteAsync(null);
        Assert.True(Main.Play.IsReady);
    }

    public void SetRemoteConfig(string json) => Http.Json($"{Server}/launcher/config.json", json);

    public void Open(object page) => Main.SelectedPage = Main.Pages.First(item => item.Content == page);

    public async Task StartAsync()
    {
        Window.Show();
        await Main.StartAsync();
    }

    public static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The expected state was not reached in time.");
            await Task.Delay(20);
        }
    }

    public void Capture(string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        Dispatcher.UIThread.RunJobs();
        using var frame = Window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("LITHIUM_SCREENSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"));
        }
    }

    public void Dispose()
    {
        Main.Stop();
        Window.Close();
        Workspace.Dispose();
    }
}
