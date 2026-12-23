using ArgbSync.Core.Audio;
using NAudio.Wave;

namespace ArgbSync.Core.Tests;

public class FftTests
{
    [Fact]
    public void Matches_a_direct_DFT()
    {
        const int n = 64;
        var rng = new Random(1);
        var input = Enumerable.Range(0, n).Select(_ => rng.NextDouble() - 0.5).ToArray();
        var re = (double[])input.Clone();
        var im = new double[n];

        Fft.Forward(re, im);

        for (var k = 0; k < n; k++)
        {
            double expRe = 0, expIm = 0;
            for (var t = 0; t < n; t++)
            {
                var a = -2 * Math.PI * k * t / n;
                expRe += input[t] * Math.Cos(a);
                expIm += input[t] * Math.Sin(a);
            }
            Assert.Equal(expRe, re[k], 9);
            Assert.Equal(expIm, im[k], 9);
        }
    }

    [Fact]
    public void Is_unnormalized_like_numpy()
    {
        // A cosine of amplitude 1 exactly on bin 4 puts n/2 into that bin
        const int n = 256;
        var re = Enumerable.Range(0, n).Select(t => Math.Cos(2 * Math.PI * 4 * t / n)).ToArray();
        var im = new double[n];
        Fft.Forward(re, im);
        Assert.Equal(n / 2.0, Math.Sqrt(re[4] * re[4] + im[4] * im[4]), 6);
    }

    [Fact]
    public void Hann_window_is_symmetric_and_zero_at_the_ends()
    {
        var w = Fft.Hann(9);
        Assert.Equal(0, w[0], 12);
        Assert.Equal(0, w[8], 12);
        Assert.Equal(1, w[4], 12);
        Assert.Equal(w[1], w[7], 12);
    }
}

public class BassAnalyzerTests
{
    private const int Rate = 48000;
    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / 60);

    private static double[] Tone(double hz, double amplitude) =>
        Enumerable.Range(0, BassAnalyzer.FftSize).Select(t => amplitude * Math.Sin(2 * Math.PI * hz * t / Rate)).ToArray();

    [Fact]
    public void A_loud_bass_note_pulses_near_full_brightness()
    {
        var analyzer = new BassAnalyzer();
        analyzer.Process(Tone(60, 0.5), Rate, TimeSpan.Zero, Frame);
        Assert.True(analyzer.Level > 0.9, $"level {analyzer.Level}");
        Assert.True(analyzer.Value > 0.9, $"value {analyzer.Value}");
    }

    [Fact]
    public void Treble_alone_does_not_pulse()
    {
        var analyzer = new BassAnalyzer();
        analyzer.Process(Tone(3000, 0.5), Rate, TimeSpan.Zero, Frame);
        Assert.Equal(0, analyzer.Level, 3);
        Assert.Equal(BassAnalyzer.MinBrightness, analyzer.Value, 3);
    }

    [Fact]
    public void A_pulse_fades_after_the_beat()
    {
        var analyzer = new BassAnalyzer();
        analyzer.Process(Tone(60, 0.5), Rate, TimeSpan.Zero, Frame);
        var peak = analyzer.Level;
        var quiet = Tone(3000, 0.1);
        for (var i = 0; i < 10; i++) analyzer.Process(quiet, Rate, TimeSpan.Zero, Frame);
        Assert.InRange(analyzer.Level, 0.01, peak * 0.5);
    }

    [Fact]
    public void Fade_speed_does_not_depend_on_frame_rate()
    {
        double FadeOver(int fps)
        {
            var a = new BassAnalyzer();
            a.Process(Tone(60, 0.5), Rate, TimeSpan.Zero, TimeSpan.FromSeconds(1.0 / fps));
            var quiet = Tone(3000, 0.1);
            for (var i = 0; i < fps / 4; i++) a.Process(quiet, Rate, TimeSpan.Zero, TimeSpan.FromSeconds(1.0 / fps));
            return a.Level;
        }
        Assert.Equal(FadeOver(40), FadeOver(120), 3);
    }

    [Fact]
    public void After_music_stops_the_lights_ease_back_to_full_brightness()
    {
        var analyzer = new BassAnalyzer();
        analyzer.Process(Tone(3000, 0.1), Rate, TimeSpan.Zero, Frame);
        Assert.True(analyzer.Value < 0.1);

        var silence = new double[BassAnalyzer.FftSize];
        for (var i = 0; i < 60 * 4; i++) analyzer.Process(silence, Rate, TimeSpan.FromSeconds(1), Frame);

        Assert.Equal(0, analyzer.Level);
        Assert.True(analyzer.Value > 0.99, $"value {analyzer.Value}");
    }
}

public class MixToMonoTests
{
    [Fact]
    public void Averages_float_stereo()
    {
        var bytes = new[] { 0.5f, -0.25f, 1f, 1f }.SelectMany(BitConverter.GetBytes).ToArray();
        var mono = new float[2];
        LoopbackCapture.MixToMono(bytes, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), mono);
        Assert.Equal([0.125f, 1f], mono);
    }

    [Fact]
    public void Converts_16_bit_pcm()
    {
        var bytes = new short[] { 16384, -16384 }.SelectMany(BitConverter.GetBytes).ToArray();
        var mono = new float[2];
        LoopbackCapture.MixToMono(bytes, new WaveFormat(44100, 16, 1), mono);
        Assert.Equal([0.5f, -0.5f], mono);
    }
}

public class SpectrumAnalyzerTests
{
    private const int Rate = 48000;
    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / 30);

    private static BassAnalyzer Listen(double hz, double amplitude, int frames = 1)
    {
        var analyzer = new BassAnalyzer();
        var tone = Enumerable.Range(0, BassAnalyzer.FftSize).Select(t => amplitude * Math.Sin(2 * Math.PI * hz * t / Rate)).ToArray();
        for (var i = 0; i < frames; i++) analyzer.Process(tone, Rate, TimeSpan.Zero, Frame);
        return analyzer;
    }

    [Theory]
    [InlineData(60)]
    [InlineData(440)]
    [InlineData(3000)]
    [InlineData(10000)]
    public void A_note_raises_its_own_band_the_most(double hz)
    {
        var bands = Listen(hz, 0.5).Spectrum.Bands.ToArray();
        var loudest = Array.IndexOf(bands, bands.Max());
        Assert.InRange(loudest, SpectrumAnalyzer.BandOf(hz) - 1, SpectrumAnalyzer.BandOf(hz) + 1);
        Assert.True(bands.Max() > 0.9);
    }

    [Fact]
    public void Quiet_music_still_fills_the_bars()
    {
        Assert.True(Listen(440, 0.02).Spectrum.Bands.ToArray().Max() > 0.9);
    }

    [Theory]
    [InlineData(8000)]
    [InlineData(44100)]
    [InlineData(192000)]
    public void Levels_stay_between_0_and_1_at_any_sample_rate(int rate)
    {
        var random = new Random(3);
        var noise = Enumerable.Range(0, BassAnalyzer.FftSize).Select(_ => random.NextDouble() * 2 - 1).ToArray();
        var analyzer = new BassAnalyzer();
        for (var i = 0; i < 5; i++) analyzer.Process(noise, rate, TimeSpan.Zero, Frame);
        Assert.All(analyzer.Spectrum.Bands.ToArray(), level => Assert.InRange(level, 0f, 1f));
    }

    [Fact]
    public void Bands_drop_to_zero_when_the_music_stops()
    {
        var analyzer = Listen(440, 0.5);
        var silence = new double[BassAnalyzer.FftSize];
        for (var i = 0; i < 90; i++) analyzer.Process(silence, Rate, TimeSpan.FromSeconds(1), Frame);
        Assert.All(analyzer.Spectrum.Bands.ToArray(), level => Assert.Equal(0, level));
    }
}
