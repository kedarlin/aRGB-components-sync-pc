namespace ArgbSync.Core.Vendors;

/// <summary>
/// Vendor RGB software that fights us for the same lights. Hardware obeys whichever program wrote
/// last, so a vendor service that keeps re-applying its own profile overrides us at random moments.
/// Services run as SYSTEM and need admin to stop; processes run as the user and can be closed directly.
/// </summary>
public sealed record VendorSoftware(string Id, string Name, string[] Services, string[] Processes)
{
    /// <summary>
    /// MSI names verified on a real MSI Center install; ASUS names from SignalRGB's docs; the rest are
    /// each vendor's main app executable.
    /// </summary>
    public static readonly IReadOnlyList<VendorSoftware> All =
    [
        new("msi", "MSI Mystic Light", ["Mystic_Light_Service", "LightKeeperService"], ["LEDKeeper2"]),
        new("asus", "ASUS Armoury Crate / Aura", ["LightingService", "ArmouryCrateControlInterface"], []),
        new("corsair", "Corsair iCUE", [], ["iCUE"]),
        new("logitech", "Logitech G HUB", [], ["lghub"]),
        new("nzxt", "NZXT CAM", [], ["NZXT CAM"]),
        new("gigabyte", "Gigabyte RGB Fusion", [], ["RGBFusion"]),
        new("signalrgb", "SignalRGB", [], ["SignalRgb"]),
    ];

    public static VendorSoftware? Find(string id) => All.FirstOrDefault(s => s.Id == id);
}

/// <summary>What the banners show for one program.</summary>
/// <param name="NeedsAdmin">Pausing stops a Windows service, which asks for admin permission.</param>
/// <param name="CanResume">It has a service we can start again; closed apps the user reopens themselves.</param>
public sealed record VendorStatus(string Id, string Name, bool Running, bool Paused, bool Ignored, bool NeedsAdmin, bool CanResume);

/// <summary>Installed services (lowercase name to running) and running process names (lowercase).</summary>
public sealed record SystemSnapshot(IReadOnlyDictionary<string, bool> Services, IReadOnlySet<string> Processes)
{
    public IEnumerable<string> RunningServices(VendorSoftware s) =>
        s.Services.Where(n => Services.TryGetValue(n.ToLowerInvariant(), out var running) && running);

    public IEnumerable<string> InstalledServices(VendorSoftware s) =>
        s.Services.Where(n => Services.ContainsKey(n.ToLowerInvariant()));

    public bool IsRunning(VendorSoftware s) =>
        RunningServices(s).Any() || s.Processes.Any(p => Processes.Contains(p.ToLowerInvariant()));
}

public static class VendorScan
{
    /// <summary>
    /// Programs that are running or that we paused. A paused program that is running again
    /// (e.g. after a reboot) is no longer paused, so <paramref name="paused"/> is pruned in place.
    /// </summary>
    public static List<VendorStatus> Evaluate(SystemSnapshot snapshot, ISet<string> paused, IReadOnlySet<string> ignored)
    {
        var found = new List<VendorStatus>();
        foreach (var s in VendorSoftware.All)
        {
            var running = snapshot.IsRunning(s);
            if (running) paused.Remove(s.Id);
            if (!running && !paused.Contains(s.Id)) continue;
            found.Add(new VendorStatus(
                s.Id, s.Name, running,
                Paused: paused.Contains(s.Id),
                Ignored: ignored.Contains(s.Id),
                NeedsAdmin: snapshot.RunningServices(s).Any(),
                CanResume: snapshot.InstalledServices(s).Any()));
        }
        return found;
    }
}
