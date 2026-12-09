using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

public static class ColorMath
{
    private const double Gamma = 2.0;

    /// <summary>
    /// Brightness percent to a light multiplier. LEDs look far brighter than their duty cycle at
    /// low levels, so the slider follows a gamma curve to make each step look evenly spaced.
    /// </summary>
    public static double BrightnessFactor(int percent) => Math.Pow(Math.Clamp(percent, 0, 100) / 100.0, Gamma);

    /// <summary>Scales a color, rounding to nearest.</summary>
    public static Color Scale(Color c, double factor) => new(
        (byte)Math.Round(c.R * factor),
        (byte)Math.Round(c.G * factor),
        (byte)Math.Round(c.B * factor));

    /// <summary>The full-brightness color for a wheel position.</summary>
    public static Color ToRgb(ColorChoice choice) => FromHsv(choice.Hue, 1 - choice.Whiteness, 1);

    /// <summary>HSV to RGB: hue in degrees, saturation and value 0-1.</summary>
    public static Color FromHsv(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);

        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = value - chroma;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (chroma, x, 0.0),
            1 => (x, chroma, 0.0),
            2 => (0.0, chroma, x),
            3 => (0.0, x, chroma),
            4 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };
        return new Color(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    /// <summary>The wheel position of an RGB color (its brightness is dropped).</summary>
    public static ColorChoice ToChoice(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        if (max == 0 || delta == 0) return new ColorChoice(0, 1);

        var hue = max == r ? 60 * ((g - b) / delta % 6)
            : max == g ? 60 * ((b - r) / delta + 2)
            : 60 * ((r - g) / delta + 4);
        return new ColorChoice(hue, 1 - delta / max).Normalized();
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static byte ToByte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}
