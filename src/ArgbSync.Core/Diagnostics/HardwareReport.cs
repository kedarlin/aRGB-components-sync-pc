using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ArgbSync.Core.OpenRgb;

namespace ArgbSync.Core.Diagnostics;

/// <summary>A piece of hardware and the ids that tell which exact model it is.</summary>
public sealed record HardwareItem(string Name, string? Id = null);

public sealed record HardwareSnapshot(
    IReadOnlyList<HardwareItem> GraphicsCards,
    IReadOnlyList<HardwareItem> Motherboards,
    IReadOnlyList<HardwareItem> Memory,
    IReadOnlyList<HardwareItem> UsbDevices);

/// <summary>
/// The "my device isn't listed" report: the model ids that support for a device is keyed on
/// (PCI and USB ids), so a missing device can be added to OpenRGB or aRGB Sync. Only built when
/// the user asks, and never sent anywhere by the app: the user reviews it and submits it.
/// No serial numbers: Windows device paths carry them after the ids, and those are dropped.
/// </summary>
public static partial class HardwareReport
{
    /// <summary>Reads the hardware from Windows. Takes a second or two, so call it off the UI thread.</summary>
    public static HardwareSnapshot Collect()
    {
        var gpus = Query("SELECT Name, PNPDeviceID FROM Win32_VideoController",
            o => new HardwareItem(Text(o, "Name"), PciId(Text(o, "PNPDeviceID"))));

        var boards = Query("SELECT Manufacturer, Product FROM Win32_BaseBoard",
            o => new HardwareItem($"{Text(o, "Manufacturer")} {Text(o, "Product")}".Trim()));

        var memory = Query("SELECT Manufacturer, PartNumber FROM Win32_PhysicalMemory",
                o => $"{Text(o, "Manufacturer")} {Text(o, "PartNumber")}".Trim())
            .GroupBy(m => m)
            .Select(g => new HardwareItem(g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key))
            .ToList();

        // One entry per USB model. Composite devices list each interface (&MI_xx) too; keep the parent's name.
        var usb = Query(@"SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB\\VID_%'",
                o => (Name: Text(o, "Name"), Path: Text(o, "PNPDeviceID")))
            .Select(d => (d.Name, Id: UsbId(d.Path), Interface: d.Path.Contains("&MI_", StringComparison.OrdinalIgnoreCase)))
            .Where(d => d.Id is not null && !d.Name.Contains("Hub", StringComparison.OrdinalIgnoreCase))
            .GroupBy(d => d.Id)
            .Select(g => g.OrderBy(d => d.Interface).First())
            .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .Select(d => new HardwareItem(d.Name, d.Id))
            .ToList();

        return new HardwareSnapshot(gpus, boards, memory, usb);
    }

    /// <summary>The report as Markdown, ready to paste into a GitHub issue.</summary>
    public static string Format(HardwareSnapshot hardware, IReadOnlyList<DeviceInfo> found, string appVersion, string windowsVersion)
    {
        var text = new StringBuilder();
        text.AppendLine($"### Hardware (aRGB Sync {appVersion}, Windows {windowsVersion})");
        Section(text, "Graphics cards", hardware.GraphicsCards);
        Section(text, "Motherboard", hardware.Motherboards);
        Section(text, "Memory", hardware.Memory);
        Section(text, "USB devices", hardware.UsbDevices);
        Section(text, "Lights found", found
            .Select(d => new HardwareItem($"{d.Name} ({d.Type}{(d.Note is null ? "" : ", experimental")})",
                string.Join(", ", d.Zones.Select(z => z.Name))))
            .ToList());
        text.AppendLine();
        text.AppendLine("_Model names and ids only: no serial numbers or personal details._");
        return text.ToString();
    }

    /// <summary>PCI\VEN_10DE&amp;DEV_2F04&amp;SUBSYS_12341043&amp;... reads "PCI 10DE:2F04, model 1043:1234".</summary>
    internal static string? PciId(string deviceId)
    {
        var m = PciPattern().Match(deviceId);
        if (!m.Success) return null;
        string Hex(string group) => m.Groups[group].Value.ToUpperInvariant();
        var id = $"PCI {Hex("ven")}:{Hex("dev")}";
        // SUBSYS is the model followed by the card maker, the other way round from how ids are usually written
        return m.Groups["sub"].Success ? $"{id}, model {Hex("subven")}:{Hex("subdev")}" : id;
    }

    /// <summary>USB\VID_1462&amp;PID_7C00... reads "1462:7C00".</summary>
    internal static string? UsbId(string deviceId)
    {
        var m = UsbPattern().Match(deviceId);
        return m.Success ? $"{m.Groups["vid"].Value}:{m.Groups["pid"].Value}".ToUpperInvariant() : null;
    }

    [GeneratedRegex(@"VEN_(?<ven>[0-9A-F]{4})&DEV_(?<dev>[0-9A-F]{4})(?<sub>&SUBSYS_(?<subdev>[0-9A-F]{4})(?<subven>[0-9A-F]{4}))?", RegexOptions.IgnoreCase)]
    private static partial Regex PciPattern();

    [GeneratedRegex(@"VID_(?<vid>[0-9A-F]{4})&PID_(?<pid>[0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex UsbPattern();

    private static void Section(StringBuilder text, string title, IReadOnlyList<HardwareItem> items)
    {
        text.AppendLine();
        text.AppendLine($"**{title}**");
        if (items.Count == 0) text.AppendLine("- (none found)");
        foreach (var item in items)
            text.AppendLine(string.IsNullOrEmpty(item.Id) ? $"- {item.Name}" : $"- {item.Name}: {item.Id}");
    }

    private static List<T> Query<T>(string wql, Func<ManagementBaseObject, T> map)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(wql);
            using var results = searcher.Get();
            return results.Cast<ManagementBaseObject>().Select(map).ToList();
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException)
        {
            Log.Error($"Hardware report: query failed ({wql})", e);
            return [];
        }
    }

    private static string Text(ManagementBaseObject o, string property) => (o[property] as string)?.Trim() ?? "";
}
