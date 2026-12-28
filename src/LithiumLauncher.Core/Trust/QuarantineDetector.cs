using LithiumLauncher.Core.Archives;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Core.Trust;

public sealed record QuarantineReport(IReadOnlyList<string> Files)
{
    public const string RepairLabel = "Repair Missing Files";

    public string Summary => $"{Describe(Files.Count == 1 ? "A LithiumRR file" : $"{Files.Count} LithiumRR files")} {Advice}";

    public string Detail => $"{ShortDetail} {Advice}";

    public string ShortDetail
    {
        get
        {
            var name = Path.GetFileName(Files[0]);
            return Describe(Files.Count == 1 ? name : $"{name} and {Files.Count - 1} more {(Files.Count == 2 ? "file" : "files")}");
        }
    }

    private string Advice =>
        $"Antivirus tools sometimes remove files like {(Files.Count == 1 ? "this one" : "these")}. "
        + $"Click {RepairLabel} to put {(Files.Count == 1 ? "it" : "them")} back. "
        + $"If {(Files.Count == 1 ? "it disappears" : "they disappear")} again, open Windows Security, then Protection history, and allow {(Files.Count == 1 ? "it" : "them")}.";

    private string Describe(string what) => $"{what} {(Files.Count == 1 ? "was installed but is" : "were installed but are")} gone now.";
}

public sealed class QuarantineDetector(ComponentManifest manifest, ComponentStore store)
{
    public async Task<QuarantineReport?> DetectAsync(string installDirectory, CancellationToken cancellationToken = default)
    {
        var expected = InstallReceipt.Read(installDirectory)?.Files ?? [];
        if (expected.Count == 0 && WasFinishedBefore(installDirectory))
        {
            expected = await ListLibrariesAsync(cancellationToken).ConfigureAwait(false);
        }

        var gone = expected.Where(file => IsGone(Path.Combine(installDirectory, file))).ToArray();
        return gone.Length == 0 ? null : new QuarantineReport(gone);
    }

    public async Task<IReadOnlyList<string>> ListLibrariesAsync(CancellationToken cancellationToken = default)
    {
        var files = new List<string> { manifest.BepInEx.EntryPoint };
        await using (var archive = await store.TryOpenCachedAsync(manifest.BepInEx, cancellationToken).ConfigureAwait(false))
        {
            if (archive is not null)
            {
                using var zip = SafeZipExtractor.OpenArchive(archive);
                files.AddRange(SafeZipExtractor.ListFiles(zip).Select(item => item.RelativePath).Where(IsLibrary));
            }
        }

        files.Add(manifest.Redirector.EntryPoint);
        return files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static bool IsLibrary(string path) =>
        path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    private static bool IsGone(string path)
    {
        if (!File.Exists(path))
        {
            return true;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileProblem.IsAntivirusBlock(exception);
        }
    }

    private bool WasFinishedBefore(string installDirectory) =>
        manifest.Redirector.ConfigFile is { } config && File.Exists(Path.Combine(installDirectory, config));
}
