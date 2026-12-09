using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

public static class ColorMath
{
    /// <summary>The app's lighting color until color modes arrive.</summary>
    public static readonly Color BaseColor = new(255, 3, 255);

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
}
