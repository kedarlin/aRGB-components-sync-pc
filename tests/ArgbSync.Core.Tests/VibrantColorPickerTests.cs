using ArgbSync.Core.Lighting;
using OpenRGB.NET;

namespace ArgbSync.Core.Tests;

public class VibrantColorPickerTests
{
    private const int Width = 48, Height = 30;
    private const float Frame = 1 / 30f;
    private static readonly Color Red = new(255, 0, 0), Forest = new(10, 65, 10), Night = new(12, 20, 70);

    /// <summary>One color, with a rectangle of another on top.</summary>
    private static Color[] Scene(Color background, Color subject = default, int x = 0, int y = 0, int width = 0, int height = 0)
    {
        var pixels = Enumerable.Repeat(background, Width * Height).ToArray();
        for (var row = y; row < y + height; row++) pixels.AsSpan(row * Width + x, width).Fill(subject);
        return pixels;
    }

    private static Color Pick(Color[] scene) => new VibrantColorPicker().Next(scene, Width, Frame);

    [Fact]
    public void A_small_vivid_subject_beats_a_big_dull_background()
    {
        var jacket = Pick(Scene(new Color(95, 80, 62), new Color(210, 40, 25), 18, 9, 12, 12));
        Assert.True(jacket.R > jacket.G * 3 && jacket.R > jacket.B * 3, $"{jacket.R},{jacket.G},{jacket.B}");

        var sign = Pick(Scene(Night, Red, 20, 10, 10, 6));
        Assert.True(sign.R > sign.B * 3, $"{sign.R},{sign.G},{sign.B}");
    }

    [Theory]
    [InlineData(150, 30, 35, 11, 8)] // a red suit, about 6% of the picture
    [InlineData(140, 110, 65, 24, 18)] // golden light, 30%
    public void A_film_with_a_strong_teal_tint_still_shows_other_colors(byte r, byte g, byte b, int width, int height)
    {
        var teal = new Color(30, 85, 100);
        var picker = new VibrantColorPicker();
        for (var i = 0; i < 60; i++) picker.Next(Scene(teal), Width, Frame);
        var color = default(Color);
        for (var i = 0; i < 15; i++)
            color = picker.Next(Scene(teal, new Color(r, g, b), (Width - width) / 2, (Height - height) / 2, width, height), Width, Frame);
        Assert.True(color.R > color.G && color.R > color.B * 1.5, $"{color.R},{color.G},{color.B}");
    }

    [Fact]
    public void A_glow_with_a_pale_center_keeps_its_deep_color()
    {
        // Mostly pale orange around a smaller deep orange
        var scene = Scene(new Color(230, 180, 150), new Color(235, 100, 30), 14, 8, 20, 14);
        var color = Pick(scene);
        Assert.True(color.R > color.G * 1.8 && color.R > color.B * 4, $"{color.R},{color.G},{color.B}");
    }

    [Fact]
    public void Black_does_not_water_down_a_dark_scene()
    {
        // Night in the middle third, black elsewhere, and a red progress bar
        var scene = Scene(new Color(4, 4, 5), Night, 0, 8, Width, 10);
        scene.AsSpan((Height - 2) * Width, Width).Fill(Red);
        var color = Pick(scene);
        Assert.True(color.B > color.R * 1.5 && color.B > color.G * 1.5, $"{color.R},{color.G},{color.B}");
    }

    [Fact]
    public void The_lights_go_off_when_nearly_everything_is_black_and_do_not_flicker_there()
    {
        var picker = new VibrantColorPicker();
        Color Show(int litRows)
        {
            var color = default(Color);
            for (var i = 0; i < 30; i++) color = picker.Next(Scene(new Color(0, 0, 0), Red, 0, 0, Width, litRows), Width, Frame);
            return color;
        }

        Assert.True(Show(4).R > 50);   // 87% black: still on, dimly
        Assert.True(Show(2).R <= 8);   // 93%: off
        Assert.True(Show(4).R <= 8);   // back to 87%: stays off
        Assert.True(Show(7).R > 100);  // 77%: on again, brighter
    }

    [Fact]
    public void Covered_pixels_are_left_out()
    {
        var picker = new VibrantColorPicker();
        var covered = new bool[Width * Height];
        for (var row = 5; row < 25; row++) covered.AsSpan(row * Width + 10, 28).Fill(true);
        var scene = Scene(Forest, new Color(0, 255, 255), 10, 5, 28, 20);
        var color = picker.Next(scene, Width, Frame, covered);
        Assert.True(color.G > color.B * 3, $"{color.R},{color.G},{color.B}");

        // Nothing left to see: keep the last color
        covered.AsSpan().Fill(true);
        Assert.Equal(color, picker.Next(scene, Width, Frame, covered));
    }

    [Fact]
    public void A_red_progress_bar_does_not_take_over_the_scene()
    {
        var forest = Pick(Scene(Forest, Red, 0, Height - 2, Width, 1));
        Assert.True(forest.G > forest.R && forest.G > forest.B, $"{forest.R},{forest.G},{forest.B}");

        var night = Pick(Scene(Night, Red, 0, Height - 2, Width, 1));
        Assert.True(night.B > night.R && night.B > night.G, $"{night.R},{night.G},{night.B}");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 255)]
    [InlineData(255, 255)]
    public void A_scene_without_color_gives_white_and_black_gives_nothing(byte grey, byte lights) =>
        Assert.Equal(new Color(lights, lights, lights), Pick(Scene(new Color(grey, grey, grey))));

    /// <summary>A dark hall under faint blue haze, with a few small green and yellow windows.</summary>
    private static Color[] DarkHall()
    {
        var scene = Scene(new Color(20, 28, 36), new Color(90, 110, 25), 14, 8, 4, 8);
        for (var row = 6; row < 12; row++) scene.AsSpan(row * Width + 28, 3).Fill(new Color(50, 120, 40));
        return scene;
    }

    [Fact]
    public void Small_windows_beat_the_haze_in_a_dark_scene()
    {
        var color = Pick(DarkHall());
        Assert.True(color.G >= color.R && color.G > color.B * 2, $"{color.R},{color.G},{color.B}");
    }

    [Fact]
    public void A_cut_to_black_turns_the_lights_off_quickly()
    {
        var picker = new VibrantColorPicker();
        picker.Next(Scene(Red), Width, Frame);
        var color = default(Color);
        for (var i = 0; i < 8; i++) color = picker.Next(Scene(new Color(0, 0, 0)), Width, Frame); // 0.27 s
        Assert.True(color.R <= 8, $"still at {color.R}");
    }

    [Fact]
    public void Lights_fade_up_dimly_when_a_dark_scene_appears()
    {
        var picker = new VibrantColorPicker();
        picker.Next(Scene(new Color(0, 0, 0)), Width, Frame);
        var previous = 0;
        for (var i = 0; i < 60; i++)
        {
            var color = picker.Next(DarkHall(), Width, Frame);
            var peak = Math.Max((int)color.R, Math.Max((int)color.G, (int)color.B));
            Assert.True(peak - previous < 20, $"jumped from {previous} to {peak}");
            Assert.True(peak < 100, $"{peak} is too bright for a dark hall");
            previous = peak;
        }
        Assert.True(previous > 40, $"only {previous}");
    }

    [Fact]
    public void Two_equally_strong_colors_do_not_flicker()
    {
        // Red and blue take turns being slightly bigger
        var picker = new VibrantColorPicker();
        Color[] Split(int redColumns) => Scene(new Color(0, 0, 255), Red, 0, 0, redColumns, Height);
        picker.Next(Split(26), Width, Frame);
        for (var i = 0; i < 30; i++)
        {
            var color = picker.Next(Split(i % 2 == 0 ? 22 : 26), Width, Frame);
            Assert.True(color.R > 200 && color.B < 60, $"frame {i}: {color.R},{color.G},{color.B}");
        }
    }

    [Fact]
    public void A_scene_cut_shows_quickly()
    {
        var picker = new VibrantColorPicker();
        picker.Next(Scene(new Color(200, 20, 20)), Width, Frame);
        var color = default(Color);
        for (var i = 0; i < 6; i++) color = picker.Next(Scene(new Color(20, 20, 200)), Width, Frame); // 0.2 s
        Assert.True(color.B > color.R * 3, $"{color.R},{color.G},{color.B}");
    }
}
