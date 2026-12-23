using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

/// <summary>
/// The app's own colors, taken from the lights' color. A pure LED color is often unreadable as text
/// (blue on black, yellow on white), so text and lines use a version shifted until it can be read.
/// </summary>
/// <param name="Fill">The lights' color as it is, for buttons and bars.</param>
/// <param name="OnFill">Black or white, whichever reads better on <paramref name="Fill"/>.</param>
/// <param name="Text">For text, outlines and sliders on the app's background.</param>
public readonly record struct AccentPalette(Color Fill, Color OnFill, Color Text)
{
    /// <summary>The WCAG contrast that body text needs.</summary>
    public const double MinContrast = 4.5;

    private static readonly Color Ink = new(8, 8, 12), Paper = new(255, 255, 255);

    /// <param name="background">What the text sits on.</param>
    public static AccentPalette From(Color color, Color background)
    {
        var towards = Luminance(background) < 0.18 ? Paper : Ink;
        var text = color;
        for (var step = 1; step <= 20 && Contrast(text, background) < MinContrast; step++)
            text = Mix(color, towards, step / 20.0);
        return new AccentPalette(color, Contrast(color, Ink) >= Contrast(color, Paper) ? Ink : Paper, text);
    }

    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static Color Mix(Color a, Color b, double amount) => new(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    private static double Luminance(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    private static double Linear(byte v)
    {
        var x = v / 255.0;
        return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }
}
