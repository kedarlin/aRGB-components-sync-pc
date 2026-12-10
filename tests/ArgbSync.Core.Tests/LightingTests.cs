using ArgbSync.Core.Lighting;
using ArgbSync.Core.OpenRgb;
using ArgbSync.Core.Settings;
using OpenRGB.NET;

namespace ArgbSync.Core.Tests;

public class ColorWheelTests
{
    [Theory]
    [InlineData(0, 255, 0, 0)]
    [InlineData(60, 255, 255, 0)]
    [InlineData(120, 0, 255, 0)]
    [InlineData(180, 0, 255, 255)]
    [InlineData(240, 0, 0, 255)]
    [InlineData(300, 255, 0, 255)]
    [InlineData(360, 255, 0, 0)]
    [InlineData(-60, 255, 0, 255)]
    public void Pure_hues_land_on_the_primaries(double hue, byte r, byte g, byte b) =>
        Assert.Equal(new Color(r, g, b), ColorMath.ToRgb(new ColorChoice(hue, 0)));

    [Fact]
    public void Full_whiteness_is_white_whatever_the_hue()
    {
        Assert.Equal(new Color(255, 255, 255), ColorMath.ToRgb(new ColorChoice(0, 1)));
        Assert.Equal(new Color(255, 255, 255), ColorMath.ToRgb(new ColorChoice(222, 1)));
    }

    [Fact]
    public void Half_whiteness_is_a_pastel()
    {
        // Red with half its saturation: full red, half green and blue
        Assert.Equal(new Color(255, 128, 128), ColorMath.ToRgb(new ColorChoice(0, 0.5)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(200, 0.3)]
    [InlineData(300, 0.75)]
    public void Rgb_converts_back_to_the_same_wheel_position(double hue, double whiteness)
    {
        var back = ColorMath.ToChoice(ColorMath.ToRgb(new ColorChoice(hue, whiteness)));
        Assert.Equal(hue, back.Hue, 0);
        Assert.Equal(whiteness, back.Whiteness, 2);
    }

    [Fact]
    public void Hex_is_uppercase_with_a_hash() => Assert.Equal("#FF00FF", ColorMath.ToHex(new Color(255, 0, 255)));
}

public class EffectsTests
{
    [Theory]
    [InlineData(1, 255, 51)]
    [InlineData(0.5, 128, 26)]
    [InlineData(0, 0, 0)]
    public void Ambience_applies_the_same_requested_intensity_in_each_zone(double intensity, byte peak, byte secondary)
    {
        var sceneColor = new Color(0, 60, 12);
        var first = new Color[1];
        var last = new Color[1];
        Effects.Render(Options(LightingMode.Ambience), 0, new ZoneSlot(0, 1, 2), first, intensity, sceneColor);
        Effects.Render(Options(LightingMode.Ambience), 0, new ZoneSlot(1, 1, 2), last, intensity, sceneColor);
        Assert.Equal(new Color(0, peak, secondary), first[0]);
        Assert.Equal(first[0], last[0]);
    }

    [Fact]
    public void Ambience_tracks_scene_changes_over_bright_player_controls()
    {
        var controls = new Color(255, 0, 0);
        var bar = new Color(0, 0, 0);
        var green = new Color(10, 65, 10);
        var blue = new Color(10, 10, 65);

        Assert.Equal(green, ScreenAmbience.DominantColor([bar, bar, controls, green, green, green, green]));
        Assert.Equal(blue, ScreenAmbience.DominantColor([bar, bar, controls, blue, blue, blue, blue]));
    }

    [Fact]
    public void Ambience_without_a_frame_does_not_show_the_previous_static_color()
    {
        Assert.All(Render(Options(LightingMode.Ambience), 0), color => Assert.Equal(new Color(0, 0, 0), color));
    }

    [Fact]
    public void Ambience_keeps_near_black_frames_dark()
    {
        var leds = new Color[1];
        Effects.Render(Options(LightingMode.Ambience), 0, new ZoneSlot(0, 1, 1), leds, 1, new Color(3, 5, 8));
        Assert.Equal(new Color(0, 0, 0), leds[0]);
    }

    private static Color[] Render(LightingOptions options, double seconds, double intensity = 1, int leds = 8)
    {
        var buffer = new Color[leds];
        Effects.Render(options, seconds, new ZoneSlot(0, leds, leds), buffer, intensity);
        return buffer;
    }

    private static LightingOptions Options(LightingMode mode, int speed = 5) => new(mode, ColorChoice.Pink, speed);

    [Fact]
    public void Static_fills_every_led_with_the_color_scaled_by_intensity()
    {
        Assert.All(Render(Options(LightingMode.Static), 0), c => Assert.Equal(new Color(255, 0, 255), c));
        Assert.All(Render(Options(LightingMode.Static), 0, intensity: 0.5), c => Assert.Equal(new Color(128, 0, 128), c));
    }

    [Fact]
    public void Breathing_goes_from_dim_to_full_and_back()
    {
        var options = Options(LightingMode.Breathing);
        var period = Effects.BreathingPeriod(options.Speed);
        Assert.Equal(Math.Round(255 * Effects.BreathingFloor), Render(options, 0)[0].R);
        Assert.Equal(255, Render(options, period / 2)[0].R);
        Assert.Equal(Render(options, 0)[0], Render(options, period)[0]);
    }

    [Fact]
    public void Faster_speeds_breathe_and_rotate_faster()
    {
        Assert.True(Effects.BreathingPeriod(10) < Effects.BreathingPeriod(1));
        Assert.True(Effects.DegreesPerSecond(10) > Effects.DegreesPerSecond(1));
    }

    [Fact]
    public void Rainbow_cycle_keeps_all_leds_the_same_but_changes_over_time()
    {
        var options = Options(LightingMode.RainbowCycle);
        var now = Render(options, 0);
        Assert.All(now, c => Assert.Equal(now[0], c));
        Assert.NotEqual(now[0], Render(options, 1)[0]);
    }

    [Fact]
    public void Rainbow_wave_spreads_a_full_rainbow_across_the_zone()
    {
        var leds = Render(Options(LightingMode.RainbowWave), 0, leds: 6);
        Assert.Equal(6, leds.Distinct().Count());
        Assert.Equal(new Color(255, 0, 0), leds[0]);
        Assert.Equal(new Color(0, 255, 255), leds[3]);
    }

    [Fact]
    public void Rainbow_wave_continues_from_one_zone_into_the_next()
    {
        // Fans with 3 LEDs, then a graphics card with 3: the card carries on where the fans stop
        var options = Options(LightingMode.RainbowWave);
        var fans = new Color[3];
        var card = new Color[3];
        Effects.Render(options, 0, new ZoneSlot(0, 3, 6), fans, 1);
        Effects.Render(options, 0, new ZoneSlot(3, 3, 6), card, 1);

        Assert.Equal(Render(options, 0, leds: 6), fans.Concat(card).ToArray());
        Assert.Equal(new Color(0, 255, 255), card[0]); // halfway round the wheel
    }

    [Fact]
    public void Rainbow_cycle_shows_the_same_color_in_every_zone()
    {
        var options = Options(LightingMode.RainbowCycle);
        var fans = new Color[8];
        var card = new Color[4];
        Effects.Render(options, 1.7, new ZoneSlot(0, 8, 12), fans, 1);
        Effects.Render(options, 1.7, new ZoneSlot(8, 4, 12), card, 1);

        Assert.Single(fans.Concat(card).Distinct());
    }

    [Fact]
    public void Whiteness_softens_the_rainbow_too()
    {
        var options = new LightingOptions(LightingMode.RainbowCycle, new ColorChoice(0, 1), 5);
        Assert.All(Render(options, 3), c => Assert.Equal(new Color(255, 255, 255), c));
    }
}

public sealed class LightingSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("argb-tests").FullName;

    [Fact]
    public void Mode_color_speed_and_palette_are_saved()
    {
        var path = Path.Combine(_dir, "settings.json");
        new SettingsStore(path).Update(s =>
        {
            s.Lighting = new LightingOptions(LightingMode.RainbowWave, new ColorChoice(120, 0.25), 8);
            s.SavedColors.Add(new ColorChoice(30, 0));
        });

        var reloaded = new SettingsStore(path);
        Assert.Equal(new LightingOptions(LightingMode.RainbowWave, new ColorChoice(120, 0.25), 8), reloaded.Get(s => s.Lighting));
        Assert.Equal([new ColorChoice(30, 0)], reloaded.Get(s => s.SavedColors));
        Assert.Contains("\"rainbow_wave\"", File.ReadAllText(path));
    }

    [Fact]
    public void Defaults_to_static_pink() =>
        Assert.Equal(LightingOptions.Default, new SettingsStore(Path.Combine(_dir, "none.json")).Get(s => s.Lighting));

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
