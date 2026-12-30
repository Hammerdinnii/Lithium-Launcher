using Avalonia;

namespace LithiumLauncher.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var instance = new Mutex(initiallyOwned: true, @"Local\LithiumRR-Launcher", out var isFirst);
        return isFirst ? BuildAvaloniaApp().StartWithClassicDesktopLifetime(args) : 0;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
