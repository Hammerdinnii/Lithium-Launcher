namespace LithiumLauncher.Core.Launch;

public sealed class GameLogs
{
    public const string CurrentName = "LogOutput.log";
    public const string PreviousName = "LogOutput.previous.log";
    public const string ErrorName = "ErrorLog.log";

    private const string LoaderCrashPattern = "preloader_*.log";

    private static readonly TimeSpan FileClockTolerance = TimeSpan.FromMilliseconds(100);

    private readonly string _installDirectory;
    private readonly LogFollower? _loader;
    private readonly LogFollower? _unity;
    private readonly HashSet<string> _oldLoaderCrashes;

    private GameLogs(string installDirectory, LogFollower? loader, LogFollower? unity)
    {
        _installDirectory = installDirectory;
        _loader = loader;
        _unity = unity;
        _oldLoaderCrashes = FindLoaderCrashes(installDirectory).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static string GetPath(string installDirectory) => Path.Combine(installDirectory, "BepInEx", CurrentName);

    public static GameLogs Begin(string installDirectory, string? unityLog = null)
    {
        var path = GetPath(installDirectory);
        var unity = unityLog is null ? null : new LogFollower(unityLog, DateTime.UtcNow - FileClockTolerance);
        try
        {
            if (File.Exists(path))
            {
                File.Move(path, Path.Combine(installDirectory, "BepInEx", PreviousName), overwrite: true);
            }

            return new GameLogs(installDirectory, new LogFollower(path), unity);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new GameLogs(installDirectory, null, unity);
        }
    }

    public static IEnumerable<string> FindLoaderCrashes(string installDirectory)
    {
        try
        {
            return Directory.Exists(installDirectory)
                ? Directory.GetFiles(installDirectory, LoaderCrashPattern).OrderDescending(StringComparer.OrdinalIgnoreCase)
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public bool HasNewLoaderCrash() => FindLoaderCrashes(_installDirectory)
        .Any(path => !_oldLoaderCrashes.Contains(path) && new FileInfo(path) is { Exists: true, Length: > 0 });

    public IReadOnlyList<string> ReadNewLines(bool gameHasClosed) => _loader?.ReadNewLines(gameHasClosed) ?? [];

    public IReadOnlyList<string> ReadNewUnityLines(bool gameHasClosed) => _unity?.ReadNewLines(gameHasClosed) ?? [];
}
