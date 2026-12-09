using System.Text;
using ArgbSync.Core.Diagnostics;
using ArgbSync.Core.Gpu;
using ArgbSync.Core.OpenRgb;
using OpenRGB.NET;

namespace ArgbSync.Core.Tests;

/// <summary>
/// Stands in for an I2C bus with an Aura chip on it (or something else, or nothing), and records
/// every write so tests can prove what was and wasn't written.
/// </summary>
internal sealed class FakeBus : II2cBus
{
    public byte Address = AuraGpuChip.DefaultAddress;
    public bool Present = true;
    public bool IsAura = true;
    public bool BlockWrites = true;
    public bool Broken;
    public readonly Dictionary<ushort, byte> Memory = [];
    public readonly List<(byte Register, byte[] Data)> Writes = [];
    private ushort _pointer;

    public static FakeBus WithChip(string name = "AUMA0-E6K5-1110", byte leds = 4)
    {
        var bus = new FakeBus();
        var bytes = Encoding.ASCII.GetBytes(name);
        for (var i = 0; i < 16; i++) bus.Memory[(ushort)(0x1000 + i)] = i < bytes.Length ? bytes[i] : (byte)0;
        bus.Memory[0x1C03] = leds;
        return bus;
    }

    public int ReadByte(byte address) => Answers(address) ? 0 : -1;

    public int ReadRegister(byte address, byte register)
    {
        if (!Answers(address)) return -1;
        if (register is >= 0xA0 and <= 0xAF) return IsAura ? register - 0xA0 : 0x55;
        if (register == 0x81) return Memory.GetValueOrDefault(_pointer);
        return 0;
    }

    public bool WriteRegister(byte address, byte register, ReadOnlySpan<byte> data)
    {
        if (!Answers(address)) return false;
        Writes.Add((register, data.ToArray()));
        switch (register)
        {
            case 0x00 when data.Length == 2:
                _pointer = (ushort)(data[0] << 8 | data[1]);
                return true;
            case 0x01:
                Memory[_pointer] = data[0];
                return true;
            case 0x03:
                if (!BlockWrites) return false;
                for (var i = 0; i < data[0]; i++) Memory[(ushort)(_pointer + i)] = data[1 + i];
                return true;
            default:
                return true;
        }
    }

    /// <summary>Writes other than moving the register pointer: the ones that change the chip.</summary>
    public IEnumerable<(byte Register, byte[] Data)> ChangingWrites => Writes.Where(w => w.Register != 0x00);

    private bool Answers(byte address) => Present && !Broken && address == Address;
}

public class AuraGpuChipTests
{
    [Fact]
    public void Identifies_an_aura_gpu_chip()
    {
        var chip = AuraGpuChip.Identify(FakeBus.WithChip("AUMA0-E6K5-1110", leds: 4));

        Assert.NotNull(chip);
        Assert.Equal("AUMA0-E6K5-1110", chip.Name);
        Assert.Equal(4, chip.LedCount);
    }

    [Fact]
    public void Writes_nothing_to_a_chip_without_the_aura_signature()
    {
        // Something else on the bus, such as a power controller: it must never be written to
        var bus = FakeBus.WithChip();
        bus.IsAura = false;

        Assert.Null(AuraGpuChip.Identify(bus));
        Assert.Empty(bus.Writes);
    }

    [Fact]
    public void Finds_nothing_when_nothing_answers()
    {
        var bus = FakeBus.WithChip();
        bus.Present = false;

        Assert.Null(AuraGpuChip.Identify(bus));
        Assert.Empty(bus.Writes);
    }

    [Theory]
    [InlineData("AUMA0-E6K5-0106")] // the same family on a motherboard
    [InlineData("DIMM_LED-0102")] // RAM
    [InlineData("SOMETHING-ELSE")]
    public void Rejects_chips_that_are_not_gpu_lighting(string name)
    {
        var bus = FakeBus.WithChip(name);

        Assert.Null(AuraGpuChip.Identify(bus));
        Assert.Empty(bus.ChangingWrites);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(200)]
    public void Rejects_implausible_led_counts(byte leds)
    {
        var bus = FakeBus.WithChip(leds: leds);

        Assert.Null(AuraGpuChip.Identify(bus));
        Assert.Empty(bus.ChangingWrites);
    }

    [Fact]
    public void Sets_colors_in_red_blue_green_order_after_taking_direct_control()
    {
        var bus = FakeBus.WithChip(leds: 2);
        var chip = AuraGpuChip.Identify(bus)!;

        chip.SetColors([new Color(10, 20, 30), new Color(40, 50, 60)]);

        Assert.Equal(1, bus.Memory[0x8020]); // direct mode
        Assert.Equal(1, bus.Memory[0x80A0]); // applied
        Assert.Equal(new byte[] { 10, 30, 20, 40, 60, 50 }, Enumerable.Range(0, 6).Select(i => bus.Memory[(ushort)(0x8100 + i)]));
    }

    [Fact]
    public void Takes_direct_control_only_once()
    {
        var bus = FakeBus.WithChip(leds: 1);
        var chip = AuraGpuChip.Identify(bus)!;

        chip.SetColors([new Color(1, 2, 3)]);
        var before = bus.ChangingWrites.Count();
        chip.SetColors([new Color(4, 5, 6)]);

        // One block write for the new colors, nothing else
        Assert.Equal(before + 1, bus.ChangingWrites.Count());
    }

    [Fact]
    public void Falls_back_to_byte_writes_when_the_bus_refuses_blocks()
    {
        var bus = FakeBus.WithChip(leds: 2);
        bus.BlockWrites = false;
        var chip = AuraGpuChip.Identify(bus)!;

        chip.SetColors([new Color(10, 20, 30), new Color(40, 50, 60)]);

        Assert.Equal(new byte[] { 10, 30, 20, 40, 60, 50 }, Enumerable.Range(0, 6).Select(i => bus.Memory[(ushort)(0x8100 + i)]));
    }

    [Fact]
    public void Splits_long_strips_into_blocks_the_bus_can_carry()
    {
        var bus = FakeBus.WithChip(leds: 12); // 36 bytes: more than one 32-byte block
        var chip = AuraGpuChip.Identify(bus)!;

        chip.SetColors(Enumerable.Range(0, 12).Select(i => new Color((byte)i, 0, 0)).ToArray());

        Assert.All(bus.Writes.Where(w => w.Register == 0x03), w => Assert.True(w.Data.Length <= 32));
        Assert.Equal(11, bus.Memory[(ushort)(0x8100 + 11 * 3)]);
    }

    [Fact]
    public void Release_hands_the_lights_back_to_the_chip()
    {
        var bus = FakeBus.WithChip();
        var chip = AuraGpuChip.Identify(bus)!;
        chip.SetColors([new Color(1, 2, 3)]);

        chip.Release();

        Assert.Equal(0, bus.Memory[0x8020]);
    }
}

public class DirectGpuLightsTests
{
    private static readonly PciIds AsusCard = new(PciIds.Nvidia, 0x2F04, PciIds.Asus, 0x1234);

    private static (DirectGpuLights Lights, FakeBus Bus) Setup(PciIds ids)
    {
        var bus = FakeBus.WithChip(leds: 4);
        return (new DirectGpuLights(() => [new GpuBus(ids, "NVIDIA GeForce RTX 5070", bus)]), bus);
    }

    private static void Fill(ZoneSlot zone, Span<Color> leds) => leds.Fill(new Color(255, 0, 255));

    [Fact]
    public void Finds_an_unlisted_asus_card()
    {
        var (lights, _) = Setup(AsusCard);

        lights.Scan(openRgbHasGpu: false, picked: null);

        var device = Assert.Single(lights.Devices);
        Assert.Equal("ASUS GeForce RTX 5070", device.Name);
        Assert.NotNull(device.Note);
        var zone = Assert.Single(device.Zones);
        Assert.Equal("ASUS GeForce RTX 5070|10DE:2F04 1043:1234|Lights", zone.Key);
        Assert.Equal(4, zone.Leds);
        Assert.True(zone.Selected);
    }

    [Fact]
    public void Leaves_cards_alone_when_openrgb_shows_a_graphics_card()
    {
        var (lights, bus) = Setup(AsusCard);

        lights.Scan(openRgbHasGpu: true, picked: null);

        Assert.Empty(lights.Devices);
        Assert.Empty(bus.Writes);
    }

    [Fact]
    public void Does_not_probe_other_card_makers()
    {
        var (lights, bus) = Setup(AsusCard with { SubVendor = 0x1462 }); // MSI

        lights.Scan(openRgbHasGpu: false, picked: null);

        Assert.Empty(lights.Devices);
        Assert.Empty(bus.Writes);
    }

    [Fact]
    public void Places_the_card_after_openrgbs_leds()
    {
        var (lights, _) = Setup(AsusCard);
        lights.Scan(openRgbHasGpu: false, picked: null);
        ZoneSlot? seen = null;

        lights.Paint((zone, _) => seen = zone, force: true, firstLed: 8, totalLeds: 12);

        Assert.Equal(new ZoneSlot(8, 4, 12), seen);
        Assert.Equal(4, lights.SelectedLeds);
    }

    [Fact]
    public void Paints_only_when_colors_change()
    {
        var (lights, bus) = Setup(AsusCard);
        lights.Scan(openRgbHasGpu: false, picked: null);

        Assert.Equal(4, lights.Paint(Fill, force: false));
        var afterFirst = bus.Writes.Count;
        Assert.Equal(4, lights.Paint(Fill, force: false));

        Assert.Equal(afterFirst, bus.Writes.Count);
        Assert.Equal(0xFF, bus.Memory[0x8100]);
    }

    [Fact]
    public void Skips_a_card_the_user_unticked()
    {
        var (lights, bus) = Setup(AsusCard);
        lights.Scan(openRgbHasGpu: false, picked: new HashSet<string> { "MSI MYSTIC LIGHT|SN1|JARGB 3" });

        Assert.Equal(0, lights.Paint(Fill, force: true));
        Assert.Empty(bus.ChangingWrites);
    }

    [Fact]
    public void Drops_a_card_that_stops_answering()
    {
        var (lights, bus) = Setup(AsusCard);
        lights.Scan(openRgbHasGpu: false, picked: null);
        bus.Broken = true;

        lights.Paint(Fill, force: true);

        Assert.Empty(lights.Devices);
    }

    [Fact]
    public void Clear_hands_the_card_back()
    {
        var (lights, bus) = Setup(AsusCard);
        lights.Scan(openRgbHasGpu: false, picked: null);
        lights.Paint(Fill, force: true);

        lights.Clear();

        Assert.Empty(lights.Devices);
        Assert.Equal(0, bus.Memory[0x8020]);
    }
}

public class HardwareReportTests
{
    [Theory]
    [InlineData(@"PCI\VEN_10DE&DEV_2F04&SUBSYS_12341043&REV_A1\4&1A2B3C4D&0&0008", "PCI 10DE:2F04, model 1043:1234")]
    [InlineData(@"PCI\VEN_1002&DEV_164E", "PCI 1002:164E")]
    [InlineData(@"ROOT\BasicDisplay\0000", null)]
    public void Reads_pci_ids_without_the_serial(string deviceId, string? expected) =>
        Assert.Equal(expected, HardwareReport.PciId(deviceId));

    [Theory]
    [InlineData(@"USB\VID_1462&PID_7C00\0123456789AB", "1462:7C00")]
    [InlineData(@"USB\VID_046d&PID_c08b&MI_01\7&2a&0&0001", "046D:C08B")]
    [InlineData(@"USB\ROOT_HUB30\4&1", null)]
    public void Reads_usb_ids_without_the_serial(string deviceId, string? expected) =>
        Assert.Equal(expected, HardwareReport.UsbId(deviceId));

    [Fact]
    public void Formats_a_report_with_ids_and_no_serials()
    {
        var hardware = new HardwareSnapshot(
            [new HardwareItem("NVIDIA GeForce RTX 5070", "PCI 10DE:2F04, model 1043:1234")],
            [new HardwareItem("Example Corp X1 Board")],
            [],
            [new HardwareItem("MSI MYSTIC LIGHT", "1462:7C00")]);
        var found = new[] { new DeviceInfo("MSI MYSTIC LIGHT", "Motherboard", [new ZoneInfo("k", "JARGB 3", 8, 0, 200, true)]) };

        var report = HardwareReport.Format(hardware, found, "1.0.0", "10.0.26300");

        Assert.Contains("- NVIDIA GeForce RTX 5070: PCI 10DE:2F04, model 1043:1234", report);
        Assert.Contains("- MSI MYSTIC LIGHT: 1462:7C00", report);
        Assert.Contains("- MSI MYSTIC LIGHT (Motherboard): JARGB 3", report);
        Assert.Contains("**Memory**\r\n- (none found)".Replace("\r\n", Environment.NewLine), report);
        Assert.DoesNotContain("0123456789AB", report);
    }
}
