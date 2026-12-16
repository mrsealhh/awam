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

        var netAdapters = new List<NetworkAdapterInfo>();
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
