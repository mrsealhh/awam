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

    public HashSet<int> GetAppWindowPids()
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

    static bool HasFragment(ReadOnlySpan<char> cls, string fragment) =>
        cls.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    static bool IsInfrastructureClass(ReadOnlySpan<char> cls)
    {
        if (cls.IsEmpty) return true;
        if (HasFragment(cls, "tooltip") || HasFragment(cls, "MSCTFIME") || HasFragment(cls, "Default IME")) return true;
        if (HasFragment(cls, "IME") && (cls.StartsWith("IME") || cls.EndsWith("IME"))) return true;
        if (cls.Equals("Dwm", StringComparison.OrdinalIgnoreCase)) return true;
        return HasFragment(cls, "GDI+ Hook Window Class") ||
            HasFragment(cls, "BroadcastEventWindow") ||
            HasFragment(cls, "Chrome_WidgetWin_0") ||
            HasFragment(cls, "Chrome_StatusTrayWindow") ||
            HasFragment(cls, "Chrome_SystemMessageWindow") ||
            HasFragment(cls, "Base_PowerMessageWindow") ||
            HasFragment(cls, "Electron_NotifyIconHostWindow") ||
            HasFragment(cls, "Electron_SystemPreferencesHostWindow") ||
            HasFragment(cls, "AvaloniaSimpleWindow") ||
            HasFragment(cls, "AvaloniaMessageWindow") ||
            HasFragment(cls, "Tao Thread Event Target") ||
            HasFragment(cls, "crashpad_") ||
            HasFragment(cls, "OleDde_Wnd") ||
            HasFragment(cls, "WinEventHook") ||
            HasFragment(cls, "CicMarshalWndClass") ||
            HasFragment(cls, "CicLoaderWndClass") ||
            HasFragment(cls, "ForegroundStaging") ||
            HasFragment(cls, "TaskListThumbnailWnd") ||
            HasFragment(cls, "ThumbnailDeviceHelperWnd") ||
            HasFragment(cls, "NotifyIconOverflowWindow") ||
            HasFragment(cls, "Shell_TrayWnd") ||
            HasFragment(cls, "WorkerW") ||
            HasFragment(cls, "COMTASKSWINDOWCLASS") ||
            cls.Equals("Progman", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsTrayHostClass(ReadOnlySpan<char> cls) =>
        HasFragment(cls, "TASKBAR_NOTIFICATION") || HasFragment(cls, "Tray");

    static bool IsAppFrameworkWindowClass(ReadOnlySpan<char> cls) =>
        cls.StartsWith("FLUTTER_RUNNER_", StringComparison.OrdinalIgnoreCase) ||
        (cls.StartsWith("Qt", StringComparison.OrdinalIgnoreCase) && HasFragment(cls, "QWindow")) ||
        cls.Equals("Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("AvaloniaWindow", StringComparison.OrdinalIgnoreCase) ||
        cls.StartsWith("WindowsForms10.Window", StringComparison.OrdinalIgnoreCase);

    static bool IsSystemWindowTitle(ReadOnlySpan<char> title) =>
        title.Equals("Task Host Window", StringComparison.Ordinal) ||
        title.Equals("DWM Notification Window", StringComparison.Ordinal) ||
        title.Equals("HiddenWindow", StringComparison.Ordinal);

    /// <summary>
    /// Classifies whether a top-level window is evidence of a user-facing application process.
    /// Beyond visible titled windows, tray/hidden main windows count too, so a hidden app (for example
    /// Weixin/uTools/ego minimized to tray, or a tray-only utility such as Everything) is not misclassified
    /// as a background child of Explorer. Message-only, IME, tooltip, crash-handler and Chromium helper
    /// windows remain excluded.
    /// </summary>
    internal static bool IsApplicationWindow(bool visible, ReadOnlySpan<char> cls, ReadOnlySpan<char> title, int width, int height)
    {
        if (IsInfrastructureClass(cls)) return false;
        if (!visible && IsTrayHostClass(cls)) return true; // includes titleless 0x0 tray notification windows
        if (title.IsEmpty)
            return visible && width > 0 && height > 0 && IsAppFrameworkWindowClass(cls);
        if (visible) return true;
        if (IsSystemWindowTitle(title)) return false;
        return width > 0 && height > 0;
    }

    static unsafe bool Callback(nint hwnd, nint lParam)
    {
        char* classBuffer = stackalloc char[96];
        int classLength = Native.GetClassNameW(hwnd, classBuffer, 96);
        if (classLength <= 0) return true;
        var cls = new ReadOnlySpan<char>(classBuffer, Math.Min(classLength, 95));
        if (IsInfrastructureClass(cls)) return true;

        bool visible = Native.IsWindowVisible(hwnd);
        int titleLength = Native.GetWindowTextLengthW(hwnd);
        char* titleBuffer = stackalloc char[256];
        int copied = titleLength > 0 ? Native.GetWindowTextW(hwnd, titleBuffer, 256) : 0;
        var title = copied > 0 ? new ReadOnlySpan<char>(titleBuffer, Math.Min(copied, 255)) : ReadOnlySpan<char>.Empty;

        int width = 0, height = 0;
        if ((!visible || title.IsEmpty) && Native.GetWindowRect(hwnd, out var rect))
        {
            width = rect.Right - rect.Left;
            height = rect.Bottom - rect.Top;
        }
        if (!visible && title.IsEmpty && !IsTrayHostClass(cls)) return true;
        if (!IsApplicationWindow(visible, cls, title, width, height)) return true;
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
        int logical = SafeLogicalProcessorCount();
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
        var smbiosMemory = ReadSmbiosMemoryInfo();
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
        GpuHardwareInfo[] gpus = [];
        try
        {
            gpus = EnumerateGpuAdapters();
            if (gpus.Length > 0)
            {
                gpuName = gpus[0].Name;
                gpuMemory = gpus[0].MemoryBytes;
            }
        }
        catch { }

        var diskDetails = ReadPhysicalDiskDetails();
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
                string drive = d.Name.TrimEnd('\\');
                int diskIndex = drive.Length >= 2 && drive[1] == ':' ? FindPhysicalDiskForVolume(drive[0]) : -1;
                PhysicalDiskDetails details = default;
                if (diskIndex >= 0) diskDetails.TryGetValue(diskIndex, out details);
                string model = !string.IsNullOrWhiteSpace(details.Model) ? details.Model : Localizer.T("固定磁盘");
                disks.Add(new DiskHardwareInfo(model, label, fs, size, drive, details.Model ?? "", details.MediaKind ?? "", details.BusKind ?? "", diskIndex, details.Health));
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
            MemoryTypeName = smbiosMemory.TypeName,
            MemorySpeedMTs = smbiosMemory.SpeedMTs,
            MemoryFormFactor = smbiosMemory.FormFactor,
            MemorySlotsUsed = smbiosMemory.SlotsUsed,
            MemorySlotsTotal = smbiosMemory.SlotsTotal,
            OsName = osName,
            OsVersion = osVersion,
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            GpuName = gpuName,
            GpuMemoryBytes = gpuMemory,
            Gpus = gpus,
            Disks = disks.ToArray(),
            Adapters = netAdapters.ToArray(),
            IsAdministrator = SafeIsAdmin(),
        };
    }

    /// <summary>DXGI/legacy display adapter enumeration shared by hardware info and GPU sensor telemetry.</summary>
    internal static GpuHardwareInfo[] EnumerateGpuAdapters()
    {
        if (!OperatingSystem.IsWindows()) return [];
        var adapters = ReadGpuAdaptersNative();
        if (adapters.Count == 0) adapters = ReadGpuAdaptersLegacy();
        if (adapters.Count > 1)
        {
            var unique = new List<GpuHardwareInfo>(adapters.Count);
            foreach (var candidate in adapters)
            {
                bool duplicate = false;
                foreach (var kept in unique)
                {
                    if (string.Equals(kept.Name, candidate.Name, StringComparison.OrdinalIgnoreCase) &&
                        kept.DeviceId == candidate.DeviceId && kept.MemoryBytes == candidate.MemoryBytes)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate) unique.Add(candidate);
            }
            adapters = unique;
        }
        adapters.Sort(static (a, b) =>
        {
            int discrete = b.IsDiscrete.CompareTo(a.IsDiscrete);
            if (discrete != 0) return discrete;
            return b.MemoryBytes.CompareTo(a.MemoryBytes);
        });
        for (int i = 0; i < adapters.Count; i++) adapters[i] = GpuHardwareDetails.Enrich(adapters[i]);
        return adapters.ToArray();
    }

    static int SafeLogicalProcessorCount()
    {
        try
        {
            uint active = Native.GetActiveProcessorCount(0xFFFF);
            if (active > 0 && active <= 4096) return (int)active;
        }
        catch { }
        return Environment.ProcessorCount;
    }

    readonly record struct SmbiosMemoryInfo(string TypeName, int SpeedMTs, string FormFactor, int SlotsUsed, int SlotsTotal);
    readonly record struct PhysicalDiskDetails(string Model, string MediaKind, string BusKind, StorageHealthInfo? Health = null);

    static unsafe SmbiosMemoryInfo ReadSmbiosMemoryInfo()
    {
        if (!OperatingSystem.IsWindows()) return default;
        try
        {
            const uint provider = 0x52534D42; // 'RSMB'
            uint size = Native.GetSystemFirmwareTable(provider, 0, null, 0);
            if (size < 8 || size > 4 * 1024 * 1024) return default;
            byte[] data = new byte[size];
            fixed (byte* p = data)
            {
                if (Native.GetSystemFirmwareTable(provider, 0, p, size) != size) return default;
            }
            int offset = 8; // RawSMBIOSData header: used method, major, minor, revision, length (DWORD)
            int totalSlots = 0, usedSlots = 0;
            int speedSum = 0, speedCount = 0, speedMax = 0;
            var typeCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var formCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            int guard = 0;
            while (offset + 4 <= data.Length && guard++ < 4096)
            {
                byte type = data[offset];
                byte len = data[offset + 1];
                if (len < 4 || offset + len > data.Length) break;
                int next = offset + len;
                while (next + 1 < data.Length && !(data[next] == 0 && data[next + 1] == 0)) next++;
                next = Math.Min(data.Length, next + 2);
                if (type == 127) break; // End-of-table
                if (type == 16 && len >= 0x0F)
                {
                    int devices = BitConverter.ToUInt16(data, offset + 0x0D);
                    if (devices > 0 && devices < 1024) totalSlots = Math.Max(totalSlots, devices);
                }
                else if (type == 17 && len >= 0x12)
                {
                    // Some SMBIOS 3.4 firmware emits a 4-byte prefix before Total Width in Type 17.
                    // Detect the layout by checking which candidate carries a real Memory Type code.
                    bool shifted = false;
                    if (len >= 0x16 && !IsMemoryTypeCode(data[offset + 0x0E]) && IsMemoryTypeCode(data[offset + 0x12]) && IsMemoryFormFactorCode(data[offset + 0x0E]))
                        shifted = true;
                    int b = offset + (shifted ? 4 : 0);
                    int rel = b - offset;
                    ushort sizeCode = len >= rel + 0x0A ? BitConverter.ToUInt16(data, b + 0x08) : (ushort)0;
                    bool installed = sizeCode != 0 && sizeCode != 0xFFFF;
                    if (!installed) { offset = next; continue; }
                    usedSlots++;
                    byte typeCode = len >= rel + 0x0F ? data[b + 0x0E] : (byte)0;
                    string? typeName = MemoryTypeName(typeCode);
                    if (typeName is not null)
                    {
                        typeCounts.TryGetValue(typeName, out int tc);
                        typeCounts[typeName] = tc + 1;
                    }
                    byte formCode = len >= rel + 0x0B ? data[b + 0x0A] : (byte)0;
                    string? form = MemoryFormFactorName(formCode);
                    if (form is not null)
                    {
                        formCounts.TryGetValue(form, out int fc);
                        formCounts[form] = fc + 1;
                    }
                    int speed = len >= rel + 0x20 ? BitConverter.ToUInt16(data, b + 0x1C) : 0;
                    if (speed == 0 || speed == 0xFFFF) speed = len >= rel + 0x13 ? BitConverter.ToUInt16(data, b + 0x11) : 0;
                    if (speed > 0 && speed != 0xFFFF && speed <= 20000)
                    {
                        speedSum += speed;
                        speedCount++;
                        if (speed > speedMax) speedMax = speed;
                    }
                }
                offset = next;
            }
            if (totalSlots < usedSlots) totalSlots = usedSlots;
            string typeNameBest = MostCommon(typeCounts);
            string formBest = MostCommon(formCounts);
            int speedBest = speedCount > 0 ? (int)Math.Round(speedSum / (double)speedCount) : 0;
            if (speedMax > 0 && speedBest > speedMax) speedBest = speedMax;
            return new SmbiosMemoryInfo(typeNameBest, speedBest, formBest, usedSlots, totalSlots);
        }
        catch { return default; }
    }

    static string MostCommon(Dictionary<string, int> counts)
    {
        string best = "";
        int bestCount = 0;
        foreach (var pair in counts)
            if (pair.Value > bestCount) { best = pair.Key; bestCount = pair.Value; }
        return best;
    }

    static bool IsMemoryTypeCode(byte code) => code is >= 0x12 and <= 0x23;

    static bool IsMemoryFormFactorCode(byte code) => code is 9 or 12 or 13 or 15 or 16;

    static string? MemoryTypeName(byte code) => code switch
    {
        18 => "DDR",
        19 => "DDR2",
        20 => "DDR2 FB-DIMM",
        24 => "DDR3",
        26 => "DDR4",
        28 => "LPDDR",
        29 => "LPDDR2",
        30 => "LPDDR3",
        31 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => null,
    };

    static string? MemoryFormFactorName(byte code) => code switch
    {
        9 => "DIMM",
        12 => "RIMM",
        13 => "SODIMM",
        15 => "FB-DIMM",
        _ => null,
    };

    static unsafe Dictionary<int, PhysicalDiskDetails> ReadPhysicalDiskDetails()
    {
        var result = new Dictionary<int, PhysicalDiskDetails>();
        if (!OperatingSystem.IsWindows()) return result;
        byte* buffer = stackalloc byte[1024];
        var query = stackalloc uint[3];
        var seekQuery = stackalloc uint[3];
        byte* seekBuffer = stackalloc byte[12];
        for (int index = 0; index < 32; index++)
        {
            nint handle = Native.CreateFileW(@"\\.\PhysicalDrive" + index, 0, 3 /* FILE_SHARE_READ | WRITE */, 0, 3 /* OPEN_EXISTING */, 0, 0);
            if (handle == -1 || handle == 0) continue;
            try
            {
                query[0] = 0; // StorageDeviceProperty
                query[1] = 0; // PropertyStandardQuery
                uint bytes = 0;
                if (Native.DeviceIoControl(handle, 0x002D1400 /* IOCTL_STORAGE_QUERY_PROPERTY */, query, 12, buffer, 1024, out bytes, 0) && bytes >= 32)
                {
                    int vendorOffset = *(int*)(buffer + 12);
                    int productOffset = *(int*)(buffer + 16);
                    uint bus = *(uint*)(buffer + 28);
                    string vendor = ReadAnsi(buffer, (int)bytes, vendorOffset);
                    string product = ReadAnsi(buffer, (int)bytes, productOffset);
                    string model = CombineStorageModel(vendor, product);
                    string busKind = BusKindName(bus);
                    string mediaKind = "";
                    seekQuery[0] = 7; // StorageDeviceSeekPenaltyProperty
                    seekQuery[1] = 0;
                    uint seekBytes = 0;
                    if (Native.DeviceIoControl(handle, 0x002D1400, seekQuery, 12, seekBuffer, 12, out seekBytes, 0) && seekBytes >= 9)
                        mediaKind = seekBuffer[8] == 0 ? "SSD" : "HDD";
                    else if (bus == 17) mediaKind = "SSD";
                    // Virtual disks (bus 14/15) do not support SMART; skip the probe entirely so startup
                    // does not pay the 180ms timeout wait for them and Health stays null.
                    var health = busKind == "Virtual"
                        ? null
                        : StorageHealthProbe.TryProbeDisk(index, busKind == "NVMe");
                    if (model.Length > 0 || mediaKind.Length > 0 || busKind.Length > 0 || health is not null)
                        result[index] = new PhysicalDiskDetails(model, mediaKind, busKind, health);
                }
            }
            finally { Native.CloseHandle(handle); }
        }
        return result;
    }

    static unsafe string ReadAnsi(byte* buffer, int length, int offset)
    {
        if (offset <= 0 || offset >= length) return "";
        int end = offset;
        while (end < length && buffer[end] != 0) end++;
        return Encoding.ASCII.GetString(buffer + offset, end - offset).Trim();
    }

    static string CombineStorageModel(string vendor, string product)
    {
        if (vendor.Length == 0) return product;
        if (product.Length == 0) return vendor;
        if (product.Contains(vendor, StringComparison.OrdinalIgnoreCase) || vendor.Contains(product, StringComparison.OrdinalIgnoreCase))
            return product;
        return vendor + " " + product;
    }

    static string BusKindName(uint bus) => bus switch
    {
        3 => "ATA",
        7 => "USB",
        8 => "RAID",
        10 => "SAS",
        11 => "SATA",
        14 or 15 => "Virtual",
        17 => "NVMe",
        _ => "",
    };

    static unsafe int FindPhysicalDiskForVolume(char driveLetter)
    {
        if (!OperatingSystem.IsWindows()) return -1;
        nint handle = Native.CreateFileW(@"\\.\" + driveLetter + ":", 0, 3, 0, 3, 0, 0);
        if (handle == -1 || handle == 0) return -1;
        try
        {
            byte* buffer = stackalloc byte[512];
            uint bytes = 0;
            if (!Native.DeviceIoControl(handle, 0x00560000 /* IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS */, null, 0, buffer, 512, out bytes, 0) || bytes < 24) return -1;
            uint count = *(uint*)buffer;
            if (count == 0) return -1;
            return *(int*)(buffer + 8);
        }
        catch { return -1; }
        finally { Native.CloseHandle(handle); }
    }

    [DllImport("dxgi.dll")]
    static extern unsafe int CreateDXGIFactory1(Guid* riid, nint* factory);

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct DxgiAdapterDesc1
    {
        public fixed char Description[128];
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    static unsafe List<GpuHardwareInfo> ReadGpuAdaptersNative()
    {
        var list = new List<GpuHardwareInfo>();
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return list;
        nint factory = 0;
        try
        {
            Guid iid = new("770aae78-f26f-4dba-a829-253c83d1b387"); // IID_IDXGIFactory1
            int hr = CreateDXGIFactory1(&iid, &factory);
            if (hr < 0 || factory == 0) return list;
            nint* vtbl = *(nint**)factory;
            var enumAdapters1 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)vtbl[12];
            for (uint i = 0; i < 16; i++)
            {
                nint adapter = 0;
                if (enumAdapters1(factory, i, &adapter) < 0 || adapter == 0) break;
                nint* avtbl = *(nint**)adapter;
                var releaseAdapter = (delegate* unmanaged[Stdcall]<nint, uint>)avtbl[2];
                try
                {
                    var getDesc1 = (delegate* unmanaged[Stdcall]<nint, DxgiAdapterDesc1*, int>)avtbl[10];
                    DxgiAdapterDesc1 desc = default;
                    if (getDesc1(adapter, &desc) < 0) continue;
                    if ((desc.Flags & 2) != 0) continue; // DXGI_ADAPTER_FLAG_SOFTWARE
                    string name = new string(desc.Description).TrimEnd('\0').Trim();
                    if (name.Length == 0 || name.Contains("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase)) continue;
                    long memory = (long)desc.DedicatedVideoMemory;
                    bool intelIntegrated = desc.VendorId == 0x8086 && !name.Contains("Arc", StringComparison.OrdinalIgnoreCase);
                    bool discrete = !intelIntegrated && (memory >= 128L * 1024 * 1024 || desc.VendorId == 0x10DE || desc.VendorId == 0x1002);
                    ulong luid = ((ulong)(uint)desc.LuidHigh << 32) | desc.LuidLow;
                    string directX = GpuHardwareDetails.TryQueryDirectX(adapter);
                    list.Add(new GpuHardwareInfo(name, memory, discrete, luid, desc.VendorId, desc.DeviceId,
                        (long)desc.SharedSystemMemory, DirectXVersion: directX));
                }
                finally { releaseAdapter(adapter); }
            }
        }
        catch { return list; }
        finally
        {
            if (factory != 0)
            {
                try
                {
                    nint* vtbl = *(nint**)factory;
                    var release = (delegate* unmanaged[Stdcall]<nint, uint>)vtbl[2];
                    release(factory);
                }
                catch { }
            }
        }
        return list;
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
    static List<GpuHardwareInfo> ReadGpuAdaptersLegacy()
    {
        var list = new List<GpuHardwareInfo>();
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
                bool integratedIntel = desc.Contains("Intel", StringComparison.OrdinalIgnoreCase) && !desc.Contains("Arc", StringComparison.OrdinalIgnoreCase);
                bool discrete = !integratedIntel && (memory >= 128L * 1024 * 1024 || desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                               desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || desc.Contains("RTX", StringComparison.OrdinalIgnoreCase) || desc.Contains("GTX", StringComparison.OrdinalIgnoreCase));
                list.Add(new GpuHardwareInfo(desc.Trim(), memory, discrete));
            }
            catch { }
        }
        return list;
    }
}
