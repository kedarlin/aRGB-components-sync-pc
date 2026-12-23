using System.Diagnostics;
using System.Runtime.InteropServices;
using ArgbSync.Core.Audio;
using ArgbSync.Core.Gpu;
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
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly RgbController _rgb;
    private readonly SettingsStore _settings;
    private readonly OpenRgbHost? _host;
    private readonly DirectGpuLights? _gpus;
    private readonly SampleRing _ring = new(BassAnalyzer.FftSize);
    private readonly LoopbackCapture _capture;
    private readonly BassAnalyzer _analyzer = new();
    private readonly Lock _gate = new();
    private Thread? _thread;
    private volatile bool _stop;
    private volatile bool _forceRepaint = true;
    private volatile bool _gpuScanNeeded = true;
    private volatile bool _gpuResetNeeded;
    private volatile int _brightness;
    private volatile int _frameRate;
    private volatile LightingOptions _options;
    private volatile bool _visualizerOn;
    private volatile string? _error;
    private volatile string? _audioError;
    private volatile bool _ambienceUnavailable;
    private volatile AmbienceRegion? _ambienceRegion;
    private volatile bool _connected;
    private readonly Lock _bandsGate = new();
    private readonly float[] _bands = new float[SpectrumAnalyzer.BandCount];
    private readonly Stopwatch _clock = new(); // what the effects animate by; the UI reads it to show the same frame
    private volatile object? _ambientColor; // a boxed Color, or null while there is no screen frame
    private long _level; // double bits, read by the UI thread
    private long _retryAt; // Stopwatch timestamp before which painting is paused after an error

    public LightingEngine(RgbController rgb, SettingsStore settings, OpenRgbHost? host, DirectGpuLights? gpus = null)
    {
        _rgb = rgb;
        _settings = settings;
        _host = host;
        _gpus = gpus;
        _brightness = settings.Get(s => s.Brightness);
        _frameRate = SupportedFrameRate(settings.Get(s => s.FrameRate));
        _options = settings.Get(s => s.Lighting);
        _capture = new LoopbackCapture(_ring);
        _capture.Failed += OnCaptureFailed;
        _capture.DeviceChanged += () => StateChanged?.Invoke();
    }

    /// <summary>Raised from background threads when errors, music sync or the audio device change.</summary>
    public event Action? StateChanged;

    public int Brightness => _brightness;

    /// <summary>Frames per second the lights are updated at: 30 or 60.</summary>
    public int FrameRate => _frameRate;

    public LightingOptions Options => _options;

    public bool VisualizerOn => _visualizerOn;

    /// <summary>The current beat pulse, 0-1, for the level meter.</summary>
    public double Level => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _level));

    /// <summary>Copies the music's current levels, low notes first, for the visualizer. All 0 with music sync off.</summary>
    /// <param name="bands">Room for <see cref="SpectrumAnalyzer.BandCount"/> levels.</param>
    public void CopyBands(Span<float> bands)
    {
        lock (_bandsGate) _bands.CopyTo(bands);
    }

    /// <summary>
    /// Fills in the colors the lights show right now as if they were one strip this long, at full
    /// brightness and without the beat, so the window can match the PC. Black while Ambience has no frame.
    /// </summary>
    public void PreviewColors(Span<Color> leds)
    {
        var ambience = _ambientColor as Color?;
        // Ambience dims with the scene. The app's own buttons shouldn't, so they get the color at full strength
        if (ambience is { } c && Math.Max(c.R, Math.Max(c.G, c.B)) is > 8 and var peak) ambience = ColorMath.Scale(c, 255.0 / peak);
        Effects.Render(_options, _clock.Elapsed.TotalSeconds, new ZoneSlot(0, leds.Length, leds.Length), leds, 1, ambience);
    }

    /// <summary>Why the lights can't be driven right now (OpenRGB or zone setup), or null.</summary>
    public string? Error => _error;

    /// <summary>Why music sync stopped, or null.</summary>
    public string? AudioError => _audioError;

    public bool AmbienceUnavailable => _ambienceUnavailable;

    public void SetAmbienceRegion(AmbienceRegion? region) => _ambienceRegion = region;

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
    /// Sets how often the lights update, from the next frame. 30 fps is plenty for these effects and halves
    /// the work, which matters most for graphics cards driven directly: each of their updates keeps the
    /// processor busy for over a millisecond.
    /// </summary>
    public void SetFrameRate(int framesPerSecond)
    {
        var rate = SupportedFrameRate(framesPerSecond);
        if (rate != _frameRate) Log.Info($"Frame rate set to {rate} fps");
        _frameRate = rate;
        _settings.Update(s => s.FrameRate = rate);
    }

    /// <summary>60 for 60 or more, otherwise 30: the two rates the app offers.</summary>
    public static int SupportedFrameRate(int framesPerSecond) => framesPerSecond >= 60 ? 60 : 30;

    /// <summary>
    /// Changes mode, color or speed from the next frame. Not saved here: the color bar sends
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
                    Log.Error($"Music sync couldn't start: {e.Message}", e.InnerException);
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
            Log.Info(on ? $"Music sync on, listening to {_capture.DeviceName}" : "Music sync off");
        }
        StateChanged?.Invoke();
        return true;
    }

    /// <summary>Turns the experimental graphics card lighting on or off (see <see cref="DirectGpuLights"/>).</summary>
    public void SetExperimentalGpu(bool on)
    {
        if (_settings.Get(s => s.ExperimentalGpu) == on) return; // the Settings page sets it while loading
        _settings.Update(s => s.ExperimentalGpu = on);
        Log.Info($"Finding unlisted graphics cards turned {(on ? "on" : "off")}");
        Invalidate();
    }

    /// <summary>
    /// Gets the lights going again after Windows slept, or started with Fast Startup while OpenRGB kept
    /// running: OpenRGB looks for its devices again, and graphics cards are set up again, because their
    /// lighting chip can lose its settings while powered down. Call it off the UI thread.
    /// </summary>
    public void Recover(string reason)
    {
        _rgb.RequestRescan(reason);
        _gpuResetNeeded = true;
        Invalidate();
    }

    /// <summary>
    /// The graphics cards driven directly, for the Devices page. Looks for them again first, so call it
    /// off the UI thread and after <see cref="RgbController.ListDevices"/> (which tells whether OpenRGB has one).
    /// </summary>
    public IReadOnlyList<DeviceInfo> ListGpus()
    {
        if (_gpus is null) return [];
        ScanGpus();
        return _gpus.Devices;
    }

    /// <summary>Re-reads zones and repaints right away, after the user changes devices.</summary>
    public void Invalidate()
    {
        _forceRepaint = true;
        _gpuScanNeeded = true;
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
        // Windows sleeps in ~16 ms steps by default, too coarse for a steady 30 or 60 fps
        _ = TimeBeginPeriod(1);
        try
        {
            var samples = new double[BassAnalyzer.FftSize];
            using var ambience = new ScreenAmbience(() => _options.Mode == LightingMode.Ambience, () => _ambienceRegion);
            Color? ambientColor = null;
            TimeSpan? missingFrameSince = null;
            var clock = _clock;
            clock.Start();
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
                    lock (_bandsGate) _analyzer.Spectrum.Bands.CopyTo(_bands);
                }
                else
                {
                    SetLevel(0);
                    lock (_bandsGate) Array.Clear(_bands);
                }

                var options = _options;
                var seconds = now.TotalSeconds;
                if (options.Mode == LightingMode.Ambience)
                {
                    ambientColor = ambience.Read(frameTime);
                    missingFrameSince = ambientColor is null ? missingFrameSince ?? now : null;
                }
                else
                {
                    ambience.Reset();
                    ambientColor = null;
                    missingFrameSince = null;
                }

                _ambientColor = ambientColor;

                var unavailable = missingFrameSince is { } since && now - since >= TimeSpan.FromMilliseconds(500);
                if (_ambienceUnavailable != unavailable)
                {
                    _ambienceUnavailable = unavailable;
                    StateChanged?.Invoke();
                }
                PaintFrame((zone, leds) => Effects.Render(options, seconds, zone, leds, intensity, ambientColor));

                // Read every frame so a frame rate change in Settings applies right away
                next += TimeSpan.FromSeconds(1.0 / _frameRate);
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
                PaintAll((zone, leds) => Effects.Render(options, seconds, zone, leds, intensity, ambientColor), force: true);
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
            if (PaintAll(fill, force) == 0) throw new UserFacingException(_rgb.NothingToPaintReason);
            if (_error is not null || !_connected)
            {
                if (_error is not null) Log.Info("Lighting: working again");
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

    /// <summary>
    /// Paints OpenRGB's zones, then any graphics cards driven directly, as one run of LEDs so
    /// effects flow across both. Returns how many LEDs were painted.
    /// </summary>
    private int PaintAll(ZoneFiller fill, bool force)
    {
        if (_gpus is null) return _rgb.Paint(fill, force);

        if (_gpuResetNeeded)
        {
            // Forget the cards so they're identified and switched to direct control again
            _gpuResetNeeded = false;
            _gpus.Clear();
            _gpuScanNeeded = true;
        }
        var gpuLeds = _gpus.SelectedLeds;
        var rgbLeds = _rgb.Paint(fill, force, extraLeds: gpuLeds);
        // After OpenRGB, so we know whether it already shows a graphics card
        if (_gpuScanNeeded)
        {
            ScanGpus();
            gpuLeds = _gpus.SelectedLeds;
        }
        return rgbLeds + _gpus.Paint(fill, force, firstLed: rgbLeds, totalLeds: rgbLeds + gpuLeds);
    }

    private void ScanGpus()
    {
        _gpuScanNeeded = false;
        if (_settings.Get(s => s.ExperimentalGpu)) _gpus!.Scan(_rgb.HasGpu, _settings.Get(s => s.Targets?.ToHashSet()));
        else _gpus!.Clear();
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
