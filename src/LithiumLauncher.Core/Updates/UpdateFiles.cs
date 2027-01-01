using System.Text.RegularExpressions;
using LithiumLauncher.Core.Components;

namespace LithiumLauncher.Core.Updates;

public static partial class UpdateFiles
{
    public const string PartialSuffix = ".part";
    public const string BackupSuffix = ".old";
    public const string IncomingSuffix = ".new";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static string GetStagedPath(AppPaths paths, string version) => Path.Combine(paths.Updates, $"LithiumRR-Launcher-{version}.exe");

    public static string? ResolveStaged(AppPaths paths, string? path)
    {
        if (path is null || !TryNormalize(path, out var full))
        {
            return null;
        }

        var folder = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths.Updates)));
        return string.Equals(Path.GetDirectoryName(full), folder.FullName, PathComparison)
            && StagedPattern().IsMatch(Path.GetFileName(full))
            && folder.LinkTarget is null
            && new FileInfo(full).LinkTarget is null
                ? full
                : null;
    }

    public static string? ResolveTarget(AppPaths paths, string? path)
    {
        if (path is null || !TryNormalize(path, out var full))
        {
            return null;
        }

        var name = Path.GetFileName(full);
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
            && !IsSame(Path.GetDirectoryName(full)!, Path.GetFullPath(paths.Updates))
            && File.Exists(full)
            && IsWindowsProgram(full)
                ? full
                : null;
    }

    public static bool IsWindowsProgram(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Span<byte> header = stackalloc byte[64];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length || !header.StartsWith("MZ"u8))
        {
            return false;
        }

        var offset = BitConverter.ToInt32(header[60..]);
        if (offset < header.Length || offset > stream.Length - 4)
        {
            return false;
        }

        stream.Position = offset;
        Span<byte> signature = stackalloc byte[4];
        stream.ReadExactly(signature);
        return signature.SequenceEqual("PE\0\0"u8);
    }

    public static async Task<FileStream> OpenVerifiedAsync(string path, string sha256, CancellationToken cancellationToken = default)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        try
        {
            var actual = await Sha256Hash.ComputeAsync(stream, cancellationToken).ConfigureAwait(false);
            return Sha256Hash.Matches(sha256, actual) ? stream : throw new ComponentIntegrityException("The launcher update", sha256, actual);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsSame(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), PathComparison);

    private static bool TryNormalize(string path, out string full)
    {
        full = "";
        try
        {
            if (!Path.IsPathFullyQualified(path))
            {
                return false;
            }

            full = Path.GetFullPath(path);
            return Path.GetFileName(full).Length > 0;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"\ALithiumRR-Launcher-[0-9][0-9A-Za-z.-]{0,140}\.exe\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StagedPattern();
}
