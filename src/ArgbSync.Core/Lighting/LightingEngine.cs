using System.Diagnostics;
using System.Runtime.InteropServices;
using ArgbSync.Core.Audio;
using ArgbSync.Core.OpenRgb;
using ArgbSync.Core.Settings;
using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

/// <summary>
/// Owns the lights: one background loop computes every frame and sends it through
/// <see cref="RgbController"/>. Every mode, with or without music sync, is just a way of computing a frame,
/// so there is never a second writer fighting the first.
/// </summary>
public sealed class LightingEngine : IDisposable
{
    private const int FramesPerSecond = 60;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly RgbController _rgb;
    private readonly SettingsStore _settings;
    private readonly OpenRgbHost? _host;
    private readonly SampleRing _ring = new(BassAnalyzer.FftSize);
    private readonly LoopbackCapture _capture;
    private readonly BassAnalyzer _analyzer = new();
    private readonly Lock _gate = new();
    private Thread? _thread;
    private volatile bool _stop;
    private volatile bool _forceRepaint = true;
    private volatile int _brightness;
    private volatile LightingOptions _options;
    private volatile bool _visualizerOn;
    private volatile string? _error;
    private volatile string? _audioError;
    private volatile bool _connected;
    private long _level; // double bits, read by the UI thread
    private long _retryAt; // Stopwatch timestamp before which painting is paused after an error

    public LightingEngine(RgbController rgb, SettingsStore settings, OpenRgbHost? host)
    {
        _rgb = rgb;
        _settings = settings;
        _host = host;
        _brightness = settings.Get(s => s.Brightness);
        _options = settings.Get(s => s.Lighting);
        _capture = new LoopbackCapture(_ring);
        _capture.Failed += OnCaptureFailed;
        _capture.DeviceChanged += () => StateChanged?.Invoke();
    }

    /// <summary>Raised from background threads when errors, music sync or the audio device change.</summary>
    public event Action? StateChanged;

    public int Brightness => _brightness;

    public LightingOptions Options => _options;

    public bool VisualizerOn => _visualizerOn;

    /// <summary>The current beat pulse, 0-1, for the level meter.</summary>
    public double Level => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _level));

    /// <summary>Why the lights can't be driven right now (OpenRGB or zone setup), or null.</summary>
    public string? Error => _error;

    /// <summary>Why music sync stopped, or null.</summary>
    public string? AudioError => _audioError;

    public string? AudioDevice => _capture.DeviceName;

    /// <summary>True once the lights have been painted successfully at least once since the last error.</summary>
    public bool Connected => _connected;

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Lighting", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        if (_settings.Get(s => s.VisualizerOn)) SetVisualizer(true);
    }

    public void SetBrightness(int percent)
    {
        _brightness = Math.Clamp(percent, 0, 100);
        _settings.Update(s => s.Brightness = _brightness);
    }

    /// <summary>
    /// Changes mode, color or speed from the next frame. Not saved here: the color wheel sends
    /// many changes per second while dragging, so callers save once the user settles.
    /// </summary>
    public void SetLighting(LightingOptions options) => _options = options with { Color = options.Color.Normalized() };

    /// <summary>Turns music sync on or off. Returns false, with <see cref="AudioError"/> set, if audio can't be captured.</summary>
    public bool SetVisualizer(bool on)
    {
        lock (_gate)
        {
            if (on == _visualizerOn) return true;
            _audioError = null;
            if (on)
            {
                try
                {
                    _capture.Start();
                }
                catch (UserFacingException e)
                {
                    _audioError = e.Message;
                    _settings.Update(s => s.VisualizerOn = false);
                    StateChanged?.Invoke();
                    return false;
                }
                _analyzer.Reset();
            }
            else
            {
                _capture.Stop();
            }
            _visualizerOn = on;
            _settings.Update(s => s.VisualizerOn = on);
        }
        StateChanged?.Invoke();
        return true;
    }

    /// <summary>Re-reads zones and repaints right away, after the user changes devices.</summary>
    public void Invalidate()
    {
        _forceRepaint = true;
        Interlocked.Exchange(ref _retryAt, 0);
    }

    private void OnCaptureFailed(string message)
    {
        lock (_gate)
        {
            _visualizerOn = false;
            _audioError = message;
            _settings.Update(s => s.VisualizerOn = false);
        }
        StateChanged?.Invoke();
    }


    private void Run()
    {
        // Windows sleeps in ~16 ms steps by default, too coarse for a steady 60 fps
        _ = TimeBeginPeriod(1);
        try
        {
            var samples = new double[BassAnalyzer.FftSize];
            var period = TimeSpan.FromSeconds(1.0 / FramesPerSecond);
            var clock = Stopwatch.StartNew();
            var last = clock.Elapsed;
            var next = last;

            while (!_stop)
            {
                var now = clock.Elapsed;
                var frameTime = now - last;
                last = now;

                // Music sync scales whatever the mode draws, with brightness as the ceiling
                var intensity = ColorMath.BrightnessFactor(_brightness);
                if (_visualizerOn)
                {
                    var sinceAudio = _ring.CopyTo(samples);
                    _analyzer.Process(samples, _ring.SampleRate, sinceAudio, frameTime);
                    intensity *= _analyzer.Value;
                    SetLevel(_analyzer.Level);
                }
                else
                {
                    SetLevel(0);
                }

                var options = _options;
                var seconds = now.TotalSeconds;
                PaintFrame((zone, leds) => Effects.Render(options, seconds, zone, leds, intensity));

                next += period;
                var wait = next - clock.Elapsed;
                if (wait > TimeSpan.Zero) Thread.Sleep(wait);
                else next = clock.Elapsed; // fell behind (e.g. a reconnect): don't try to catch up
            }

            // Leave the lights at full brightness, not wherever the last beat left them
            try
            {
                var options = _options;
                var seconds = clock.Elapsed.TotalSeconds;
                var intensity = ColorMath.BrightnessFactor(_brightness);
                _rgb.Paint((zone, leds) => Effects.Render(options, seconds, zone, leds, intensity), force: true);
            }
            catch (UserFacingException)
            {
            }
        }
        finally
        {
            _ = TimeEndPeriod(1);
        }
    }

    private void PaintFrame(ZoneFiller fill)
    {
        if (Stopwatch.GetTimestamp() < Interlocked.Read(ref _retryAt)) return;
        try
        {
            var force = _forceRepaint;
            _forceRepaint = false;
            _rgb.Paint(fill, force);
            if (_error is not null || !_connected)
            {
                _error = null;
                _connected = true;
                StateChanged?.Invoke();
            }
        }
        catch (UserFacingException e)
        {
            if (_error != e.Message)
            {
                Log.Error($"Lighting: {e.Message}", e.InnerException);
                _error = e.Message;
                _connected = false;
                StateChanged?.Invoke();
            }
            _forceRepaint = true;
            Interlocked.Exchange(ref _retryAt, Stopwatch.GetTimestamp() + (long)(RetryDelay.TotalSeconds * Stopwatch.Frequency));
            RestartServerIfGone();
        }
    }

    /// <summary>If OpenRGB went away (crashed, or the user closed theirs), bring the bundled one up.</summary>
    private void RestartServerIfGone()
    {
        if (_host is null || OpenRgbHost.IsPortOpen(_rgb.Port)) return;
        try
        {
            _host.EnsureRunning();
            Interlocked.Exchange(ref _retryAt, 0);
        }
        catch (UserFacingException e)
        {
            _error = e.Message;
            StateChanged?.Invoke();
        }
    }

    private void SetLevel(double level) => Interlocked.Exchange(ref _level, BitConverter.DoubleToInt64Bits(level));

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(TimeSpan.FromSeconds(2));
        _capture.Failed -= OnCaptureFailed;
        _capture.Dispose();
        // The UI saves color changes after a short pause; this catches one made just before quitting
        _settings.Update(s => s.Lighting = _options);
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);
}
