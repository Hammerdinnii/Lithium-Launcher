using System.Text.Json;

namespace LithiumLauncher.Core.Steam;

public sealed class SteamTokenGuard : IAsyncDisposable
{
    public const string TokenFileName = "account.config";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan FinalSweepLimit = TimeSpan.FromSeconds(5);

    private static readonly EnumerationOptions Search = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    private readonly string _storageRoot;
    private readonly string _journalPath;
    private readonly HashSet<string> _baseline;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _watcher;
    private bool _disposed;

    private SteamTokenGuard(string storageRoot, string journalPath, HashSet<string> baseline)
    {
        _storageRoot = storageRoot;
        _journalPath = journalPath;
        _baseline = baseline;
        _watcher = Task.Run(WatchAsync);
    }

    public bool LeftoversRemain { get; private set; }

    public static string DefaultStorageRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IsolatedStorage");

    public static SteamTokenGuard Begin(string storageRoot, string journalPath)
    {
        Recover(storageRoot, journalPath);
        var baseline = FindTokenFiles(storageRoot).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var relative = baseline.Select(path => Path.GetRelativePath(storageRoot, path)).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        File.WriteAllText(journalPath, JsonSerializer.Serialize(relative));
        return new SteamTokenGuard(storageRoot, journalPath, baseline);
    }

    public static bool Recover(string storageRoot, string journalPath)
    {
        if (!File.Exists(journalPath))
        {
            return true;
        }

        string[] relative;
        try
        {
            relative = JsonSerializer.Deserialize<string[]>(File.ReadAllText(journalPath)) ?? [];
        }
        catch (JsonException)
        {
            relative = [];
        }

        var baseline = relative
            .Select(path => Path.GetFullPath(Path.Combine(storageRoot, path)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!Sweep(storageRoot, baseline))
        {
            return false;
        }

        File.Delete(journalPath);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _stop.CancelAsync().ConfigureAwait(false);
        await _watcher.ConfigureAwait(false);

        var deadline = DateTime.UtcNow + FinalSweepLimit;
        var clean = Sweep(_storageRoot, _baseline);
        while (!clean && DateTime.UtcNow < deadline)
        {
            await Task.Delay(PollInterval).ConfigureAwait(false);
            clean = Sweep(_storageRoot, _baseline);
        }

        LeftoversRemain = !clean;
        if (clean)
        {
            File.Delete(_journalPath);
        }

        _stop.Dispose();
    }

    private async Task WatchAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Sweep(_storageRoot, _baseline);
            try
            {
                await Task.Delay(PollInterval, _stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static bool Sweep(string storageRoot, HashSet<string> baseline)
    {
        var clean = true;
        foreach (var path in FindTokenFiles(storageRoot))
        {
            if (!baseline.Contains(path))
            {
                clean &= TryErase(path);
            }
        }

        return clean;
    }

    private static bool TryErase(string path)
    {
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                var zeros = new byte[Math.Min(stream.Length, 1 << 20)];
                stream.Write(zeros);
                stream.Flush(flushToDisk: true);
            }

            File.Delete(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<string> FindTokenFiles(string storageRoot)
    {
        if (!Directory.Exists(storageRoot))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateFiles(storageRoot, TokenFileName, Search).Select(Path.GetFullPath).ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
