using ArgbSync.Core;
using ArgbSync.Core.Gpu;
using ArgbSync.Core.Lighting;
using ArgbSync.Core.OpenRgb;
using ArgbSync.Core.Settings;
using ArgbSync.Core.Vendors;
using Microsoft.Win32;

namespace ArgbSync.App.Services;

/// <summary>The app's long-lived services, created once at startup and shared by every page.</summary>
public sealed class AppServices : IDisposable
{
    public AppServices()
    {
        Settings = new SettingsStore(AppPaths.SettingsFile, AppPaths.LegacySettingsFile);

        // OPENRGB_PORT lets a developer test against a second OpenRGB without touching their main one
        var port = int.TryParse(Environment.GetEnvironmentVariable("OPENRGB_PORT"), out var p) ? p : RgbController.DefaultPort;
        Host = new OpenRgbHost(port, OpenRgbHost.DefaultBundledExe, AppPaths.OpenRgbConfigDir);
        Rgb = new RgbController(Settings, port);
        Engine = new LightingEngine(Rgb, Settings, Host, DirectGpuLights.ForThisPc());
        Vendors = new VendorSoftwareService(Settings);
        Updates = new UpdateService();
    }

    public SettingsStore Settings { get; }
    public OpenRgbHost Host { get; }
    public RgbController Rgb { get; }
    public LightingEngine Engine { get; }
    public VendorSoftwareService Vendors { get; }
    public UpdateService Updates { get; }

    /// <summary>Set when OpenRGB couldn't be started at launch; the dashboard shows it.</summary>
    public string? StartupError { get; private set; }

    /// <summary>USB lighting controllers take a moment to come back after Windows wakes up.</summary>
    private static readonly TimeSpan WakeSettle = TimeSpan.FromSeconds(3);

    /// <summary>Starts OpenRGB if needed, then the lighting loop. Slow (up to ~20 s), so call it off the UI thread.</summary>
    public void Start()
    {
        var alreadyRunning = false;
        try
        {
            alreadyRunning = Host.EnsureRunning();
        }
        catch (UserFacingException e)
        {
            StartupError = e.Message;
            Log.Error("OpenRGB startup failed", e);
        }
        // An OpenRGB that kept running (a service, or across Fast Startup, which is a hibernate) may still
        // hold connections to devices that have since reconnected: have it look for them again
        if (alreadyRunning) Rgb.RequestRescan("it was already running when aRGB Sync started");
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Engine.Start();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            Log.Info("Windows is going to sleep");
        }
        else if (e.Mode == PowerModes.Resume)
        {
            Log.Info("Windows woke up");
            Task.Delay(WakeSettle).ContinueWith(_ => Engine.Recover("Windows woke up"), TaskScheduler.Default);
        }
    }

    /// <summary>Stops the lights loop (leaving the static color), then the OpenRGB we started.</summary>
    public void Dispose()
    {
        // A static event: without this, the services would never be freed
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        Engine.Dispose();
        Rgb.Dispose();
        Host.Dispose();
    }
}
