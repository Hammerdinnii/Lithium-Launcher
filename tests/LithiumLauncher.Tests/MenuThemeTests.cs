using LithiumGameplay;

namespace LithiumLauncher.Tests;

public sealed class MenuThemeTests
{
    private static readonly ThemeColor Orange = Hex("D64100");
    private static readonly ThemeColor Red = Hex("B92B27");
    private static readonly ThemeColor CardTitle = Hex("B33600");

    public static TheoryData<string> PresetNames => new(ThemePresets.All.Select(preset => preset.Name));

    public static TheoryData<string> AnyColor => new(
        "000000", "0B0D12", "0F1F3D", "1E4FA8", "0000FF", "0F5E63", "1B6B3A", "00FF00", "F2C14E", "FFFF00", "C8501E", "F15A25", "8E1B2B", "C0202A",
        "FF0000", "D65A8A", "FF00FF", "4B1F7A", "5A6379", "707070", "777777", "808080", "B2A8A2", "F4F1EC", "FFFFFF");

    [Fact]
    public void DarkKeepsTheExactColorsOfVersion112()
    {
        var dark = MenuColors.For(ThemeChoice.LithiumDark)!;
        Assert.Same(MenuColors.Dark, dark);
        Assert.Equal(
            new[] { "#16181D", "#22252E", "#323744", "#464D60", "#5A6379", "#7A8294", "#ECEFF4", "#A8B0BE" },
            new[] { dark.Panel, dark.Card, dark.Raised, dark.Pressed, dark.Lifted, dark.Glow, dark.MainText, dark.MutedText }.Select(color => color.ToHex()));
        Assert.Equal("#FF773B", dark.Text(Orange).ToHex());
        Assert.InRange(dark.Text(Orange).ContrastWith(dark.Card), 5.7, 5.9);
        Assert.InRange(dark.Text(Red).ContrastWith(dark.Card), 5.7, 5.9);
        Assert.True(ThemeTones.Over(dark.Panel, dark.Glow, 0.3f).ContrastWith(dark.Panel) >= MenuColors.HoverContrast);
        Assert.Null(dark.Direction);
        Assert.Equal((4.5, 1.6, 2.1), (MenuColors.WarmTextContrast, MenuColors.HoverContrast, MenuColors.PressedContrast));
    }

    [Fact]
    public void OffHasNoColorsAtAll() => Assert.Null(MenuColors.For(ThemeChoice.LithiumDark with { Mode = ThemeMode.Off }));

    [Fact]
    public void TheNineWantedPresetsExist()
    {
        Assert.Equal(
            new[] { "Lithium Dark", "Midnight Blue", "Deep Purple", "Emerald", "Crimson", "Sunset Gradient", "Ocean Gradient", "Synthwave Gradient", "Aurora Gradient" },
            ThemePresets.All.Select(preset => preset.Name));
        Assert.Equal(Enum.GetValues<GradientDirection>(), ThemePresets.All.Where(preset => preset.Mode == ThemeMode.Gradient).Select(preset => preset.Direction).Distinct().Order());
    }

    [Theory]
    [MemberData(nameof(PresetNames))]
    public void EveryPresetIsReadableAndLightsUp(string name)
    {
        var preset = ThemePresets.All.Single(item => item.Name == name);
        var choice = ThemePresets.Apply(preset, ThemeChoice.LithiumDark);
        var colors = MenuColors.For(choice)!;
        Assert.Equal(name, ThemePresets.NameOf(choice));
        Assert.False(colors.IsLight);
        if (preset.Mode != ThemeMode.Dark)
        {
            Assert.Equal(preset.ColorA, colors.Start);
            Assert.Equal(preset.Mode == ThemeMode.Gradient ? preset.ColorB : preset.ColorA, colors.End);
        }

        foreach (var surface in Surfaces(colors))
        {
            Assert.True(colors.MainText.ContrastWith(surface) >= 6);
            Assert.True(colors.MutedText.ContrastWith(surface) >= 4.5);
            Assert.True(colors.Text(Orange).ContrastWith(surface) >= 4.4);
            Assert.True(colors.Text(CardTitle).ContrastWith(surface) >= 4.4);
            Assert.True(colors.Text(Red).ContrastWith(surface) >= 3.9);
        }

        foreach (var page in new[] { colors.Start, colors.End, colors.Panel, colors.Card })
        {
            var lit = ThemeTones.Over(page, colors.Glow, 0.3f);
            Assert.True(lit.Luminance > page.Luminance);
            Assert.True(lit.ContrastWith(page) >= 1.4);
            Assert.True(colors.MainText.ContrastWith(lit) >= 4.5);
            Assert.True(colors.Text(CardTitle).ContrastWith(lit) >= 2.7);
        }
    }

    [Theory]
    [MemberData(nameof(AnyColor))]
    public void AnySolidColorStaysExactAndReadable(string hex)
    {
        var colors = Solid(hex);
        Assert.Equal(Hex(hex), colors.Panel);
        Assert.Equal(colors.Panel.Luminance > 0.179, colors.IsLight);
        Assert.Equal(colors.Panel, colors.Surface("PrimarySolid", Hex("F9F3EF")));
        foreach (var surface in Surfaces(colors))
        {
            Assert.True(colors.MainText.ContrastWith(surface) >= 4.5);
            Assert.True(colors.MutedText.ContrastWith(surface) >= 4.45);
            Assert.True(colors.Text(Orange).ContrastWith(surface) >= 2.95);
            Assert.True(colors.Text(Red).ContrastWith(surface) >= 2.95);
        }

        Assert.True(colors.Card.ContrastWith(colors.Panel) >= 1.12);
        Assert.NotEqual(colors.Card.ToHex(), colors.Raised.ToHex());
    }

    [Theory]
    [MemberData(nameof(AnyColor))]
    public void ACardUnderTheMouseStandsOutOnAnyColor(string hex)
    {
        var colors = Solid(hex);
        foreach (var page in new[] { colors.Panel, colors.Card })
        {
            Assert.True(ThemeTones.Over(page, colors.Glow, 0.3f).ContrastWith(page) >= 1.15);
            Assert.True(colors.MainText.ContrastWith(ThemeTones.Over(page, colors.Glow, 0.3f)) >= 4.5);
            Assert.True(colors.MainText.ContrastWith(ThemeTones.Over(page, colors.Glow, 0.4f)) >= 4.5);
        }
    }

    [Theory]
    [InlineData("0F1F3D", true)]
    [InlineData("000000", true)]
    [InlineData("F4F1EC", false)]
    [InlineData("F2C14E", false)]
    [InlineData("FFFFFF", false)]
    public void DarkPagesGetALiftAndBrightPagesGetAShade(string hex, bool isLift)
    {
        var colors = Solid(hex);
        var lit = ThemeTones.Over(colors.Panel, colors.Glow, 0.3f);
        Assert.Equal(isLift, lit.Luminance > colors.Panel.Luminance);

        var card = colors.Control(Shade(0f, 0.3f, 0.4f, "000000"));
        Assert.Equal(colors.Glow, card.Surface);
        Assert.Equal(new[] { 0f, 0.3f, 0.4f }, card.SurfaceTints.Take(3).Select(tint => tint.Alpha));
        Assert.Equal(colors.MainText, card.Content);
    }

    [Theory]
    [InlineData("B33600")]
    [InlineData("D64100")]
    [InlineData("F15A25")]
    [InlineData("B92B27")]
    public void WarmTextKeepsARecognizableHueOnEveryPreset(string hex)
    {
        foreach (var preset in ThemePresets.All)
        {
            var text = MenuColors.For(ThemePresets.Apply(preset, ThemeChoice.LithiumDark))!.Text(Hex(hex));
            Assert.Equal(Hex(hex).Hue, text.Hue, 1f);
            Assert.True(text.Saturation >= 0.35f);
        }
    }

    [Fact]
    public void WarmTextGetsDarkerOnABrightPage()
    {
        var colors = Solid("F2C14E");
        var text = colors.Text(Hex("F15A25"));
        Assert.True(text.Luminance < Hex("F15A25").Luminance);
        Assert.Equal(Hex("F15A25").Hue, text.Hue, 1f);
        Assert.True(text.ContrastWith(colors.Panel) >= 4.5);
    }

    [Theory]
    [InlineData("D45427")]
    [InlineData("F15A25")]
    [InlineData("C34441")]
    public void SolidOrangeButtonsStayOnEveryTheme(string accent)
    {
        var button = new ControlColors(ThemeColor.White, new[] { Hex(accent), Hex(accent) }, ThemeColor.White, Plain);
        var gradientButton = button with { HasGradient = true };
        foreach (var colors in ThemePresets.All.Select(preset => MenuColors.For(ThemePresets.Apply(preset, ThemeChoice.LithiumDark))!).Append(Solid("F2C14E")).Append(Solid("FFFFFF")))
        {
            Assert.Same(button, colors.Control(button));
            Assert.Same(gradientButton, colors.Control(gradientButton));
            Assert.Equal(Hex(accent), colors.Surface("HighlightedAccent", Hex(accent)));
        }
    }

    private static readonly ControlColors WhiteChip = new(ThemeColor.White, new[] { Hex("FFFFFF"), Hex("E2E2E2"), Hex("CCCCCC"), Hex("FFFFFF"), Hex("FFFFFF", 0.4f) }, Hex("555555"), Enumerable.Repeat(ThemeColor.White, 5).ToArray());

    [Theory]
    [InlineData("F4F1EC", false)]
    [InlineData("F2C14E", true)]
    [InlineData("D65A8A", true)]
    [InlineData("0F1F3D", true)]
    [InlineData("0A2A5E", true)]
    public void AChipUnderTheMouseKeepsReadableText(string hex, bool getsBrighter)
    {
        var colors = Solid(hex);
        var chip = colors.Control(WhiteChip);
        var (rest, hover) = (chip.Surface.Times(chip.SurfaceTints[0]), chip.Surface.Times(chip.SurfaceTints[1]));
        Assert.Equal(colors.Panel, rest);
        Assert.Equal(getsBrighter, hover.Luminance > rest.Luminance);
        Assert.True(hover.ContrastWith(rest) >= MenuColors.HoverContrast);
        Assert.Equal(colors.MutedText, chip.Content);
        Assert.True(chip.Content.ContrastWith(hover) >= MenuColors.HoverTextContrast);
    }

    [Fact]
    public void AWhitePageKeepsTheChipTheGameDrew()
    {
        var chip = Solid("FFFFFF").Control(WhiteChip);
        Assert.Equal(WhiteChip, chip);
        Assert.True(chip.Content.ContrastWith(chip.Surface.Times(chip.SurfaceTints[1])) >= 4.5);
    }

    [Fact]
    public void ColorsThatTheModeDoesNotUseDoNotCountAsAChange()
    {
        var (a, b) = (Hex("123456"), Hex("654321"));
        var choice = new ThemeChoice(ThemeMode.Solid, a, b, GradientDirection.Diagonal);
        Assert.Equal(choice.WithoutUnusedColors(), (choice with { ColorB = a, Direction = GradientDirection.Horizontal }).WithoutUnusedColors());
        Assert.NotEqual(choice.WithoutUnusedColors(), (choice with { ColorA = b }).WithoutUnusedColors());
        var gradient = choice with { Mode = ThemeMode.Gradient };
        Assert.Equal(gradient, gradient.WithoutUnusedColors());
        Assert.Equal((choice with { Mode = ThemeMode.Dark }).WithoutUnusedColors(), (ThemeChoice.LithiumDark with { ColorA = b }).WithoutUnusedColors());
    }

    [Theory]
    [InlineData(GradientDirection.Vertical, 0f, 0f, 1f, 1f)]
    [InlineData(GradientDirection.Horizontal, 0f, 1f, 0f, 1f)]
    [InlineData(GradientDirection.Diagonal, 0f, 0.5f, 0.5f, 1f)]
    public void AGradientRunsInItsDirection(GradientDirection direction, float topLeft, float topRight, float bottomLeft, float bottomRight)
    {
        var (first, second) = (Hex("000000"), Hex("FFFFFF"));
        const int size = 65;
        var pixels = GradientImage.Pixels(first, second, direction, size);
        Assert.Equal(size * size, pixels.Length);
        Assert.Equal(topLeft, At(0, 0), 0.001f);
        Assert.Equal(topRight, At(size - 1, 0), 0.001f);
        Assert.Equal(bottomLeft, At(0, size - 1), 0.001f);
        Assert.Equal(bottomRight, At(size - 1, size - 1), 0.001f);
        Assert.Equal(0.5f, At(size / 2, size / 2), 0.001f);

        for (var step = 1; step < size; step++)
        {
            Assert.True(At(step, step) > At(step - 1, step - 1));
            Assert.InRange(At(step, step) - At(step - 1, step - 1), 0f, 1.01f / (size - 1));
        }

        float At(int column, int rowFromTop) => pixels[(size - 1 - rowFromTop) * size + column].Red;
    }

    [Theory]
    [InlineData(GradientDirection.Vertical)]
    [InlineData(GradientDirection.Horizontal)]
    [InlineData(GradientDirection.Diagonal)]
    public void AGradientMixesAllChannelsAndIsSolid(GradientDirection direction)
    {
        var (first, second) = (Hex("2B0F54"), Hex("98185A"));
        var middle = GradientImage.ColorAt(first, second, direction, 0.5f, 0.5f);
        Assert.True(middle.Matches(ThemeColor.Blend(first, second, 0.5f)));
        Assert.Equal(first, GradientImage.ColorAt(first, second, direction, -1f, -1f));
        Assert.True(second.Matches(GradientImage.ColorAt(first, second, direction, 2f, 2f)));
        Assert.All(GradientImage.Pixels(first, second, direction, 8), pixel => Assert.Equal(1f, pixel.Alpha));
        Assert.Equal(GradientImage.Size * GradientImage.Size, GradientImage.Pixels(first, second, direction).Length);
    }

    [Theory]
    [InlineData("000000", "FFFFFF")]
    [InlineData("0000FF", "FFFF00")]
    [InlineData("FFFFFF", "0F1F3D")]
    [InlineData("0B0D12", "F2C14E")]
    [InlineData("FF0000", "0000FF")]
    public void AGradientWithFarColorsStaysReadableAtBothEnds(string first, string second)
    {
        var colors = Gradient(first, second);
        foreach (var step in Enumerable.Range(0, 11))
        {
            Assert.True(colors.MainText.ContrastWith(ThemeColor.Blend(colors.Start, colors.End, step / 10f)) >= 4.45);
        }

        foreach (var page in new[] { colors.Start, colors.End, colors.Panel })
        {
            Assert.True(ThemeTones.Over(page, colors.Glow, 0.3f).ContrastWith(page) >= 1.1);
            Assert.True(colors.MainText.ContrastWith(ThemeTones.Over(page, colors.Glow, 0.4f)) >= 3);
        }
    }

    [Fact]
    public void AGradientKeepsItsDirectionAndItsMiddleColor()
    {
        foreach (var direction in Enum.GetValues<GradientDirection>())
        {
            var colors = MenuColors.For(new ThemeChoice(ThemeMode.Gradient, Hex("0A2A5E"), Hex("0A5662"), direction))!;
            Assert.Equal(direction, colors.Direction);
            Assert.Equal(ThemeColor.Blend(Hex("0A2A5E"), Hex("0A5662"), 0.5f), colors.Panel);
        }
    }

    [Fact]
    public void ThePresetButtonsWalkThroughAllPresetsAndBack()
    {
        var choice = ThemeChoice.LithiumDark;
        foreach (var preset in ThemePresets.All.Skip(1).Append(ThemePresets.All[0]))
        {
            choice = ThemePresets.Next(choice, 1);
            Assert.Equal(preset.Name, ThemePresets.NameOf(choice));
        }

        Assert.Equal("Aurora Gradient", ThemePresets.NameOf(ThemePresets.Next(choice, -1)));

        var custom = new ThemeChoice(ThemeMode.Solid, Hex("123456"), Hex("654321"), GradientDirection.Diagonal);
        Assert.Equal("Custom", ThemePresets.NameOf(custom));
        Assert.Equal("Lithium Dark", ThemePresets.NameOf(ThemePresets.Next(custom, 1)));
        Assert.Equal("Aurora Gradient", ThemePresets.NameOf(ThemePresets.Next(custom, -1)));
        Assert.Equal(custom with { Mode = ThemeMode.Dark }, ThemePresets.Next(custom, 1));
    }

    [Fact]
    public void HueStepsGoAroundTheColorWheel()
    {
        var color = Hex("1E4FA8");
        var turned = color;
        for (var step = 0; step < 24; step++)
        {
            var next = turned.WithHueMovedBy(ThemeChoice.HueStep);
            Assert.NotEqual(turned.ToHex(), next.ToHex());
            turned = next;
        }

        Assert.Equal(color.Hue, turned.Hue, 6f);
        Assert.Equal(color.Hue, color.WithHueMovedBy(ThemeChoice.HueStep).WithHueMovedBy(-ThemeChoice.HueStep).Hue, 2f);
    }

    [Theory]
    [MemberData(nameof(AnyColor))]
    public void EveryColorStepDoesSomething(string hex)
    {
        var color = Hex(hex);
        Assert.NotEqual(color.ToHex(), color.WithLightnessMovedBy(color.Value > 0.5f ? -ThemeChoice.BrightnessStep : ThemeChoice.BrightnessStep).ToHex());
        var visible = color.WithLightnessMovedBy(hex is "000000" or "0B0D12" ? 0.1f : hex is "FFFFFF" or "F4F1EC" ? -0.1f : 0f);
        Assert.NotEqual(visible.ToHex(), visible.WithHueMovedBy(ThemeChoice.HueStep).ToHex());
        Assert.NotEqual(visible.ToHex(), visible.WithHueMovedBy(-ThemeChoice.HueStep).ToHex());
    }

    [Fact]
    public void BrightnessStepsStopBeforeBlackAndWhite()
    {
        var (dark, bright) = (Hex("1E4FA8"), Hex("1E4FA8"));
        for (var step = 0; step < 40; step++)
        {
            (dark, bright) = (dark.WithLightnessMovedBy(-ThemeChoice.BrightnessStep), bright.WithLightnessMovedBy(ThemeChoice.BrightnessStep));
        }

        Assert.True(dark.Value is > 0.02f and < 0.1f);
        Assert.True(bright.Value > 0.9f && bright.Saturation > 0.01f);
        Assert.Equal(0.3f, Hex("1E4FA8", 0.3f).WithLightnessMovedBy(0.04f).Alpha, 0.001f);
    }

    [Fact]
    public void SwatchesAreDifferentColors() =>
        Assert.Equal(12, ThemeChoice.Swatches.Select(color => color.ToHex()).Distinct().Count());

    [Fact]
    public void AValidSettingIsReadAndCanBeWrittenAgain()
    {
        var choice = new ThemeChoice(ThemeMode.Gradient, Hex("2B0F54"), Hex("98185A"), GradientDirection.Diagonal);
        var (read, problem) = ThemeChoice.Read(choice.Mode.ToString(), choice.ColorA.ToHex(), choice.ColorB.ToHex(), choice.Direction.ToString());
        Assert.Null(problem);
        Assert.Equal(choice, read);
        Assert.Equal((choice, null), ThemeChoice.Read(" gradient ", "2b0f54", " #98185a", "DIAGONAL"));
        Assert.Equal((ThemeChoice.LithiumDark, null), ThemeChoice.Read("Dark", "#0F1F3D", "#4B1F7A", "Vertical"));
    }

    [Theory]
    [InlineData("Solid", "#12345", "#4B1F7A", "Vertical", "color A")]
    [InlineData("Solid", "blue", "#4B1F7A", "Vertical", "color A")]
    [InlineData("Solid", "", "#4B1F7A", "Vertical", "color A")]
    [InlineData("Solid", null, "#4B1F7A", "Vertical", "color A")]
    [InlineData("Solid", "#+12345", "#4B1F7A", "Vertical", "color A")]
    [InlineData("Solid", "##123456", "#4B1F7A", "Vertical", "color A")]
    [InlineData("Gradient", "#0F1F3D", "#GGGGGG", "Vertical", "color B")]
    [InlineData("Gradient", "#0F1F3D", "#4B1F7A99", "Vertical", "color B")]
    [InlineData("Gradient", "#0F1F3D", "#4B1F7A", "Sideways", "direction")]
    [InlineData("Gradient", "#0F1F3D", "#4B1F7A", "1", "direction")]
    [InlineData("Rainbow", "#0F1F3D", "#4B1F7A", "Vertical", "mode")]
    [InlineData("Off", "#0F1F3D", "#4B1F7A", "Vertical", "mode")]
    [InlineData("2", "#0F1F3D", "#4B1F7A", "Vertical", "mode")]
    [InlineData(null, null, null, null, "mode")]
    public void ABrokenSettingFallsBackToLithiumDark(string? mode, string? colorA, string? colorB, string? direction, string reason)
    {
        var (choice, problem) = ThemeChoice.Read(mode, colorA, colorB, direction);
        Assert.Contains(reason, problem);
        Assert.Equal(ThemeMode.Dark, choice.Mode);
        Assert.Equal("Lithium Dark", ThemePresets.NameOf(choice));
        Assert.Same(MenuColors.Dark, MenuColors.For(choice));
        Assert.NotNull(MenuColors.For(choice with { Mode = ThemeMode.Gradient }));
    }

    [Fact]
    public void AColorThatIsNotUsedDoesNotBreakTheTheme()
    {
        var (solid, problem) = ThemeChoice.Read("Solid", "#123456", "broken", "broken");
        Assert.Null(problem);
        Assert.Equal((ThemeMode.Solid, Hex("123456"), ThemeChoice.LithiumDark.ColorB), (solid.Mode, solid.ColorA, solid.ColorB));
        Assert.Null(ThemeChoice.Read("Dark", "broken", null, null).Problem);
    }

    [Fact]
    public void ColorAAndColorBAreChangedOnTheirOwn()
    {
        var choice = ThemeChoice.LithiumDark.WithColor(isSecond: false, Hex("111111")).WithColor(isSecond: true, Hex("222222"));
        Assert.Equal((Hex("111111"), Hex("222222")), (choice.ColorA, choice.ColorB));
        Assert.Equal((Hex("111111"), Hex("222222")), (choice.ColorOf(isSecond: false), choice.ColorOf(isSecond: true)));
    }

    [Fact]
    public void GradientThenSolidThenOffGivesBackEveryOriginalColor()
    {
        var game = new Dictionary<int, (ThemeColor Original, string Role, bool IsOwn)>
        {
            [1] = (Hex("F9F3EF"), "PrimarySolid", false),
            [2] = (Hex("FFFFFF"), "SecondarySolid", false),
            [3] = (Hex("393939"), "MainPrimary", false),
            [4] = (Hex("B33600"), "CardPrimary", false),
            [5] = (Hex("DB9100"), "gold star", true),
            [6] = (Hex("B36B00"), "dark gold star", true),
            [7] = (Hex("FFFFFF", 0.8f), "bottom bar", true)
        };
        var shown = game.ToDictionary(item => item.Key, item => item.Value.Original);
        var ledger = new ColorLedger();

        foreach (var choice in new[]
        {
            new ThemeChoice(ThemeMode.Gradient, Hex("4A1648"), Hex("8C331C"), GradientDirection.Vertical),
            new ThemeChoice(ThemeMode.Gradient, Hex("FFFFFF"), Hex("F2C14E"), GradientDirection.Diagonal),
            new ThemeChoice(ThemeMode.Solid, Hex("F2C14E"), default, default),
            ThemeChoice.LithiumDark,
            new ThemeChoice(ThemeMode.Solid, Hex("0F1F3D"), default, default)
        })
        {
            Show(null);
            Assert.Equal(game.ToDictionary(item => item.Key, item => item.Value.Original), shown);

            var colors = MenuColors.For(choice)!;
            Show(colors);
            Assert.Equal(colors.Panel, shown[1]);
            Assert.Equal(colors.MainText, shown[3]);
            Assert.Equal(colors.Text(Hex("DB9100")), shown[5]);
            Assert.Equal(Hex("FFFFFF", 0.8f), shown[7]);
        }

        Show(null);
        Assert.Equal(game.ToDictionary(item => item.Key, item => item.Value.Original), shown);

        void Show(MenuColors? colors)
        {
            foreach (var (id, (original, role, isOwn)) in game)
            {
                var fromPalette = isOwn ? Hex("393939") : original;
                var themed = colors is null ? fromPalette : role.EndsWith("Solid", StringComparison.Ordinal) ? colors.Surface(role, fromPalette) : colors.Text(fromPalette);
                shown[id] = ledger.Switch(id, colors, shown[id], themed, isOwn);
            }

            if (colors is null)
            {
                ledger.Clear();
            }
        }
    }

    private static IEnumerable<ThemeColor> Surfaces(MenuColors colors) => new[] { colors.Start, colors.End, colors.Panel, colors.Card, colors.Raised };

    private static readonly ThemeColor[] Plain = Enumerable.Repeat(ThemeColor.White, 5).ToArray();

    private static ControlColors Shade(float rest, float hover, float pressed, string color) =>
        new(Hex(color), new[] { rest, hover, pressed, rest, rest }.Select(alpha => ThemeColor.White with { Alpha = alpha }).ToArray(), Hex("393939"), Plain);

    private static MenuColors Solid(string hex) => MenuColors.For(new ThemeChoice(ThemeMode.Solid, Hex(hex), default, default))!;

    private static MenuColors Gradient(string first, string second) =>
        MenuColors.For(new ThemeChoice(ThemeMode.Gradient, Hex(first), Hex(second), GradientDirection.Vertical))!;

    private static ThemeColor Hex(string hex, float alpha = 1f) => ThemeColor.FromHex(hex, alpha);
}
