using System;
using System.Globalization;
using System.IO;
using System.Text;
using Awam.Core;

namespace Awam.App;

/// <summary>Builds a plain-text diagnostic bundle for bug reports/performance comparisons. No system data leaves the machine unless the user saves it.</summary>
public static class DiagnosticsReport
{
    public static string Build(AwamStore store)
    {
        var inv = CultureInfo.InvariantCulture;
        var snap = store.Snapshot.Peek();
        var hw = store.Hardware;
        var sb = new StringBuilder(2048);
        sb.AppendLine("Awam (Awa Task Manager) diagnostics");
        sb.Append("generated_utc=").AppendLine(DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", inv));
        sb.Append("version=").AppendLine(AwamStore.AppVersion);
        sb.Append("ui_language=").AppendLine(store.Language.ToString());
        sb.Append("data_source=").AppendLine(store.IsDemo.Peek() ? "demo (synthetic snapshots, never persisted)" : OperatingSystem.IsMacOS() ? "live (macOS Mach / libproc)" : OperatingSystem.IsLinux() ? "live (Linux /proc)" : "live (Windows native sampler)");
        sb.Append("theme=").AppendLine(store.IsLight.Peek() ? "light" : "dark");
        sb.Append("ui_font_scale=").AppendLine(store.FontScale.Peek().ToString("0.##", inv));
        sb.Append("sampling_interval_ms=").AppendLine(store.IntervalMs.Peek().ToString(inv));
        sb.Append("paused=").AppendLine(store.Paused.Peek() ? "true" : "false");
        sb.AppendLine();
        sb.AppendLine("[hardware]");
        sb.Append("cpu=").AppendLine(hw.CpuName);
        sb.Append("cpu_cores_physical_logical=").Append(hw.PhysicalCores.ToString(inv)).Append('/').AppendLine(hw.LogicalCores.ToString(inv));
        sb.Append("cpu_base_mhz=").AppendLine(hw.CpuBaseMHz.ToString("0", inv));
        sb.Append("memory_total_bytes=").AppendLine(hw.MemoryTotalBytes.ToString(inv));
        sb.Append("memory_type=").AppendLine(hw.MemoryTypeName);
        sb.Append("memory_speed_mts=").AppendLine(hw.MemorySpeedMTs.ToString(inv));
        sb.Append("memory_slots_used_total=").Append(hw.MemorySlotsUsed.ToString(inv)).Append('/').AppendLine(hw.MemorySlotsTotal.ToString(inv));
        sb.Append("memory_form_factor=").AppendLine(hw.MemoryFormFactor);
        sb.Append("gpu=").AppendLine(hw.GpuName);
        sb.Append("gpu_memory_bytes=").AppendLine(hw.GpuMemoryBytes.ToString(inv));
        sb.Append("gpu_adapters=").AppendLine(hw.Gpus.Length.ToString(inv));
        for (int i = 0; i < hw.Gpus.Length; i++)
        {
            var gpu = hw.Gpus[i];
            sb.Append("gpu_").Append(i.ToString(inv)).Append('=').Append(gpu.Name).Append(" | ").Append(gpu.IsDiscrete ? "discrete" : "integrated").Append(" | ").AppendLine(gpu.MemoryBytes.ToString(inv));
        }
        sb.Append("os=").Append(hw.OsName).Append(' ').AppendLine(hw.OsVersion);
        sb.Append("architecture=").AppendLine(hw.Architecture);
        sb.Append("administrator=").AppendLine(hw.IsAdministrator ? "true" : "false");
        sb.Append("disks=").AppendLine(hw.Disks.Length.ToString(inv));
        sb.Append("network_adapters=").AppendLine(hw.Adapters.Length.ToString(inv));
        sb.AppendLine();
        sb.AppendLine("[last_snapshot]");
        if (snap.IsEmpty)
        {
            sb.AppendLine("empty=true");
        }
        else
        {
            sb.Append("timestamp=").AppendLine(snap.Timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", inv));
            sb.Append("sequence=").AppendLine(snap.Sequence.ToString(inv));
            sb.Append("processes=").AppendLine(snap.TotalProcesses.ToString(inv));
            sb.Append("threads=").AppendLine(snap.TotalThreads.ToString(inv));
            sb.Append("handles=").AppendLine(snap.TotalHandles.ToString(inv));
            sb.Append("cpu_percent=").AppendLine(snap.CpuPercent.ToString("0.###", inv));
            sb.Append("memory_percent=").AppendLine(snap.MemoryPercent.ToString("0.###", inv));
            sb.Append("disk_read_bytes_per_sec=").AppendLine(snap.DiskReadBytesPerSec.ToString("0.#", inv));
            sb.Append("disk_write_bytes_per_sec=").AppendLine(snap.DiskWriteBytesPerSec.ToString("0.#", inv));
            sb.Append("disk_active_percent=").AppendLine(snap.DiskActivePercent.ToString("0.##", inv));
            sb.Append("net_recv_bytes_per_sec=").AppendLine(snap.NetRecvBytesPerSec.ToString("0.#", inv));
            sb.Append("net_send_bytes_per_sec=").AppendLine(snap.NetSendBytesPerSec.ToString("0.#", inv));
            sb.Append("gpu_percent=").AppendLine(snap.GpuPercent.ToString("0.##", inv));
            sb.Append("gpu_available=").AppendLine(snap.GpuAvailable ? "true" : "false");
            sb.Append("gpu_dedicated_bytes=").AppendLine(snap.GpuDedicatedBytes.ToString(inv));
            sb.Append("gpu_shared_bytes=").AppendLine(snap.GpuSharedBytes.ToString(inv));
            sb.Append("last_sample_ms=").AppendLine(snap.SampleDurationMs.ToString("0.###", inv));
            int gpuProcesses = 0;
            for (int i = 0; i < snap.Processes.Length; i++) if (snap.Processes[i].GpuPercent > 0) gpuProcesses++;
            sb.Append("processes_with_gpu_activity=").AppendLine(gpuProcesses.ToString(inv));
            if (!string.IsNullOrEmpty(snap.Warning)) sb.Append("warning=").AppendLine(snap.Warning);
        }
        sb.AppendLine();
        sb.AppendLine("[sampler_profile_last_frame]");
        var windowsSampler = store.Engine.Sampler switch
        {
            WindowsSystemSampler direct => direct,
            DeferredSystemSampler deferred => deferred.InnerSampler as WindowsSystemSampler,
            _ => null,
        };
        if (windowsSampler is not null)
        {
            var p = windowsSampler.LastProfile;
            sb.Append("total_ms=").AppendLine(p.TotalMs.ToString("0.###", inv));
            sb.Append("memory_ms=").AppendLine(p.MemoryMs.ToString("0.###", inv));
            sb.Append("cpu_ms=").AppendLine(p.CpuMs.ToString("0.###", inv));
            sb.Append("pdh_ms=").AppendLine(p.PdhMs.ToString("0.###", inv));
            sb.Append("processes_ms=").AppendLine(p.ProcessesMs.ToString("0.###", inv));
            sb.Append("ntquery_ms=").AppendLine(p.NtQueryMs.ToString("0.###", inv));
            sb.Append("window_enum_ms=").AppendLine(p.WindowEnumMs.ToString("0.###", inv));
            sb.Append("parse_loop_ms=").AppendLine(p.ParseLoopMs.ToString("0.###", inv));
            sb.Append("pdh_available=").AppendLine(windowsSampler.PdhAvailable ? "true" : "false");
        }
        else
        {
            sb.AppendLine("sampler=" + store.Engine.Sampler.Name + " (no native profile)");
        }
        sb.AppendLine();
        sb.AppendLine("[history]");
        sb.Append("points_in_memory=").AppendLine(store.History.Count.ToString(inv));
        sb.Append("capacity=").AppendLine(store.History.Capacity.ToString(inv));
        sb.Append("estimated_buffer_bytes=").AppendLine(store.History.EstimatedBytes.ToString(inv));
        sb.Append("persistence_enabled=").AppendLine(store.HistoryPersistenceEnabled ? "true" : "false");
        sb.Append("persistence_journal_configured=").AppendLine(store.Journal is not null ? "true" : "false");
        if (store.Journal is { } journal)
        {
            sb.Append("journal_directory=").AppendLine(journal.DirectoryPath);
            sb.Append("journal_retention_days=").AppendLine(journal.Retention.TotalDays.ToString("0.#", inv));
            sb.Append("journal_flush_batch=").AppendLine(journal.FlushBatchSize.ToString(inv));
            sb.Append("journal_loaded_count_last_start=").AppendLine(journal.LoadedCount.ToString(inv));
            sb.Append("journal_pending=").AppendLine(journal.PendingCount.ToString(inv));
            sb.Append("journal_last_error=").AppendLine(journal.LastError ?? string.Empty);
        }
        sb.AppendLine();
        sb.AppendLine("[update]");
        var update = store.AvailableUpdate.Peek();
        sb.Append("available=").AppendLine(update is not null ? "true" : "false");
        sb.Append("available_tag=").AppendLine(update?.Tag ?? string.Empty);
        sb.Append("status=").AppendLine(store.UpdateStatus.Peek() ?? string.Empty);
        sb.Append("error=").AppendLine(store.UpdateError.Peek() ?? string.Empty);
        sb.Append("security_note=").AppendLine(store.UpdateSecurityNote.Peek() ?? string.Empty);
        sb.Append("checking=").AppendLine(store.UpdateChecking.Peek() ? "true" : "false");
        sb.Append("downloading=").AppendLine(store.UpdateDownloading.Peek() ? "true" : "false");
        sb.Append("auto_update=").AppendLine(store.UpdateAutoUpdate.Peek() ? "true" : "false");
        sb.Append("allow_prerelease=").AppendLine(store.UpdateAllowPrerelease.Peek() ? "true" : "false");
        string? downloadPath = store.UpdateDownloadPath.Peek();
        bool downloadExists = false;
        string downloadReadOnly = "unknown";
        if (!string.IsNullOrWhiteSpace(downloadPath))
        {
            try
            {
                var file = new FileInfo(downloadPath);
                downloadExists = file.Exists;
                if (downloadExists) downloadReadOnly = file.IsReadOnly ? "true" : "false";
            }
            catch
            {
                downloadExists = false;
                downloadReadOnly = "unknown";
            }
        }
        sb.Append("download_path=").AppendLine(downloadPath ?? string.Empty);
        sb.Append("download_path_exists=").AppendLine(downloadExists ? "true" : "false");
        sb.Append("download_path_readonly=").AppendLine(downloadReadOnly);
        sb.AppendLine();
        sb.AppendLine("[memory_and_leaks]");
        sb.AppendLine("process_memory_column=private_working_set (summable, excludes shared pages)");
        sb.AppendLine("process_commit_metric=private_commit_bytes (提交内存)");
        var leaks = store.LeakFindings;
        sb.Append("suspected_leaks=").AppendLine(leaks.Length.ToString(inv));
        for (int i = 0; i < leaks.Length; i++)
            sb.Append("leak_").Append(i).Append('=').Append(leaks[i].Kind).Append(' ').Append(leaks[i].Name)
                .Append(" pid=").Append(leaks[i].Pid).Append(" growth=").Append(leaks[i].Growth)
                .Append(" span_min=").Append(leaks[i].ObservedMinutes.ToString("0.#", inv))
                .AppendLine(leaks[i].Simulated ? " simulated=true" : "");
        sb.AppendLine();
        sb.AppendLine("[recent_errors]");
        string recentErrors = ErrorLog.FormatRecent(20);
        sb.AppendLine(recentErrors.Length > 0 ? recentErrors : "none");
        sb.AppendLine();
        AppendLogSection(sb);
        sb.AppendLine();
        sb.AppendLine("[notes]");
        sb.AppendLine("All counters are collected locally. Saving this file only writes the path you choose in the native save dialog.");
        return sb.ToString();
    }

    static void AppendLogSection(StringBuilder sb)
    {
        sb.AppendLine("[logs]");
        sb.Append("log_directory=").AppendLine(ErrorLog.StorageDirectory);
        sb.Append("error_log=").AppendLine(ErrorLog.LogFilePath);
        sb.Append("win32_log=").AppendLine(ErrorLog.Win32LogFilePath);
        string errors = ReadTail(ErrorLog.LogFilePath, 16000);
        string win32 = ReadTail(ErrorLog.Win32LogFilePath, 12000);
        sb.Append("error_log_exists=").AppendLine(errors.Length > 0 ? "true" : "false");
        sb.Append("win32_log_exists=").AppendLine(win32.Length > 0 ? "true" : "false");
        sb.AppendLine();
        sb.AppendLine("[error_log_contents]");
        sb.AppendLine(errors.Length > 0 ? errors : "none");
        sb.AppendLine();
        sb.AppendLine("[win32_window_errors]");
        sb.AppendLine(win32.Length > 0 ? win32 : "none");
    }

    static string ReadTail(string path, int maxChars)
    {
        try
        {
            if (!File.Exists(path)) return string.Empty;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            int bytes = (int)Math.Min(length, maxChars * 4L);
            stream.Seek(-bytes, SeekOrigin.End);
            var buffer = new byte[bytes];
            int read = stream.Read(buffer, 0, bytes);
            string text = Encoding.UTF8.GetString(buffer, 0, read).Trim();
            return text.Length <= maxChars ? text : text[^maxChars..];
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// UI-less capture for field failures (including a window that cannot open): writes a self-contained text
    /// bundle with version/OS info, log locations and raw error logs, and prints the path for attaching to an issue.
    /// </summary>
    public static int WriteBundle(string? outputPath = null)
    {
        try
        {
            string path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine(ErrorLog.StorageDirectory, "awam-diagnostics.txt")
                : Path.GetFullPath(outputPath);
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(4096);
            sb.AppendLine("Awam (Awa Task Manager) diagnostics bundle (CLI capture)");
            sb.Append("generated_utc=").AppendLine(DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", inv));
            sb.Append("version=").AppendLine(AwamStore.AppVersion);
            sb.Append("os=").AppendLine(System.Runtime.InteropServices.RuntimeInformation.OSDescription);
            sb.Append("os_architecture=").AppendLine(System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString());
            sb.Append("process_architecture=").AppendLine(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString());
            sb.Append("framework=").AppendLine(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
            sb.Append("base_directory=").AppendLine(AppContext.BaseDirectory);
            sb.Append("preferences_file=").AppendLine(UserPreferences.DefaultPath());
            sb.AppendLine();
            AppendLogSection(sb);
            sb.AppendLine();
            sb.AppendLine("[notes]");
            sb.AppendLine("Attach this file (and the logs folder if available) to the issue report. No network upload is performed by Awam.");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Console.WriteLine("Diagnostics exported: " + path);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Diagnostics export failed: " + ex.Message);
            return 1;
        }
    }
}
