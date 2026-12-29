using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Awam.Core;

/// <summary>Static presentation catalog for executable names. No per-sample string lookups beyond the initial resolve.</summary>
public static class ProcessCatalog
{
    internal const int MaxCacheEntries = 512;
    static readonly ConcurrentDictionary<string, ProcessMetadata> s_cache = new(StringComparer.OrdinalIgnoreCase);
    internal static int CachedCount => s_cache.Count;

    static readonly Dictionary<string, (string Friendly, string Description)> s_known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["explorer"] = ("Windows 资源管理器", "Windows 文件资源管理器"),
        ["System"] = ("系统", "Windows 内核与驱动程序"),
        ["Idle"] = ("系统空闲进程", "未占用的处理器时间"),
        ["Registry"] = ("注册表", "注册表内存映射"),
        ["MemCompression"] = ("内存压缩", "压缩不活跃的内存页"),
        ["Secure System"] = ("安全系统", "基于虚拟化的安全"),
        ["smss"] = ("Windows 会话管理器", "Windows 会话管理器"),
        ["csrss"] = ("客户端服务器运行时", "Windows 客户端/服务器子系统"),
        ["wininit"] = ("Windows 启动应用程序", "Windows 启动初始化"),
        ["winlogon"] = ("Windows 登录应用程序", "Windows 登录与锁屏"),
        ["services"] = ("服务控制管理器", "Windows 服务控制管理器"),
        ["lsass"] = ("本地安全机构进程", "本地安全策略与身份验证"),
        ["dwm"] = ("桌面窗口管理器", "桌面合成与视觉效果"),
        ["fontdrvhost"] = ("字体驱动程序主机", "字体驱动用户模式主机"),
        ["SearchHost"] = ("搜索", "Windows 搜索界面"),
        ["StartMenuExperienceHost"] = ("开始", "Windows 开始菜单"),
        ["ShellExperienceHost"] = ("Shell 体验主机", "Windows Shell 体验"),
        ["RuntimeBroker"] = ("运行时代理", "WinRT 权限中介"),
        ["svchost"] = ("服务主机", "Windows 服务宿主进程"),
        ["taskhostw"] = ("任务宿主", "Windows 任务宿主"),
        ["sihost"] = ("Shell 基础结构主机", "Shell 基础结构主机"),
        ["ctfmon"] = ("CTF 加载程序", "输入法与文本服务"),
        ["ApplicationFrameHost"] = ("应用程序框架主机", "UWP 应用窗口宿主"),
        ["MsMpEng"] = ("Microsoft Defender 防病毒", "Microsoft Defender 反恶意软件服务"),
        ["SecurityHealthService"] = ("Windows 安全中心服务", "Windows 安全运行状况"),
        ["chrome"] = ("Google Chrome", "Google Chrome 浏览器"),
        ["msedge"] = ("Microsoft Edge", "Microsoft Edge 浏览器"),
        ["firefox"] = ("Mozilla Firefox", "Mozilla Firefox 浏览器"),
        ["Code"] = ("Visual Studio Code", "轻量级代码编辑器"),
        ["devenv"] = ("Visual Studio", "Microsoft Visual Studio"),
        ["WindowsTerminal"] = ("Windows Terminal", "Windows 终端"),
        ["pwsh"] = ("PowerShell 7", "跨平台 PowerShell"),
        ["powershell"] = ("Windows PowerShell", "Windows PowerShell"),
        ["cmd"] = ("命令提示符", "Windows 命令处理器"),
        ["dotnet"] = ("dotnet", ".NET 主机"),
        ["node"] = ("Node.js JavaScript 运行时", "Node.js 运行时"),
        ["java"] = ("Java 虚拟机", "Java 运行时"),
        ["javaw"] = ("Java 虚拟机", "Java 运行时"),
        ["idea64"] = ("IntelliJ IDEA", "JetBrains IntelliJ IDEA"),
        ["msbuild"] = ("MSBuild", "Microsoft 生成引擎"),
        ["VBCSCompiler"] = ("Roslyn 编译器服务器", ".NET 编译器平台"),
        ["ms-teams"] = ("Microsoft Teams", "Microsoft Teams 协作工具"),
        ["Teams"] = ("Microsoft Teams", "Microsoft Teams 协作工具"),
        ["WeChat"] = ("微信", "微信桌面客户端"),
        ["Weixin"] = ("微信", "微信桌面客户端"),
        ["QQ"] = ("QQ", "腾讯 QQ"),
        ["DingTalk"] = ("钉钉", "钉钉协作客户端"),
        ["feishu"] = ("飞书", "飞书协作客户端"),
        ["Spotify"] = ("Spotify", "Spotify 音乐"),
        ["steam"] = ("Steam", "Steam 游戏平台"),
        ["Docker Desktop"] = ("Docker Desktop", "Docker 桌面端"),
        ["docker"] = ("Docker", "容器运行时"),
        ["com.docker.backend"] = ("Docker Backend", "Docker 后端服务"),
        ["wslservice"] = ("WSL 服务", "Windows Subsystem for Linux"),
        ["vmmemWSL"] = ("WSL 虚拟机", "WSL 内存与虚拟机工作负载"),
        ["Everything"] = ("Everything", "文件搜索工具"),
        ["notepad"] = ("记事本", "Windows 记事本"),
        ["mspaint"] = ("画图", "Windows 画图"),
        ["Taskmgr"] = ("任务管理器", "Windows 任务管理器"),
        ["Awam"] = ("Awam", "Awa Task Manager · 基于 AwAUI 的现代 Windows 任务管理器"),
        ["updater"] = ("更新程序", "后台更新进程"),
        ["conhost"] = ("控制台窗口主机", "控制台窗口宿主"),
        ["OpenConsole"] = ("OpenConsole", "Windows 控制台宿主"),
        ["AggregatorHost"] = ("聚合器主机", "诊断数据聚合"),
        ["Widgets"] = ("小组件", "Windows 小组件"),
        ["msedgewebview2"] = ("Microsoft Edge WebView2", "WebView2 运行时"),
    };

    public static ProcessMetadata Get(string name)
    {
        if (string.IsNullOrEmpty(name)) name = "unknown";
        return s_cache.GetOrAdd(name, static key =>
        {
            // Bound the name metadata cache only on misses: normal machines have a few hundred distinct image
            // names, while long-running sessions with lots of short-lived executables must not grow unbounded.
            // Keeping Count off the hit path matters because demo seeding hits this lookup ~850k times per store.
            if (s_cache.Count >= MaxCacheEntries) s_cache.Clear();
            string display = key;
            bool isExe = key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            if (isExe) display = key[..^4];
            if (!s_known.TryGetValue(display, out var info))
            {
                info = (display, isExe ? "后台进程" : "系统进程");
            }
            string friendly = Localizer.T(info.Item1);
            string description = Localizer.T(info.Item2);
            int hash = 0;
            for (int i = 0; i < display.Length; i++)
                hash = unchecked(hash * 31 + char.ToUpperInvariant(display[i]));
            int badge = (hash & 0x7fffffff) % 8;
            return new ProcessMetadata(key, friendly, description, badge);
        });
    }

    /// <summary>Clears cached metadata after a UI language change so the next snapshot uses the new language.</summary>
    public static void ResetCache() => s_cache.Clear();

    /// <summary>Warm the cache with known names to avoid first-sample allocations inside the hot parse loop.</summary>
    public static void Warm()
    {
        foreach (var key in s_known.Keys) Get(key);
        Get("System.exe");
        Get("unknown");
    }
}
