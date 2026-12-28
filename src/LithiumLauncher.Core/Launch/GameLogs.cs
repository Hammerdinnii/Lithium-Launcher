using System.Text;

namespace LithiumLauncher.Core.Launch;

public sealed class GameLogs
{
    public const string CurrentName = "LogOutput.log";
    public const string PreviousName = "LogOutput.previous.log";
    public const string ErrorName = "ErrorLog.log";

    private const string LoaderCrashPattern = "preloader_*.log";
    private const int ChunkBytes = 1024 * 1024;

    private readonly string _installDirectory;
    private readonly bool _isFresh;
    private readonly HashSet<string> _oldLoaderCrashes;
    private readonly StringBuilder _pending = new();
    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private long _position;

    private GameLogs(string installDirectory, bool isFresh)
    {
        _installDirectory = installDirectory;
        _isFresh = isFresh;
        _oldLoaderCrashes = FindLoaderCrashes(installDirectory).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static string GetPath(string installDirectory) => Path.Combine(installDirectory, "BepInEx", CurrentName);

    public static GameLogs Begin(string installDirectory)
    {
        var path = GetPath(installDirectory);
        try
        {
            if (File.Exists(path))
            {
                File.Move(path, Path.Combine(installDirectory, "BepInEx", PreviousName), overwrite: true);
            }

            return new GameLogs(installDirectory, isFresh: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new GameLogs(installDirectory, isFresh: false);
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

    public IReadOnlyList<string> ReadNewLines(bool gameHasClosed)
    {
        var lines = new List<string>();
        if (!_isFresh)
        {
            return lines;
        }

        try
        {
            using var stream = new FileStream(GetPath(_installDirectory), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < _position)
            {
                _position = 0;
                _pending.Clear();
                _decoder.Reset();
            }

            var added = stream.Length - _position;
            if (added > 0)
            {
                Append(stream, (int)Math.Min(added, ChunkBytes));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return lines;
        }

        var parts = _pending.ToString().Split('\n');
        _pending.Clear();
        lines.AddRange(parts[..^1].Select(line => line.TrimEnd('\r')));
        if (gameHasClosed)
        {
            lines.Add(parts[^1]);
        }
        else
        {
            _pending.Append(parts[^1]);
        }

        return lines;
    }

    private void Append(FileStream stream, int bufferSize)
    {
        var bytes = new byte[bufferSize];
        var text = new char[bufferSize + 1];
        stream.Seek(_position, SeekOrigin.Begin);
        while (stream.Read(bytes) is > 0 and var read)
        {
            _position += read;
            _pending.Append(text, 0, _decoder.GetChars(bytes.AsSpan(0, read), text, flush: false));
        }
    }
}
