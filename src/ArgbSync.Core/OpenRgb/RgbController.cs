using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using ArgbSync.Core.Settings;
using OpenRGB.NET;

namespace ArgbSync.Core.OpenRgb;

/// <summary>Fills one zone's LED colors for the current frame.</summary>
public delegate void ZoneFiller(ZoneSlot zone, Span<Color> leds);

/// <summary>
/// The OpenRGB connection plus the zones being driven: the user's picks, or every lit zone.
/// One lock guards the client, because the lighting loop and the UI both use it.
/// </summary>
public sealed partial class RgbController(SettingsStore settings, int port = RgbController.DefaultPort) : IDisposable
{
    public const int DefaultPort = 6742;
    private const string Host = "127.0.0.1";

    /// <summary>Resend unchanged colors this often, so lights recover if something else overwrote them.</summary>
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan RecheckEmpty = TimeSpan.FromSeconds(3);

    /// <summary>How long OpenRGB gets to find devices again after a rescan before "no devices" counts as a problem.</summary>
    private static readonly TimeSpan RescanGrace = TimeSpan.FromSeconds(20);

    /// <summary>OpenRGB SDK packet asking the server to detect its hardware again (no payload).</summary>
    private const uint RescanPacketId = 140;

    private readonly Lock _gate = new();
    private OpenRgbClient? _client;
    private List<Target>? _targets;
    private long _resolvedAt;
    private long _rescanAt;
    private string? _loggedTargets;
    private volatile bool _deviceListChanged;

    public int Port => port;

    /// <summary>True when OpenRGB lists a graphics card, as of the last device fetch.</summary>
    public bool HasGpu { get; private set; }

    /// <summary>Why <see cref="Paint"/> had nothing to paint, as of the last device fetch.</summary>
    public string NothingToPaintReason { get; private set; } = NoZonesSelected;

    private const string NoZonesSelected = "No lighting zones selected. Open Devices to pick some or set LED counts.";

    /// <summary>
    /// Paints every target zone and returns how many LEDs that was (0 is not an error here: other
    /// lights may be picked). Zones whose colors didn't change since the last frame are skipped,
    /// except for a periodic resend. Reconnects once if the connection dropped.
    /// </summary>
    /// <param name="extraLeds">LEDs painted after these (graphics cards), so effects can span them all.</param>
    public int Paint(ZoneFiller fill, bool force = false, int extraLeds = 0)
    {
        lock (_gate)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (_deviceListChanged)
                    {
                        _deviceListChanged = false;
                        _targets = null;
                    }
                    // Nothing to paint: look again now and then, as OpenRGB may still be detecting devices
                    if (_targets is { Count: 0 } && Stopwatch.GetElapsedTime(_resolvedAt) > RecheckEmpty) _targets = null;
                    if (_targets is null)
                    {
                        _targets = ResolveTargets();
                        _resolvedAt = Stopwatch.GetTimestamp();
                    }
                    return PaintTargets(fill, force, extraLeds);
                }
                catch (Exception e) when (IsConnectionProblem(e) && attempt == 0)
                {
                    // Usually OpenRGB restarted under us: reconnect and try again once
                    if (_client is not null) Log.Info($"Lost the OpenRGB connection ({(e.InnerException ?? e).Message}), reconnecting");
                    CloseClient();
                }
                catch (Exception e) when (e is not UserFacingException)
                {
                    CloseClient();
                    throw new ConnectionLostException(e);
                }
            }
        }
    }

    private int PaintTargets(ZoneFiller fill, bool force, int extraLeds)
    {
        var now = Stopwatch.GetTimestamp();
        var targets = _targets!;
        var leds = targets.Sum(t => t.Buffer.Length);
        var first = 0;
        foreach (var t in targets)
        {
            fill(new ZoneSlot(first, t.Buffer.Length, leds + extraLeds), t.Buffer);
            first += t.Buffer.Length;
            var stale = Stopwatch.GetElapsedTime(t.LastWrite, now) > KeepAlive;
            if (!force && !stale && t.Buffer.AsSpan().SequenceEqual(t.Last)) continue;

            _client!.UpdateZoneLeds(t.Device, t.Zone, t.Buffer);
            t.Buffer.CopyTo(t.Last, 0);
            t.LastWrite = now;
        }
        return leds;
    }

    /// <summary>Lists every device and zone, picking up devices plugged in since we connected.</summary>
    public DeviceList ListDevices()
    {
        lock (_gate)
        {
            var devices = FetchDevices();
            _targets = null;
            var targets = settings.Get(s => s.Targets?.ToHashSet());
            var list = devices.Select(d => new DeviceInfo(
                d.Name,
                PrettyType(d.Type),
                d.Zones.Select(z =>
                {
                    var key = ZoneKey(d, z);
                    var leds = (int)z.LedCount;
                    return new ZoneInfo(key, z.Name, leds, (int)z.LedsMin, (int)z.LedsMax,
                        Selected: leds > 0 && (targets is null || targets.Contains(key)));
                }).ToList())).ToList();
            return new DeviceList(list, targets is null);
        }
    }

    /// <summary>Choose the zones to light, or null for every zone that has LEDs.</summary>
    public void SetTargets(IReadOnlyCollection<string>? keys)
    {
        lock (_gate)
        {
            settings.Update(s => s.Targets = keys?.ToList());
            _targets = null;
        }
    }

    /// <summary>Set how many LEDs are connected to an addressable header, and remember it.</summary>
    public void SetZoneSize(string key, int size)
    {
        lock (_gate)
        {
            var devices = FetchDevices();
            foreach (var d in devices)
            {
                foreach (var z in d.Zones)
                {
                    if (ZoneKey(d, z) != key) continue;
                    if (z.LedsMin == z.LedsMax)
                        throw new UserFacingException($"\"{z.Name}\" has a fixed LED count");
                    if (size < z.LedsMin || size > z.LedsMax)
                        throw new UserFacingException($"LED count must be between {z.LedsMin} and {z.LedsMax}");

                    Call(() => _client!.ResizeZone(d.Index, z.Index, size));
                    settings.Update(s => s.ZoneSizes[key] = size);
                    _targets = null;
                    return;
                }
            }
            throw new UserFacingException("That zone no longer exists. Refresh the device list.");
        }
    }

    /// <summary>
    /// Zone identity that survives restarts: the serial survives moving a USB device to another port,
    /// and the location is the fallback. Same format as the earlier Python version.
    /// </summary>
    public static string ZoneKey(Device device, Zone zone) =>
        ZoneKey(device.Name, device.Serial, device.Location, zone.Name);

    internal static string ZoneKey(string device, string? serial, string? location, string zone) =>
        $"{device}|{(string.IsNullOrEmpty(serial) ? location : serial)}|{zone}";

    internal static string PrettyType(DeviceType type) => type switch
    {
        DeviceType.Dram => "RAM",
        DeviceType.Gpu => "Graphics card",
        DeviceType.Ledstrip => "LED strip",
        _ => SplitWords().Replace(type.ToString(), " $1").Trim(),
    };

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex SplitWords();

    /// <summary>
    /// Asks OpenRGB to detect its hardware again. After sleep or Fast Startup, USB lighting controllers
    /// reconnect underneath a running OpenRGB, which then keeps writing to connections that no longer
    /// exist: it reports the colors as set while the lights stay unchanged. A rescan reopens them.
    /// Sent on its own short connection, since the client library doesn't offer it. Older OpenRGB
    /// versions that don't know the request ignore it or answer "unsupported". Returns false if
    /// OpenRGB couldn't be reached.
    /// </summary>
    public bool RequestRescan(string reason)
    {
        try
        {
            using var tcp = new TcpClient();
            using (var timeout = new CancellationTokenSource(2000))
                tcp.ConnectAsync(Host, port, timeout.Token).AsTask().GetAwaiter().GetResult();
            var stream = tcp.GetStream();
            stream.Write(RescanPacket());
            // Newer servers answer with an acknowledgement: wait briefly so closing doesn't cut the request off
            stream.ReadTimeout = 1000;
            try { _ = stream.Read(new byte[64]); }
            catch (IOException) { }
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException)
        {
            Log.Error($"Couldn't ask OpenRGB to look for devices again ({reason})", e);
            return false;
        }
        Log.Info($"Asked OpenRGB to look for devices again ({reason})");
        Interlocked.Exchange(ref _rescanAt, Stopwatch.GetTimestamp());
        _deviceListChanged = true;
        return true;
    }

    /// <summary>The 16-byte SDK header: "ORGB", device index, packet id, payload size (little-endian).</summary>
    internal static byte[] RescanPacket()
    {
        var packet = new byte[16];
        "ORGB"u8.CopyTo(packet);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(8), RescanPacketId);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(12), 0);
        return packet;
    }

    private bool Rescanning => Stopwatch.GetElapsedTime(Interlocked.Read(ref _rescanAt)) < RescanGrace;

    private List<Target> ResolveTargets()
    {
        var devices = FetchDevices();
        var picked = settings.Get(s => s.Targets?.ToHashSet());
        var targets = new List<Target>();
        var names = new List<string>();
        foreach (var d in devices)
        {
            var zones = d.Zones.Where(z => z.LedCount > 0 && (picked is null || picked.Contains(ZoneKey(d, z)))).ToList();
            if (zones.Count == 0) continue;
            // Direct control: without this, the device keeps running its own hardware effect
            Call(() => _client!.SetCustomMode(d.Index));
            targets.AddRange(zones.Select(z => new Target(d.Index, z.Index, (int)z.LedCount)));
            names.AddRange(zones.Select(z => $"{d.Name} > {z.Name} ({z.LedCount} LEDs)"));
        }
        // Names only: zone keys hold serial numbers, which don't belong in a log people may share
        var summary = names.Count == 0 ? "nothing" : string.Join(", ", names);
        if (summary != _loggedTargets)
        {
            Log.Info($"OpenRGB has {devices.Length} device(s); lighting {summary}");
            _loggedTargets = summary;
        }
        return targets;
    }

    /// <summary>Current devices, after re-applying saved LED counts (a fresh OpenRGB config starts ARGB headers at 0).</summary>
    private Device[] FetchDevices()
    {
        var client = Connect();
        var devices = Call(client.GetAllControllerData);
        HasGpu = devices.Any(d => d.Type == DeviceType.Gpu);
        NothingToPaintReason = devices.Length > 0 ? NoZonesSelected
            : Rescanning ? "OpenRGB is looking for your devices again…"
            : "OpenRGB found no RGB devices";
        var sizes = settings.Get(s => new Dictionary<string, int>(s.ZoneSizes));
        var resized = false;
        foreach (var d in devices)
        {
            foreach (var z in d.Zones)
            {
                if (!sizes.TryGetValue(ZoneKey(d, z), out var size)) continue;
                if (z.LedsMin == z.LedsMax || z.LedCount == size || size < z.LedsMin || size > z.LedsMax) continue;
                Call(() => client.ResizeZone(d.Index, z.Index, size));
                resized = true;
            }
        }
        return resized ? Call(client.GetAllControllerData) : devices;
    }

    private OpenRgbClient Connect()
    {
        if (_client is { Connected: true }) return _client;
        CloseClient();
        try
        {
            _client = new OpenRgbClient(Host, port, AppPaths.AppName, autoConnect: true, timeoutMs: 2000);
        }
        catch (Exception e)
        {
            throw new UserFacingException($"Can't reach OpenRGB on port {port}", e);
        }
        // OpenRGB tells clients when it rescans hardware; zones are re-resolved on the next frame
        _client.DeviceListUpdated += (_, _) =>
        {
            _deviceListChanged = true;
            Log.Info("OpenRGB's device list changed");
        };
        Log.Info($"Connected to OpenRGB on port {port}");
        return _client;
    }

    private static bool IsConnectionProblem(Exception e) => e is ConnectionLostException or not UserFacingException;

    /// <summary>Runs a client call, closing the connection on failure so the next call reconnects.</summary>
    private T Call<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception e) when (e is not UserFacingException)
        {
            CloseClient();
            throw new ConnectionLostException(e);
        }
    }

    private void Call(Action call) => Call(() => { call(); return true; });

    private void CloseClient()
    {
        try { _client?.Dispose(); }
        catch (Exception e) { Log.Error("Closing the OpenRGB connection failed", e); }
        _client = null;
        _targets = null;
    }

    public void Dispose()
    {
        lock (_gate) CloseClient();
    }

    private sealed class Target(int device, int zone, int leds)
    {
        public int Device { get; } = device;
        public int Zone { get; } = zone;
        public Color[] Buffer { get; } = new Color[leds];
        public Color[] Last { get; } = new Color[leds];
        public long LastWrite { get; set; }
    }
}
