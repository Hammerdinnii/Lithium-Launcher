using System.IO.Compression;

namespace LithiumLauncher.Core.Archives;

public sealed class UnsafeArchiveException(string message) : LauncherException(message);

public sealed record ZipExtractionLimits(int MaxEntries, long MaxTotalBytes)
{
    public static ZipExtractionLimits Default { get; } = new(5_000, 1L << 30);
}

public static class SafeZipExtractor
{
    private const int UnixFileTypeMask = 0xF000;
    private const int UnixDirectory = 0x4000;
    private const int UnixRegularFile = 0x8000;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static async Task<IReadOnlyList<string>> ExtractAsync(
        Stream archiveStream,
        string destination,
        IProgress<double>? progress = null,
        ZipExtractionLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        limits ??= ZipExtractionLimits.Default;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));

        using var archive = OpenArchive(archiveStream);
        var plan = Plan(archive, root, limits);

        Directory.CreateDirectory(root);
        var written = new List<string>(plan.Count);
        long remaining = limits.MaxTotalBytes;
        for (var index = 0; index < plan.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = plan[index];
            RejectReparsePoints(root, item.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(item.FullPath)!);
            remaining -= await WriteEntryAsync(item, remaining, cancellationToken).ConfigureAwait(false);
            written.Add(item.RelativePath);
            progress?.Report((index + 1d) / plan.Count);
        }

        return written;
    }

    public static IReadOnlyList<(string RelativePath, ZipArchiveEntry Entry)> ListFiles(ZipArchive archive) =>
        archive.Entries
            .Select(entry => (Path: NormalizeEntryPath(entry), Entry: entry))
            .Where(item => item.Path is not null)
            .Select(item => (item.Path!, item.Entry))
            .ToList();

    public static ZipArchive OpenArchive(Stream stream)
    {
        try
        {
            return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException exception)
        {
            throw new LauncherException("The archive is damaged and cannot be opened.", exception);
        }
    }

    private static List<PlannedEntry> Plan(ZipArchive archive, string root, ZipExtractionLimits limits)
    {
        if (archive.Entries.Count > limits.MaxEntries)
        {
            throw new UnsafeArchiveException("The archive contains too many files.");
        }

        var plan = new List<PlannedEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var (relative, entry) in ListFiles(archive))
        {
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new UnsafeArchiveException("The archive tries to write outside the install folder.");
            }

            if (!seen.Add(relative))
            {
                throw new UnsafeArchiveException("The archive contains the same file twice.");
            }

            total += entry.Length;
            if (total > limits.MaxTotalBytes)
            {
                throw new UnsafeArchiveException("The archive expands to more data than expected.");
            }

            plan.Add(new PlannedEntry(entry, relative, full));
        }

        return plan;
    }

    private static string? NormalizeEntryPath(ZipArchiveEntry entry)
    {
        var name = entry.FullName.Replace('\\', '/');
        var isDirectory = name.EndsWith('/');
        var type = (entry.ExternalAttributes >> 16) & UnixFileTypeMask;
        if (type != 0 && type != UnixRegularFile && type != UnixDirectory)
        {
            throw new UnsafeArchiveException("The archive contains a link or special file.");
        }

        var segments = (isDirectory ? name[..^1] : name).Split('/');
        if (segments.Any(segment => !IsSafeSegment(segment)))
        {
            throw new UnsafeArchiveException("The archive contains an unsafe file path.");
        }

        return isDirectory || type == UnixDirectory ? null : string.Join('/', segments);
    }

    private static bool IsSafeSegment(string segment)
    {
        if (segment.Length == 0 || segment is "." or "..")
        {
            return false;
        }

        if (segment.EndsWith('.') || segment.EndsWith(' '))
        {
            return false;
        }

        if (segment.Any(character => character < ' ' || character is ':' or '*' or '?' or '"' or '<' or '>' or '|'))
        {
            return false;
        }

        return !ReservedNames.Contains(segment.Split('.')[0]);
    }

    private static void RejectReparsePoints(string root, string relativePath)
    {
        var current = root;
        foreach (var segment in relativePath.Split('/'))
        {
            current = Path.Combine(current, segment);
            var info = new FileInfo(current);
            if (info.LinkTarget is not null || (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            {
                throw new UnsafeArchiveException("The install folder contains a link where a normal file or folder is expected.");
            }
        }
    }

    private static async Task<long> WriteEntryAsync(PlannedEntry item, long remaining, CancellationToken cancellationToken)
    {
        await using var source = item.Entry.Open();
        await using var target = new FileStream(item.FullPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        var buffer = new byte[1 << 16];
        long written = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            written += read;
            if (written > remaining)
            {
                throw new UnsafeArchiveException("The archive expands to more data than expected.");
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return written;
    }

    private sealed record PlannedEntry(ZipArchiveEntry Entry, string RelativePath, string FullPath);
}
