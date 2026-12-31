using System;
using System.Collections.Generic;
using System.Globalization;

namespace Awam.Core;

/// <summary>UI language. Append new languages here and add their strings in <see cref="Localizer"/>.</summary>
public enum AppLanguage
{
    ZhHans = 0,
    English = 1,
    Korean = 2,
    TraditionalChinese = 3,
    Japanese = 4,
    German = 5,
    Spanish = 6,
}

/// <summary>
/// Lightweight, AOT-friendly string localizer shared by Core and App. Chinese source text is the lookup key;
/// English and Korean translations live in one table below so adding a language only requires a new enum value,
/// a new column, and filling entries (missing entries fall back to the Chinese source text).
/// </summary>
public static partial class Localizer
{
    static readonly Dictionary<string, string?[]> s_map = new(StringComparer.Ordinal);
    static readonly HashSet<string> s_missing = new(StringComparer.Ordinal);

    static Localizer()
    {
        // ── Core: formatting / priority / catalog / services ─────────────────────────────
        Add("低", "Low", "낮음");
        Add("低于正常", "Below normal", "보통 이하");
        Add("普通", "Normal", "보통");
        Add("高于正常", "Above normal", "보통 이상");
        Add("高", "High", "높음");
        Add("实时", "Realtime", "실시간");
        Add("未知", "Unknown", "알 수 없음");
        Add("速率未知", "Unknown", "속도 알 수 없음");
        Add("天", "d", "일");
        Add("小时", "h", "시간");
        Add("分", "m", "분");
        Add("秒", "s", "초");
        Add("分钟", "min", "분");
        Add("正在运行", "Running", "실행 중");
        Add("已停止", "Stopped", "중지됨");
        Add("正在启动", "Starting", "시작 중");
        Add("正在停止", "Stopping", "중지 중");
        Add("已暂停", "Paused", "일시 중지됨");
        Add("正在暂停", "Pausing", "일시 중지 중");
        Add("正在继续", "Continuing", "계속 중");
        Add("引导", "Boot", "부팅");
        Add("系统", "System", "시스템");
        Add("自动", "Automatic", "자동");
        Add("手动", "Manual", "수동");
        Add("已禁用", "Disabled", "사용 안 함");
        Add("服务已在运行。", "The service is already running.", "서비스가 이미 실행 중입니다.");
        Add("服务未启动。", "The service is not started.", "서비스가 시작되지 않았습니다.");
        Add("后台进程", "Background process", "백그라운드 프로세스");
        Add("系统进程", "System process", "시스템 프로세스");
        Add("Windows 资源管理器", "Windows Explorer", "Windows 파일 탐색기");
        Add("Windows 文件资源管理器", "Windows File Explorer", "Windows 파일 탐색기");
        Add("系统", "System", "시스템");
        Add("Windows 内核与驱动程序", "Windows kernel and drivers", "Windows 커널 및 드라이버");
        Add("系统空闲进程", "System Idle Process", "시스템 유휴 프로세스");
        Add("未占用的处理器时间", "Unused processor time", "사용되지 않는 프로세서 시간");
        Add("注册表", "Registry", "레지스트리");
        Add("注册表内存映射", "Registry memory mappings", "레지스트리 메모리 매핑");
        Add("内存压缩", "Memory Compression", "메모리 압축");
        Add("压缩不活跃的内存页", "Compresses inactive memory pages", "비활성 메모리 페이지 압축");
        Add("安全系统", "Secure System", "보안 시스템");
        Add("基于虚拟化的安全", "Virtualization-based security", "가상화 기반 보안");
        Add("Windows 会话管理器", "Windows Session Manager", "Windows 세션 관리자");
        Add("客户端服务器运行时", "Client Server Runtime", "클라이언트 서버 런타임");
        Add("Windows 客户端/服务器子系统", "Windows client/server subsystem", "Windows 클라이언트/서버 하위 시스템");
        Add("Windows 启动应用程序", "Windows Start Application", "Windows 시작 애플리케이션");
        Add("Windows 启动初始化", "Windows startup initialization", "Windows 시작 초기화");
        Add("Windows 登录应用程序", "Windows Logon Application", "Windows 로그온 애플리케이션");
        Add("Windows 登录与锁屏", "Windows logon and lock screen", "Windows 로그온 및 잠금 화면");
        Add("服务控制管理器", "Service Control Manager", "서비스 제어 관리자");
        Add("Windows 服务控制管理器", "Windows Service Control Manager", "Windows 서비스 제어 관리자");
        Add("本地安全机构进程", "Local Security Authority Process", "로컬 보안 기관 프로세스");
        Add("本地安全策略与身份验证", "Local security policy and authentication", "로컬 보안 정책 및 인증");
        Add("桌面窗口管理器", "Desktop Window Manager", "데스크톱 창 관리자");
        Add("桌面合成与视觉效果", "Desktop composition and visual effects", "데스크톱 구성 및 시각 효과");
        Add("字体驱动程序主机", "Font Driver Host", "글꼴 드라이버 호스트");
        Add("字体驱动用户模式主机", "Font driver user-mode host", "글꼴 드라이버 사용자 모드 호스트");
        Add("搜索", "Search", "검색");
        Add("Windows 搜索界面", "Windows Search interface", "Windows 검색 인터페이스");
        Add("开始", "Start", "시작");
        Add("Windows 开始菜单", "Windows Start menu", "Windows 시작 메뉴");
        Add("Shell 体验主机", "Shell Experience Host", "셸 환경 호스트");
        Add("Windows Shell 体验", "Windows Shell experience", "Windows 셸 환경");
        Add("运行时代理", "Runtime Broker", "런타임 브로커");
        Add("WinRT 权限中介", "WinRT permission broker", "WinRT 권한 중개자");
        Add("服务主机", "Service Host", "서비스 호스트");
        Add("Windows 服务宿主进程", "Windows service host process", "Windows 서비스 호스트 프로세스");
        Add("任务宿主", "Task Host", "작업 호스트");
        Add("Windows 任务宿主", "Windows Task Host", "Windows 작업 호스트");
        Add("Shell 基础结构主机", "Shell Infrastructure Host", "셸 인프라 호스트");
        Add("输入法与文本服务", "Input method and text services", "입력기 및 텍스트 서비스");
        Add("CTF 加载程序", "CTF Loader", "CTF 로더");
        Add("应用程序框架主机", "Application Frame Host", "애플리케이션 프레임 호스트");
        Add("UWP 应用窗口宿主", "UWP app window host", "UWP 앱 창 호스트");
        Add("Microsoft Defender 防病毒", "Microsoft Defender Antivirus", "Microsoft Defender 바이러스 백신");
        Add("Microsoft Defender 反恶意软件服务", "Microsoft Defender antimalware service", "Microsoft Defender 맬웨어 방지 서비스");
        Add("Windows 安全中心服务", "Windows Security Service", "Windows 보안 서비스");
        Add("Windows 安全运行状况", "Windows security health", "Windows 보안 상태");
        Add("Google Chrome 浏览器", "Google Chrome browser", "Google Chrome 브라우저");
        Add("Microsoft Edge 浏览器", "Microsoft Edge browser", "Microsoft Edge 브라우저");
        Add("Mozilla Firefox 浏览器", "Mozilla Firefox browser", "Mozilla Firefox 브라우저");
        Add("轻量级代码编辑器", "Lightweight code editor", "경량 코드 편집기");
        Add("Windows 终端", "Windows terminal", "Windows 터미널");
        Add("跨平台 PowerShell", "Cross-platform PowerShell", "크로스 플랫폼 PowerShell");
        Add("命令提示符", "Command Prompt", "명령 프롬프트");
        Add("Windows 命令处理器", "Windows command processor", "Windows 명령 프로세서");
        Add(".NET 主机", ".NET host", ".NET 호스트");
        Add("Node.js JavaScript 运行时", "Node.js JavaScript Runtime", "Node.js JavaScript 런타임");
        Add("Node.js 运行时", "Node.js runtime", "Node.js 런타임");
        Add("Java 虚拟机", "Java Virtual Machine", "Java 가상 머신");
        Add("Java 运行时", "Java runtime", "Java 런타임");
        Add("Roslyn 编译器服务器", "Roslyn Compiler Server", "Roslyn 컴파일러 서버");
        Add(".NET 编译器平台", ".NET compiler platform", ".NET 컴파일러 플랫폼");
        Add("Microsoft 生成引擎", "Microsoft build engine", "Microsoft 빌드 엔진");
        Add("Microsoft Teams 协作工具", "Microsoft Teams collaboration tool", "Microsoft Teams 협업 도구");
        Add("微信", "WeChat", "위챗");
        Add("微信桌面客户端", "WeChat desktop client", "위챗 데스크톱 클라이언트");
        Add("钉钉", "DingTalk", "딩톡");
        Add("钉钉协作客户端", "DingTalk collaboration client", "딩톡 협업 클라이언트");
        Add("飞书", "Feishu", "페이수");
        Add("飞书协作客户端", "Feishu collaboration client", "페이수 협업 클라이언트");
        Add("Spotify 音乐", "Spotify music", "Spotify 음악");
        Add("Steam 游戏平台", "Steam gaming platform", "Steam 게임 플랫폼");
        Add("Docker 桌面端", "Docker Desktop", "Docker 데스크톱");
        Add("容器运行时", "Container runtime", "컨테이너 런타임");
        Add("Docker 后端服务", "Docker backend service", "Docker 백엔드 서비스");
        Add("WSL 服务", "WSL Service", "WSL 서비스");
        Add("Windows Subsystem for Linux", "Windows Subsystem for Linux", "Linux용 Windows 하위 시스템");
        Add("WSL 虚拟机", "WSL Virtual Machine", "WSL 가상 머신");
        Add("WSL 内存与虚拟机工作负载", "WSL memory and VM workload", "WSL 메모리 및 가상 머신 워크로드");
        Add("文件搜索工具", "File search tool", "파일 검색 도구");
        Add("记事本", "Notepad", "메모장");
        Add("Windows 记事本", "Windows Notepad", "Windows 메모장");
        Add("画图", "Paint", "그림판");
        Add("Windows 画图", "Windows Paint", "Windows 그림판");
        Add("任务管理器", "Task Manager", "작업 관리자");
        Add("Windows 任务管理器", "Windows Task Manager", "Windows 작업 관리자");
        Add("Awa Task Manager · 基于 AwAUI 的现代 Windows 任务管理器", "Awa Task Manager · a modern Windows task manager built with AwAUI", "Awa Task Manager · AwAUI로 만든 현대적인 Windows 작업 관리자");
        Add("更新程序", "Updater", "업데이트 프로그램");
        Add("后台更新进程", "Background update process", "백그라운드 업데이트 프로세스");
        Add("控制台窗口主机", "Console Window Host", "콘솔 창 호스트");
        Add("控制台窗口宿主", "Console window host", "콘솔 창 호스트");
        Add("聚合器主机", "Aggregator Host", "집계자 호스트");
        Add("诊断数据聚合", "Diagnostic data aggregation", "진단 데이터 집계");
        Add("小组件", "Widgets", "위젯");
        Add("Windows 小组件", "Windows Widgets", "Windows 위젯");
        Add("WebView2 运行时", "WebView2 runtime", "WebView2 런타임");
        AddAppStrings();
        AddPluginStrings();
        AddV0205Strings();
        AddV0206Strings();
        AddV0207Strings();
        AddV0209Strings();
        AddV021UpdateStrings();
        AddV021ErrorStrings();
        AddV021PluginStrings();
        AddV021MainStrings();
        AddV022ShortcutStrings();
        AddV022ActionStrings();
        AddV022HistoryStrings();
        AddV022TableStrings();
        AddV0232MainStrings();
        AddV0233MainStrings();
        AddV0234MainStrings();
        AddV0235MainStrings();
        AddV0236MainStrings();
        AddV0239MainStrings();
        AddV0250MainStrings();
        AddV0252MainStrings();
        AddTranslatedStrings();
    }

    static partial void AddAppStrings();
    static partial void AddPluginStrings();
    static partial void AddV0205Strings();
    static partial void AddV0206Strings();
    static partial void AddV0207Strings();
    static partial void AddV0209Strings();
    static partial void AddV021UpdateStrings();
    static partial void AddV021ErrorStrings();
    static partial void AddV021PluginStrings();
    static partial void AddV021MainStrings();
    static partial void AddV022ShortcutStrings();
    static partial void AddV022ActionStrings();
    static partial void AddV022HistoryStrings();
    static partial void AddV022TableStrings();
    static partial void AddV0232MainStrings();
    static partial void AddV0233MainStrings();
    static partial void AddV0234MainStrings();
    static partial void AddV0235MainStrings();
    static partial void AddV0236MainStrings();
    static partial void AddV0239MainStrings();
    static partial void AddV0250MainStrings();
    static partial void AddV0252MainStrings();
    static partial void AddTranslatedStrings();

    static void Add(string zh, string en, string ko)
    {
        var values = new string?[7];
        values[(int)AppLanguage.ZhHans] = zh;
        values[(int)AppLanguage.English] = en;
        values[(int)AppLanguage.Korean] = ko;
        s_map[zh] = values;
    }

    static void AddTranslated(AppLanguage language, string zh, string value)
    {
        if (!s_map.TryGetValue(zh, out var values))
        {
            values = new string?[7];
            values[(int)AppLanguage.ZhHans] = zh;
            s_map[zh] = values;
        }
        values[(int)language] = value;
    }

    /// <summary>True when every registered key has a non-empty translation in the given language (other than source Chinese).</summary>
    public static bool HasCompleteTranslations(AppLanguage language)
    {
        if (language == AppLanguage.ZhHans) return true;
        int index = (int)language;
        foreach (var pair in s_map)
            if (HasCjk(pair.Key) && string.IsNullOrEmpty(pair.Value[index])) return false;
        return true;
    }

    public static AppLanguage Current { get; private set; } = AppLanguage.ZhHans;
    public static IReadOnlyCollection<string> MissingKeys => s_missing;

    public static void ClearMissingKeys() => s_missing.Clear();

    public static void SetLanguage(AppLanguage language)
    {
        if (Current == language) return;
        Current = language;
        ProcessCatalog.ResetCache();
    }

    public static string T(string zh) => Translate(Current, zh);

    public static string F(string zhTemplate, params object?[] args)
    {
        string format = Translate(Current, zhTemplate);
        return args.Length == 0 ? format : string.Format(CultureInfo.InvariantCulture, format, args);
    }

    static bool HasCjk(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= '\u4e00' && c <= '\u9fff') return true;
        }
        return false;
    }

    public static string Translate(AppLanguage language, string zh)
    {
        if (language == AppLanguage.ZhHans || string.IsNullOrEmpty(zh)) return zh;
        if (!HasCjk(zh)) return zh;
        if (!s_map.TryGetValue(zh, out var values))
        {
            s_missing.Add(zh);
            return zh;
        }
        string? value = values[(int)language];
        if (!string.IsNullOrEmpty(value)) return value;
        s_missing.Add(zh);
        // English falls back to the Chinese source (matching legacy behavior); other languages fall back to English.
        string? english = values[(int)AppLanguage.English];
        return language != AppLanguage.English && !string.IsNullOrEmpty(english) ? english : zh;
    }

    public static string Format(AppLanguage language, string zhTemplate, params object?[] args)
    {
        string format = Translate(language, zhTemplate);
        return args.Length == 0 ? format : string.Format(CultureInfo.InvariantCulture, format, args);
    }

    public static string LanguageName(AppLanguage language) => language switch
    {
        AppLanguage.English => "English",
        AppLanguage.Korean => "한국어",
        AppLanguage.TraditionalChinese => "繁體中文",
        AppLanguage.Japanese => "日本語",
        AppLanguage.German => "Deutsch",
        AppLanguage.Spanish => "Español",
        _ => "简体中文",
    };

    /// <summary>Stable short code stored in preferences.txt for each language.</summary>
    public static string LanguageCode(AppLanguage language) => language switch
    {
        AppLanguage.ZhHans => "zh",
        AppLanguage.TraditionalChinese => "zh-tw",
        AppLanguage.English => "en",
        AppLanguage.Korean => "ko",
        AppLanguage.Japanese => "ja",
        AppLanguage.German => "de",
        AppLanguage.Spanish => "es",
        _ => "zh",
    };

    /// <summary>Best-effort first-run language from the OS display language; unsupported locales fall back to English.</summary>
    public static AppLanguage DetectSystemLanguage()
    {
        CultureInfo culture = CultureInfo.CurrentUICulture;
        if (string.IsNullOrEmpty(culture.Name)) culture = CultureInfo.InstalledUICulture;
        string name = culture.Name.ToLowerInvariant();
        if (name.StartsWith("zh", StringComparison.Ordinal))
        {
            if (name.Contains("tw", StringComparison.Ordinal) || name.Contains("hk", StringComparison.Ordinal) ||
                name.Contains("mo", StringComparison.Ordinal) || name.Contains("hant", StringComparison.Ordinal))
                return AppLanguage.TraditionalChinese;
            return AppLanguage.ZhHans;
        }
        if (name.StartsWith("ko", StringComparison.Ordinal)) return AppLanguage.Korean;
        if (name.StartsWith("ja", StringComparison.Ordinal)) return AppLanguage.Japanese;
        if (name.StartsWith("de", StringComparison.Ordinal)) return AppLanguage.German;
        if (name.StartsWith("es", StringComparison.Ordinal)) return AppLanguage.Spanish;
        return AppLanguage.English;
    }

    public static bool TryParseLanguage(string? text, out AppLanguage language)
    {
        language = AppLanguage.ZhHans;
        if (string.IsNullOrWhiteSpace(text)) return false;
        switch (text.Trim().ToLowerInvariant())
        {
            case "zh":
            case "zh-cn":
            case "zh-hans":
            case "cn":
            case "chinese":
                language = AppLanguage.ZhHans;
                return true;
            case "zh-tw":
            case "zh-hant":
            case "zh-hk":
            case "tw":
            case "traditionalchinese":
                language = AppLanguage.TraditionalChinese;
                return true;
            case "en":
            case "en-us":
            case "english":
                language = AppLanguage.English;
                return true;
            case "ko":
            case "ko-kr":
            case "kr":
            case "korean":
                language = AppLanguage.Korean;
                return true;
            case "ja":
            case "ja-jp":
            case "jp":
            case "japanese":
                language = AppLanguage.Japanese;
                return true;
            case "de":
            case "de-de":
            case "german":
                language = AppLanguage.German;
                return true;
            case "es":
            case "es-es":
            case "spanish":
                language = AppLanguage.Spanish;
                return true;
            default:
                return false;
        }
    }
}
