using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Updates;

namespace UpdatePreview;

internal static class Program
{
    private const string FolderVariable = "LITHIUM_UPDATE_PREVIEW";
    private const string BreakStartVariable = "LITHIUM_UPDATE_PREVIEW_BREAK_START";

    [STAThread]
    public static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is not { Length: > 0 } folder)
        {
            return 1;
        }

        var startsAfterUpdate = UpdateArguments.Parse(args) is { IsSwap: false, StagedPath: not null, Failure: null };
        if (startsAfterUpdate && Environment.GetEnvironmentVariable(BreakStartVariable) == "1")
        {
            return 7;
        }

        var paths = new AppPaths(Path.Combine(folder, "data"));
        return new LauncherHost(paths, @"Local\LithiumRR-UpdatePreview", arguments => CreateServices(folder, paths, arguments)).Run(args);
    }

    private static AppServices CreateServices(string folder, AppPaths paths, UpdateArguments arguments)
    {
        var client = new HttpClient(new LocalRelease(folder));
        return new AppServices(paths, ComponentManifest.LoadEmbedded(), new ServerDefaults(LocalRelease.Server, new PhotonSettings()), client, client)
        {
            IsPublicRelease = true,
            StartedWith = arguments
        };
    }
}
