using System;

namespace Awam.Core;

/// <summary>
/// Best-effort read-only drive health probe. NVMe drives use the SMART/Health Information log page through
/// IOCTL_STORAGE_QUERY_PROPERTY (StorageDeviceProtocolSpecificProperty); ATA drives use classic SMART READ DATA
/// via IOCTL_SMART_RCV_DRIVE_DATA. Failures (unsupported controller, permissions, USB bridge) simply yield no data.
/// </summary>
internal static unsafe class StorageHealthProbe
{
    const uint IoctlStorageQueryProperty = 0x002D1400;
    const uint IoctlSmartReceiveDriveData = 0x0007C088;
    const uint IoctlAtaPassThrough = 0x0004D02C;
    const uint StorageDeviceProtocolSpecificProperty = 50;
    const uint ProtocolTypeNvme = 3;
    const uint NvmeDataTypeLogPage = 2;
    const uint NvmeLogPageHealthInfo = 0x02;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool DeviceIoControl(nint device, uint ioControlCode, void* inBuffer, uint inBufferSize,
        void* outBuffer, uint outBufferSize, out uint bytesReturned, nint overlapped);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern nint OpenThread(uint access, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool inheritHandle, uint threadId);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool CancelSynchronousIo(nint threadHandle);

    const int ProbeTimeoutMs = 180;

    /// <summary>
    /// Probes a physical drive on a short-lived background thread with a bounded wait. Some IDE/USB bridges can
    /// block SMART IOCTLs indefinitely; CancelSynchronousIo asks the blocked IOCTL to return so startup and
    /// MCP requests never stall, and the worker owns its drive handle so a timeout cannot race handle closure.
    /// </summary>
    public static StorageHealthInfo? TryProbeDisk(int diskIndex, bool preferNvme)
    {
        if (!OperatingSystem.IsWindows() || diskIndex < 0 || diskIndex > 63) return null;
        StorageHealthInfo? result = null;
        int threadId = 0;
        // Do NOT dispose this event via `using`: on timeout the worker is still running and its finally
        // block will call Set() later. Disposing here would race that Set() into an ObjectDisposedException
        // on a background thread (a process-level unhandled exception). It is only disposed after the
        // worker has completed and joined; on timeout it is left for GC (an un-waited ManualResetEventSlim
        // holds no OS handle).
        var done = new System.Threading.ManualResetEventSlim(false);
        var worker = new System.Threading.Thread(() =>
        {
            try
            {
                threadId = (int)GetCurrentThreadId();
                nint handle = Native.CreateFileW(@"\\.\PhysicalDrive" + diskIndex, 0, 3 /* FILE_SHARE_READ|WRITE */, 0, 3 /* OPEN_EXISTING */, 0, 0);
                if (handle == 0 || handle == -1) return;
                try { result = ProbeOpened(handle, preferNvme); }
                finally { Native.CloseHandle(handle); }
            }
            catch
            {
                // Never let an exception escape the worker thread; an unhandled background exception
                // would terminate the process.
            }
            finally
            {
                try { done.Set(); }
                catch (ObjectDisposedException) { }
            }
        })
        {
            IsBackground = true,
            Name = "Awam.StorageHealth",
        };
        worker.Start();
        if (!done.Wait(ProbeTimeoutMs))
        {
            // Bounded wait expired: give up on this disk (health stays null), ask the blocked IOCTL to
            // return, and deliberately leave `done` undisposed so the worker can still Set() safely.
            int tid = System.Threading.Volatile.Read(ref threadId);
            if (tid != 0)
            {
                nint thread = OpenThread(0x0001 /* THREAD_TERMINATE */, false, (uint)tid);
                if (thread != 0)
                {
                    try { CancelSynchronousIo(thread); }
                    finally { Native.CloseHandle(thread); }
                }
            }
            return null;
        }
        // Wait returned true, so the worker reached its finally block; join guarantees it fully exited
        // before the event is disposed.
        worker.Join();
        done.Dispose();
        return result;
    }

    static StorageHealthInfo? ProbeOpened(nint handle, bool preferNvme)
    {
        if (handle == 0 || handle == -1) return null;
        if (preferNvme)
        {
            var nvme = TryNvme(handle);
            if (nvme is not null) return nvme;
        }
        var ata = TryAtaPassThrough(handle) ?? TryAta(handle);
        if (ata is not null) return ata;
        return preferNvme ? null : TryNvme(handle);
    }

    /// <summary>ATA PASS-THROUGH (IOCTL_ATA_PASS_THROUGH) SMART READ DATA for modern SATA/AHCI controllers.</summary>
    static StorageHealthInfo? TryAtaPassThrough(nint handle)
    {
        try
        {
            // ATA_PASS_THROUGH_EX is 48 bytes on 64-bit; 512-byte SMART data follows at DataBufferOffset.
            byte* buffer = stackalloc byte[48 + 512];
            new Span<byte>(buffer, 48 + 512).Clear();
            *(ushort*)(buffer + 0) = 48;     // Length
            *(ushort*)(buffer + 2) = 0x02;   // ATA_FLAGS_DATA_IN
            buffer[4] = 0;                   // PathId
            buffer[5] = 0;                   // TargetId
            buffer[6] = 0;                   // Lun
            *(uint*)(buffer + 8) = 512;      // DataTransferLength
            *(uint*)(buffer + 12) = 5;       // TimeOutValue seconds
            *(ulong*)(buffer + 24) = 48;     // DataBufferOffset
            byte* task = buffer + 40;
            task[0] = 0xD0; // features: SMART READ DATA
            task[1] = 1;    // sector count
            task[2] = 1;    // sector number
            task[3] = 0x4F; // cylinder low
            task[4] = 0xC2; // cylinder high
            task[5] = 0xA0; // device/head
            task[6] = 0xB0; // command: SMART
            if (!DeviceIoControl(handle, IoctlAtaPassThrough, buffer, 48 + 512, buffer, 48 + 512, out uint returned, 0))
                return null;
            // Require the full ATA_PASS_THROUGH_EX header + 512-byte SMART data block to be reported.
            if (returned < 48 + 512) return null;
            byte[] smart = new byte[512];
            new Span<byte>(buffer + 48, 512).CopyTo(smart);
            return ParseAtaSmart(smart);
        }
        catch
        {
            return null;
        }
    }

    static StorageHealthInfo? TryNvme(nint handle)
    {
        try
        {
            // Input: STORAGE_PROPERTY_QUERY (12 bytes) + STORAGE_PROTOCOL_SPECIFIC_DATA (40 bytes).
            byte* input = stackalloc byte[64];
            new Span<byte>(input, 64).Clear();
            *(uint*)(input + 0) = StorageDeviceProtocolSpecificProperty;
            *(uint*)(input + 4) = 0; // PropertyStandardQuery
            byte* protocol = input + 12;
            *(uint*)(protocol + 0) = ProtocolTypeNvme;
            *(uint*)(protocol + 4) = NvmeDataTypeLogPage;
            *(uint*)(protocol + 8) = NvmeLogPageHealthInfo;
            *(uint*)(protocol + 12) = 0;
            *(uint*)(protocol + 16) = 40; // data offset from start of STORAGE_PROTOCOL_SPECIFIC_DATA
            *(uint*)(protocol + 20) = 512;
            // Output: STORAGE_PROTOCOL_DATA_DESCRIPTOR (8 + 40 bytes) + 512-byte log page.
            byte* output = stackalloc byte[1024];
            new Span<byte>(output, 1024).Clear();
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, input, 52, output, 1024, out uint returned, 0))
                return null;
            if (returned < 48 || returned > 1024) return null;
            int dataOffset = *(int*)(output + 8 + 16);
            int length = *(int*)(output + 8 + 20);
            if (length < 512) return null;
            // Descriptor (8 bytes) + STORAGE_PROTOCOL_SPECIFIC_DATA (40 bytes) precede the log page.
            // Validate the relative offset without signed overflow before forming a pointer.
            int relativeOffset = dataOffset >= 40 ? dataOffset : 40;
            if (relativeOffset < 40 || relativeOffset > (int)returned - 8 - 512) return null;
            int payloadOffset = 8 + relativeOffset;
            byte[] log = new byte[512];
            new Span<byte>(output + payloadOffset, 512).CopyTo(log);
            return ParseNvmeHealth(log);
        }
        catch
        {
            return null;
        }
    }

    static StorageHealthInfo? TryAta(nint handle)
    {
        try
        {
            byte* input = stackalloc byte[64];
            new Span<byte>(input, 64).Clear();
            // SENDCMDINPARAMS + SENDCMDOUTPARAMS headers only; payload is not transmitted on input.
            *(uint*)(input + 0) = 512; // cBufferSize
            input[4] = 0xD0; // bFeaturesReg: SMART READ DATA
            input[5] = 1;    // bSectorCountReg
            input[6] = 1;    // bSectorNumberReg
            input[7] = 0x4F; // bCylLowReg
            input[8] = 0xC2; // bCylHighReg
            input[9] = 0xA0; // bDriveHeadReg
            input[10] = 0xB0; // bCommandReg: SMART
            input[12] = 0;   // bDriveNumber
            byte* output = stackalloc byte[528];
            new Span<byte>(output, 528).Clear();
            if (!DeviceIoControl(handle, IoctlSmartReceiveDriveData, input, 36, output, 528, out uint returned, 0))
                return null;
            if (returned < 528) return null;
            if (output[4] != 0) return null; // bDriverError
            byte[] smart = new byte[512];
            new Span<byte>(output + 16, 512).CopyTo(smart);
            return ParseAtaSmart(smart);
        }
        catch
        {
            return null;
        }
    }

    internal static StorageHealthInfo? ParseNvmeHealth(ReadOnlySpan<byte> log)
    {
        if (log.Length < 512) return null;
        byte critical = log[0];
        // Temperature is an unsigned 16-bit Kelvin value; 0 (or anything outside a plausible 0..150 C
        // range) means "not reported / invalid", so expose null instead of clamping -273 C up to 0 C.
        int rawKelvin = log[1] | (log[2] << 8);
        double? tempC = rawKelvin is >= 273 and <= 423 ? rawKelvin - 273.15 : null;
        int percentageUsed = log[5];
        // Percentage Used is nominally 0..100, but a damaged log can report 255; clamp it so health
        // stays within 0..100 (raw > 100 -> 0% health) while critical-warning logic below uses the raw value.
        int usedClamped = Math.Clamp(percentageUsed, 0, 100);
        double health = Math.Clamp(100 - usedClamped, 0, 100);
        long? hours = ReadLow64(log, 128) is ulong h && h > 0 ? (long)Math.Min(h, long.MaxValue) : null;
        ulong writtenUnits = ReadLow64(log, 48);
        long? written = writtenUnits > 0 ? ClampBytes(writtenUnits, 512_000UL) : null;
        bool warning = critical != 0 || percentageUsed >= 90 || (tempC is double t && t >= 80);
        double? temperature = tempC is double tc ? Math.Clamp(tc, 0, 150) : null;
        return new StorageHealthInfo(health, temperature, hours, written, warning, "NVMe SMART");
    }

    internal static StorageHealthInfo? ParseAtaSmart(ReadOnlySpan<byte> data)
    {
        // A full SMART READ DATA block is 512 bytes, but tolerate truncated/damaged payloads that still
        // carry the 2-byte revision header plus complete attribute entries instead of reading past the span.
        if (data.Length < 2) return null;
        // Revision bytes are usually 0x00 0x01 or 0x01 0x00; reject all-zero/blank payloads.
        if (data[0] == 0 && data[1] == 0) return null;
        bool anyAttribute = false;
        double? health = null;
        double? temperature = null;
        long? hours = null;
        long? written = null;
        bool warning = false;
        for (int i = 0; i < 30; i++)
        {
            int offset = 2 + i * 12;
            if (offset + 12 > data.Length) break; // stop at the last complete attribute entry
            byte id = data[offset];
            if (id == 0) continue;
            anyAttribute = true;
            byte value = data[offset + 3];
            ulong raw = 0;
            for (int b = 0; b < 6; b++) raw |= (ulong)data[offset + 5 + b] << (8 * b);
            // Normalized value is a single byte; clamp explicitly so health always stays within 0..100.
            if (id == 231) health = Math.Clamp((int)value, 0, 100);          // SSD Life Left
            else if (id == 233 && health is null) health = Math.Clamp((int)value, 0, 100); // Media Wearout
            else if (id == 202 && health is null) health = Math.Clamp(100 - (int)value, 0, 100); // Percent Lifetime Used
            if (id == 194)
            {
                int rawTemp = (int)(raw & 0xFFFF);
                if (rawTemp is < 1 or > 150) rawTemp = (int)(raw & 0xFF);
                if (rawTemp is >= 1 and <= 150) temperature = rawTemp;
            }
            if (id == 9 && raw > 0) hours = (long)Math.Min(raw, long.MaxValue);
            if (id == 241 && raw > 0) written = ClampBytes(raw, 512UL);
            if (id is 5 or 197 or 198 && raw > 0) warning = true;
            if ((id == 231 || id == 233) && value <= 10) warning = true;
        }
        if (!anyAttribute) return null;
        return new StorageHealthInfo(health, temperature, hours, written, warning, "ATA SMART");
    }

    static ulong ReadLow64(ReadOnlySpan<byte> data, int offset)
    {
        if (offset + 8 > data.Length) return 0;
        ulong value = 0;
        for (int i = 0; i < 8; i++) value |= (ulong)data[offset + i] << (8 * i);
        return value;
    }

    static long ClampBytes(ulong units, ulong unitBytes)
    {
        if (units > (ulong)long.MaxValue / unitBytes) return long.MaxValue;
        return (long)(units * unitBytes);
    }
}
