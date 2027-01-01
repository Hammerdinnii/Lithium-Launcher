using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using LithiumLauncher.App.Services;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.App.Views;

namespace LithiumLauncher.App;

public sealed class App(Func<AppServices> createServices) : Application
{
    public App()
        : this(() => AppServices.CreateDefault())
    {
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = createServices();
            AppDomain.CurrentDomain.UnhandledException += (_, arguments) =>
                services.Log.Error("unhandled error", arguments.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, arguments) =>
            {
                services.Log.Error("unobserved error", arguments.Exception);
                arguments.SetObserved();
            };

            var window = new MainWindow();
            var viewModel = new MainWindowViewModel(services, new DesktopShell(window));
            window.DataContext = viewModel;
            window.Opened += async (_, _) => await viewModel.StartAsync();
            desktop.ShutdownRequested += (_, _) => viewModel.Stop();
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
