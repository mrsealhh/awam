namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0207Strings()
    {
        Add("• 外观与体验：默认浅色主题、无系统边框自绘标题栏（拖动/缩放/最小化/最大化/关闭）、6 款玻璃主题、Lucide 与自绘图标、简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español 界面、85%–130% 字体缩放、实时/演示数据源、窗口内快捷键、Windows 全局显示/隐藏与双击快速呼出热键可自定义（默认 Ctrl+Alt+Esc 与 Shift+Space）、跟随 Windows 强调色、Windows 11 Mica 背景材质可选、诊断信息导出、无头预览与真实事件级 UI 测试。",
            "• Look & feel: light theme by default, frameless custom title bar (drag/resize/minimize/maximize/close), 6 glass themes, Lucide and custom icons, Simplified Chinese / Traditional Chinese / English / 日本語 / 한국어 / Deutsch / Español UI, 85%–130% font scaling, live/demo sources, in-window shortcuts, customizable global Windows show/hide and double-tap quick-open hotkeys (default Ctrl+Alt+Esc and Shift+Space), follow Windows accent color, optional Windows 11 Mica backdrop, diagnostics export, headless previews and real event-level UI tests.",
            "• 외관과 경험: 기본 밝은 테마, 시스템 테두리 없는 사용자 지정 제목 표시줄(끌기/크기 조절/최소화/최대화/닫기), 6가지 유리 테마, Lucide 및 사용자 지정 아이콘, 중국어 간체 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español UI, 85%–130% 글꼴 크기 조절, 실시간/데모 데이터 소스, 창 내 단축키, 사용자 지정 가능한 Windows 전역 표시/숨김 및 두 번 누르기 빠른 열기 단축키(기본 Ctrl+Alt+Esc 및 Shift+Space), Windows 강조 색 따르기, 선택적 Windows 11 Mica 배경, 진단 정보 내보내기, 헤드리스 미리보기 및 실제 이벤트 수준 UI 테스트.");
        Add("• 当前未覆盖：MFT/USN 全局文件枚举、其他界面语言（当前已覆盖 7 种）、发布包 Authenticode 代码签名证书（校验已内建，当前发布包未签名需确认），以及需要内核驱动或厂商接口的 CPU 封装功耗、风扇与 SMART 健康度；Windows ARM64 提供 CI 预览构建，安装提供 scripts/install.ps1 与 Inno Setup 安装包 Awam-Setup.exe；这些主要是后续迭代或需真实用户反馈优化的项。",
            "• Not yet covered: global MFT/USN file enumeration, additional UI languages (7 are currently covered), an Authenticode code-signing certificate for release packages (verification is built in; unsigned packages require confirmation), and CPU package power, fans and SMART health that need kernel drivers or vendor interfaces. Windows ARM64 has a CI preview build, and installation is provided by scripts/install.ps1 and the Inno Setup package Awam-Setup.exe; these remain future iterations or items to refine from real user feedback.",
            "• 아직 미지원: MFT/USN 전역 파일 열거, 추가 UI 언어(현재 7개 언어 지원), 릴리스 패키지용 Authenticode 코드 서명 인증서(검증은 내장되어 있으며 서명되지 않은 패키지는 확인 필요), 커널 드라이버나 공급업체 인터페이스가 필요한 CPU 패키지 전력·팬·SMART 상태. Windows ARM64는 CI 미리보기 빌드를 제공하고 설치에는 scripts/install.ps1과 Inno Setup 패키지 Awam-Setup.exe를 제공합니다. 이 항목들은 향후 반복 개발 또는 실제 사용자 피드백 기반 개선 대상입니다.");
        Add("• 发布：支持 NativeAOT / win-x64 单文件发布，platforms 工作流提供 Windows ARM64 预览构建；scripts/install.ps1 提供每用户安装/卸载与开始菜单快捷方式，installer/Awam.iss 构建 Inno Setup 安装包 Awam-Setup.exe，scripts/sign-release.ps1 提供 Authenticode 签名钩子；详见仓库 README。",
            "• Distribution: NativeAOT / win-x64 single-file publishing, with a Windows ARM64 preview build in the platforms workflow; scripts/install.ps1 provides per-user install/uninstall and a Start Menu shortcut, installer/Awam.iss builds the Inno Setup package Awam-Setup.exe, and scripts/sign-release.ps1 provides the Authenticode signing hook; see the repository README.",
            "• 배포: NativeAOT / win-x64 단일 파일 게시를 지원하며 platforms 워크플로에서 Windows ARM64 미리보기 빌드를 제공합니다. scripts/install.ps1은 사용자별 설치/제거와 시작 메뉴 바로 가기를 제공하고 installer/Awam.iss는 Inno Setup 패키지 Awam-Setup.exe를 빌드하며 scripts/sign-release.ps1은 Authenticode 서명 훅을 제공합니다. 자세한 내용은 저장소 README를 참고하세요.");
    }
}
