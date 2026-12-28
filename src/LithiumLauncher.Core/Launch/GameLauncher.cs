using System.Diagnostics;
using System.Globalization;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Redirector;

namespace LithiumLauncher.Core.Launch;

public sealed class GameLauncher(ComponentManifest manifest, SetupInspector inspector, ILauncherLog log)
{
    public async Task SyncSettingsAsync(LauncherConfig config, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(config.InstallDirectory, manifest.Redirector.ConfigFile!);
        if (ServerUrlPolicy.Evaluate(config.ServerUrl).IsUsable
            && config.Photon.IsComplete
            && File.Exists(manifest.Redirector.GetEntryPointPath(config.InstallDirectory))
            && !RedirectorConfig.IsCurrent(path, config))
        {
            await RedirectorConfig.WriteAsync(path, config, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<Process> StartAsync(LauncherConfig config, CancellationToken cancellationToken = default)
    {
        await SyncSettingsAsync(config, cancellationToken).ConfigureAwait(false);
        var report = await inspector.InspectAsync(config, cancellationToken).ConfigureAwait(false);
        if (!report.IsReady)
        {
            throw new LauncherException(report.Quarantine?.Summary ?? report.FirstProblem!.Message);
        }

        var start = BuildStartInfo(config, report.Install.ExecutablePath!);
        log.Info($"launch: starting in {config.LaunchMode} mode");
        return Process.Start(start) ?? throw new LauncherException("The game could not be started.");
    }

    internal ProcessStartInfo BuildStartInfo(LauncherConfig config, string executablePath)
    {
        var start = new ProcessStartInfo(executablePath)
        {
            WorkingDirectory = Path.GetDirectoryName(executablePath)!,
            UseShellExecute = false
        };

        foreach (var argument in manifest.Game.LaunchArguments[config.LaunchMode].Concat(LaunchFlagParser.Parse(config.CustomLaunchFlags)))
        {
            start.ArgumentList.Add(argument);
        }

        var appId = manifest.Game.AppId.ToString(CultureInfo.InvariantCulture);
        start.Environment["SteamAppId"] = appId;
        start.Environment["SteamGameId"] = appId;
        return start;
    }
}
