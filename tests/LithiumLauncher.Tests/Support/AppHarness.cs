using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using FakeDepotDownloader;
using LithiumLauncher.App.Services;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.App.Views;
using LithiumLauncher.Core.Configuration;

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

    public Task CopyTextAsync(string text)
    {
        Copied = text;
        return Task.CompletedTask;
    }

    public void OpenFolder(string path)
    {
    }

    public void RevealFile(string path) => Revealed = path;

    public void OpenLink(Uri address)
    {
    }
}

public sealed class AppHarness : IDisposable
{
    private const string Server = "https://play.lithium.test";

    public AppHarness(bool configured = true, bool online = true, bool gameInstalled = false, bool publicRelease = false)
    {
        var (manifest, http) = TestComponents.CreateCatalog();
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
            SyntheticGame.Write(Workspace.GameDirectory);
        }

        Services = new AppServices(Workspace.Paths, manifest, ServerDefaults.Empty, http.CreateClient(), http.CreateClient())
        {
            IsPublicRelease = publicRelease
        };
        if (configured)
        {
            Services.SaveConfig(TestComponents.Config(Workspace.GameDirectory));
        }

        Main = new MainWindowViewModel(Services, Shell);
        Window = new MainWindow { DataContext = Main };
    }

    public TestWorkspace Workspace { get; } = new();

    public StubShell Shell { get; } = new();

    public AppServices Services { get; }

    public MainWindowViewModel Main { get; }

    public Window Window { get; }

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
