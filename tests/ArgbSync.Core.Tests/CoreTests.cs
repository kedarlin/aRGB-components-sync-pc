using ArgbSync.Core.Lighting;
using ArgbSync.Core.OpenRgb;
using ArgbSync.Core.Settings;
using ArgbSync.Core.Vendors;
using OpenRGB.NET;

namespace ArgbSync.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("argb-tests").FullName;

    private string PathOf(string name) => Path.Combine(_dir, name);

    [Fact]
    public void Starts_with_defaults_when_there_is_no_file()
    {
        var store = new SettingsStore(PathOf("settings.json"));
        Assert.Equal(100, store.Get(s => s.Brightness));
        Assert.Equal(30, store.Get(s => s.FrameRate));
        Assert.Equal(AppTheme.Dark, store.Get(s => s.Theme));
        Assert.True(store.Get(s => s.CloseToTray));
        Assert.Null(store.Get(s => s.Targets));
    }

    [Fact]
    public void Saves_and_reloads()
    {
        var path = PathOf("settings.json");
        new SettingsStore(path).Update(s =>
        {
            s.Brightness = 25;
            s.Theme = AppTheme.System;
            s.Targets = ["a|b|c"];
            s.ZoneSizes["a|b|c"] = 8;
        });

        var reloaded = new SettingsStore(path);
        Assert.Equal(25, reloaded.Get(s => s.Brightness));
        Assert.Equal(AppTheme.System, reloaded.Get(s => s.Theme));
        Assert.Equal(["a|b|c"], reloaded.Get(s => s.Targets));
        Assert.Equal(8, reloaded.Get(s => s.ZoneSizes["a|b|c"]));
        Assert.Contains("\"zone_sizes\"", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(30, 30)]
    [InlineData(60, 60)]
    [InlineData(0, 30)]
    [InlineData(45, 30)]
    [InlineData(144, 60)]
    public void Frame_rate_is_30_or_60(int asked, int expected) =>
        Assert.Equal(expected, LightingEngine.SupportedFrameRate(asked));

    [Fact]
    public void Imports_the_Electron_versions_file_once()
    {
        var legacy = PathOf("legacy.json");
        File.WriteAllText(legacy, """
            {"auto_start": true, "tray_behavior": "minimize", "brightness": 50, "targets": ["MSI|x|JARGB 3"],
             "zone_sizes": {"MSI|x|JARGB 3": 8}, "paused_software": null, "ignored_software": ["msi"]}
            """);
        var store = new SettingsStore(PathOf("settings.json"), legacy);

        Assert.Equal(50, store.Get(s => s.Brightness));
        Assert.Equal(["MSI|x|JARGB 3"], store.Get(s => s.Targets));
        Assert.Equal(8, store.Get(s => s.ZoneSizes["MSI|x|JARGB 3"]));
        Assert.Equal(["msi"], store.Get(s => s.IgnoredSoftware));
        Assert.Empty(store.Get(s => s.PausedSoftware));
    }

    [Fact]
    public void A_corrupt_file_falls_back_to_defaults_and_is_kept_for_inspection()
    {
        var path = PathOf("settings.json");
        File.WriteAllText(path, "{ not json");
        var store = new SettingsStore(path);
        Assert.Equal(100, store.Get(s => s.Brightness));
        Assert.True(File.Exists(path + ".bad"));
    }

    [Fact]
    public void A_value_from_a_newer_version_falls_back_without_resetting_the_rest()
    {
        var path = PathOf("settings.json");
        File.WriteAllText(path, """
            {"brightness": 40, "mode": "some_future_mode", "theme": "neon", "zone_sizes": {"a|b|c": 8}}
            """);
        var store = new SettingsStore(path);

        Assert.Equal(LightingMode.Static, store.Get(s => s.Mode));
        Assert.Equal(AppTheme.Dark, store.Get(s => s.Theme));
        Assert.Equal(40, store.Get(s => s.Brightness));
        Assert.Equal(8, store.Get(s => s.ZoneSizes["a|b|c"]));
        Assert.False(File.Exists(path + ".bad"));
    }

    [Fact]
    public void Lighting_modes_save_as_snake_case_and_reload()
    {
        var path = PathOf("settings.json");
        new SettingsStore(path).Update(s => s.Mode = LightingMode.RainbowWave);

        Assert.Contains("\"rainbow_wave\"", File.ReadAllText(path));
        Assert.Equal(LightingMode.RainbowWave, new SettingsStore(path).Get(s => s.Mode));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}

public class RgbControllerTests
{
    [Fact]
    public void Zone_key_prefers_the_serial_and_falls_back_to_the_location()
    {
        Assert.Equal("MSI|SN1|JARGB 1", RgbController.ZoneKey("MSI", "SN1", "HID: 1", "JARGB 1"));
        Assert.Equal("MSI|HID: 1|JARGB 1", RgbController.ZoneKey("MSI", "", "HID: 1", "JARGB 1"));
    }

    [Theory]
    [InlineData(DeviceType.Motherboard, "Motherboard")]
    [InlineData(DeviceType.Dram, "RAM")]
    [InlineData(DeviceType.HeadsetStand, "Headset Stand")]
    [InlineData(DeviceType.Ledstrip, "LED strip")]
    public void Device_types_read_naturally(DeviceType type, string expected) =>
        Assert.Equal(expected, RgbController.PrettyType(type));

    [Fact]
    public void Rescan_request_is_an_empty_packet_140()
    {
        byte[] expected = [(byte)'O', (byte)'R', (byte)'G', (byte)'B', 0, 0, 0, 0, 140, 0, 0, 0, 0, 0, 0, 0];
        Assert.Equal(expected, RgbController.RescanPacket());
    }

    [Fact]
    public async Task Rescan_request_reaches_the_server()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var received = Task.Run(async () =>
        {
            using var socket = await listener.AcceptTcpClientAsync();
            var buffer = new byte[16];
            await socket.GetStream().ReadExactlyAsync(buffer);
            socket.GetStream().Write(new byte[16]); // an acknowledgement, as newer servers send
            return buffer;
        });

        var rgb = new RgbController(new SettingsStore(Path.Combine(Path.GetTempPath(), $"argb-{Guid.NewGuid():N}.json")), port);
        Assert.True(rgb.RequestRescan("test"));
        Assert.Equal(RgbController.RescanPacket(), await received);
        listener.Stop();
    }

    [Fact]
    public void Rescan_request_reports_when_openrgb_isnt_there()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop(); // a port nothing listens on

        var rgb = new RgbController(new SettingsStore(Path.Combine(Path.GetTempPath(), $"argb-{Guid.NewGuid():N}.json")), port);
        Assert.False(rgb.RequestRescan("test"));
    }
}

public class ColorMathTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 0.25)]
    [InlineData(100, 1)]
    [InlineData(150, 1)]
    public void Brightness_follows_a_gamma_curve(int percent, double expected) =>
        Assert.Equal(expected, ColorMath.BrightnessFactor(percent), 9);

    [Fact]
    public void Scaling_rounds_to_nearest() =>
        Assert.Equal(new Color(128, 2, 128), ColorMath.Scale(new Color(255, 3, 255), 0.5));
}

public class VendorScanTests
{
    private static SystemSnapshot Snapshot(Dictionary<string, bool>? services = null, params string[] processes) =>
        new(services ?? [], processes.ToHashSet());

    [Fact]
    public void Nothing_running_means_no_banners() =>
        Assert.Empty(VendorScan.Evaluate(Snapshot(), new HashSet<string>(), new HashSet<string>()));

    [Fact]
    public void A_running_service_needs_admin_and_can_be_resumed()
    {
        var found = VendorScan.Evaluate(
            Snapshot(new() { ["mystic_light_service"] = true, ["lightkeeperservice"] = false }),
            new HashSet<string>(), new HashSet<string>());

        var msi = Assert.Single(found);
        Assert.Equal("msi", msi.Id);
        Assert.True(msi.Running);
        Assert.True(msi.NeedsAdmin);
        Assert.True(msi.CanResume);
    }

    [Fact]
    public void An_app_without_services_is_closed_directly_and_cannot_be_resumed()
    {
        var found = VendorScan.Evaluate(Snapshot(null, "icue"), new HashSet<string>(), new HashSet<string>(["corsair"]));
        var icue = Assert.Single(found);
        Assert.False(icue.NeedsAdmin);
        Assert.False(icue.CanResume);
        Assert.True(icue.Ignored);
    }

    [Fact]
    public void A_paused_program_shows_as_paused_until_it_runs_again()
    {
        var paused = new HashSet<string>(["msi"]);
        var stopped = Snapshot(new() { ["mystic_light_service"] = false });

        var found = Assert.Single(VendorScan.Evaluate(stopped, paused, new HashSet<string>()));
        Assert.True(found.Paused);
        Assert.False(found.Running);

        var restarted = Snapshot(new() { ["mystic_light_service"] = true });
        found = Assert.Single(VendorScan.Evaluate(restarted, paused, new HashSet<string>()));
        Assert.False(found.Paused);
        Assert.Empty(paused);
    }
}
