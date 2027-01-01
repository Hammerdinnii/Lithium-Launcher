using Avalonia;
using LithiumLauncher.App.Services;

namespace LithiumLauncher.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => LauncherHost.ForCurrentUser().Run(args);

    public static AppBuilder BuildAvaloniaApp() => Configure(() => new App());

    internal static AppBuilder Configure(Func<App> createApp) =>
        AppBuilder.Configure(createApp).UsePlatformDetect().WithInterFont().LogToTrace();
}
