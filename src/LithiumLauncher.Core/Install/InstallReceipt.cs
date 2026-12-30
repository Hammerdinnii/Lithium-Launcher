using System.Text.Json;
using System.Text.Json.Serialization;
using LithiumLauncher.Core.Game;

namespace LithiumLauncher.Core.Install;

public sealed record InstallReceipt
{
    public const string FileName = ".lithium-launcher.json";

    private const int MaxBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Directory { get; init; } = "";

    public bool CreatedByLauncher { get; init; }

    public IReadOnlyList<string> Files { get; init; } = [];

    public IReadOnlyList<string> Plugins { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DamagedGameFiles { get; init; }

    [JsonIgnore]
    public string? GameFileProblem => DamagedGameFiles switch
    {
        null => null,
        <= 0 => "The game files could not be checked.",
        1 => "1 game file is missing or damaged.",
        { } count => $"{count} game files are missing or damaged."
    };

    public static string GetPath(string installDirectory) => Path.Combine(installDirectory, FileName);

    public static InstallReceipt? Read(string installDirectory)
    {
        try
        {
            var file = new FileInfo(GetPath(installDirectory));
            return file.Exists && file.Length <= MaxBytes
                ? JsonSerializer.Deserialize<InstallReceipt>(File.ReadAllText(file.FullName), Options) is { } receipt
                    ? receipt with { Directory = receipt.Directory ?? "", Files = receipt.Files ?? [], Plugins = receipt.Plugins ?? [] }
                    : null
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void ClaimNewFolder(string installDirectory)
    {
        var isNew = !System.IO.Directory.Exists(installDirectory) || !System.IO.Directory.EnumerateFileSystemEntries(installDirectory).Any();
        if (isNew)
        {
            new InstallReceipt { Directory = Normalize(installDirectory), CreatedByLauncher = true }.Write(installDirectory);
        }
    }

    public static void RecordFiles(string installDirectory, IEnumerable<string> files)
    {
        var receipt = ReadOrCreate(installDirectory);
        var recorded = files.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!receipt.Files.SequenceEqual(recorded, StringComparer.Ordinal))
        {
            (receipt with { Files = recorded }).Write(installDirectory);
        }
    }

    public static void RecordPlugins(string installDirectory, IEnumerable<string> plugins)
    {
        var receipt = ReadOrCreate(installDirectory);
        var recorded = plugins.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!receipt.Plugins.SequenceEqual(recorded, StringComparer.Ordinal))
        {
            (receipt with { Plugins = recorded }).Write(installDirectory);
        }
    }

    public static string? RecordGameFileCheck(string installDirectory, GameFileReport? report)
    {
        var previous = ReadOrCreate(installDirectory);
        var current = previous with { DamagedGameFiles = report is { IsIntact: true } ? null : report?.ProblemCount ?? 0 };
        if (current.DamagedGameFiles != previous.DamagedGameFiles)
        {
            current.Write(installDirectory);
        }

        return current.GameFileProblem;
    }

    public bool Claims(string installDirectory) =>
        CreatedByLauncher && string.Equals(Directory, Normalize(installDirectory), StringComparison.OrdinalIgnoreCase);

    private static InstallReceipt ReadOrCreate(string installDirectory) =>
        Read(installDirectory) ?? new InstallReceipt { Directory = Normalize(installDirectory) };

    private static string Normalize(string directory) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

    private void Write(string installDirectory)
    {
        System.IO.Directory.CreateDirectory(installDirectory);
        var temporary = GetPath(installDirectory) + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Options));
        File.Move(temporary, GetPath(installDirectory), overwrite: true);
    }
}
