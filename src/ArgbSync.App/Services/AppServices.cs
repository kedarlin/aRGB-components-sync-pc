using ArgbSync.Core;
using ArgbSync.Core.Gpu;
using ArgbSync.Core.Lighting;
using ArgbSync.Core.OpenRgb;
using ArgbSync.Core.Settings;
using ArgbSync.Core.Vendors;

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

    /// <summary>Starts OpenRGB if needed, then the lighting loop. Slow (up to ~20 s), so call it off the UI thread.</summary>
    public void Start()
    {
        try
        {
            Host.EnsureRunning();
        }
        catch (UserFacingException e)
        {
            StartupError = e.Message;
            Log.Error("OpenRGB startup failed", e);
        }
        Engine.Start();
    }

    /// <summary>Stops the lights loop (leaving the static color), then the OpenRGB we started.</summary>
    public void Dispose()
    {
        Engine.Dispose();
        Rgb.Dispose();
        Host.Dispose();
    }
}
