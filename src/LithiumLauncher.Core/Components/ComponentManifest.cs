using System.Text.Json;
using System.Text.Json.Serialization;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.Core.Components;

[JsonConverter(typeof(JsonStringEnumConverter<ComponentKind>))]
public enum ComponentKind
{
    Zip,
    File
}

public sealed record GameTarget
{
    public required string Label { get; init; }

    public required uint AppId { get; init; }

    public required uint DepotId { get; init; }

    public required string ManifestId { get; init; }

    public required IReadOnlyDictionary<LaunchMode, IReadOnlyList<string>> LaunchArguments { get; init; }

    public int RequiredFreeGigabytes { get; init; } = 10;

    [JsonIgnore]
    public ulong ManifestNumber => ulong.Parse(ManifestId, System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record ComponentDescriptor
{
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    public required string Version { get; init; }

    public required ComponentKind Kind { get; init; }

    public required Uri Url { get; init; }

    public required string Sha256 { get; init; }

    public required long SizeBytes { get; init; }

    public required string EntryPoint { get; init; }

    public string InstallPath { get; init; } = "";

    public string? ConfigFile { get; init; }

    public required string License { get; init; }

    public required Uri Homepage { get; init; }

    public string GetInstallRoot(string installDirectory) =>
        InstallPath.Length == 0 ? installDirectory : Path.Combine(installDirectory, InstallPath);

    public string GetEntryPointPath(string installDirectory) => Path.Combine(GetInstallRoot(installDirectory), EntryPoint);
}

public sealed record UnityLibraryPin(string Version, string Sha256, long SizeBytes);

public sealed record UnityLibraryCatalog
{
    public required string UrlTemplate { get; init; }

    public required IReadOnlyList<UnityLibraryPin> Pins { get; init; }

    public ComponentDescriptor? Find(string version)
    {
        var pin = Pins.FirstOrDefault(item => item.Version == version);
        return pin is null
            ? null
            : new ComponentDescriptor
            {
                Id = ComponentManifest.UnityLibrariesId,
                DisplayName = $"Unity {version} reference libraries",
                Version = version,
                Kind = ComponentKind.Zip,
                Url = new Uri(UrlTemplate.Replace("{VERSION}", version, StringComparison.Ordinal)),
                Sha256 = pin.Sha256,
                SizeBytes = pin.SizeBytes,
                EntryPoint = "UnityEngine.CoreModule.dll",
                InstallPath = "BepInEx/unity-libs",
                License = "See the BepInEx project",
                Homepage = new Uri("https://unity.bepinex.dev/")
            };
    }
}

public sealed record ComponentManifest
{
    public const string DepotDownloaderId = "depotdownloader";
    public const string BepInExId = "bepinex";
    public const string RedirectorId = "redirector";
    public const string UnityLibrariesId = "unity-libraries";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public required int SchemaVersion { get; init; }

    public required GameTarget Game { get; init; }

    public required IReadOnlyList<ComponentDescriptor> Components { get; init; }

    public required UnityLibraryCatalog UnityLibraries { get; init; }

    [JsonIgnore]
    public ComponentDescriptor DepotDownloader => Get(DepotDownloaderId);

    [JsonIgnore]
    public ComponentDescriptor BepInEx => Get(BepInExId);

    [JsonIgnore]
    public ComponentDescriptor Redirector => Get(RedirectorId);

    public ComponentDescriptor Get(string id) =>
        Components.FirstOrDefault(component => component.Id == id)
        ?? throw new LauncherException($"The component manifest has no entry for '{id}'.");

    public static ComponentManifest LoadEmbedded()
    {
        using var stream = typeof(ComponentManifest).Assembly.GetManifestResourceStream("components.json")
            ?? throw new LauncherException("The embedded component manifest is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static ComponentManifest Parse(string json)
    {
        ComponentManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ComponentManifest>(json, Options)
                ?? throw new LauncherException("The component manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new LauncherException("The component manifest is not valid.", exception);
        }

        manifest.Validate();
        return manifest;
    }

    private void Validate()
    {
        if (SchemaVersion != 1)
        {
            throw new LauncherException($"Component manifest schema {SchemaVersion} is not supported.");
        }

        if (!ulong.TryParse(Game.ManifestId, out _))
        {
            throw new LauncherException("The Steam manifest ID is not valid.");
        }

        if (Game.RequiredFreeGigabytes is < 1 or > 1000)
        {
            throw new LauncherException("The free disk space the game needs is not valid.");
        }

        if (Components.Select(component => component.Id).Distinct(StringComparer.Ordinal).Count() != Components.Count)
        {
            throw new LauncherException("The component manifest lists the same component twice.");
        }

        var unityLibraries = UnityLibraries.Pins.Select(pin => UnityLibraries.Find(pin.Version)!);
        foreach (var component in Components.Concat(unityLibraries))
        {
            if (!Sha256Hash.IsPinned(component.Sha256))
            {
                throw new LauncherException($"{component.DisplayName} has no valid SHA-256 pin, so it cannot be installed.");
            }

            if (component.Url.Scheme != Uri.UriSchemeHttps)
            {
                throw new LauncherException($"{component.DisplayName} must be downloaded over https.");
            }

            if (component.SizeBytes <= 0)
            {
                throw new LauncherException($"{component.DisplayName} has no valid size.");
            }
        }

        _ = DepotDownloader;
        _ = BepInEx;
        _ = Redirector;
    }
}
