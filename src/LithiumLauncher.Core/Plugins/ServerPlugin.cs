using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LithiumLauncher.Core.Components;

namespace LithiumLauncher.Core.Plugins;

public sealed partial record ServerPlugin(string Id, string Version, Uri DownloadUrl, string Sha256, bool Required, bool Enabled)
{
    public const string Folder = "BepInEx/plugins";

    private static readonly string[] ReservedNames =
    [
        "RecNetPlugin", "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    [JsonIgnore]
    public string RelativePath => GetRelativePath(Id);

    public static string GetRelativePath(string id) => $"{Folder}/{id}.dll";

    public static bool IsSafeId(string? id) =>
        id is not null
        && IdPattern().IsMatch(id)
        && !ReservedNames.Contains(id.Split('.')[0], StringComparer.OrdinalIgnoreCase);

    public ComponentDescriptor ToComponent() => new()
    {
        Id = $"plugin:{Id}",
        DisplayName = Id,
        Version = Version,
        Kind = ComponentKind.File,
        Url = DownloadUrl,
        Sha256 = Sha256,
        SizeBytes = 0,
        EntryPoint = RelativePath,
        License = "",
        Homepage = DownloadUrl
    };

    public static ServerPlugin? Read(JsonElement element, Uri? server)
    {
        if (element.ValueKind != JsonValueKind.Object
            || ReadText(element, "id") is not { } id || !IsSafeId(id)
            || ReadText(element, "version") is not { } version || !VersionPattern().IsMatch(version)
            || ReadText(element, "sha256") is not { } sha256 || !Sha256Hash.IsPinned(sha256) || sha256.Any(char.IsAsciiLetterUpper)
            || PluginSource.Parse(ReadText(element, "downloadUrl"), server) is not { } address
            || ReadFlag(element, "required", missing: false) is not { } required
            || ReadFlag(element, "enabled", missing: true) is not { } enabled)
        {
            return null;
        }

        return new ServerPlugin(id, version, address, sha256, required, enabled);
    }

    private static string? ReadText(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? PlainText.Read(value) : null;

    private static bool? ReadFlag(JsonElement element, string name, bool missing) =>
        !element.TryGetProperty(name, out var value) ? missing : value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}(-[0-9A-Za-z.-]{1,32})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}

public sealed class ServerPluginList : IReadOnlyList<ServerPlugin>, IEquatable<ServerPluginList>
{
    public const int MaxEntries = 20;

    private readonly ServerPlugin[] _plugins;

    public ServerPluginList(IEnumerable<ServerPlugin> plugins, int rejected = 0)
    {
        _plugins = [.. plugins];
        Rejected = rejected;
    }

    public static ServerPluginList Empty { get; } = new([]);

    public int Rejected { get; }

    public int Count => _plugins.Length;

    public ServerPlugin this[int index] => _plugins[index];

    public static ServerPluginList Parse(JsonElement? value, Uri? server)
    {
        if (value is not { ValueKind: JsonValueKind.Array } entries)
        {
            return Empty;
        }

        var accepted = new List<ServerPlugin>();
        foreach (var entry in entries.EnumerateArray().Take(MaxEntries))
        {
            if (ServerPlugin.Read(entry, server) is { } plugin
                && !accepted.Exists(known => string.Equals(known.Id, plugin.Id, StringComparison.OrdinalIgnoreCase)))
            {
                accepted.Add(plugin);
            }
        }

        return new ServerPluginList(accepted, entries.GetArrayLength() - accepted.Count);
    }

    public IEnumerable<ServerPlugin> GetWanted(bool includeOptional) =>
        _plugins.Where(plugin => plugin.Enabled && (plugin.Required || includeOptional));

    public bool Equals(ServerPluginList? other) => other is not null && _plugins.SequenceEqual(other._plugins);

    public override bool Equals(object? obj) => Equals(obj as ServerPluginList);

    public override int GetHashCode() => _plugins.Aggregate(0, HashCode.Combine);

    public IEnumerator<ServerPlugin> GetEnumerator() => _plugins.AsEnumerable().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
