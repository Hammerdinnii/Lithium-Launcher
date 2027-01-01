using LithiumGameplay;

namespace LithiumLauncher.Tests;

public sealed class MenuColorsTests
{
    private static readonly MenuColors DarkTheme = MenuColors.Dark;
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
    [InlineData("1C1831", 1f)]
    [InlineData("0AA975", 1f)]
    [InlineData("39D427", 1f)]
    [InlineData("6F4184", 1f)]
    [InlineData("FF7F4D", 1f)]
    [InlineData("E99E4B", 1f)]
    [InlineData("F9BF4D", 1f)]
    [InlineData("B33600", 0.01f)]
    public void LightAndColoredTextStays(string hex, float alpha) =>
        Assert.Equal(Hex(hex, alpha), DarkTheme.Text(Hex(hex, alpha)));

    [Theory]
    [InlineData("B33600", 1f)]
    [InlineData("D64100", 1f)]
    [InlineData("D64100", 0.4f)]
    [InlineData("F15A25", 1f)]
    [InlineData("E06C21", 1f)]
    [InlineData("D45427", 1f)]
    [InlineData("B44A25", 1f)]
    [InlineData("B1422B", 0.4f)]
    [InlineData("B92B27", 1f)]
    public void DarkWarmTextGetsBrighterAndKeepsItsHue(string hex, float alpha)
    {
        var before = Hex(hex, alpha);
        var after = DarkTheme.Text(before);

        foreach (var surface in new[] { DarkTheme.Panel, DarkTheme.Card, DarkTheme.Raised })
        {
            Assert.True(after.ContrastWith(surface) >= MenuColors.WarmTextContrast);
            Assert.True(after.ContrastWith(surface) > before.ContrastWith(surface));
        }

        Assert.Equal(before.Hue, after.Hue, 1f);
        Assert.InRange(after.Saturation, 0.5f, 1f);
        Assert.InRange(after.ContrastWith(DarkTheme.Raised), MenuColors.WarmTextContrast, MenuColors.WarmTextContrast + 0.05);
        Assert.Equal(alpha, after.Alpha);
        Assert.Equal(after, DarkTheme.Text(after));
    }

    [Theory]
    [InlineData("FF0000", 0f)]
    [InlineData("FFFF00", 60f)]
    [InlineData("00FF00", 120f)]
    [InlineData("0000FF", 240f)]
    [InlineData("FF00FF", 300f)]
    [InlineData("FF0040", 345f)]
    [InlineData("808080", 0f)]
    public void HuesAreRight(string hex, float hue) => Assert.Equal(hue, Hex(hex).Hue, 0.2f);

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
        Assert.True(MenuColors.IsPageGradient(new[] { Hex("EEB275"), Hex("F5D2B8"), Hex("F9F3EF") }));
        Assert.False(MenuColors.IsPageGradient(new[] { Hex("FF7F4D"), Hex("E99E4B") }));
        Assert.False(MenuColors.IsPageGradient(new[] { ThemeColor.White, ThemeColor.White }));
        Assert.False(MenuColors.IsPageGradient(new[] { Hex("000000"), Hex("F9F3EF") }));
        Assert.False(MenuColors.IsPageGradient(new[] { Hex("22252E"), Hex("16181D") }));
        Assert.False(MenuColors.IsPageGradient(new[] { Hex("F9F3EF") }));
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
        AssertLightsUp(dark);
        Assert.Equal(DarkTheme.Panel with { Alpha = 0.4f }, dark.SurfaceTints[4]);
        Assert.Equal(DarkTheme.MutedText, dark.ContentTints[0]);
        Assert.Equal(ThemeColor.White, dark.ContentTints[2]);
        Assert.Equal(DarkTheme.MutedText with { Alpha = 0.6f }, dark.ContentTints[4]);
    }

    [Fact]
    public void AWhiteButtonWithOrangeTextGetsABrighterOrange()
    {
        var button = Control("FFFFFF", Plain(), "F15A25", Plain());
        var dark = DarkTheme.Control(button);
        Assert.Equal(DarkTheme.Panel, dark.Surface);
        Assert.Same(button.SurfaceTints, dark.SurfaceTints);
        Assert.Equal(DarkTheme.Text(button.Content), dark.Content);
        Assert.NotEqual(button.Content, dark.Content);
        Assert.Same(button.ContentTints, dark.ContentTints);
    }

    [Fact]
    public void AnOutlinedOrangeButtonOnlyGetsBrighterText()
    {
        var button = Control("E06C21", States(0.15f, 0.3f, 0.45f), "D64100", Plain());
        var dark = DarkTheme.Control(button);
        Assert.Equal(button.Surface, dark.Surface);
        Assert.Same(button.SurfaceTints, dark.SurfaceTints);

        foreach (var (tint, page) in button.SurfaceTints.Take(2).SelectMany(tint => new[] { (tint, DarkTheme.Panel), (tint, DarkTheme.Card) }))
        {
            var background = Over(page, button.Surface, tint.Alpha);
            Assert.True(dark.Content.ContrastWith(background) >= (tint.Alpha < 0.3f ? 3.5 : 2.7));
            Assert.True(dark.Content.ContrastWith(background) > 1.5 * button.Content.ContrastWith(background));
        }
    }

    [Theory]
    [InlineData("000000", "000000", 0f, 0.3f, 0.4f)]
    [InlineData("000000", "000000", 0.2f, 0.4f, 0.6f)]
    [InlineData("555555", "393939", 0f, 0.3f, 0.3f)]
    [InlineData("555555", "393939", 0.3f, 0.5f, 0.7f)]
    public void ACardLightsUpUnderTheMouse(string shade, string content, float rest, float hover, float pressed)
    {
        var card = Control(shade, States(rest, hover, pressed), content, Plain());
        var dark = DarkTheme.Control(card);
        Assert.Equal(DarkTheme.Glow, dark.Surface);
        Assert.Same(card.SurfaceTints, dark.SurfaceTints);
        Assert.Equal(DarkTheme.MainText, dark.Content);

        foreach (var page in new[] { DarkTheme.Panel, DarkTheme.Card })
        {
            var (resting, lit) = (Over(page, dark.Surface, rest), Over(page, dark.Surface, hover));
            Assert.True(lit.Luminance > resting.Luminance);
            Assert.True(rest > 0f || lit.ContrastWith(resting) >= MenuColors.HoverContrast);
            Assert.True(lit.ContrastWith(page) > Over(page, card.Surface, hover).ContrastWith(page));
            Assert.True(DarkTheme.MainText.ContrastWith(lit) >= 4.5);
        }
    }

    [Fact]
    public void ACardTitleStaysReadableWhileTheCardIsLit()
    {
        var title = DarkTheme.Text(Hex("B33600"));
        foreach (var page in new[] { DarkTheme.Panel, DarkTheme.Card })
        {
            Assert.True(title.ContrastWith(Over(page, DarkTheme.Glow, 0.3f)) >= 3);
        }
    }

    [Theory]
    [InlineData("000000", 0.85f, 0.85f, 0.9f)]
    [InlineData("3A3A3A", 0.8f, 0.8f, 0.8f)]
    [InlineData("602121", 0f, 0.3f, 0.4f)]
    [InlineData("1C1831", 0f, 0.3f, 0.3f)]
    [InlineData("E09D21", 0.5f, 0.6f, 0.7f)]
    public void SolidDarkAndColoredHighlightsStay(string surface, float rest, float hover, float pressed)
    {
        var button = Control(surface, States(rest, hover, pressed), "FFFFFF", Plain());
        Assert.Equal(button, DarkTheme.Control(button));
    }

    [Theory]
    [InlineData("FFFFFF", "F1F1F1", "E5E5E5")]
    [InlineData("FFFFFF", "EEEEEE", "E2E2E2")]
    [InlineData("F9F3EF", "D4CBC7", "BCACA4")]
    [InlineData("F9F3EF", "E9DDD7", "E2D3CC")]
    public void ALightButtonLightsUpUnderTheMouse(string rest, string hover, string pressed)
    {
        var button = Control("FFFFFF", new[] { Hex(rest), Hex(hover), Hex(pressed), Hex(rest), Hex("D1D1D1", 0.2f) }, "D45427", Plain());
        var dark = DarkTheme.Control(button);
        AssertLightsUp(dark);
        Assert.Equal(dark.SurfaceTints[0], dark.SurfaceTints[3]);
        Assert.Equal(0.2f, dark.SurfaceTints[4].Alpha);
        Assert.True(dark.Content.ContrastWith(dark.SurfaceTints[1]) >= 3);
    }

    [Fact]
    public void AnArrowThatOnlyGetsMoreSolidAlsoLightsUp()
    {
        var arrow = Control("F9F3EF", States(0.7f, 0.85f, 0.95f), "FFFFFF", new[] { Hex("B44A25"), Hex("E05C29"), Hex("E57126"), Hex("B44A25"), Clear });
        var dark = DarkTheme.Control(arrow);
        Assert.Equal(DarkTheme.Card with { Alpha = 0.7f }, dark.Surface.Times(dark.SurfaceTints[0]));
        Assert.Equal(new[] { 0.7f, 0.85f, 0.95f, 0.7f, 0f }, dark.SurfaceTints.Select(tint => tint.Alpha));
        AssertLightsUp(dark);
    }

    [Fact]
    public void AButtonWithoutAHoverColorGetsNone()
    {
        var item = Control("F1E0D8", Enumerable.Repeat(ThemeColor.White, 5).ToArray(), "555555", Plain());
        var dark = DarkTheme.Control(item);
        Assert.Same(item.SurfaceTints, dark.SurfaceTints);
        Assert.Equal(DarkTheme.Card, dark.Surface);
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
    public void AnInvisibleButtonStaysInvisibleAndGetsReadableText()
    {
        var button = Control("555555", new[] { Clear, Hex("FFFFFF", 0.3f) }, "FFFFFF", new[] { Hex("393939"), Hex("393939") });
        var dark = DarkTheme.Control(button);
        Assert.Equal(0f, dark.Surface.Times(dark.SurfaceTints[0]).Alpha);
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

        ledger.Record(4, Hex("FF7F4D"), DarkTheme.Text(Hex("FF7F4D")));
        Assert.Equal(3, ledger.Count);
        Assert.Equal(originals[1], ledger.OriginalOf(1, DarkTheme.Surface(originals[1])));
        Assert.Equal(originals[2], ledger.OriginalOf(2, DarkTheme.Text(originals[2])));
        Assert.Equal(originals[3], ledger.OriginalOf(3, DarkTheme.Text(originals[3])));
        Assert.Null(ledger.OriginalOf(4, Hex("FF7F4D")));
        Assert.Null(ledger.OriginalOf(99, ThemeColor.White));
    }

    [Fact]
    public void TextThatTheGameColoredItselfKeepsItsColor()
    {
        var (gold, dark, light) = (Hex("DB9100"), DarkTheme.MainText, Hex("393939"));
        var ledger = new ColorLedger();
        Assert.Equal(gold, ledger.Switch(1, DarkTheme, gold, dark, isOwnText: true));
        Assert.Equal(0, ledger.Count);
        Assert.Equal(gold, ledger.Switch(1, null, gold, light, isOwnText: true));

        var brown = Hex("B33600");
        var lifted = ledger.Switch(2, DarkTheme, brown, dark, isOwnText: true);
        Assert.Equal(DarkTheme.Text(brown), lifted);
        Assert.Equal(brown, ledger.Switch(2, null, lifted, light, isOwnText: true));
    }

    [Fact]
    public void ThePaletteDecidesAboutEverythingElse()
    {
        var ledger = new ColorLedger();
        Assert.Equal(DarkTheme.Panel, ledger.Switch(1, DarkTheme, Hex("F9F3EF"), DarkTheme.Panel, isOwnText: false));
        Assert.Equal(Hex("F9F3EF"), ledger.Switch(1, null, DarkTheme.Panel, ThemeColor.White, isOwnText: false));
        Assert.Equal(ThemeColor.White, ledger.Switch(2, null, DarkTheme.Panel, ThemeColor.White, isOwnText: false));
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

    private static ThemeColor Over(ThemeColor page, ThemeColor layer, float alpha)
    {
        return new ThemeColor(Mix(page.Red, layer.Red), Mix(page.Green, layer.Green), Mix(page.Blue, layer.Blue));

        float Mix(float below, float above) => (float)FromLinear(ToLinear(below) * (1 - alpha) + ToLinear(above) * alpha);
        static double ToLinear(float value) => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        static double FromLinear(double value) => value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
    }

    private static ThemeColor[] States(float rest, float hover, float pressed) =>
        new[] { rest, hover, pressed, rest, 0f }.Select(alpha => ThemeColor.White with { Alpha = alpha }).ToArray();

    private static void AssertLightsUp(ControlColors control)
    {
        var (rest, hover, pressed) = (control.Surface.Times(control.SurfaceTints[0]), control.Surface.Times(control.SurfaceTints[1]), control.Surface.Times(control.SurfaceTints[2]));
        Assert.True(hover.Luminance > rest.Luminance);
        Assert.True(pressed.Luminance > hover.Luminance);
        Assert.InRange(hover.ContrastWith(rest), MenuColors.HoverContrast, MenuColors.HoverContrast + 0.25);
        Assert.True(pressed.ContrastWith(rest) >= MenuColors.PressedContrast);
    }

    private static ThemeColor[] Plain() => new[] { ThemeColor.White, ThemeColor.White with { Alpha = 0.4f } };

    private static ControlColors Control(string surface, ThemeColor[] tints, string content, ThemeColor[] contentTints, bool hasGradient = false) =>
        new(Hex(surface), tints, Hex(content), contentTints, hasGradient);
}
