using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Launch;

namespace LithiumLauncher.Core.Diagnostics;

public sealed record SupportBundleRequest(LauncherConfig Config, RedactionContext Privacy)
{
    public SetupReport? Setup { get; init; }

    public GameSessionSummary? LastSession { get; init; }
}

public sealed record SupportBundle(string FilePath, IReadOnlyList<string> Files, IReadOnlyDictionary<string, int> Redactions);

public sealed class SupportBundleExporter(AppPaths paths)
{
    private const int MaxLogBytes = 5 * 1024 * 1024;
    private const int LauncherLogFiles = 3;
    private const int LoaderCrashFiles = 2;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public async Task<SupportBundle> ExportAsync(
        SupportBundleRequest request,
        string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        var redactor = new Redactor(request.Privacy);
        var totals = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var documents = new List<(string Name, string Text)>();
        foreach (var (name, path) in FindLogs(request.Config))
        {
            var raw = await ReadTailAsync(path, cancellationToken).ConfigureAwait(false);
            var result = await Task.Run(() => redactor.Redact(raw), cancellationToken).ConfigureAwait(false);
            foreach (var (category, count) in result.Counts)
            {
                totals[category] = totals.GetValueOrDefault(category) + count;
            }

            documents.Add((name, result.Text));
        }

        documents.Add(("summary.json", redactor.Redact(BuildSummary(request, totals, text => redactor.Redact(text).Text)).Text));
        if (documents.Any(document => !redactor.IsClean(document.Text)))
        {
            throw new LauncherException("The support bundle was not created because some private details could not be removed safely.");
        }

        Directory.CreateDirectory(outputDirectory);
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var destination = Path.Combine(outputDirectory, $"LithiumRR-Support-{stamp}.zip");
        await WriteArchiveAsync(destination, documents, cancellationToken).ConfigureAwait(false);
        return new SupportBundle(destination, documents.Select(document => document.Name).ToArray(), totals);
    }

    private IEnumerable<(string Name, string Path)> FindLogs(LauncherConfig config)
    {
        if (Directory.Exists(paths.LogsDirectory))
        {
            foreach (var path in Directory
                .EnumerateFiles(paths.LogsDirectory, "launcher-*.log")
                .OrderDescending(StringComparer.Ordinal)
                .Take(LauncherLogFiles))
            {
                yield return ($"launcher/{Path.GetFileName(path)}", path);
            }
        }

        foreach (var name in new[] { GameLogs.CurrentName, GameLogs.PreviousName, GameLogs.ErrorName })
        {
            var path = Path.Combine(config.InstallDirectory, "BepInEx", name);
            if (File.Exists(path))
            {
                yield return ($"BepInEx/{name}", path);
            }
        }

        foreach (var path in GameLogs.FindLoaderCrashes(config.InstallDirectory).Take(LoaderCrashFiles))
        {
            yield return ($"BepInEx/{Path.GetFileName(path)}", path);
        }
    }

    private static async Task<string> ReadTailAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var truncated = stream.Length > MaxLogBytes;
        if (truncated)
        {
            stream.Seek(-MaxLogBytes, SeekOrigin.End);
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        if (truncated)
        {
            await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        }

        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string BuildSummary(SupportBundleRequest request, IReadOnlyDictionary<string, int> totals, Func<string, string> clean) =>
        JsonSerializer.Serialize(
            new
            {
                Launcher = BuildInfo.Version,
                OperatingSystem = RuntimeInformation.OSDescription,
                Architecture = RuntimeInformation.OSArchitecture.ToString(),
                Mode = request.Config.LaunchMode.ToString(),
                ServerConfigured = ServerUrlPolicy.Evaluate(request.Config.ServerUrl).IsUsable,
                PhotonConfigured = request.Config.Photon.IsComplete,
                Setup = request.Setup?.Steps.Select(step => new { Step = step.Step.ToString(), State = step.State.ToString(), Message = clean(step.Message) }),
                LastSession = request.LastSession is { } session
                    ? new
                    {
                        session.ExitCode,
                        session.Seconds,
                        Mode = session.Mode.ToString(),
                        Problem = session.Problem?.Kind.ToString(),
                        Message = clean(session.Problem?.Message ?? "")
                    }
                    : null,
                Removed = totals.Select(item => new { What = item.Key, Count = item.Value })
            },
            JsonOptions);

    private static async Task WriteArchiveAsync(
        string destination,
        IReadOnlyList<(string Name, string Text)> documents,
        CancellationToken cancellationToken)
    {
        var temporary = destination + ".tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                foreach (var (name, text) in documents)
                {
                    await using var entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
                    await entry.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).ConfigureAwait(false);
                }
            }

            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
