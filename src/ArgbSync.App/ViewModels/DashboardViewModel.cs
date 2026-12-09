using System.Windows.Media;
using System.Windows.Threading;
using ArgbSync.App.Services;
using ArgbSync.Core.Lighting;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ArgbSync.App.ViewModels;

public enum ConnectionState
{
    Connecting,
    Connected,
    Problem,
}

public sealed partial class DashboardViewModel : ObservableObject
{
    /// <summary>The slider snaps to these, so each step looks clearly different on the fans.</summary>
    public static readonly int[] BrightnessSteps = [0, 25, 50, 75, 100];

    private readonly AppServices _services;
    private bool _syncing;

    public DashboardViewModel(AppServices services, ConflictsViewModel conflicts)
    {
        _services = services;
        Conflicts = conflicts;
        // Engine events arrive on background threads; UI properties must change on the UI thread
        var ui = Dispatcher.CurrentDispatcher;
        _services.Engine.StateChanged += () => ui.BeginInvoke(Refresh);

        // The meter only needs to look smooth to the eye; the lights run on their own 60 fps loop
        var meter = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        meter.Tick += (_, _) =>
        {
            Level = _services.Engine.Level;
            if (!_services.Engine.Connected || ConnectionState != ConnectionState.Connected) Refresh();
        };
        meter.Start();
        Refresh();
    }

    public ConflictsViewModel Conflicts { get; }

    [ObservableProperty]
    public partial bool VisualizerOn { get; set; }

    [ObservableProperty]
    public partial double Level { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BrightnessLabel), nameof(PreviewBrush))]
    public partial int BrightnessStep { get; set; }

    public string BrightnessLabel => $"{BrightnessSteps[BrightnessStep]}%";

    /// <summary>The color the fans show at this brightness, so the swatch matches what you see.</summary>
    public Brush PreviewBrush
    {
        get
        {
            var c = ColorMath.Scale(ColorMath.BaseColor, ColorMath.BrightnessFactor(BrightnessSteps[BrightnessStep]));
            var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            brush.Freeze();
            return brush;
        }
    }

    [ObservableProperty]
    public partial string? LightsError { get; set; }

    [ObservableProperty]
    public partial string? AudioError { get; set; }

    [ObservableProperty]
    public partial ConnectionState ConnectionState { get; set; }

    [ObservableProperty]
    public partial string ConnectionText { get; set; } = "";

    [ObservableProperty]
    public partial string MusicHint { get; set; } = "";

    partial void OnVisualizerOnChanged(bool value)
    {
        if (_syncing) return;
        // Starting audio capture talks to Windows audio; keep it off the UI thread
        Task.Run(() => _services.Engine.SetVisualizer(value));
    }

    partial void OnBrightnessStepChanged(int value)
    {
        if (!_syncing) _services.Engine.SetBrightness(BrightnessSteps[value]);
    }

    public void Refresh()
    {
        var engine = _services.Engine;
        _syncing = true;
        try
        {
            VisualizerOn = engine.VisualizerOn;
            BrightnessStep = NearestStep(engine.Brightness);
        }
        finally
        {
            _syncing = false;
        }

        LightsError = engine.Error ?? (engine.Connected ? null : _services.StartupError);
        AudioError = engine.AudioError is { } audio ? $"Music sync stopped: {audio}" : null;

        (ConnectionState, ConnectionText) = (LightsError, engine.Connected) switch
        {
            (not null, _) => (ConnectionState.Problem, "Can't control the lights"),
            (null, false) => (ConnectionState.Connecting, "Connecting to OpenRGB…"),
            _ => (ConnectionState.Connected,
                _services.Host.StartedByUs ? "Connected to the built-in OpenRGB" : "Connected to your OpenRGB"),
        };

        MusicHint = engine.VisualizerOn
            ? engine.AudioDevice is { } device ? $"Listening to {device}" : "Listening…"
            : "Lights pulse with the bass of whatever is playing";
    }

    private static int NearestStep(int percent)
    {
        var best = 0;
        for (var i = 1; i < BrightnessSteps.Length; i++)
            if (Math.Abs(BrightnessSteps[i] - percent) < Math.Abs(BrightnessSteps[best] - percent)) best = i;
        return best;
    }
}
