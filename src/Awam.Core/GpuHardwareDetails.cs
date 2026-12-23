using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Awam.Core;

internal static unsafe class GpuHardwareDetails
{
    [StructLayout(LayoutKind.Sequential)]
    struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct OpenAdapter
    {
        public Luid AdapterLuid;
        public uint hAdapter;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct QueryAdapterInfo
    {
        public uint hAdapter;
        public uint Type;
        public nint pPrivateDriverData;
        public uint PrivateDriverDataSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AdapterAddress
    {
        public uint BusNumber;
        public uint DeviceNumber;
        public uint FunctionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SegmentSizeInfo
    {
        public ulong DedicatedVideoMemorySize;
        public ulong DedicatedSystemMemorySize;
        public ulong SharedSystemMemorySize;
    }

    const uint KmtQueryAdapterAddress = 6;
    const uint KmtQuerySegmentSize = 3;
    const string DisplayClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    [DllImport("gdi32.dll")]
    static extern int D3DKMTOpenAdapterFromLuid(ref OpenAdapter open);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTQueryAdapterInfo(ref QueryAdapterInfo query);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTCloseAdapter(ref uint adapter);

    static readonly int[] s_featureLevels = [0xC100, 0xC000, 0xB100, 0xB000, 0xA100, 0xA000];
    static readonly string[] s_featureLabels = ["12 (FL 12.1)", "12 (FL 12.0)", "11 (FL 11.1)", "11 (FL 11.0)", "10 (FL 10.1)", "10 (FL 10.0)"];

    public static string TryQueryDirectX(nint adapter)
    {
        if (!OperatingSystem.IsWindows() || adapter == 0) return "";
        try
        {
            nint library = Native.LoadLibraryExW("d3d12.dll", 0, 0x00000800);
            if (library == 0) return "";
            nint proc = Native.GetProcAddress(library, "D3D12CreateDevice");
            if (proc == 0) return "";
            var create = (delegate* unmanaged[Stdcall]<nint, int, Guid*, nint*, int>)proc;
            Guid iid = new("189819f1-1db6-4b57-be54-1821339b85f7");
            for (int i = 0; i < s_featureLevels.Length; i++)
            {
                nint device = 0;
                if (create(adapter, s_featureLevels[i], &iid, &device) < 0) continue;
                if (device != 0)
                {
                    try
                    {
                        nint* vtbl = *(nint**)device;
                        var release = (delegate* unmanaged[Stdcall]<nint, uint>)vtbl[2];
                        release(device);
                    }
                    catch { }
                }
                return s_featureLabels[i];
            }
        }
        catch { }
        return "";
    }

    public static GpuHardwareInfo Enrich(GpuHardwareInfo gpu)
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return gpu;
        string driverVersion = gpu.DriverVersion;
        string driverDate = gpu.DriverDate;
        if (driverVersion.Length == 0 || driverDate.Length == 0)
            ReadDriverInfo(gpu.Name, ref driverVersion, ref driverDate);

        long shared = gpu.SharedMemoryBytes;
        bool hasPci = gpu.HasPciLocation;
        uint bus = gpu.BusNumber, device = gpu.DeviceNumber, function = gpu.FunctionNumber;
        long reserved = gpu.HardwareReservedBytes;
        if (gpu.Luid != 0)
        {
            var open = new OpenAdapter
            {
                AdapterLuid = new Luid { LowPart = (uint)gpu.Luid, HighPart = (int)(uint)(gpu.Luid >> 32) },
            };
            if (D3DKMTOpenAdapterFromLuid(ref open) == 0 && open.hAdapter != 0)
            {
                try
                {
                    var sizes = default(SegmentSizeInfo);
                    var sizeQuery = new QueryAdapterInfo
                    {
                        hAdapter = open.hAdapter,
                        Type = KmtQuerySegmentSize,
                        pPrivateDriverData = (nint)(&sizes),
                        PrivateDriverDataSize = (uint)sizeof(SegmentSizeInfo),
                    };
                    if (D3DKMTQueryAdapterInfo(ref sizeQuery) == 0)
                    {
                        if (sizes.SharedSystemMemorySize > 0 && sizes.SharedSystemMemorySize <= (ulong)long.MaxValue)
                            shared = (long)sizes.SharedSystemMemorySize;
                        if (sizes.DedicatedVideoMemorySize > (ulong)Math.Max(0, gpu.MemoryBytes) &&
                            sizes.DedicatedVideoMemorySize - (ulong)Math.Max(0, gpu.MemoryBytes) <= (ulong)long.MaxValue)
                            reserved = (long)(sizes.DedicatedVideoMemorySize - (ulong)Math.Max(0, gpu.MemoryBytes));
                    }
                    var address = default(AdapterAddress);
                    var addressQuery = new QueryAdapterInfo
                    {
                        hAdapter = open.hAdapter,
                        Type = KmtQueryAdapterAddress,
                        pPrivateDriverData = (nint)(&address),
                        PrivateDriverDataSize = (uint)sizeof(AdapterAddress),
                    };
                    if (D3DKMTQueryAdapterInfo(ref addressQuery) == 0 &&
                        address.BusNumber <= 255 && address.DeviceNumber <= 31 && address.FunctionNumber <= 7)
                    {
                        hasPci = true;
                        bus = address.BusNumber;
                        device = address.DeviceNumber;
                        function = address.FunctionNumber;
                    }
                }
                catch { }
                finally
                {
                    uint handle = open.hAdapter;
                    try { _ = D3DKMTCloseAdapter(ref handle); } catch { }
                }
            }
        }

        return gpu with
        {
            SharedMemoryBytes = shared,
            DriverVersion = driverVersion,
            DriverDate = driverDate,
            HasPciLocation = hasPci,
            BusNumber = bus,
            DeviceNumber = device,
            FunctionNumber = function,
            HardwareReservedBytes = reserved,
        };
    }

    static void ReadDriverInfo(string adapterName, ref string version, ref string date)
    {
        try
        {
            using var classes = Registry.LocalMachine.OpenSubKey(DisplayClassKey);
            if (classes is null) return;
            string? fallbackVersion = null;
            string? fallbackDate = null;
            foreach (string subName in classes.GetSubKeyNames())
            {
                try
                {
                    using var sub = classes.OpenSubKey(subName);
                    if (sub?.GetValue("DriverDesc") is not string desc || desc.Length == 0) continue;
                    string? keyVersion = sub.GetValue("DriverVersion") as string ?? "";
                    string? keyDate = ReadDriverDate(sub.GetValue("DriverDate"));
                    if (string.Equals(desc, adapterName, StringComparison.OrdinalIgnoreCase))
                    {
                        version = keyVersion;
                        date = keyDate;
                        return;
                    }
                    if (fallbackVersion is null && (adapterName.Contains(desc, StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains(adapterName, StringComparison.OrdinalIgnoreCase)))
                    {
                        fallbackVersion = keyVersion;
                        fallbackDate = keyDate;
                    }
                }
                catch { }
            }
            if (fallbackVersion is not null)
            {
                version = fallbackVersion;
                date = fallbackDate ?? "";
            }
        }
        catch { }
    }

    static string ReadDriverDate(object? raw)
    {
        try
        {
            if (raw is string text) return text.Trim();
            if (raw is byte[] bytes && bytes.Length >= 8)
            {
                long fileTime = BitConverter.ToInt64(bytes, 0);
                if (fileTime > 0)
                    return DateTimeOffset.FromFileTime(fileTime).UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        catch { }
        return "";
    }
}
