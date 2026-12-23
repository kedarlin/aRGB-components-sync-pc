using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ArgbSync.Core.Audio;
using ArgbSync.Core.Lighting;
using ArgbSync.Core.Visuals;
using RgbColor = OpenRGB.NET.Color;

namespace ArgbSync.App.Views.Controls;

/// <summary>
/// The neon city on the dashboard. It only watches the lighting engine: nothing done here changes the lights.
/// It draws 30 times a second while it can be seen, and not at all in the tray or minimized.
/// </summary>
public sealed class SkylineView : FrameworkElement
{
    public static readonly DependencyProperty EngineProperty =
        DependencyProperty.Register(nameof(Engine), typeof(LightingEngine), typeof(SkylineView));

    /// <summary>Above this many pixels (a maximized window on a 4K screen) it draws smaller and lets WPF enlarge it.</summary>
    private const double MaxPixels = 1_200_000;

    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33), StillFrameTime = TimeSpan.FromMilliseconds(500);

    private readonly SkylineRenderer _city = new();
    private readonly DispatcherTimer _timer;
    private readonly float[] _bands = new float[SpectrumAnalyzer.BandCount];
    private RgbColor[] _colors = [];
    private WriteableBitmap? _bitmap;
    private Window? _window;
    private long _lastFrame;
    private double _pointerX = double.NaN;

    public SkylineView()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = FrameTime };
        _timer.Tick += (_, _) => DrawFrame();
        ClipToBounds = true;
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null) _window.StateChanged += OnWindowStateChanged;
            UpdateTimer();
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null) _window.StateChanged -= OnWindowStateChanged;
            _window = null;
            UpdateTimer();
        };
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    public LightingEngine? Engine
    {
        get => (LightingEngine?)GetValue(EngineProperty);
        set => SetValue(EngineProperty, value);
    }

    /// <summary>True while it's drawing.</summary>
    public bool IsRunning => _timer.IsEnabled;

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateTimer();

    private void UpdateTimer()
    {
        var run = IsVisible && _window is not null && _window.WindowState != WindowState.Minimized;
        if (run == _timer.IsEnabled) return;
        _timer.IsEnabled = run;
        if (run) DrawFrame();
    }

    private void DrawFrame()
    {
        if (Engine is not { } engine || ActualWidth < 1 || ActualHeight < 1) return;

        // People who turned animations off in Windows get a still city in the lights' color
        var animate = SystemParameters.ClientAreaAnimation;
        _timer.Interval = animate ? FrameTime : StillFrameTime;

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        scale *= Math.Min(1, Math.Sqrt(MaxPixels / (ActualWidth * scale * ActualHeight * scale)));
        int width = Math.Max(1, (int)Math.Round(ActualWidth * scale)), height = Math.Max(1, (int)Math.Round(ActualHeight * scale));
        _city.Resize(width, height, scale);
        if (_bitmap is null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
        {
            _bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
            InvalidateVisual();
        }

        if (_colors.Length != _city.Buildings) _colors = new RgbColor[_city.Buildings];
        engine.PreviewColors(_colors);
        engine.CopyBands(_bands);

        var now = Stopwatch.GetTimestamp();
        var elapsed = _lastFrame == 0 ? FrameTime : Stopwatch.GetElapsedTime(_lastFrame, now);
        _lastFrame = now;
        _city.Render(new SkylineFrame
        {
            Bands = _bands,
            Colors = _colors,
            Beat = engine.Level,
            Brightness = engine.Brightness / 100.0,
            Playing = animate && engine.VisualizerOn && _bands.AsSpan().ContainsAnyExcept(0f),
            PointerX = animate ? _pointerX : double.NaN,
            Elapsed = animate ? elapsed : TimeSpan.Zero,
        });
        _bitmap.WritePixels(new Int32Rect(0, 0, width, height), _city.Pixels, width * 4, 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_bitmap is not null) dc.DrawImage(_bitmap, new Rect(RenderSize));
        else dc.DrawRectangle(Brushes.Black, null, new Rect(RenderSize));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _pointerX = e.GetPosition(this).X;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _pointerX = double.NaN;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (SystemParameters.ClientAreaAnimation) _city.Tap(e.GetPosition(this).X);
    }
}
