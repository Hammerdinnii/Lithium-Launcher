using System.Security.Cryptography;
using LithiumLauncher.Core.Components;

namespace LithiumLauncher.Core.Game;

public sealed record GameFileReport(int Checked, IReadOnlyList<string> Missing, IReadOnlyList<string> Damaged)
{
    public bool IsIntact => Checked > 0 && Missing.Count == 0 && Damaged.Count == 0;

    public int ProblemCount => Missing.Count + Damaged.Count;
}

public sealed class GameFileVerifier(GameTarget target)
{
    public async Task<GameFileReport?> VerifyAsync(
        string installDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var manifestPath = DepotMetadata.GetManifestPath(installDirectory, target.DepotId, target.ManifestNumber);
        if (!DepotMetadata.HasIntactManifest(manifestPath))
        {
            return null;
        }

        IReadOnlyList<DepotFile> files;
        try
        {
            files = DepotMetadata.ReadManifest(manifestPath);
        }
        catch (Exception exception) when (exception is InvalidDataException or OverflowException)
        {
            return null;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDirectory));
        var missing = new List<string>();
        var damaged = new List<string>();
        var totalBytes = Math.Max(1, files.Sum(file => file.Size));
        long checkedBytes = 0;
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.GetFullPath(Path.Combine(root, file.RelativePath));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return null;
            }

            var info = new FileInfo(path);
            if (!info.Exists)
            {
                missing.Add(file.RelativePath);
            }
            else if (info.Length != file.Size || !await MatchesAsync(path, file, cancellationToken).ConfigureAwait(false))
            {
                damaged.Add(file.RelativePath);
            }

            checkedBytes += file.Size;
            progress?.Report((double)checkedBytes / totalBytes);
        }

        return new GameFileReport(files.Count, missing, damaged);
    }

    private static async Task<bool> MatchesAsync(string path, DepotFile file, CancellationToken cancellationToken)
    {
        if (file.Size == 0)
        {
            return true;
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, useAsync: true);
        var hash = await SHA1.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return string.Equals(Convert.ToHexString(hash), file.Sha1, StringComparison.OrdinalIgnoreCase);
    }
}
