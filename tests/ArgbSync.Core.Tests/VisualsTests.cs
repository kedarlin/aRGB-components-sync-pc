using ArgbSync.Core.Audio;
using ArgbSync.Core.Lighting;
using ArgbSync.Core.Visuals;
using OpenRGB.NET;

namespace ArgbSync.Core.Tests;

public class AccentPaletteTests
{
    private static readonly Color Dark = new(8, 8, 12), Light = new(243, 243, 247);

    [Fact]
    public void Text_is_readable_for_every_color_on_both_themes()
    {
        foreach (var background in new[] { Dark, Light })
            for (var hue = 0; hue < 360; hue += 5)
                for (var white = 0.0; white <= 1; white += 0.25)
                {
                    var palette = AccentPalette.From(ColorMath.FromHsv(hue, 1 - white, 1), background);
                    Assert.True(AccentPalette.Contrast(palette.Text, background) >= AccentPalette.MinContrast, $"text, hue {hue}, white {white}");
                    Assert.True(AccentPalette.Contrast(palette.OnFill, palette.Fill) >= AccentPalette.MinContrast, $"on fill, hue {hue}, white {white}");
                }
    }

    [Fact]
    public void A_readable_color_is_used_as_it_is()
    {
        var cyan = new Color(0, 255, 255);
        Assert.Equal(cyan, AccentPalette.From(cyan, Dark).Text);
    }
}

public class SkylineRendererTests
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1.0 / 30);

    private static SkylineRenderer Create(int width = 800, int height = 340, double scale = 1)
    {
        var city = new SkylineRenderer();
        city.Resize(width, height, scale);
        return city;
    }

    private static void Render(SkylineRenderer city, float level = 0, Color? color = null, double pointer = double.NaN, double brightness = 1)
    {
        var bands = Enumerable.Repeat(level, SpectrumAnalyzer.BandCount).ToArray();
        var colors = Enumerable.Repeat(color ?? new Color(255, 0, 255), city.Buildings).ToArray();
        city.Render(new SkylineFrame
        {
            Bands = bands, Colors = colors, Beat = level, Brightness = brightness, Playing = true, PointerX = pointer, Elapsed = Tick,
        });
    }

    /// <summary>How much light the picture gives off, in the columns asked for.</summary>
    private static double Light(SkylineRenderer city, int from = 0, int to = int.MaxValue)
    {
        double sum = 0;
        for (var y = 0; y < city.PixelHeight; y++)
            for (var x = from; x < Math.Min(to, city.PixelWidth); x++)
            {
                var p = city.Pixels[y * city.PixelWidth + x];
                sum += (p >> 16 & 255) + (p >> 8 & 255) + (p & 255);
            }
        return sum;
    }

    /// <summary>Pixels too bright to be sky, rain or dark walls.</summary>
    private static int LitWindows(SkylineRenderer city, int from, int to)
    {
        var count = 0;
        for (var y = 0; y < city.PixelHeight; y++)
            for (var x = from; x < to; x++)
                if ((city.Pixels[y * city.PixelWidth + x] >> 16 & 255) > 110) count++;
        return count;
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(40, 20, 1)]
    [InlineData(616, 330, 1.25)]
    [InlineData(3840, 700, 2)]
    public void Draws_at_any_size(int width, int height, double scale)
    {
        var city = Create(width, height, scale);
        city.Tap(5);
        for (var i = 0; i < 3; i++) Render(city, 1, pointer: 3);
        Assert.All(city.Pixels, p => Assert.Equal(0xFFu, p >> 24)); // every pixel painted, none see-through
    }

    [Fact]
    public void Louder_music_lights_up_more_of_the_city()
    {
        var city = Create();
        Render(city, 0);
        var quiet = Light(city);
        Render(city, 1);
        Assert.True(Light(city) > quiet * 1.3);
    }

    [Fact]
    public void Buildings_grow_under_the_mouse()
    {
        var city = Create();
        Render(city, 0);
        var before = LitWindows(city, 60, 140);
        Render(city, 0, pointer: 100);
        Assert.True(LitWindows(city, 60, 140) > before * 1.2);
    }

    [Fact]
    public void The_city_dims_with_the_lights_but_stays_visible()
    {
        var city = Create();
        Render(city, 0.5f, brightness: 1);
        var full = Light(city);
        Render(city, 0.5f, brightness: 0);
        Assert.InRange(Light(city), full * 0.1, full * 0.7);
    }

    [Fact]
    public void It_takes_the_color_of_the_lights()
    {
        var city = Create();
        Render(city, 0.8f, new Color(255, 0, 0));
        long red = 0, blue = 0;
        foreach (var p in city.Pixels)
        {
            red += p >> 16 & 255;
            blue += p & 255;
        }
        Assert.True(red > blue * 2);
    }

    [Fact]
    public void Dim_colors_stay_colorful_instead_of_turning_grey()
    {
        // The bottom of a blue breath, at low brightness
        var city = Create();
        Render(city, 0.5f, new Color(0, 5, 20), brightness: 0.25);
        // The glowing line along the street, the brightest highlight. The middle value ignores raindrops.
        var street = city.Pixels.AsSpan((int)(city.PixelHeight * 0.82) * city.PixelWidth, city.PixelWidth).ToArray();
        var red = street.Select(p => p >> 16 & 255).Order().ElementAt(street.Length / 2);
        var blue = street.Select(p => p & 255).Order().ElementAt(street.Length / 2);
        Assert.True(blue >= red * 1.5, $"blue {blue}, red {red}");
    }
}
