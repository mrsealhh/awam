using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Awam.Core;

/// <summary>One registry Run startup entry. Actions modify the user's own registry hives; HKLM needs elevation.</summary>
public sealed record StartupItem(
    string Name,
    string Command,
    string Location,
    string Scope,
    bool Enabled,
    RegistryHive Hive,
    RegistryView View,
    string RunSubKey,
    string ApprovedSubKey);

public static class StartupCatalog
{
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static StartupItem[] Load(out string? error)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Startup(out error);
        error = null;
        var items = new List<StartupItem>(32);
        try
        {
            ReadHive(RegistryHive.CurrentUser, RegistryView.Registry64, Localizer.T("当前用户"), items);
            ReadHive(RegistryHive.LocalMachine, RegistryView.Registry64, Localizer.T("所有用户"), items);
            ReadHive(RegistryHive.LocalMachine, RegistryView.Registry32, Localizer.T("所有用户 (32 位)"), items);
            items.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        return items.ToArray();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void ReadHive(RegistryHive hive, RegistryView view, string scope, List<StartupItem> items)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var runKey = baseKey.OpenSubKey(RunPath);
        if (runKey is null) return;
        using var approvedKey = baseKey.OpenSubKey(ApprovedPath);
        foreach (string valueName in runKey.GetValueNames())
        {
            if (string.IsNullOrWhiteSpace(valueName)) continue;
            string command = runKey.GetValue(valueName) as string ?? "";
            bool enabled = true;
            if (approvedKey?.GetValue(valueName) is byte[] state && state.Length > 0)
                enabled = (state[0] & 1) == 0;
            string location = (hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM") + @"\...\Run" + (view == RegistryView.Registry32 ? Localizer.T(" (32 位)") : "");
            items.Add(new StartupItem(valueName, command, location, scope, enabled, hive, view, RunPath, ApprovedPath));
        }
    }

    /// <summary>Enables/disables a Run entry by writing Explorer's StartupApproved binary state. Null = success.</summary>
    public static string? SetEnabled(StartupItem item, bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(item.Hive, item.View);
            using var key = baseKey.CreateSubKey(item.ApprovedSubKey, writable: true);
            if (key is null) return Localizer.T("无法打开启动项审批注册表键。");
            var state = new byte[12];
            state[0] = enabled ? (byte)0x02 : (byte)0x03;
            key.SetValue(item.Name, state, RegistryValueKind.Binary);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return item.Hive == RegistryHive.LocalMachine ? Localizer.T("修改所有用户的启动项需要管理员权限。") : Localizer.T("没有权限修改此启动项。");
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Deletes a Run entry and its StartupApproved state. Null = success.</summary>
    public static string? Delete(StartupItem item)
    {
        if (!OperatingSystem.IsWindows()) return MacCatalogs.Unsupported;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(item.Hive, item.View);
            using var runKey = baseKey.OpenSubKey(item.RunSubKey, writable: true);
            if (runKey is null) return Localizer.T("启动项已不存在。");
            runKey.DeleteValue(item.Name, throwOnMissingValue: false);
            using var approved = baseKey.OpenSubKey(item.ApprovedSubKey, writable: true);
            approved?.DeleteValue(item.Name, throwOnMissingValue: false);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return item.Hive == RegistryHive.LocalMachine ? Localizer.T("删除所有用户的启动项需要管理员权限。") : Localizer.T("没有权限删除此启动项。");
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
