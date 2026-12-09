using System.Runtime.InteropServices;

namespace ArgbSync.Core.Gpu;

/// <summary>
/// NVIDIA graphics cards and their I2C buses, through the driver's own API (nvapi64.dll, installed
/// with every NVIDIA driver). Function ids, the I2C request layout and "lighting chips sit on port 1"
/// follow the OpenRGB project's NvAPI support (GPL-2.0-or-later).
/// </summary>
public static unsafe class NvidiaGpus
{
    private static readonly Lock Gate = new();
    private static Api? _api;
    private static bool _loaded;

    /// <summary>Every NVIDIA card in the PC; empty without an NVIDIA driver.</summary>
    public static IReadOnlyList<GpuBus> Find()
    {
        var api = Load();
        if (api is null) return [];

        var handles = stackalloc nint[64];
        int count;
        if (api.EnumGpus(handles, &count) != 0) return [];

        var gpus = new List<GpuBus>();
        var name = stackalloc byte[64];
        for (var i = 0; i < count; i++)
        {
            uint device, subsystem, revision, extDevice;
            if (api.PciIdentifiers(handles[i], &device, &subsystem, &revision, &extDevice) != 0) continue;
            var ids = new PciIds((ushort)device, (ushort)(device >> 16), (ushort)subsystem, (ushort)(subsystem >> 16));

            var fullName = api.FullName(handles[i], name) == 0 ? Marshal.PtrToStringAnsi((nint)name) ?? "" : "";
            gpus.Add(new GpuBus(ids, string.IsNullOrWhiteSpace(fullName) ? "NVIDIA graphics card" : fullName.Trim(), new Bus(api, handles[i])));
        }
        return gpus;
    }

    private static Api? Load()
    {
        lock (Gate)
        {
            if (_loaded) return _api;
            _loaded = true;
            try
            {
                _api = Api.TryCreate();
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                _api = null;
            }
            return _api;
        }
    }

    /// <summary>NVAPI exports one function, which hands out the rest by id.</summary>
    private sealed class Api
    {
        public delegate* unmanaged[Cdecl]<nint*, int*, int> EnumGpus;
        public delegate* unmanaged[Cdecl]<nint, uint*, uint*, uint*, uint*, int> PciIdentifiers;
        public delegate* unmanaged[Cdecl]<nint, byte*, int> FullName;
        public delegate* unmanaged[Cdecl]<nint, I2cRequest*, uint*, int> I2cRead;
        public delegate* unmanaged[Cdecl]<nint, I2cRequest*, uint*, int> I2cWrite;

        public static Api? TryCreate()
        {
            if (!NativeLibrary.TryLoad("nvapi64.dll", out var lib)) return null;
            if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out var queryExport)) return null;
            var query = (delegate* unmanaged[Cdecl]<uint, nint>)queryExport;

            nint initialize = query(0x0150E828), enumGpus = query(0xE5AC921F), pciIds = query(0x2DDFB66E),
                fullName = query(0xCEEE8E9F), read = query(0x4D7B0709), write = query(0x283AC65A);
            if (initialize == 0 || enumGpus == 0 || pciIds == 0 || fullName == 0 || read == 0 || write == 0) return null;
            if (((delegate* unmanaged[Cdecl]<int>)initialize)() != 0) return null;

            return new Api
            {
                EnumGpus = (delegate* unmanaged[Cdecl]<nint*, int*, int>)enumGpus,
                PciIdentifiers = (delegate* unmanaged[Cdecl]<nint, uint*, uint*, uint*, uint*, int>)pciIds,
                FullName = (delegate* unmanaged[Cdecl]<nint, byte*, int>)fullName,
                I2cRead = (delegate* unmanaged[Cdecl]<nint, I2cRequest*, uint*, int>)read,
                I2cWrite = (delegate* unmanaged[Cdecl]<nint, I2cRequest*, uint*, int>)write,
            };
        }
    }

    /// <summary>One GPU's I2C port 1, where card makers attach their lighting chips.</summary>
    private sealed class Bus(Api api, nint gpu) : II2cBus
    {
        private const byte LightingPort = 1;

        public int ReadByte(byte address)
        {
            byte value = 0;
            return Transfer(address, null, &value, 1, write: false) ? value : -1;
        }

        public int ReadRegister(byte address, byte register)
        {
            byte value = 0;
            return Transfer(address, register, &value, 1, write: false) ? value : -1;
        }

        public bool WriteRegister(byte address, byte register, ReadOnlySpan<byte> data)
        {
            Span<byte> copy = stackalloc byte[data.Length];
            data.CopyTo(copy);
            fixed (byte* buffer = copy) return Transfer(address, register, buffer, (uint)data.Length, write: true);
        }

        private bool Transfer(byte address, byte? register, byte* data, uint size, bool write)
        {
            var reg = register ?? 0;
            var request = new I2cRequest
            {
                Version = (uint)sizeof(I2cRequest) | (3u << 16),
                DeviceAddress = (byte)(address << 1), // NVAPI wants the 8-bit form
                RegisterAddress = register is null ? null : &reg,
                RegisterAddressSize = register is null ? 0u : 1u,
                Data = data,
                Size = size,
                Speed = 0xFFFF, // the driver's default speed
                PortId = LightingPort,
                IsPortIdSet = 1,
            };
            uint unknown = 0;
            return (write ? api.I2cWrite(gpu, &request, &unknown) : api.I2cRead(gpu, &request, &unknown)) == 0;
        }
    }

    /// <summary>NV_I2C_INFO_V3.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct I2cRequest
    {
        public uint Version;
        public uint DisplayMask;
        public byte IsDdcPort;
        public byte DeviceAddress;
        public byte* RegisterAddress;
        public uint RegisterAddressSize;
        public byte* Data;
        public uint Size;
        public uint Speed;
        public int SpeedKhz;
        public byte PortId;
        public uint IsPortIdSet;
    }
}
