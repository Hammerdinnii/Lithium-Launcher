using System.IO.Compression;
using System.Security.Cryptography;
using LithiumLauncher.Core.Archives;
using LithiumLauncher.Core.Components;

namespace LithiumLauncher.Core.Trust;

public enum TrustState
{
    NotInstalled,
    CannotVerify,
    Modified,
    Verified
}

public sealed record ComponentTrust(
    ComponentDescriptor Component,
    TrustState State,
    string? InstalledSha256,
    int FilesChecked,
    IReadOnlyList<string> Problems);

public sealed class ComponentInspector(ComponentStore store)
{
    private static readonly string[] GuardedFolders = ["BepInEx/plugins", "BepInEx/patchers", "BepInEx/core", "dotnet"];

    public async Task<ComponentTrust> InspectAsync(
        ComponentDescriptor component,
        string installDirectory,
        CancellationToken cancellationToken = default)
    {
        var entryPoint = component.GetEntryPointPath(installDirectory);
        if (!File.Exists(entryPoint))
        {
            return new ComponentTrust(component, TrustState.NotInstalled, null, 0, []);
        }

        try
        {
            var installedHash = await Sha256Hash.ComputeFileAsync(entryPoint, cancellationToken).ConfigureAwait(false);
            if (component.Kind == ComponentKind.File)
            {
                return Sha256Hash.Matches(component.Sha256, installedHash)
                    ? new ComponentTrust(component, TrustState.Verified, installedHash, 1, [])
                    : new ComponentTrust(component, TrustState.Modified, installedHash, 1, [component.EntryPoint]);
            }

            await using var archive = await store.TryOpenCachedAsync(component, cancellationToken).ConfigureAwait(false);
            if (archive is null)
            {
                return new ComponentTrust(component, TrustState.CannotVerify, installedHash, 0, []);
            }

            return await CompareAsync(component, archive, installDirectory, installedHash, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new ComponentTrust(component, TrustState.CannotVerify, null, 0, []);
        }
    }

    public async Task<IReadOnlyList<string>> FindUnexpectedLibrariesAsync(
        ComponentManifest manifest,
        string installDirectory,
        IEnumerable<string>? knownLibraries = null,
        CancellationToken cancellationToken = default)
    {
        var expected = new HashSet<string>(knownLibraries ?? [], StringComparer.OrdinalIgnoreCase) { manifest.Redirector.EntryPoint };
        var known = expected.Count;
        await using (var archive = await store.TryOpenCachedAsync(manifest.BepInEx, cancellationToken).ConfigureAwait(false))
        {
            if (archive is not null)
            {
                using var zip = SafeZipExtractor.OpenArchive(archive);
                expected.UnionWith(SafeZipExtractor.ListFiles(zip).Select(item => item.RelativePath));
            }
        }

        var hasArchive = expected.Count > known;
        var unexpected = new List<string>();
        foreach (var folder in GuardedFolders)
        {
            var path = Path.Combine(installDirectory, folder);
            if (!Directory.Exists(path) || (!hasArchive && folder is "BepInEx/core" or "dotnet"))
            {
                continue;
            }

            unexpected.AddRange(Directory
                .EnumerateFiles(path, "*.dll", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(installDirectory, file).Replace('\\', '/'))
                .Where(file => !expected.Contains(file)));
        }

        return unexpected.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static async Task<ComponentTrust> CompareAsync(
        ComponentDescriptor component,
        Stream archive,
        string installDirectory,
        string installedHash,
        CancellationToken cancellationToken)
    {
        using var zip = SafeZipExtractor.OpenArchive(archive);
        var root = component.GetInstallRoot(installDirectory);
        var files = SafeZipExtractor.ListFiles(zip);
        var problems = new List<string>();
        foreach (var (relativePath, entry) in files)
        {
            if (!await MatchesAsync(entry, Path.Combine(root, relativePath), cancellationToken).ConfigureAwait(false))
            {
                problems.Add(relativePath);
            }
        }

        var state = problems.Count == 0 ? TrustState.Verified : TrustState.Modified;
        return new ComponentTrust(component, state, installedHash, files.Count, problems);
    }

    private static async Task<bool> MatchesAsync(ZipArchiveEntry entry, string path, CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != entry.Length)
        {
            return false;
        }

        await using var source = entry.Open();
        var expected = await SHA256.HashDataAsync(source, cancellationToken).ConfigureAwait(false);
        return Sha256Hash.Matches(Sha256Hash.Format(expected), await Sha256Hash.ComputeFileAsync(path, cancellationToken).ConfigureAwait(false));
    }
}
