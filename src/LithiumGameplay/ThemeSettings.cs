using BepInEx.Configuration;
using BepInEx.Logging;

namespace LithiumGameplay;

internal sealed class ThemeSettings
{
    public static readonly ThemeChoice Off = ThemeChoice.LithiumDark with { Mode = ThemeMode.Off };

    private const string Section = "Menus";

    private readonly ConfigFile _config;
    private readonly ConfigEntry<bool> _isOn;
    private readonly ConfigEntry<string> _mode;
    private readonly ConfigEntry<string> _colorA;
    private readonly ConfigEntry<string> _colorB;
    private readonly ConfigEntry<string> _direction;

    public ThemeSettings(ConfigFile config, ManualLogSource log)
    {
        var standard = ThemeChoice.LithiumDark;
        _config = config;
        _isOn = config.Bind(Section, "DarkMode2D", true, "Own colors for the flat 2D menus. The older 3D menus never change.");
        _mode = config.Bind(Section, "ThemeMode", standard.Mode.ToString(), "Dark, Solid (color A), or Gradient (color A to color B).");
        _colorA = config.Bind(Section, "ColorA", standard.ColorA.ToHex(), "A color such as #0F1F3D.");
        _colorB = config.Bind(Section, "ColorB", standard.ColorB.ToHex(), "A color such as #4B1F7A. Only used by Gradient.");
        _direction = config.Bind(Section, "GradientDirection", standard.Direction.ToString(), "Vertical, Horizontal, or Diagonal. Only used by Gradient.");
        (Choice, var problem) = ThemeChoice.Read(_mode.Value, _colorA.Value, _colorB.Value, _direction.Value);
        if (problem is not null)
        {
            log.LogWarning($"The menu theme falls back to Lithium Dark, because {problem}.");
        }
    }

    public bool IsOn => _isOn.Value;

    public ThemeChoice Choice { get; private set; }

    public ThemeChoice Shown => IsOn ? Choice.WithoutUnusedColors() : Off;

    public void Save(bool isOn, ThemeChoice choice)
    {
        var savesEachTime = _config.SaveOnConfigSet;
        _config.SaveOnConfigSet = false;
        Choice = choice;
        _isOn.Value = isOn;
        _mode.Value = choice.Mode.ToString();
        _colorA.Value = choice.ColorA.ToHex();
        _colorB.Value = choice.ColorB.ToHex();
        _direction.Value = choice.Direction.ToString();
        _config.SaveOnConfigSet = savesEachTime;
        _config.Save();
    }
}
