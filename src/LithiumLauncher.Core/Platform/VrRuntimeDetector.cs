using System.Text.Json;

namespace LithiumLauncher.Core.Platform;

public enum VrRuntime
{
    OpenXr,
    SteamVr,
    MetaQuestLink
}

public enum VrReadiness
{
    Unknown,
    Ready,
    SteamVrMissing,
    NothingFound
}

public sealed record VrFolders(string LocalAppData, string ProgramFiles, string ProgramFilesX86, string? OculusBase = null)
{
    public static VrFolders ForCurrentUser() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetEnvironmentVariable("OculusBase"));
}

public sealed class VrRuntimeDetector(IRegistryReader registry, VrFolders folders)
{
    private const int MaxPathFileBytes = 256 * 1024;

    private static readonly string[] OpenXrKeys =
    [
        @"HKEY_CURRENT_USER\SOFTWARE\Khronos\OpenXR\1",
        @"HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1"
    ];

    private static readonly string[] OculusKeys =
    [
        @"HKEY_LOCAL_MACHINE\SOFTWARE\Oculus VR, LLC\Oculus",
        @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Oculus VR, LLC\Oculus"
    ];

    private static readonly string[] SteamKeys =
    [
        @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 250820",
        @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 250820"
    ];

    public VrReadiness Check() => !registry.IsAvailable ? VrReadiness.Unknown
        : Find() is not { Count: > 0 } found ? VrReadiness.NothingFound
        : found.Contains(VrRuntime.SteamVr) ? VrReadiness.Ready
        : VrReadiness.SteamVrMissing;

    public bool? IsSteamVrInstalled() => Check() switch
    {
        VrReadiness.Unknown => null,
        VrReadiness.Ready => true,
        _ => false
    };

    public IReadOnlyList<VrRuntime> Find()
    {
        var found = new List<VrRuntime>();
        if (OpenXrKeys.Any(key => FileExists(registry.Read(key, "ActiveRuntime"))))
        {
            found.Add(VrRuntime.OpenXr);
        }

        if (FindSteamVrFolders().Any(folder =>
            FileExists(Combine(folder, "bin", "win64", "vrserver.exe")) || FileExists(Combine(folder, "bin", "vrclient_x64.dll"))))
        {
            found.Add(VrRuntime.SteamVr);
        }

        if (FindOculusFolders().Any(folder => FileExists(Combine(folder, "Support", "oculus-runtime", "OVRServer_x64.exe"))))
        {
            found.Add(VrRuntime.MetaQuestLink);
        }

        return found;
    }

    private IEnumerable<string?> FindSteamVrFolders() =>
    [
        .. ReadOpenVrPaths(),
        .. SteamKeys.Select(key => registry.Read(key, "InstallLocation")),
        Combine(registry.Read(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"), "steamapps", "common", "SteamVR"),
        Combine(folders.ProgramFilesX86, "Steam", "steamapps", "common", "SteamVR")
    ];

    private IEnumerable<string?> FindOculusFolders() =>
    [
        .. OculusKeys.Select(key => registry.Read(key, "Base")),
        folders.OculusBase,
        Combine(folders.ProgramFiles, "Oculus"),
        Combine(folders.ProgramFiles, "Meta Horizon")
    ];

    private IEnumerable<string?> ReadOpenVrPaths()
    {
        try
        {
            var file = new FileInfo(Combine(folders.LocalAppData, "openvr", "openvrpaths.vrpath") ?? "openvrpaths.vrpath");
            if (!file.Exists || file.Length > MaxPathFileBytes)
            {
                return [];
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("runtime", out var runtime)
                && runtime.ValueKind == JsonValueKind.Array
                ? runtime.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()).ToArray()
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static bool FileExists(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    private static string? Combine(string? root, params string[] parts) =>
        string.IsNullOrWhiteSpace(root) ? null : Path.Combine([root, .. parts]);
}
