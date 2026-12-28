using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Core.Diagnostics;

public sealed record SupportBundle(string FilePath, IReadOnlyList<string> Files, IReadOnlyDictionary<string, int> Redactions);

public sealed class SupportBundleExporter(AppPaths paths)
{
    private const int MaxLogBytes = 5 * 1024 * 1024;
    private const int LauncherLogFiles = 3;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public async Task<SupportBundle> ExportAsync(
        LauncherConfig config,
        SetupReport? setup,
        string outputDirectory,
        RedactionContext? context = null,
        CancellationToken cancellationToken = default)
    {
        var redactor = new Redactor(context ?? RedactionContext.FromEnvironment(config.Photon.Values()));
        var totals = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var documents = new List<(string Name, string Text)>();
        foreach (var (name, path) in FindLogs(config))
        {
            var raw = await ReadTailAsync(path, cancellationToken).ConfigureAwait(false);
            var result = await Task.Run(() => redactor.Redact(raw), cancellationToken).ConfigureAwait(false);
            foreach (var (category, count) in result.Counts)
            {
                totals[category] = totals.GetValueOrDefault(category) + count;
            }

            documents.Add((name, result.Text));
        }

        documents.Add(("summary.json", redactor.Redact(BuildSummary(config, setup, totals)).Text));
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

        var gameLog = Path.Combine(config.InstallDirectory, "BepInEx", "LogOutput.log");
        if (File.Exists(gameLog))
        {
            yield return ("BepInEx/LogOutput.log", gameLog);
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

    private static string BuildSummary(LauncherConfig config, SetupReport? setup, IReadOnlyDictionary<string, int> totals) =>
        JsonSerializer.Serialize(
            new
            {
                Launcher = BuildInfo.Version,
                OperatingSystem = RuntimeInformation.OSDescription,
                Architecture = RuntimeInformation.OSArchitecture.ToString(),
                Mode = config.LaunchMode.ToString(),
                ServerConfigured = ServerUrlPolicy.Evaluate(config.ServerUrl).IsUsable,
                PhotonConfigured = config.Photon.IsComplete,
                Setup = setup?.Steps.Select(step => new { Step = step.Step.ToString(), State = step.State.ToString(), step.Message }),
                Removed = totals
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
