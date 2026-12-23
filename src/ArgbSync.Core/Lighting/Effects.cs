using ArgbSync.Core.OpenRgb;
using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

/// <summary>
/// Computes each frame of the lighting modes. Pure functions of the options and the time,
/// so every mode is easy to test and music sync can scale any of them.
/// </summary>
public static class Effects
{
    /// <summary>Breathing never goes fully dark, so the lights don't look switched off.</summary>
    public const double BreathingFloor = 0.08;

    /// <summary>Fills one zone's LEDs for the frame at <paramref name="seconds"/>.</summary>
    /// <param name="intensity">0-1 overall multiplier: brightness, times the beat pulse in music sync.</param>
    public static void Render(LightingOptions options, double seconds, ZoneSlot zone, Span<Color> leds, double intensity,
        Color? ambience = null)
    {
        switch (options.Mode)
        {
            case LightingMode.Ambience:
                {
                    var color = ambience ?? new Color(0, 0, 0);
                    var peak = Math.Max(color.R, Math.Max(color.G, color.B));
                    // The screen supplies the color, dimmed when little of it is lit (VibrantColorPicker).
                    // The brightness slider and music sync scale that.
                    leds.Fill(peak > 8 ? ColorMath.Scale(color, intensity) : new Color(0, 0, 0));
                    break;
                }
            case LightingMode.Breathing:
                {
                    var phase = seconds / BreathingPeriod(options.Speed);
                    var breath = BreathingFloor + (1 - BreathingFloor) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * phase));
                    leds.Fill(ColorMath.Scale(ColorMath.ToRgb(options.Color), intensity * breath));
                    break;
                }
            case LightingMode.RainbowCycle:
                {
                    var color = ColorMath.FromHsv(seconds * DegreesPerSecond(options.Speed), 1 - options.Color.Whiteness, 1);
                    leds.Fill(ColorMath.Scale(color, intensity));
                    break;
                }
            case LightingMode.RainbowWave:
                {
                    // One rainbow across every LED in the PC, not one per zone, so the colors flow from device to device
                    var start = seconds * DegreesPerSecond(options.Speed);
                    var total = Math.Max(zone.TotalLeds, zone.FirstLed + leds.Length);
                    for (var i = 0; i < leds.Length; i++)
                    {
                        var hue = start + 360.0 * (zone.FirstLed + i) / total;
                        leds[i] = ColorMath.Scale(ColorMath.FromHsv(hue, 1 - options.Color.Whiteness, 1), intensity);
                    }
                    break;
                }
            default:
                leds.Fill(ColorMath.Scale(ColorMath.ToRgb(options.Color), intensity));
                break;
        }
    }

    /// <summary>Seconds per breath: 7.5 s at speed 1 down to about 1.7 s at speed 10.</summary>
    public static double BreathingPeriod(int speed) => 7.5 - 0.65 * (ClampSpeed(speed) - 1);

    /// <summary>Rainbow rotation: about one turn per 30 s at speed 1, under 2 s at speed 10.</summary>
    public static double DegreesPerSecond(int speed) => 12 * Math.Pow(ClampSpeed(speed), 1.3);

    private static int ClampSpeed(int speed) => Math.Clamp(speed, LightingOptions.MinSpeed, LightingOptions.MaxSpeed);
}
