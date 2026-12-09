namespace ArgbSync.Core.Gpu;

/// <summary>
/// One I2C bus, with the few SMBus-style transfers lighting chips need. Addresses are 7-bit.
/// Kept this small so tests can stand in a fake chip for the real bus.
/// </summary>
public interface II2cBus
{
    /// <summary>Reads one byte without naming a register. -1 if nothing answered.</summary>
    int ReadByte(byte address);

    /// <summary>Reads one byte from a register. -1 if nothing answered.</summary>
    int ReadRegister(byte address, byte register);

    /// <summary>Writes bytes to a register. False if the write wasn't accepted.</summary>
    bool WriteRegister(byte address, byte register, ReadOnlySpan<byte> data);
}

/// <summary>A graphics card's PCI identity. The subsystem pair names the exact model, such as 1043:89F2.</summary>
public readonly record struct PciIds(ushort Vendor, ushort Device, ushort SubVendor, ushort SubDevice)
{
    public const ushort Nvidia = 0x10DE;
    public const ushort Asus = 0x1043;

    public override string ToString() => $"{Vendor:X4}:{Device:X4} {SubVendor:X4}:{SubDevice:X4}";
}

/// <summary>A graphics card and the I2C bus its lighting chip sits on.</summary>
public sealed record GpuBus(PciIds Ids, string Name, II2cBus Bus);
