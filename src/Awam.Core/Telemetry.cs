using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Awam.Core;

internal sealed class WindowEnumerator
{
    static WindowEnumerator? s_active;
    static readonly Native.EnumWindowsProc s_callback = Callback;
    readonly HashSet<int> _pids = new(128);

    public HashSet<int> GetVisibleWindowPids()
    {
        _pids.Clear();
        s_active = this;
        try
        {
            Native.EnumWindows(s_callback, 0);
        }
        finally
        {
            s_active = null;
        }
        return _pids;
    }

    static bool Callback(nint hwnd, nint lParam)
    {
        if (!Native.IsWindowVisible(hwnd)) return true;
        if (Native.GetWindowTextLengthW(hwnd) == 0) return true;
        if (Native.GetWindow(hwnd, 4) != 0) return true; // GW_OWNER: skip owned popups/tooltips
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != 0) s_active?._pids.Add((int)pid);
        return true;
    }
}

/// <summary>PDH-backed disk/GPU telemetry. Wildcard counters are read once per sample via formatted counter arrays.</summary>
internal static class HardwareInfoCollector
{
    public static HardwareInfo Collect()
    {
        if (OperatingSystem.IsMacOS()) return MacSystemSampler.CollectHardware();
        if (OperatingSystem.IsLinux()) return LinuxSystemSampler.CollectHardware();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string cpuName = Localizer.T("未知处理器");
        double baseMHz = 0;
        int logical = Environment.ProcessorCount;
        int physical = logical;
        long memoryTotal = 0;
        string osName = "Windows";
        string osVersion = "";
        string gpuName = Localizer.T("未检测到 GPU");
        long gpuMemory = 0;

        try
        {
            using var cpuKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            cpuName = (cpuKey?.GetValue("ProcessorNameString") as string)?.Trim() ?? cpuName;
            if (cpuKey?.GetValue("~MHz") is int mhz) baseMHz = mhz;
        }
        catch { }
        try { physical = CountPhysicalCores(); } catch { }
        try
        {
            var mem = new Native.MemoryStatusEx { Length = (uint)Marshal.SizeOf<Native.MemoryStatusEx>() };
            if (Native.GlobalMemoryStatusEx(ref mem)) memoryTotal = (long)mem.TotalPhys;
        }
        catch { }
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string product = key?.GetValue("ProductName") as string ?? "Windows";
            string build = key?.GetValue("CurrentBuildNumber") as string ?? "";
            string display = key?.GetValue("DisplayVersion") as string ?? "";
            if (product.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase) && int.TryParse(build, out int b) && b >= 22000)
                product = product.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
            osName = product;
            osVersion = string.IsNullOrEmpty(display) ? build : $"{display} · {build}";
        }
        catch { }
        try
        {
            var adapters = ReadGpuAdapters();
            if (adapters.Count > 0)
            {
                adapters.Sort((a, b) => b.Priority.CompareTo(a.Priority));
                gpuName = adapters[0].Name;
                gpuMemory = adapters[0].Memory;
            }
        }
        catch { }

        var disks = new List<DiskHardwareInfo>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                string label;
                try { label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? Localizer.T("本地磁盘") : d.VolumeLabel; } catch { label = Localizer.T("本地磁盘"); }
                string fs;
                try { fs = d.DriveFormat; } catch { fs = Localizer.T("未知"); }
                long size;
                try { size = d.TotalSize; } catch { size = 0; }
                disks.Add(new DiskHardwareInfo(Localizer.T("固定磁盘"), label, fs, size, d.Name.TrimEnd('\\')));
            }
        }
        catch { }

        var netAdapters = TryCollectNetworkAdaptersNative() ?? CollectNetworkAdaptersManaged();

        return new HardwareInfo
        {
            CpuName = cpuName,
            CpuBaseMHz = baseMHz,
            PhysicalCores = physical,
            LogicalCores = logical,
            Architecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            MemoryTotalBytes = memoryTotal,
            OsName = osName,
            OsVersion = osVersion,
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            GpuName = gpuName,
            GpuMemoryBytes = gpuMemory,
            Disks = disks.ToArray(),
            Adapters = netAdapters.ToArray(),
            IsAdministrator = SafeIsAdmin(),
        };
    }

    static bool SafeIsAdmin()
    {
        try { return Native.IsUserAnAdmin(); } catch { return false; }
    }

    /// <summary>
    /// Reads up to four operational physical/logical adapters directly through GetAdaptersAddresses.
    /// Avoids NetworkInterface.GetAllNetworkInterfaces/GetIPProperties (tens of milliseconds of managed
    /// WMI-like enumeration and allocations) on the live-startup hardware path. Returns null when the
    /// native fast path is unavailable so the caller can fall back to NetworkInterface.
    /// </summary>
    static unsafe List<NetworkAdapterInfo>? TryCollectNetworkAdaptersNative()
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return null;
        const uint AfUnspec = 0;
        const uint FlagsSkipUnused = 0x0002 | 0x0004 | 0x0008; // skip anycast, multicast, DNS server lists
        const uint ErrorSuccess = 0;
        const uint ErrorBufferOverflow = 111;
        uint size = 0;
        uint status = Native.GetAdaptersAddresses(AfUnspec, FlagsSkipUnused, 0, null, ref size);
        if (status == ErrorSuccess) return [];
        if (status != ErrorBufferOverflow || size == 0) return null;
        byte* buffer = null;
        try
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                buffer = (byte*)NativeMemory.Alloc((nuint)size);
                status = Native.GetAdaptersAddresses(AfUnspec, FlagsSkipUnused, 0, buffer, ref size);
                if (status != ErrorBufferOverflow) break;
                NativeMemory.Free(buffer);
                buffer = null;
            }
            if (status != ErrorSuccess || buffer is null) return null;
            var adapters = new List<NetworkAdapterInfo>(4);
            byte* p = buffer;
            int guard = 0;
            while (p is not null && adapters.Count < 4 && guard++ < 64)
            {
                // IP_ADAPTER_ADDRESSES_LH (x64): union Length/IfIndex @0, Next @8, Description @64,
                // FriendlyName @72, IfType @100, OperStatus @104, Transmit/ReceiveLinkSpeed @184/@192.
                uint operStatus = *(uint*)(p + 104);
                uint ifType = *(uint*)(p + 100);
                if (operStatus == 1 && ifType != 24 && ifType != 131) // up, not loopback/tunnel
                {
                    nint descriptionPtr = *(nint*)(p + 64);
                    nint friendlyPtr = *(nint*)(p + 72);
                    string description = descriptionPtr != 0 ? Marshal.PtrToStringUni(descriptionPtr) ?? "" : "";
                    string name = friendlyPtr != 0 ? Marshal.PtrToStringUni(friendlyPtr) ?? "" : description;
                    if (name.Length == 0) name = description;
                    if (name.Length == 0) name = Localizer.T("已连接");
                    long txSpeed = (long)*(ulong*)(p + 184);
                    long rxSpeed = (long)*(ulong*)(p + 192);
                    long speed = Math.Max(txSpeed, rxSpeed);

                    string addressText = Localizer.T("已连接");
                    nint unicast = *(nint*)(p + 24);
                    int unicastGuard = 0;
                    while (unicast != 0 && unicastGuard++ < 32)
                    {
                        // IP_ADAPTER_UNICAST_ADDRESS_LH: Next @8, SOCKET_ADDRESS @16 { lpSockaddr, length }.
                        nint sockaddr = *(nint*)(unicast + 16);
                        int sockaddrLength = *(int*)(unicast + 24);
                        if (sockaddr != 0 && sockaddrLength >= 8 && *(ushort*)sockaddr == 2) // AF_INET
                        {
                            byte* b = (byte*)sockaddr + 4;
                            addressText = $"{b[0]}.{b[1]}.{b[2]}.{b[3]}";
                            break;
                        }
                        unicast = *(nint*)(unicast + 8);
                    }
                    adapters.Add(new NetworkAdapterInfo(name, description, speed, addressText));
                }
                p = *(byte**)(p + 8);
            }
            return adapters;
        }
        finally
        {
            if (buffer is not null) NativeMemory.Free(buffer);
        }
    }

    static List<NetworkAdapterInfo> CollectNetworkAdaptersManaged()
    {
        var netAdapters = new List<NetworkAdapterInfo>(4);
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                string addressText = Localizer.T("已连接");
                try
                {
                    var props = ni.GetIPProperties();
                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            addressText = ua.Address.ToString();
                            break;
                        }
                    }
                }
                catch { }
                long speed = 0;
                try { speed = ni.Speed; } catch { }
                netAdapters.Add(new NetworkAdapterInfo(ni.Name, ni.Description, speed, addressText));
                if (netAdapters.Count >= 4) break;
            }
        }
        catch { }
        return netAdapters;
    }

    static unsafe int CountPhysicalCores()
    {
        int size = 0;
        Native.GetLogicalProcessorInformation(null, ref size);
        if (size <= 0) return Environment.ProcessorCount;
        byte* buffer = (byte*)NativeMemory.Alloc((nuint)size);
        try
        {
            if (!Native.GetLogicalProcessorInformation(buffer, ref size)) return Environment.ProcessorCount;
            int entrySize = IntPtr.Size == 8 ? 32 : 24;
            int count = size / entrySize;
            int cores = 0;
            for (int i = 0; i < count; i++)
            {
                int relationship = *(int*)(buffer + i * entrySize + IntPtr.Size);
                if (relationship == 0) cores++;
            }
            return cores > 0 ? cores : Environment.ProcessorCount;
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static List<(string Name, long Memory, int Priority)> ReadGpuAdapters()
    {
        var list = new List<(string, long, int)>();
        using var classes = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        if (classes is null) return list;
        foreach (string subName in classes.GetSubKeyNames())
        {
            if (subName.Length != 4 || !int.TryParse(subName, out _)) continue;
            try
            {
                using var sub = classes.OpenSubKey(subName);
                string? desc = sub?.GetValue("DriverDesc") as string;
                if (string.IsNullOrWhiteSpace(desc)) continue;
                if (desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) || desc.Contains("Remote", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || desc.Contains("Parsec", StringComparison.OrdinalIgnoreCase))
                    continue;
                long memory = 0;
                object? memObj = sub?.GetValue("HardwareInformation.qwMemorySize");
                if (memObj is long l) memory = l;
                else if (memObj is byte[] bytes && bytes.Length >= 8) memory = BitConverter.ToInt64(bytes, 0);
                int priority = desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
                               desc.Contains("Arc", StringComparison.OrdinalIgnoreCase) || desc.Contains("RTX", StringComparison.OrdinalIgnoreCase) || desc.Contains("GTX", StringComparison.OrdinalIgnoreCase)
                    ? 3 : 1;
                list.Add((desc.Trim(), memory, priority));
            }
            catch { }
        }
        return list;
    }
}
