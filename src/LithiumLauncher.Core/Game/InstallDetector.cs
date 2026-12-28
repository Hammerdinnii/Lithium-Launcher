using LithiumLauncher.Core.Components;

namespace LithiumLauncher.Core.Game;

public enum GameInstallState
{
    NotInstalled,
    Incomplete,
    DifferentBuild,
    UnknownBuild,
    Valid
}

public sealed record GameInstall(GameInstallState State, string? ExecutablePath, string Summary)
{
    public bool IsValid => State == GameInstallState.Valid;
}

public sealed class InstallDetector(GameTarget target)
{
    public GameInstall Detect(string installDirectory)
    {
        if (!Directory.Exists(installDirectory))
        {
            return new GameInstall(GameInstallState.NotInstalled, null, "The game is not installed yet.");
        }

        var executable = FindExecutable(installDirectory);
        var installed = DepotMetadata.ReadInstalledManifests(installDirectory);
        if (installed.TryGetValue(target.DepotId, out var manifest))
        {
            if (manifest == ulong.MaxValue)
            {
                return new GameInstall(GameInstallState.Incomplete, executable, "The last download did not finish.");
            }

            if (manifest != target.ManifestNumber)
            {
                return new GameInstall(GameInstallState.DifferentBuild, executable, $"This folder holds a different build, not {target.Label}.");
            }

            return executable is null
                ? new GameInstall(GameInstallState.Incomplete, null, "Some game files are missing.")
                : new GameInstall(GameInstallState.Valid, executable, $"Build {target.Label} is installed.");
        }

        return executable is null
            ? new GameInstall(GameInstallState.NotInstalled, null, "The game is not installed yet.")
            : new GameInstall(GameInstallState.UnknownBuild, executable, $"A game was found, but Steam has not confirmed it is build {target.Label}.");
    }

    public static string? FindExecutable(string installDirectory)
    {
        if (!File.Exists(Path.Combine(installDirectory, "GameAssembly.dll")))
        {
            return null;
        }

        return Directory.EnumerateFiles(installDirectory, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(path => Directory.Exists(Path.Combine(installDirectory, Path.GetFileNameWithoutExtension(path) + "_Data")))
            .Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }
}
