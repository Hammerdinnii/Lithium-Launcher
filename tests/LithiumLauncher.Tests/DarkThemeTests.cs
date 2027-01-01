using LithiumGameplay;

namespace LithiumLauncher.Tests;

public sealed class DarkThemeTests
{
    private static readonly ThemeColor Clear = ThemeColor.White with { Alpha = 0f };

    [Theory]
    [InlineData("FFFFFF", "16181D")]
    [InlineData("F0F2F5", "22252E")]
    [InlineData("F9F3EF", "22252E")]
    [InlineData("E2E2E2", "323744")]
    [InlineData("D9DCE1", "323744")]
    public void LightSurfacesGetTheirDarkVersion(string light, string dark) =>
        Assert.Equal("#" + dark, DarkTheme.Surface(Hex(light)).ToHex());

    [Theory]
    [InlineData("PrimarySolid", "F9F3EF", "16181D")]
    [InlineData("SecondarySolid", "FFFFFF", "22252E")]
    [InlineData("HighlightSolid", "F9F3EF", "22252E")]
    [InlineData("InputField", "FFFFFF", "323744")]
    [InlineData("SomethingNew", "FFFFFF", "16181D")]
    public void KnownMenuRolesKeepTheirDepth(string role, string light, string dark) =>
        Assert.Equal("#" + dark, DarkTheme.Surface(role, Hex(light)).ToHex());

    [Theory]
    [InlineData(1f)]
    [InlineData(0.78f)]
    [InlineData(0.15f)]
    [InlineData(0.02f)]
    public void TransparencyIsKeptExactly(float alpha)
    {
        foreach (var role in new[] { "PrimarySolid", "SecondarySolid", "InputField", "Other" })
        {
            Assert.Equal(alpha, DarkTheme.Surface(role, Hex("FFFFFF", alpha)).Alpha);
        }

        Assert.Equal(alpha, DarkTheme.Surface(Hex("FFFFFF", alpha)).Alpha);
        Assert.Equal(alpha, DarkTheme.Surface(Hex("F0F2F5", alpha)).Alpha);
        Assert.Equal(alpha, DarkTheme.Surface(Hex("CCCCCC", alpha)).Alpha);
        Assert.Equal(alpha, DarkTheme.Text(Hex("393939", alpha)).Alpha);
        Assert.Equal(alpha, DarkTheme.Text(Hex("555555", alpha)).Alpha);
        Assert.Equal(alpha, DarkTheme.Pattern("HomePage", Hex("F1E0D8", alpha), Clear).Tint.Alpha);
    }

    [Theory]
    [InlineData("F15A25")]
    [InlineData("FF7F4D")]
    [InlineData("E99E4B")]
    [InlineData("00B6FF")]
    [InlineData("0AA975")]
    [InlineData("B92B27")]
    [InlineData("F9BF4D")]
    [InlineData("6F4184")]
    [InlineData("10524B")]
    public void AccentColorsAreNeverTouched(string accent)
    {
        var color = Hex(accent);
        Assert.Equal(color, DarkTheme.Surface(color));
        Assert.Equal(color, DarkTheme.Surface("HighlightedAccent", color));
        Assert.Equal(color, DarkTheme.Text(color));
        Assert.Equal((color, Clear), DarkTheme.Pattern("HomePage", color, Clear));
    }

    [Theory]
    [InlineData("000000")]
    [InlineData("595959")]
    [InlineData("B2A8A2")]
    public void SurfacesThatAreNotLightStay(string hex) => Assert.Equal(Hex(hex), DarkTheme.Surface(Hex(hex)));

    [Fact]
    public void InvisibleColorsStay()
    {
        foreach (var alpha in new[] { 0f, 0.01f })
        {
            Assert.Equal(Hex("FFFFFF", alpha), DarkTheme.Surface("PrimarySolid", Hex("FFFFFF", alpha)));
            Assert.Equal(Hex("FFFFFF", alpha), DarkTheme.Surface(Hex("FFFFFF", alpha)));
            Assert.Equal(Hex("393939", alpha), DarkTheme.Text(Hex("393939", alpha)));
        }
    }

    [Theory]
    [InlineData("000000", "ECEFF4")]
    [InlineData("393939", "ECEFF4")]
    [InlineData("444444", "A8B0BE")]
    [InlineData("555555", "A8B0BE")]
    [InlineData("666666", "A8B0BE")]
    public void DarkNeutralTextGetsLight(string dark, string light) =>
        Assert.Equal("#" + light, DarkTheme.Text(Hex(dark)).ToHex());

    [Theory]
    [InlineData("FFFFFF", 1f)]
    [InlineData("FFFFFF", 0.8f)]
    [InlineData("F1F1F1", 1f)]
    [InlineData("D64100", 1f)]
    [InlineData("1C1831", 1f)]
    public void LightAndColoredTextStays(string hex, float alpha) =>
        Assert.Equal(Hex(hex, alpha), DarkTheme.Text(Hex(hex, alpha)));

    [Fact]
    public void NewTextIsEasyToReadOnEveryDarkSurface()
    {
        foreach (var surface in new[] { DarkTheme.Panel, DarkTheme.Card, DarkTheme.Raised })
        {
            Assert.True(DarkTheme.MainText.ContrastWith(surface) >= 7);
            Assert.True(DarkTheme.MutedText.ContrastWith(surface) >= 4.5);
        }

        Assert.True(DarkTheme.MainText.ContrastWith(DarkTheme.Pressed) >= 4.5);
    }

    [Fact]
    public void ABackgroundWithAColoredGradientStays()
    {
        var orange = new[] { Hex("FF7F4D"), Hex("E99E4B") };
        var (color, gradient) = DarkTheme.Background("TitleRoot", ThemeColor.White, orange);
        Assert.Equal(ThemeColor.White, color);
        Assert.Same(orange, gradient);
    }

    [Fact]
    public void ABackgroundWithAPlainGradientFollowsItsColor()
    {
        var plain = new[] { ThemeColor.White, ThemeColor.White with { Alpha = 0f } };
        var (color, gradient) = DarkTheme.Background("PrimarySolid", Hex("F9F3EF"), plain);
        Assert.Equal(DarkTheme.Panel, color);
        Assert.Same(plain, gradient);
    }

    [Theory]
    [InlineData("BackgroundAccent", "22252E", "16181D")]
    [InlineData("HomeButtonBase", "464D60", "323744")]
    public void LightPageGradientsGetDark(string role, string first, string last)
    {
        var (color, gradient) = DarkTheme.Background(role, ThemeColor.White, new[] { Hex("F5D2B8", 0.5f), Hex("F9F3EF") });
        Assert.Equal(ThemeColor.White, color);
        Assert.Equal(new[] { Hex(first, 0.5f), Hex(last) }, gradient);
    }

    [Fact]
    public void OnlyLightPageGradientsCountAsHardCodedPages()
    {
        Assert.True(DarkTheme.IsPageGradient(new[] { Hex("EEB275"), Hex("F5D2B8"), Hex("F9F3EF") }));
        Assert.False(DarkTheme.IsPageGradient(new[] { Hex("FF7F4D"), Hex("E99E4B") }));
        Assert.False(DarkTheme.IsPageGradient(new[] { ThemeColor.White, ThemeColor.White }));
        Assert.False(DarkTheme.IsPageGradient(new[] { Hex("000000"), Hex("F9F3EF") }));
        Assert.False(DarkTheme.IsPageGradient(new[] { Hex("22252E"), Hex("16181D") }));
        Assert.False(DarkTheme.IsPageGradient(new[] { Hex("F9F3EF") }));
    }

    [Theory]
    [InlineData("HomePage", "323744")]
    [InlineData("WinterWonderlandHome", "323744")]
    [InlineData("DialogPage", "323744")]
    [InlineData("Card", "FFFFFF")]
    [InlineData("ProfileBG", "FFFFFF")]
    public void OnlyPagePatternsGetSofter(string role, string expected) =>
        Assert.Equal(Hex(expected, 0.15f), DarkTheme.Pattern(role, Hex("FFFFFF", 0.15f), Clear).Tint);

    [Fact]
    public void ThePatternMixesWithADarkColorEvenWhenItsBackgroundIsClear()
    {
        Assert.Equal(DarkTheme.Panel with { Alpha = 0f }, DarkTheme.Pattern("WinterWonderlandHome", Hex("FFFFFF", 0.15f), Clear).Background);
        Assert.Equal(Hex("FFFFFF"), DarkTheme.Pattern("Card", Hex("000000", 0.3f), Hex("FFFFFF")).Background);
    }

    [Fact]
    public void AWhiteChipGetsDarkWithReadableText()
    {
        var chip = Control("FFFFFF", new[] { Hex("FFFFFF"), Hex("E2E2E2"), Hex("CCCCCC"), Hex("FFFFFF"), Hex("FFFFFF", 0.4f) },
            "FFFFFF", new[] { Hex("555555"), Hex("555555"), Hex("FFFFFF"), Hex("555555"), Hex("555555", 0.6f) });
        var dark = DarkTheme.Control(chip);

        Assert.Equal(ThemeColor.White, dark.Surface);
        Assert.Equal(DarkTheme.Panel, dark.SurfaceTints[0]);
        Assert.Equal(DarkTheme.Raised, dark.SurfaceTints[1]);
        Assert.True(dark.SurfaceTints[2].Value > dark.SurfaceTints[1].Value);
        Assert.Equal(DarkTheme.Panel with { Alpha = 0.4f }, dark.SurfaceTints[4]);
        Assert.Equal(DarkTheme.MutedText, dark.ContentTints[0]);
        Assert.Equal(ThemeColor.White, dark.ContentTints[2]);
        Assert.Equal(DarkTheme.MutedText with { Alpha = 0.6f }, dark.ContentTints[4]);
    }

    [Fact]
    public void AWhiteButtonWithOrangeTextKeepsItsOrange()
    {
        var button = Control("FFFFFF", Plain(), "F15A25", Plain());
        var dark = DarkTheme.Control(button);
        Assert.Equal(DarkTheme.Panel, dark.Surface);
        Assert.Equal(button.Content, dark.Content);
        Assert.Same(button.ContentTints, dark.ContentTints);
    }

    [Theory]
    [InlineData("D45427")]
    [InlineData("C34441")]
    [InlineData("24A065")]
    [InlineData("657296")]
    public void AColoredButtonWithWhiteTextStays(string accent)
    {
        var button = Control("FFFFFF", new[] { Hex(accent), Hex(accent) }, "FFFFFF", Plain());
        Assert.Same(button, DarkTheme.Control(button));
    }

    [Fact]
    public void DarkTextOnAColoredButtonStays()
    {
        var button = Control("F9BF4D", Plain(), "393939", Plain());
        Assert.Same(button, DarkTheme.Control(button));
    }

    [Fact]
    public void AGradientButtonOnlyGetsAReadableDisabledLabel()
    {
        var button = Control("FFFFFF", Plain(), "FFFFFF", new[] { ThemeColor.White, Hex("333333", 0.4f) }, hasGradient: true);
        var dark = DarkTheme.Control(button);
        Assert.Equal(button.Surface, dark.Surface);
        Assert.Same(button.SurfaceTints, dark.SurfaceTints);
        Assert.Equal(ThemeColor.White, dark.ContentTints[0]);
        Assert.Equal(DarkTheme.MainText with { Alpha = 0.4f }, dark.ContentTints[1]);

        var simple = Control("FFFFFF", Plain(), "FFFFFF", Plain(), hasGradient: true);
        Assert.Same(simple, DarkTheme.Control(simple));
    }

    [Fact]
    public void AnInvisibleButtonOnlyChangesItsDarkText()
    {
        var button = Control("555555", new[] { Clear, Hex("FFFFFF", 0.3f) }, "FFFFFF", new[] { Hex("393939"), Hex("393939") });
        var dark = DarkTheme.Control(button);
        Assert.Equal(button.Surface, dark.Surface);
        Assert.Same(button.SurfaceTints, dark.SurfaceTints);
        Assert.All(dark.ContentTints, tint => Assert.Equal(DarkTheme.MainText, tint));

        var white = Control("602121", new[] { Clear, Hex("FFFFFF", 0.3f) }, "FFFFFF", Plain());
        Assert.Equal(white, DarkTheme.Control(white));
    }

    [Theory]
    [InlineData("FFFFFF", "2F3475")]
    [InlineData("D8E8E4", "0E3238")]
    public void AControlStaysLightWhenItsColoredTextWouldBeUnreadable(string surface, string text)
    {
        var control = Control(surface, Plain(), text, Plain());
        Assert.Same(control, DarkTheme.Control(control));
        var field = new FieldColors(Hex(surface), Hex(text), Hex(text));
        Assert.Same(field, DarkTheme.Field(field));
    }

    [Fact]
    public void AnInputFieldGetsDarkButAColoredOneStays()
    {
        var field = DarkTheme.Field(new FieldColors(ThemeColor.White, Hex("393939"), Hex("666666")));
        Assert.Equal(new FieldColors(DarkTheme.Raised, DarkTheme.MainText, DarkTheme.MutedText), field);

        var modified = new FieldColors(Hex("BADBC5"), Hex("393939"), Hex("666666"));
        Assert.Same(modified, DarkTheme.Field(modified));
    }

    [Fact]
    public void ASliderGetsAVisibleHandle()
    {
        var slider = Control("FFFFFF", new[] { ThemeColor.White, Hex("EEEEEE"), Hex("FFFFFF", 0.5f) }, "555555", Plain());
        var dark = DarkTheme.Slider(slider);
        Assert.Equal(ThemeColor.White, dark.Surface);
        Assert.Equal(new[] { DarkTheme.Pressed, DarkTheme.Lifted, DarkTheme.Lifted with { Alpha = 0.5f } }, dark.SurfaceTints);
        Assert.Equal(DarkTheme.MutedText, dark.Content);

        var purple = Control("8560A8", Plain(), "FFFFFF", Plain());
        Assert.Same(purple, DarkTheme.Slider(purple));
    }

    [Theory]
    [InlineData(true, false, false, false, true, 1f, ElementKind.Themed)]
    [InlineData(false, false, false, false, true, 1f, ElementKind.Unthemed)]
    [InlineData(true, true, false, false, true, 1f, ElementKind.Picture)]
    [InlineData(true, false, true, false, true, 1f, ElementKind.Mask)]
    [InlineData(true, false, false, true, true, 1f, ElementKind.Legacy3D)]
    [InlineData(false, true, false, true, true, 1f, ElementKind.Legacy3D)]
    [InlineData(true, false, false, false, false, 1f, ElementKind.Legacy3D)]
    [InlineData(true, false, false, false, true, 0f, ElementKind.Invisible)]
    [InlineData(true, false, false, false, true, 0.01f, ElementKind.Invisible)]
    public void ExcludedElementsAreRecognized(bool themed, bool picture, bool mask, bool legacy, bool menu, float alpha, ElementKind expected) =>
        Assert.Equal(expected, ThemeElements.Classify(new ElementFacts(themed, picture, mask, legacy, menu, alpha)));

    [Fact]
    public void SwitchingOffGivesBackTheExactColor()
    {
        var ledger = new ColorLedger();
        var originals = new Dictionary<int, ThemeColor> { [1] = Hex("F9F3EF", 0.37f), [2] = new(0.2231f, 0.2232f, 0.2233f), [3] = Hex("F15A25") };
        foreach (var (id, color) in originals)
        {
            ledger.Record(id, color, id == 1 ? DarkTheme.Surface(color) : DarkTheme.Text(color));
        }

        Assert.Equal(2, ledger.Count);
        Assert.Equal(originals[1], ledger.OriginalOf(1, DarkTheme.Surface(originals[1])));
        Assert.Equal(originals[2], ledger.OriginalOf(2, DarkTheme.Text(originals[2])));
        Assert.Null(ledger.OriginalOf(3, originals[3]));
        Assert.Null(ledger.OriginalOf(99, ThemeColor.White));
    }

    [Fact]
    public void AnElementTheGameChangedMeanwhileIsLeftAlone()
    {
        var ledger = new ColorLedger();
        ledger.Record(1, ThemeColor.White, DarkTheme.Panel);
        Assert.Null(ledger.OriginalOf(1, Hex("F15A25")));
    }

    [Fact]
    public void RecordingTwiceKeepsTheFirstOriginal()
    {
        var ledger = new ColorLedger();
        ledger.Record(1, ThemeColor.White, DarkTheme.Panel);
        ledger.Record(1, DarkTheme.Panel, DarkTheme.Card);
        Assert.Equal(ThemeColor.White, ledger.OriginalOf(1, DarkTheme.Card));
    }

    [Fact]
    public void DestroyedElementsAreForgotten()
    {
        var ledger = new ColorLedger();
        for (var id = 1; id <= 4; id++)
        {
            ledger.Record(id, ThemeColor.White, DarkTheme.Panel);
        }

        Assert.Equal(3, ledger.Prune(id => id == 2));
        Assert.Equal(1, ledger.Count);
        Assert.Null(ledger.OriginalOf(1, DarkTheme.Panel));
        Assert.Equal(ThemeColor.White, ledger.OriginalOf(2, DarkTheme.Panel));
        ledger.Clear();
        Assert.Equal(0, ledger.Count);
    }

    [Fact]
    public void ColorsKeepTheirValuesAsText()
    {
        Assert.Equal("#16181D", ThemeColor.FromHex("#16181D").ToHex());
        Assert.Equal(21, ThemeColor.White.ContrastWith(Hex("000000")), 3);
        Assert.Equal(0f, Hex("000000").Saturation);
    }

    private static ThemeColor Hex(string hex, float alpha = 1f) => ThemeColor.FromHex(hex, alpha);

    private static ThemeColor[] Plain() => new[] { ThemeColor.White, ThemeColor.White with { Alpha = 0.4f } };

    private static ControlColors Control(string surface, ThemeColor[] tints, string content, ThemeColor[] contentTints, bool hasGradient = false) =>
        new(Hex(surface), tints, Hex(content), contentTints, hasGradient);
}
