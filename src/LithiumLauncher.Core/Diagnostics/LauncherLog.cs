using System.Globalization;

namespace LithiumLauncher.Core.Diagnostics;

public interface ILauncherLog
{
    void Info(string message);

    void Warn(string message);

    void Error(string message, Exception? exception = null);
}

public sealed class NullLauncherLog : ILauncherLog
{
    public static NullLauncherLog Instance { get; } = new();

    public void Info(string message)
    {
    }

    public void Warn(string message)
    {
    }

    public void Error(string message, Exception? exception = null)
    {
    }
}

public sealed class LogTail(int capacity = 200)
{
    private readonly Queue<string> _lines = new();

    public void Clear()
    {
        lock (_lines)
        {
            _lines.Clear();
        }
    }

    public void Add(string line)
    {
        lock (_lines)
        {
            _lines.Enqueue(line);
            while (_lines.Count > capacity)
            {
                _lines.Dequeue();
            }
        }
    }

    public override string ToString()
    {
        lock (_lines)
        {
            return string.Join('\n', _lines);
        }
    }
}

public sealed class FileLauncherLog(AppPaths paths, Func<Redactor> redactor, LogTail? tail = null) : ILauncherLog
{
    private const int KeepFiles = 7;

    private readonly object _gate = new();
    private bool _pruned;

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private void Write(string level, string message)
    {
        var now = DateTimeOffset.UtcNow;
        var safe = redactor().Redact(message).Text;
        tail?.Add($"{now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} {safe}");
        var line = $"{now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}Z {level} {safe}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(paths.LogsDirectory);
                Prune();
                var name = $"launcher-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log";
                File.AppendAllText(Path.Combine(paths.LogsDirectory, name), line);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private void Prune()
    {
        if (_pruned)
        {
            return;
        }

        _pruned = true;
        foreach (var old in Directory.EnumerateFiles(paths.LogsDirectory, "launcher-*.log").OrderDescending(StringComparer.Ordinal).Skip(KeepFiles))
        {
            File.Delete(old);
        }
    }
}
