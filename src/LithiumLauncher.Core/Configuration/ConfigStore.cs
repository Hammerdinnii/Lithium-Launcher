using System.Text.Json;

namespace LithiumLauncher.Core.Configuration;

public sealed record ConfigLoadResult(LauncherConfig Overrides, string? Warning);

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

    public ConfigLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new ConfigLoadResult(new LauncherConfig(), null);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(FilePath), Options)
                ?? throw new JsonException("The configuration file is empty.");
            return new ConfigLoadResult(KeepOverrides(parsed), null);
        }
        catch (JsonException)
        {
            var backup = FilePath + ".invalid";
            File.Move(FilePath, backup, overwrite: true);
            return new ConfigLoadResult(
                new LauncherConfig(),
                $"The settings file could not be read, so defaults were restored. The old file was kept as {Path.GetFileName(backup)}.");
        }
    }

    public LauncherConfig Save(LauncherConfig config)
    {
        var overrides = KeepOverrides(config);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(overrides, Options));
        File.Move(temporary, FilePath, overwrite: true);
        return overrides;
    }

    public LauncherConfig Resolve(LauncherConfig overrides, RemoteConfig? remote)
    {
        var photon = remote?.Photon ?? defaults.Photon;
        return overrides with
        {
            InstallDirectory = Fill(overrides.InstallDirectory, paths.DefaultInstallDirectory),
            ServerUrl = Fill(overrides.ServerUrl, defaults.ServerUrl),
            Photon = new PhotonSettings
            {
                RealtimeAppId = Fill(overrides.Photon.RealtimeAppId, photon.RealtimeAppId),
                VoiceAppId = Fill(overrides.Photon.VoiceAppId, photon.VoiceAppId),
                ChatAppId = Fill(overrides.Photon.ChatAppId, photon.ChatAppId)
            }
        };
    }

    private LauncherConfig KeepOverrides(LauncherConfig config)
    {
        var photon = config.Photon ?? new PhotonSettings();
        return config with
        {
            SchemaVersion = LauncherConfig.CurrentSchemaVersion,
            InstallDirectory = Strip(config.InstallDirectory, paths.DefaultInstallDirectory),
            ServerUrl = Strip(config.ServerUrl, defaults.ServerUrl),
            LaunchMode = Enum.IsDefined(config.LaunchMode) ? config.LaunchMode : LaunchMode.Screen,
            CustomLaunchFlags = (config.CustomLaunchFlags ?? "").Trim(),
            Photon = new PhotonSettings
            {
                RealtimeAppId = Strip(photon.RealtimeAppId, defaults.Photon.RealtimeAppId),
                VoiceAppId = Strip(photon.VoiceAppId, defaults.Photon.VoiceAppId),
                ChatAppId = Strip(photon.ChatAppId, defaults.Photon.ChatAppId)
            }
        };
    }

    private static string Fill(string value, string fallback) => value.Length == 0 ? fallback : value;

    private static string Strip(string? value, string fallback)
    {
        var trimmed = (value ?? "").Trim();
        return string.Equals(trimmed, fallback, StringComparison.OrdinalIgnoreCase) ? "" : trimmed;
    }
}
