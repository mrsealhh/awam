using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V022ProcessActionsTests
{
    const int MissingPid = 0x7FFFFFFC;

    [Fact]
    public void SuspensionSupport_MatchesOperatingSystem()
    {
        Assert.Equal(OperatingSystem.IsWindows(), ProcessActions.IsSuspensionSupported);
    }

    [Fact]
    public void InvalidProtectedAndMissingTargets_ReturnErrors()
    {
        int[] refusedPids = [-1, 0, Environment.ProcessId, 4];
        foreach (int pid in refusedPids)
        {
            Assert.NotNull(ProcessActions.SetSuspended(pid, true));
            Assert.NotNull(ProcessActions.SetSuspended(pid, false));
            Assert.NotNull(ProcessActions.ApplyWindowAction(pid, ProcessWindowAction.BringToFront));
            Assert.NotNull(ProcessActions.ApplyWindowAction(pid, ProcessWindowAction.Close));
        }

        Assert.NotNull(ProcessActions.SetSuspended(MissingPid, true));
        Assert.NotNull(ProcessActions.SetSuspended(MissingPid, false));
        Assert.NotNull(ProcessActions.ApplyWindowAction(MissingPid, ProcessWindowAction.Restore));
        Assert.NotNull(ProcessActions.ApplyWindowAction(MissingPid, (ProcessWindowAction)999));
    }

    [Fact]
    public void WindowOwnerQueries_ReturnConsistentState()
    {
        bool foregroundOk = ProcessActions.TryGetForegroundWindowOwner(out int foregroundPid, out string? foregroundTitle);
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(foregroundOk);
            Assert.Equal(0, foregroundPid);
            Assert.Null(foregroundTitle);
            Assert.False(ProcessActions.TryGetWindowUnderCursorOwner(out int nonWindowsPid, out string? nonWindowsTitle));
            Assert.Equal(0, nonWindowsPid);
            Assert.Null(nonWindowsTitle);
            return;
        }

        if (foregroundOk)
        {
            Assert.True(foregroundPid > 0);
            if (foregroundTitle is not null) Assert.False(string.IsNullOrWhiteSpace(foregroundTitle));
        }
        else
        {
            Assert.Equal(0, foregroundPid);
            Assert.Null(foregroundTitle);
        }

        bool cursorOk = ProcessActions.TryGetWindowUnderCursorOwner(out int cursorPid, out string? cursorTitle);
        if (cursorOk)
        {
            Assert.True(cursorPid > 0);
            if (cursorTitle is not null) Assert.False(string.IsNullOrWhiteSpace(cursorTitle));
        }
        else
        {
            Assert.Equal(0, cursorPid);
            Assert.Null(cursorTitle);
        }
    }

    [Fact]
    public void SuspendAndResume_ChildProcess_OnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        using Process child = StartIdleChild();
        try
        {
            int pid = child.Id;
            Assert.False(child.HasExited);
            long creation = GetCreationTime100ns(pid);
            long wrongCreation = creation + TimeSpan.TicksPerSecond * 5;

            Assert.NotNull(ProcessActions.SetSuspended(pid, true, wrongCreation));
            Assert.False(child.HasExited);

            Assert.Null(ProcessActions.SetSuspended(pid, true, creation));
            Assert.False(child.HasExited);
            Assert.Null(ProcessActions.SetSuspended(pid, false, creation));
            Assert.False(child.HasExited);

            Assert.Null(ProcessActions.SetSuspended(pid, true));
            Assert.Null(ProcessActions.SetSuspended(pid, false));
            Assert.False(child.HasExited);

            Assert.NotNull(ProcessActions.ApplyWindowAction(pid, ProcessWindowAction.Restore, wrongCreation));
            Assert.NotNull(ProcessActions.ApplyWindowAction(pid, ProcessWindowAction.Restore, creation));
            Assert.False(child.HasExited);
        }
        finally
        {
            KillQuietly(child);
        }
    }

    [Fact]
    public void ActionStrings_HaveAllSevenLanguageTranslations()
    {
        string[] keys =
        [
            "仅 Windows 支持暂停或恢复进程。",
            "该进程受保护，不能暂停或恢复。",
            "拒绝访问：暂停或恢复此进程可能需要管理员权限。",
            "当前系统不支持暂停或恢复进程。",
            "暂停或恢复进程失败（NTSTATUS 0x{0:X8}）。",
            "仅 Windows 支持窗口操作。",
            "该进程受保护，不能执行窗口操作。",
            "拒绝访问：执行窗口操作可能需要管理员权限。",
            "不支持的窗口操作。",
            "未找到进程 {0} 的可见窗口。",
            "无法将进程 {0} 的窗口切换到前台。",
            "无法向进程 {0} 的窗口发送关闭请求：{1}",
        ];
        AppLanguage[] languages =
        [
            AppLanguage.English,
            AppLanguage.Korean,
            AppLanguage.TraditionalChinese,
            AppLanguage.Japanese,
            AppLanguage.German,
            AppLanguage.Spanish,
        ];
        foreach (string key in keys)
        {
            foreach (AppLanguage language in languages)
            {
                string translated = Localizer.Translate(language, key);
                Assert.False(string.IsNullOrWhiteSpace(translated), key + " / " + language);
                Assert.NotEqual(key, translated);
            }
        }
    }

    static Process StartIdleChild()
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "ping.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("-n");
        startInfo.ArgumentList.Add("30");
        startInfo.ArgumentList.Add("127.0.0.1");
        var process = Process.Start(startInfo);
        Assert.NotNull(process);
        return process!;
    }

    static long GetCreationTime100ns(int pid)
    {
        nint handle = Native.OpenProcess(Native.ProcessQueryLimitedInformation, false, pid);
        Assert.True(handle != 0);
        try
        {
            Assert.True(Native.GetProcessTimes(handle, out long creation, out _, out _, out _));
            return creation;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }

    static void KillQuietly(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                _ = process.WaitForExit(3000);
            }
        }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
    }
}
