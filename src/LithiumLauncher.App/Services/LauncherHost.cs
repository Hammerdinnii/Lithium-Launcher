using Avalonia;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Updates;

namespace LithiumLauncher.App.Services;

public sealed class LauncherHost(AppPaths paths, string instanceName, Func<UpdateArguments, AppServices> createServices)
{
    public const int SwapFailed = 2;

    public static LauncherHost ForCurrentUser()
    {
        var paths = AppPaths.ForCurrentUser();
        return new LauncherHost(paths, @"Local\LithiumRR-Launcher", arguments => AppServices.CreateDefault(paths, arguments));
    }

    public int Run(string[] args)
    {
        var arguments = UpdateArguments.Parse(args);
        if (arguments.IsSwap)
        {
            return ApplyUpdateAsync(arguments).GetAwaiter().GetResult();
        }

        using var instance = ClaimInstance();
        return instance is null
            ? 0
            : Program.Configure(() => new App(() => createServices(arguments))).StartWithClassicDesktopLifetime(args);
    }

    private async Task<int> ApplyUpdateAsync(UpdateArguments arguments)
    {
        var redactor = new Redactor(RedactionContext.FromEnvironment([], [ServerDefaults.LoadEmbedded().ServerUrl]));
        var log = new FileLauncherLog(paths, () => redactor);
        try
        {
            var swap = new LauncherSwap(paths, log, new SystemUpdateProcesses(), ClaimInstance);
            return await swap.RunAsync(Environment.ProcessPath, arguments) == SwapResult.Updated ? 0 : SwapFailed;
        }
        catch (Exception exception)
        {
            log.Error("launcher update: unexpected error", exception);
            return SwapFailed;
        }
    }

    private Mutex? ClaimInstance()
    {
        var instance = new Mutex(initiallyOwned: false, instanceName, out var isFirst);
        if (isFirst)
        {
            return instance;
        }

        instance.Dispose();
        return null;
    }
}
