using System.Reflection;

namespace LithiumLauncher.Core;

public static class BuildInfo
{
    public const string RepositorySlug = "Hammerdinnii/Lithium-Launcher";
    public const string ReleaseAssetName = "LithiumRR-Launcher-win-x64.exe";

    public static string RepositoryUrl => $"https://github.com/{RepositorySlug}";

    public static string Version
    {
        get
        {
            var informational = typeof(BuildInfo).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            var separator = informational.IndexOf('+');
            return separator < 0 ? informational : informational[..separator];
        }
    }
}
