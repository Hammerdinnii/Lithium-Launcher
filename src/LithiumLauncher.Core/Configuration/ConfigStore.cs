using System.Text.Json;

namespace LithiumLauncher.Core.Configuration;

public sealed record ConfigLoadResult(LauncherConfig Config, string? Warning);

public sealed class ConfigStore(AppPaths paths, ServerDefaults defaults)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    public string FilePath => paths.ConfigFile;

    public LauncherConfig CreateDefault() => ApplyDefaults(new LauncherConfig());

    public ConfigLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new ConfigLoadResult(CreateDefault(), null);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(FilePath), Options)
                ?? throw new JsonException("The configuration file is empty.");
            return new ConfigLoadResult(ApplyDefaults(Clean(parsed)), null);
        }
        catch (JsonException)
        {
            var backup = FilePath + ".invalid";
            File.Move(FilePath, backup, overwrite: true);
            return new ConfigLoadResult(
                CreateDefault(),
                $"The settings file could not be read, so defaults were restored. The old file was kept as {Path.GetFileName(backup)}.");
        }
    }

    public LauncherConfig Save(LauncherConfig config)
    {
        var clean = Clean(config);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(RemoveDefaults(clean), Options));
        File.Move(temporary, FilePath, overwrite: true);
        return ApplyDefaults(clean);
    }

    private static LauncherConfig Clean(LauncherConfig config)
    {
        var photon = config.Photon ?? new PhotonSettings();
        return config with
        {
            SchemaVersion = LauncherConfig.CurrentSchemaVersion,
            InstallDirectory = (config.InstallDirectory ?? "").Trim(),
            ServerUrl = (config.ServerUrl ?? "").Trim(),
            LaunchMode = Enum.IsDefined(config.LaunchMode) ? config.LaunchMode : LaunchMode.Screen,
            CustomLaunchFlags = (config.CustomLaunchFlags ?? "").Trim(),
            Photon = new PhotonSettings
            {
                RealtimeAppId = (photon.RealtimeAppId ?? "").Trim(),
                VoiceAppId = (photon.VoiceAppId ?? "").Trim(),
                ChatAppId = (photon.ChatAppId ?? "").Trim()
            }
        };
    }

    private LauncherConfig ApplyDefaults(LauncherConfig config) => config with
    {
        InstallDirectory = Fill(config.InstallDirectory, paths.DefaultInstallDirectory),
        ServerUrl = Fill(config.ServerUrl, defaults.ServerUrl),
        Photon = new PhotonSettings
        {
            RealtimeAppId = Fill(config.Photon.RealtimeAppId, defaults.Photon.RealtimeAppId),
            VoiceAppId = Fill(config.Photon.VoiceAppId, defaults.Photon.VoiceAppId),
            ChatAppId = Fill(config.Photon.ChatAppId, defaults.Photon.ChatAppId)
        }
    };

    private LauncherConfig RemoveDefaults(LauncherConfig config) => config with
    {
        ServerUrl = Strip(config.ServerUrl, defaults.ServerUrl),
        Photon = new PhotonSettings
        {
            RealtimeAppId = Strip(config.Photon.RealtimeAppId, defaults.Photon.RealtimeAppId),
            VoiceAppId = Strip(config.Photon.VoiceAppId, defaults.Photon.VoiceAppId),
            ChatAppId = Strip(config.Photon.ChatAppId, defaults.Photon.ChatAppId)
        }
    };

    private static string Fill(string value, string fallback) => value.Length == 0 ? fallback : value;

    private static string Strip(string value, string fallback) =>
        string.Equals(value, fallback, StringComparison.OrdinalIgnoreCase) ? "" : value;
}
