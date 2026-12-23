namespace ArgbSync.Core.Audio;

/// <summary>
/// Turns recent audio into a brightness pulse that follows the bass. Ported from the earlier
/// Python version with the same tuning; its per-frame constants were tuned at 40 fps, so they
/// are scaled by the real frame time here and behave the same at any frame rate.
/// </summary>
public sealed class BassAnalyzer
{
    public const int FftSize = 2048;
    private const int RmsWindow = 512;
    private const double BassLowHz = 20, BassHighHz = 150;

    /// <summary>Dimmest the lights get between beats, so they never go fully dark mid-song.</summary>
    public const double MinBrightness = 0.06;

    private const double PulseThreshold = 0.35; // bass below this share of the recent peak is ignored
    private const double PulseCurve = 1.5;      // >1 makes strong beats stand out more
    private const double Decay = 0.82;          // how fast a pulse fades, per 40 fps frame
    private const double PeakDecay = 0.995;     // how fast the loudness reference adapts down
    private const double PeakFloor = 0.5;       // keeps near-silence from being amplified to full pulses
    private const double EaseBack = 0.06;       // return to full brightness after the music stops
    private const double ReferenceFrame = 1.0 / 40;

    private static readonly double[] Window = Fft.Hann(FftSize);
    private static readonly TimeSpan SilentHold = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(0.2);

    private readonly double[] _re = new double[FftSize];
    private readonly double[] _im = new double[FftSize];
    private TimeSpan _silentFor;
    private double _peak = PeakFloor;

    /// <summary>The beat pulse, 0-1. Drives the level meter.</summary>
    public double Level { get; private set; }

    /// <summary>The whole range of the music, for the on-screen visualizer. Shares this class's FFT.</summary>
    public SpectrumAnalyzer Spectrum { get; } = new();

    /// <summary>Brightness multiplier for the lights, <see cref="MinBrightness"/>-1.</summary>
    public double Value { get; private set; } = 1;

    /// <summary>Analyzes one frame.</summary>
    /// <param name="samples"><see cref="FftSize"/> mono samples, oldest first.</param>
    /// <param name="sinceLastAudio">How long ago audio last arrived.</param>
    /// <param name="frameTime">Time since the previous frame.</param>
    public void Process(ReadOnlySpan<double> samples, int sampleRate, TimeSpan sinceLastAudio, TimeSpan frameTime)
    {
        var frames = frameTime.TotalSeconds / ReferenceFrame;

        double sumSquares = 0;
        foreach (var s in samples[^RmsWindow..]) sumSquares += s * s;
        var silent = Math.Sqrt(sumSquares / RmsWindow) < 0.002 || sinceLastAudio > Stale;
        _silentFor = silent ? _silentFor + frameTime : TimeSpan.Zero;

        if (_silentFor > SilentHold)
        {
            Level = 0;
            Spectrum.Fade(frameTime);
            Value += (1 - Value) * (1 - Math.Pow(1 - EaseBack, frames));
            return;
        }

        for (var i = 0; i < FftSize; i++)
        {
            _re[i] = samples[i] * Window[i];
            _im[i] = 0;
        }
        Fft.Forward(_re, _im);
        Spectrum.Process(_re, _im, sampleRate, frameTime);

        // RMS of the bass bins' magnitudes
        var hzPerBin = (double)sampleRate / FftSize;
        var first = (int)Math.Ceiling(BassLowHz / hzPerBin);
        var last = (int)Math.Ceiling(BassHighHz / hzPerBin) - 1;
        double power = 0;
        for (var b = first; b <= last; b++) power += _re[b] * _re[b] + _im[b] * _im[b];
        var bass = Math.Sqrt(power / (last - first + 1));

        _peak = Math.Max(Math.Max(bass, _peak * Math.Pow(PeakDecay, frames)), PeakFloor);
        var relative = bass / _peak;
        var pulse = Math.Pow(Math.Clamp((relative - PulseThreshold) / (1 - PulseThreshold), 0, 1), PulseCurve);
        Level = pulse > Level ? pulse : Level * Math.Pow(Decay, frames);
        Value = MinBrightness + (1 - MinBrightness) * Level;
    }

    public void Reset()
    {
        _silentFor = TimeSpan.Zero;
        _peak = PeakFloor;
        Level = 0;
        Value = 1;
        Spectrum.Reset();
    }
}
