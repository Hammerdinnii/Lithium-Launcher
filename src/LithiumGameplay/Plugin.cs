using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace LithiumGameplay;

[BepInPlugin(Id, "LithiumGameplay", "1.1.2")]
[BepInDependency("net.rec.plugin", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    private const string Id = "net.lithiumrr.gameplay";
    private const string RedirectorSettings = "net.rec.plugin.cfg";

    private readonly CancellationTokenSource _closing = new();

    public override void Load()
    {
        try
        {
            var settings = new HudSettings(Config);
            var feed = StartFeed();
            Hud.Connect(settings, () => feed?.Current, Log);
            AddComponent<Hud>();
            StartDarkMode(settings);
            Log.LogInfo($"Ready. Press {settings.ToggleKey} in the game to show the overlay.");
        }
        catch (Exception exception)
        {
            Log.LogWarning($"The overlay is off, because it could not start: {exception.Message}");
        }
    }

    private void StartDarkMode(HudSettings settings)
    {
        try
        {
            DarkMode.Connect(settings.DarkMenus, settings.DarkKey, Log);
            AddComponent<DarkMode>();
            Log.LogInfo($"2D RRUI dark mode is {(settings.DarkMenus.Value ? "on" : "off")}. Press {settings.DarkKey} to switch it.");
        }
        catch (Exception exception)
        {
            Log.LogWarning($"Dark menus are not available, because they could not start: {exception.Message}");
        }
    }

    public override bool Unload()
    {
        _closing.Cancel();
        return base.Unload();
    }

    private GameplayFeed? StartFeed()
    {
        var path = Path.Combine(Paths.ConfigPath, RedirectorSettings);
        if ((File.Exists(path) ? ServerAddress.Find(File.ReadAllText(path)) : null) is not { } server)
        {
            Log.LogWarning("No server address was found, so the overlay only shows its timer.");
            return null;
        }

        var feed = new GameplayFeed(server, Log);
        _ = Task.Run(() => feed.RunAsync(_closing.Token));
        return feed;
    }
}

internal sealed class HudSettings
{
    public HudSettings(ConfigFile config)
    {
        ToggleKey = ReadKey(config, "Show or hide the overlay", KeyCode.F8);
        TimerKey = ReadKey(config, "Start or stop the timer", KeyCode.F9);
        ResetKey = ReadKey(config, "Reset the timer", KeyCode.F10);
        DarkKey = ReadKey(config, "Switch dark menus on or off", KeyCode.F7);
        DarkMenus = config.Bind("Menus", "DarkMode2D", true, "Dark colors for the flat 2D menus. The older 3D menus never change.");
        ShowAtStart = config.Bind("Overlay", "Show at start", false).Value;
        Scale = config.Bind("Overlay", "Scale", 1f, new ConfigDescription("Size of the overlay.", new AcceptableValueRange<float>(0.5f, 3f))).Value;
        Top = config.Bind("Overlay", "Distance from the top", 0.26f, new ConfigDescription("Part of the screen height. The standard value keeps the game's own buttons free.", new AcceptableValueRange<float>(0f, 0.9f))).Value;
        Names = new HudKeys(ToggleKey.ToString(), TimerKey.ToString(), ResetKey.ToString(), DarkKey.ToString());
    }

    public KeyCode ToggleKey { get; }

    public KeyCode TimerKey { get; }

    public KeyCode ResetKey { get; }

    public KeyCode DarkKey { get; }

    public ConfigEntry<bool> DarkMenus { get; }

    public bool ShowAtStart { get; }

    public float Scale { get; }

    public float Top { get; }

    public HudKeys Names { get; }

    private static KeyCode ReadKey(ConfigFile config, string name, KeyCode standard) =>
        Enum.TryParse<KeyCode>(config.Bind("Keys", name, standard.ToString(), "A Unity key name, such as F8 or K.").Value, ignoreCase: true, out var key)
            ? key
            : standard;
}
