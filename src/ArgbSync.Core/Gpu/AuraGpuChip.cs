using System.Text;
using OpenRGB.NET;

namespace ArgbSync.Core.Gpu;

/// <summary>
/// The ENE lighting chip ASUS puts on its graphics cards ("Aura"). The register map, the identity
/// test and the red-blue-green color order come from the OpenRGB project's ENE SMBus support
/// (GPL-2.0-or-later), which drives the same chip on the ASUS cards it lists.
/// </summary>
/// <remarks>
/// The chip has 16-bit registers behind an 8-bit bus: write the register number to 0x00, then
/// read a byte at 0x81, write one at 0x01, or write a run of bytes at 0x03.
/// </remarks>
public sealed class AuraGpuChip
{
    /// <summary>Where every ASUS RTX card in OpenRGB's list has this chip.</summary>
    public const byte DefaultAddress = 0x67;

    /// <summary>More than any card has; a bigger count means we're not talking to what we think.</summary>
    public const int MaxLeds = 32;

    private const byte PointerRegister = 0x00, WriteByteRegister = 0x01, WriteBlockRegister = 0x03, ReadByteRegister = 0x81;
    private const ushort NameRegister = 0x1000, ConfigRegister = 0x1C00;
    private const ushort DirectModeRegister = 0x8020, ApplyRegister = 0x80A0, ColorRegister = 0x8100;
    private const int LedCountOffset = 0x03;
    private const int BlockBytes = 30; // SMBus blocks carry at most 32 bytes; keep whole LEDs together

    // The same chip family also sits on ASUS motherboards, where the registers mean something else
    private static readonly HashSet<string> MotherboardChips = ["AUMA0-E6K5-0104", "AUMA0-E6K5-0105", "AUMA0-E6K5-0106"];

    private readonly II2cBus _bus;
    private readonly byte _address;
    private bool _direct;

    private AuraGpuChip(II2cBus bus, byte address, string name, int leds)
    {
        _bus = bus;
        _address = address;
        Name = name;
        LedCount = leds;
    }

    /// <summary>The chip's own version string, such as AUMA0-E6K5-0107.</summary>
    public string Name { get; }

    public int LedCount { get; }

    /// <summary>
    /// Returns the chip at <paramref name="address"/> if it is an Aura GPU lighting chip, otherwise null.
    /// Nothing is written until the chip has passed a read-only test, because other chips on a
    /// graphics card's bus (such as its power controller) must never be written to.
    /// </summary>
    public static AuraGpuChip? Identify(II2cBus bus, byte address = DefaultAddress)
    {
        // 1. Something answers at the address (read-only)
        if (bus.ReadByte(address) < 0 && bus.ReadRegister(address, 0x00) < 0) return null;

        // 2. The chip's signature: registers A0-AF hold 00-0F (read-only)
        for (var i = 0; i < 16; i++)
            if (bus.ReadRegister(address, (byte)(0xA0 + i)) != i) return null;

        // 3. Only now that we know it's this chip family: ask for its name and LED count
        try
        {
            var chip = new AuraGpuChip(bus, address, "", 0);
            var name = chip.ReadName();
            if (name is null || !name.StartsWith("AUMA0-E6K5-", StringComparison.Ordinal) || MotherboardChips.Contains(name)) return null;

            var leds = chip.Read((ushort)(ConfigRegister + LedCountOffset));
            if (leds is < 1 or > MaxLeds) return null;
            return new AuraGpuChip(bus, address, name, leds);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Shows these colors (one per LED). Takes the chip over from its built-in effect on first use.</summary>
    /// <exception cref="IOException">The chip stopped answering.</exception>
    public void SetColors(ReadOnlySpan<Color> colors)
    {
        if (!_direct)
        {
            Write(DirectModeRegister, 1);
            Write(ApplyRegister, 1);
            _direct = true;
        }

        Span<byte> bytes = stackalloc byte[LedCount * 3];
        for (var i = 0; i < LedCount; i++)
        {
            var c = i < colors.Length ? colors[i] : default;
            bytes[i * 3] = c.R;
            bytes[i * 3 + 1] = c.B; // the chip stores red, blue, green
            bytes[i * 3 + 2] = c.G;
        }

        for (var offset = 0; offset < bytes.Length; offset += BlockBytes)
        {
            var chunk = bytes.Slice(offset, Math.Min(BlockBytes, bytes.Length - offset));
            WriteBlock((ushort)(ColorRegister + offset), chunk);
        }
    }

    /// <summary>Hands the lights back to the chip's own saved effect.</summary>
    public void Release()
    {
        if (!_direct) return;
        Write(DirectModeRegister, 0);
        Write(ApplyRegister, 1);
        _direct = false;
    }

    private string? ReadName()
    {
        var bytes = new byte[16];
        for (var i = 0; i < bytes.Length; i++)
        {
            var b = Read((ushort)(NameRegister + i));
            if (b < 0) return null;
            bytes[i] = (byte)b;
        }
        return Encoding.ASCII.GetString(bytes).TrimEnd('\0');
    }

    private void Point(ushort register)
    {
        // The register number goes out high byte first
        ReadOnlySpan<byte> number = [(byte)(register >> 8), (byte)register];
        if (!_bus.WriteRegister(_address, PointerRegister, number)) throw new IOException("The lighting chip stopped answering");
    }

    private int Read(ushort register)
    {
        Point(register);
        return _bus.ReadRegister(_address, ReadByteRegister);
    }

    private void Write(ushort register, byte value)
    {
        Point(register);
        if (!_bus.WriteRegister(_address, WriteByteRegister, [value])) throw new IOException("The lighting chip stopped answering");
    }

    private void WriteBlock(ushort register, ReadOnlySpan<byte> data)
    {
        Point(register);
        Span<byte> block = stackalloc byte[data.Length + 1];
        block[0] = (byte)data.Length; // SMBus block writes start with their length
        data.CopyTo(block[1..]);
        if (_bus.WriteRegister(_address, WriteBlockRegister, block)) return;

        // Some buses don't take block writes: fall back to one byte at a time (about 5x slower)
        for (var i = 0; i < data.Length; i++) Write((ushort)(register + i), data[i]);
    }
}
