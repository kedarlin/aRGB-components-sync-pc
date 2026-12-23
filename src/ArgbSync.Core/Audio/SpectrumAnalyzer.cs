namespace ArgbSync.Core.Audio;

/// <summary>
/// Groups an FFT into a few bands, low notes first, for the on-screen visualizer. The lights don't use it:
/// they follow <see cref="BassAnalyzer.Value"/>.
/// </summary>
public sealed class SpectrumAnalyzer
{
    public const int BandCount = 32;

    private const double LowHz = 40, HighHz = 14000;
    private const double RangeDb = 42;             // quietest part of the music still shown, below the loudest band
    private const double TiltDbPerOctave = 3;      // music gets quieter toward the treble; this evens the bands out
    private const double ReferenceFallDb = 4;      // how fast the loudness reference adapts down, per second
    private const double ReferenceFloorDb = -55;   // keeps near-silence from being amplified to full bars
    private const double FallPerSecond = 2.2;      // how fast a bar drops after a note

    private readonly float[] _bands = new float[BandCount];
    private double _referenceDb = ReferenceFloorDb;

    /// <summary>Each band's level, 0-1.</summary>
    public ReadOnlySpan<float> Bands => _bands;

    /// <summary>Updates the bands from a Hann-windowed, unnormalized FFT.</summary>
    public void Process(ReadOnlySpan<double> re, ReadOnlySpan<double> im, int sampleRate, TimeSpan frameTime)
    {
        Span<double> db = stackalloc double[BandCount];
        var hzPerBin = (double)sampleRate / re.Length;
        var fullScale = re.Length / 4.0; // the peak bin of a full-volume sine through a Hann window
        var loudest = double.NegativeInfinity;

        for (var i = 0; i < BandCount; i++)
        {
            double from = Edge(i) / hzPerBin, to = Edge(i + 1) / hzPerBin;
            double power;
            if (to - from < 1)
            {
                // Low bands are narrower than one bin: read between bins, so neighbours don't move as one block
                var middle = (from + to) / 2;
                var bin = (int)middle;
                power = Lerp(Power(re, im, bin), Power(re, im, bin + 1), middle - bin);
            }
            else
            {
                power = 0;
                for (var bin = (int)from; bin <= (int)to; bin++) power = Math.Max(power, Power(re, im, bin));
            }
            db[i] = 10 * Math.Log10(power / (fullScale * fullScale) + 1e-12)
                    + TiltDbPerOctave * Math.Log2(Edge(i) / LowHz);
            loudest = Math.Max(loudest, db[i]);
        }

        _referenceDb = Math.Max(Math.Max(loudest, _referenceDb - ReferenceFallDb * frameTime.TotalSeconds), ReferenceFloorDb);
        var fall = Fall(frameTime);
        for (var i = 0; i < BandCount; i++)
        {
            var level = Math.Clamp((db[i] - _referenceDb + RangeDb) / RangeDb, 0, 1);
            // Squared, so the loud notes stand out from the rest
            _bands[i] = Math.Max((float)(level * level), _bands[i] - fall);
        }
    }

    /// <summary>Lets the bands drop while nothing plays.</summary>
    public void Fade(TimeSpan frameTime)
    {
        var fall = Fall(frameTime);
        for (var i = 0; i < BandCount; i++) _bands[i] = Math.Max(0, _bands[i] - fall);
    }

    public void Reset()
    {
        Array.Clear(_bands);
        _referenceDb = ReferenceFloorDb;
    }

    /// <summary>The band a frequency falls in.</summary>
    internal static int BandOf(double hz) =>
        Math.Clamp((int)(BandCount * Math.Log(hz / LowHz) / Math.Log(HighHz / LowHz)), 0, BandCount - 1);

    private static float Fall(TimeSpan frameTime) => (float)(FallPerSecond * frameTime.TotalSeconds);

    private static double Edge(int band) => LowHz * Math.Pow(HighHz / LowHz, (double)band / BandCount);

    private static double Power(ReadOnlySpan<double> re, ReadOnlySpan<double> im, int bin)
    {
        bin = Math.Min(bin, re.Length / 2 - 1);
        return re[bin] * re[bin] + im[bin] * im[bin];
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
