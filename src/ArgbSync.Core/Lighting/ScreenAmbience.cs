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

    private sealed record Sample(Color Color, long StartedAt);
}
