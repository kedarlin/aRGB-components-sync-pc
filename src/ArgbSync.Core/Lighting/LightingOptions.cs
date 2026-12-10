namespace ArgbSync.Core.Lighting;

public enum LightingMode
{
    /// <summary>One color, steady.</summary>
    Static,

    /// <summary>One color, slowly fading in and out.</summary>
    Breathing,

    /// <summary>Every LED shows the same color, moving through the rainbow.</summary>
    RainbowCycle,

    /// <summary>A full rainbow around each zone that rotates.</summary>
    RainbowWave,

    /// <summary>The dominant color in the active window or selected video area.</summary>
    Ambience,
}

/// <summary>
/// A color picked on the wheel: <paramref name="Hue"/> in degrees (0 red, 120 green, 240 blue) and
/// <paramref name="Whiteness"/> from 0 (pure color, the wheel's edge) to 1 (white, its center).
/// Brightness is separate, so a color looks the same at any brightness.
/// </summary>
public readonly record struct ColorChoice(double Hue, double Whiteness)
{
    public static readonly ColorChoice Pink = new(300, 0);

    public ColorChoice Normalized() => new(((Hue % 360) + 360) % 360, Math.Clamp(Whiteness, 0, 1));
}

/// <summary>What the lights show, apart from brightness and music sync.</summary>
/// <param name="Speed">1 (slow) to 10 (fast), for the animated modes.</param>
public sealed record LightingOptions(LightingMode Mode, ColorChoice Color, int Speed)
{
    public const int MinSpeed = 1, MaxSpeed = 10;

    public static readonly LightingOptions Default = new(LightingMode.Static, ColorChoice.Pink, 5);

    public bool UsesColor => Mode is LightingMode.Static or LightingMode.Breathing;

    public bool IsAnimated => Mode != LightingMode.Static;
}
