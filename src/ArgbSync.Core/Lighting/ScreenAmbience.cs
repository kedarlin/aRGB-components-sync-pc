using System.Diagnostics;
using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

internal sealed class ScreenAmbience : IDisposable
{
    private static readonly TimeSpan CaptureInterval = TimeSpan.FromSeconds(1.0 / 30);
    private static readonly TimeSpan MaxSampleAge = TimeSpan.FromMilliseconds(250);
    private readonly Thread _thread;
    private volatile bool _stop;
    private volatile Sample? _latest;
    private (double R, double G, double B)? _smoothed;

    public ScreenAmbience(Func<bool> isActive, Func<AmbienceRegion?> selectedRegion)
    {
        _thread = new Thread(() => Capture(isActive, selectedRegion)) { IsBackground = true, Name = "Ambience capture" };
        _thread.Start();
    }

    public Color? Read(TimeSpan frameTime)
    {
        var sample = _latest;
        if (sample is null || Stopwatch.GetElapsedTime(sample.StartedAt) > MaxSampleAge)
        {
            Reset();
            return null;
        }

        var target = sample.Color;
        // Blend each LED frame, with the same response time at either lighting frame rate.
        var blend = 1 - Math.Exp(-frameTime.TotalMilliseconds / 45);
        var result = _smoothed is { } previous
            ? (R: previous.R + (target.R - previous.R) * blend,
                G: previous.G + (target.G - previous.G) * blend,
                B: previous.B + (target.B - previous.B) * blend)
            : (target.R, target.G, target.B);
        _smoothed = result;
        return new Color((byte)Math.Round(result.R), (byte)Math.Round(result.G), (byte)Math.Round(result.B));
    }

    public void Reset() => _smoothed = null;

    private void Capture(Func<bool> isActive, Func<AmbienceRegion?> selectedRegion)
    {
        using var capture = new DesktopColorCapture();
        while (!_stop)
        {
            if (!isActive())
            {
                _latest = null;
                Thread.Sleep(100);
                continue;
            }

            var startedAt = Stopwatch.GetTimestamp();
            if (capture.Read(selectedRegion()) is { } color)
                _latest = new Sample(color, startedAt);
            var wait = CaptureInterval - Stopwatch.GetElapsedTime(startedAt);
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(TimeSpan.FromMilliseconds(150));
    }

    internal static Color? DominantColor(ReadOnlySpan<Color> pixels)
    {
        if (pixels.IsEmpty) return null;

        // Vote by hue. Capping individual votes keeps small, saturated overlays from dominating.
        Span<(int Weight, int Red, int Green, int Blue)> hues = stackalloc (int, int, int, int)[12];
        hues.Clear();
        int red = 0, green = 0, blue = 0, visible = 0;
        foreach (var pixel in pixels)
        {
            red += pixel.R;
            green += pixel.G;
            blue += pixel.B;
            var max = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
            if (max >= 12) visible++;
            var weight = Math.Min(80, max - Math.Min(pixel.R, Math.Min(pixel.G, pixel.B)));
            if (weight < 12) continue;

            var hue = ColorMath.ToChoice(pixel).Hue;
            ref var bin = ref hues[(int)((hue + 15) / 30) % hues.Length];
            bin.Weight += weight;
            bin.Red += pixel.R * weight;
            bin.Green += pixel.G * weight;
            bin.Blue += pixel.B * weight;
        }

        var best = (Weight: 0, Red: 0, Green: 0, Blue: 0);
        for (var i = 0; i < hues.Length; i++)
        {
            var left = hues[(i + hues.Length - 1) % hues.Length];
            var center = hues[i];
            var right = hues[(i + 1) % hues.Length];
            var weight = left.Weight + center.Weight + right.Weight;
            if (weight <= best.Weight) continue;
            best = (weight, left.Red + center.Red + right.Red, left.Green + center.Green + right.Green,
                left.Blue + center.Blue + right.Blue);
        }

        return best.Weight > 0 && best.Weight >= visible * 12
            ? Average(best.Red, best.Green, best.Blue, best.Weight)
            : Average(red, green, blue, pixels.Length);
    }

    private static Color Average(int red, int green, int blue, int weight) =>
        new((byte)(red / weight), (byte)(green / weight), (byte)(blue / weight));

    private sealed record Sample(Color Color, long StartedAt);
}
