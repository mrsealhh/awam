using System;
using System.Collections.Generic;
using System.Security;
using Microsoft.Win32;

namespace Awam.App;

public enum TaskManagerReplacementState
{
    Unsupported,
    Disabled,
    Enabled,
    Conflict,
}

public sealed record TaskManagerReplacementStatus(TaskManagerReplacementState State, string Detail);

/// <summary>
/// Optional replacement for the built-in Windows Task Manager via the documented IFEO taskmgr.exe
/// Debugger hook. Awam preserves third-party configuration, only removes the exact Debugger value it wrote,
/// and never changes key ACLs. Changing HKLM requires the process to be running as administrator.
/// </summary>
public static class TaskManagerReplacement
{
    internal const string IfeoKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe";
    public const string LaunchArgument = "--task-manager";

    public static bool IsSupported => OperatingSystem.IsWindows();

    public static string CommandFor(string executablePath) =>
        "\"" + executablePath.Trim().Trim('"') + "\" " + LaunchArgument;

    public static string ExpectedCommand => CommandFor(Environment.ProcessPath ?? "Awam.exe");

    public static TaskManagerReplacementStatus Query()
    {
        if (!IsSupported) return new(TaskManagerReplacementState.Unsupported, Loc.T("仅 Windows 支持替换系统任务管理器。"));
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(IfeoKeyPath, writable: false);
            if (key is null)
                return DisabledDetail();
            return ClassifyKey(key, ExpectedCommand);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return new(TaskManagerReplacementState.Conflict, Loc.F("读取系统任务管理器配置失败：{0}", ex.Message));
        }
    }

    public static string? Enable()
    {
        if (!IsSupported) return Loc.T("仅 Windows 支持替换系统任务管理器。");
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(IfeoKeyPath, writable: true);
            if (key is null) return Loc.T("无法打开系统任务管理器配置项。");
            var status = ClassifyKey(key, ExpectedCommand);
            if (status.State == TaskManagerReplacementState.Enabled) return null;
            if (status.State == TaskManagerReplacementState.Conflict)
                return Loc.T("检测到 taskmgr.exe 已由其他程序配置，为避免覆盖 Awam 未启用替换。请先恢复原配置。");
            key.SetValue("Debugger", ExpectedCommand, RegistryValueKind.String);
            if (!string.Equals(key.GetValue("Debugger") as string, ExpectedCommand, StringComparison.OrdinalIgnoreCase))
                return Loc.T("写入任务管理器配置后校验失败。");
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return Loc.T("需要管理员权限：请以管理员身份运行 Awam 后再启用替换。");
        }
        catch (SecurityException)
        {
            return Loc.T("需要管理员权限：请以管理员身份运行 Awam 后再启用替换。");
        }
        catch (Exception ex)
        {
            return Loc.F("启用系统任务管理器替换失败：{0}", ex.Message);
        }
    }

    public static string? Disable()
    {
        if (!IsSupported) return Loc.T("仅 Windows 支持替换系统任务管理器。");
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(IfeoKeyPath, writable: true);
            if (key is null) return null;
            var status = ClassifyKey(key, ExpectedCommand);
            if (status.State == TaskManagerReplacementState.Disabled) return null;
            if (status.State != TaskManagerReplacementState.Enabled)
                return Loc.T("当前 taskmgr.exe 入口不是由 Awam 配置，未做修改。");
            key.DeleteValue("Debugger", throwOnMissingValue: false);
            if (string.Equals(key.GetValue("Debugger") as string, ExpectedCommand, StringComparison.OrdinalIgnoreCase))
                return Loc.T("恢复 Windows 任务管理器后校验失败。");
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return Loc.T("需要管理员权限：请以管理员身份运行 Awam 后再恢复系统任务管理器。");
        }
        catch (SecurityException)
        {
            return Loc.T("需要管理员权限：请以管理员身份运行 Awam 后再恢复系统任务管理器。");
        }
        catch (Exception ex)
        {
            return Loc.F("恢复系统任务管理器失败：{0}", ex.Message);
        }
    }

    static TaskManagerReplacementStatus DisabledDetail() =>
        new(TaskManagerReplacementState.Disabled, Loc.T("当前使用 Windows 自带任务管理器。启用后 Ctrl+Shift+Esc、任务栏菜单和 taskmgr.exe 都会打开 Awam（需要管理员权限）。"));

    static TaskManagerReplacementStatus ClassifyKey(RegistryKey key, string expected)
    {
        bool hasDebugger = false;
        bool debuggerIsString = true;
        string? debugger = null;
        bool hasUseFilter = false;
        foreach (string name in key.GetValueNames())
        {
            if (string.Equals(name, "Debugger", StringComparison.OrdinalIgnoreCase))
            {
                hasDebugger = true;
                object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value is string text) debugger = text;
                else debuggerIsString = false;
            }
            else if (string.Equals(name, "UseFilter", StringComparison.OrdinalIgnoreCase))
            {
                hasUseFilter = true;
            }
        }
        return ClassifyValues(true, hasDebugger, debugger, debuggerIsString, hasUseFilter, key.SubKeyCount, expected);
    }

    internal static TaskManagerReplacementStatus ClassifyValues(
        bool keyExists, bool hasDebugger, string? debuggerValue, bool debuggerIsString,
        bool hasUseFilter, int subKeyCount, string expected)
    {
        if (!keyExists || (!hasDebugger && !hasUseFilter && subKeyCount == 0))
        {
            return new TaskManagerReplacementStatus(TaskManagerReplacementState.Disabled,
                Loc.T("当前使用 Windows 自带任务管理器。启用后 Ctrl+Shift+Esc、任务栏菜单和 taskmgr.exe 都会打开 Awam（需要管理员权限）。"));
        }
        if (debuggerIsString && hasDebugger &&
            string.Equals(debuggerValue?.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase) &&
            !hasUseFilter && subKeyCount == 0)
        {
            return new TaskManagerReplacementStatus(TaskManagerReplacementState.Enabled,
                Loc.T("已由 Awam 替换系统任务管理器：按 Ctrl+Shift+Esc、任务栏“任务管理器”或运行 taskmgr.exe 都会打开 Awam。"));
        }
        var parts = new List<string>(3);
        if (hasDebugger)
            parts.Add(debuggerIsString
                ? Loc.F("Debugger={0}（并非 Awam 当前配置）", string.IsNullOrEmpty(debuggerValue) ? Loc.T("空值") : debuggerValue)
                : Loc.T("Debugger 为非文本值"));
        if (hasUseFilter) parts.Add("UseFilter");
        if (subKeyCount > 0) parts.Add(Loc.F("{0} 个子项", subKeyCount));
        return new TaskManagerReplacementStatus(TaskManagerReplacementState.Conflict,
            Loc.F("检测到 taskmgr.exe 已被其他程序配置（{0}），Awam 未修改该入口。", string.Join("、", parts)));
    }
}
