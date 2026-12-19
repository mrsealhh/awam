namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0205Strings()
    {
        // Scheduled Tasks
        Add("所有用户 · 计划任务", "All users · Scheduled task", "모든 사용자 · 예약 작업");
        Add("当前用户 · 计划任务", "Current user · Scheduled task", "현재 사용자 · 예약 작업");
        Add("系统 · 计划任务", "System · Scheduled task", "시스템 · 예약 작업");
        Add("其他用户 · 计划任务", "Other user · Scheduled task", "다른 사용자 · 예약 작업");
        Add("无法启动任务计划程序命令行。", "Unable to start the Task Scheduler command line.", "작업 스케줄러 명령줄을 시작할 수 없습니다.");
        Add("任务计划程序操作超时。", "The Task Scheduler operation timed out.", "작업 스케줄러 작업 시간이 초과되었습니다.");
        Add("任务计划程序操作失败（退出码 {0}）：需要管理员权限，或任务不存在。", "Task Scheduler operation failed (exit code {0}): administrator access is required or the task does not exist.", "작업 스케줄러 작업 실패(종료 코드 {0}): 관리자 권한이 필요하거나 작업이 없습니다.");
        Add("任务计划程序操作失败：需要管理员权限，或任务不存在。", "Task Scheduler operation failed: administrator access is required or the task does not exist.", "작업 스케줄러 작업 실패: 관리자 권한이 필요하거나 작업이 없습니다.");
        Add("任务计划程序操作失败：{0}", "Task Scheduler operation failed: {0}", "작업 스케줄러 작업 실패: {0}");
        Add("无效的计划任务路径。", "Invalid scheduled task path.", "잘못된 예약 작업 경로입니다.");
        Add("将删除计划任务「{0}」。此操作不会删除程序本体，但任务将不再自动运行；修改系统任务需要管理员权限。", "Delete scheduled task \"{0}\". This does not remove the program itself, but the task will no longer run automatically; changing system tasks requires administrator access.", "예약 작업 \"{0}\"을(를) 삭제합니다. 프로그램 자체는 삭제되지 않지만 작업은 더 이상 자동으로 실행되지 않습니다. 시스템 작업 변경에는 관리자 권한이 필요합니다.");
        Add("计划任务", "Scheduled task", "예약 작업");
        Add("已更新计划任务「{0}」。", "Updated scheduled task \"{0}\".", "예약 작업 \"{0}\"을(를) 업데이트했습니다.");

        // Run new task identities
        Add("标准权限", "Standard", "표준 권한");
        Add("管理员（UAC）", "Administrator (UAC)", "관리자(UAC)");
        Add("其他用户", "Another user", "다른 사용자");
        Add("运行身份", "Run as", "실행 신원");
        Add("选择以哪个账户身份启动任务；SYSTEM、TrustedInstaller 与其他用户需要管理员权限或凭据。", "Choose the account identity for the task; SYSTEM, TrustedInstaller and another user require administrator access or credentials.", "작업을 실행할 계정 신원을 선택하세요. SYSTEM, TrustedInstaller 및 다른 사용자는 관리자 권한 또는 자격 증명이 필요합니다.");
        Add("以当前用户的普通权限通过系统外壳启动。", "Launch with the current user's standard permissions through the system shell.", "시스템 셸을 통해 현재 사용자의 표준 권한으로 실행합니다.");
        Add("通过 UAC 提升权限启动；需要确认管理员授权。", "Launch elevated through UAC; administrator authorization is required.", "UAC를 통해 권한을 높여 실행합니다. 관리자 승인이 필요합니다.");
        Add("复制登录进程令牌，以 SYSTEM 身份在桌面启动；需要管理员权限。", "Duplicate the logon process token and launch on the desktop as SYSTEM; administrator access is required.", "로그온 프로세스 토큰을 복제하여 SYSTEM 신원으로 데스크톱에서 실행합니다. 관리자 권한이 필요합니다.");
        Add("按需启动 TrustedInstaller 服务并使用其令牌；需要管理员权限。", "Start the TrustedInstaller service on demand and use its token; administrator access is required.", "필요할 때 TrustedInstaller 서비스를 시작하고 해당 토큰을 사용합니다. 관리자 권한이 필요합니다.");
        Add("弹出 Windows 凭据提示，以其他用户身份运行；需要提供该账户密码。", "Prompt for Windows credentials and run as another user; the account password is required.", "Windows 자격 증명을 묻고 다른 사용자로 실행합니다. 해당 계정 암호가 필요합니다.");
        Add("以此身份运行需要管理员权限，请先以管理员身份启动 Awam。", "Running with this identity requires administrator access; start Awam as administrator first.", "이 신원으로 실행하려면 관리자 권한이 필요합니다. 먼저 Awam을 관리자 권한으로 시작하세요.");
        Add("无法找到 TrustedInstaller 进程，请确认 TrustedInstaller 服务可用。", "Unable to find the TrustedInstaller process; verify that the TrustedInstaller service is available.", "TrustedInstaller 프로세스를 찾을 수 없습니다. TrustedInstaller 서비스를 사용할 수 있는지 확인하세요.");
        Add("以 {0} 身份启动被拒绝：请以管理员身份运行 Awam。", "Launching as {0} was denied: run Awam as administrator.", "{0} 신원으로 실행이 거부되었습니다. Awam을 관리자 권한으로 실행하세요.");
        Add("以 {0} 身份启动失败：找不到可用的进程令牌或可执行文件。", "Failed to launch as {0}: no usable process token or executable was found.", "{0} 신원으로 실행하지 못했습니다. 사용 가능한 프로세스 토큰 또는 실행 파일을 찾지 못했습니다.");
        Add("以 {0} 身份启动失败：{1}", "Failed to launch as {0}: {1}", "{0} 신원으로 실행하지 못했습니다: {1}");
        Add("已取消其他用户启动。", "Launching as another user was canceled.", "다른 사용자로 실행이 취소되었습니다.");
        Add("以其他用户身份启动失败：{0}", "Failed to launch as another user: {0}", "다른 사용자로 실행하지 못했습니다: {0}");
        Add("需要提升权限才能启动该任务。", "Elevation is required to launch this task.", "이 작업을 실행하려면 권한 상승이 필요합니다.");
        Add("访问被拒绝：需要一个已提升权限的管理员进程。", "Access denied: an elevated administrator process is required.", "액세스가 거부되었습니다. 권한이 상승된 관리자 프로세스가 필요합니다.");
        Add("缺少所需权限（SeImpersonatePrivilege），请以管理员身份运行 Awam。", "Required privilege (SeImpersonatePrivilege) is missing; run Awam as administrator.", "필요한 권한(SeImpersonatePrivilege)이 없습니다. Awam을 관리자 권한으로 실행하세요.");
        Add("以指定身份启动失败：{0}", "Failed to launch with the selected identity: {0}", "선택한 신원으로 실행하지 못했습니다: {0}");
        Add("已以 {0} 身份启动：{1}", "Launched as {0}: {1}", "{0} 신원으로 실행했습니다: {1}");

        // Advanced service recovery dialog
        Add("高级恢复策略", "Advanced recovery policy", "고급 복구 정책");
        Add("设置服务失败时的操作、重启消息、失败命令与重置周期。写入服务控制管理器需要管理员权限。", "Configure failure actions, reboot message, failure command and reset period. Writing to Service Control Manager requires administrator access.", "서비스 실패 시 동작, 재부팅 메시지, 실패 명령 및 재설정 기간을 설정합니다. 서비스 제어 관리자에 쓰려면 관리자 권한이 필요합니다.");
        Add("失败操作", "Failure actions", "실패 동작");
        Add("第 {0} 次失败", "Failure {0}", "{0}번째 실패");
        Add("不操作", "No action", "동작 없음");
        Add("重启服务", "Restart service", "서비스 다시 시작");
        Add("运行程序", "Run program", "프로그램 실행");
        Add("重启计算机", "Restart computer", "컴퓨터 다시 시작");
        Add("延迟（秒）", "Delay (seconds)", "지연(초)");
        Add("重置失败计数（分钟）", "Reset fail count (minutes)", "실패 횟수 재설정(분)");
        Add("失败命令", "Failure command", "실패 명령");
        Add("重启消息", "Reboot message", "재부팅 메시지");
        Add("非崩溃失败也触发恢复操作", "Run recovery actions on non-crash failures", "비충돌 실패에도 복구 동작 실행");
        Add("恢复预设", "Recovery presets", "복구 사전 설정");
        Add("快速重启（1 / 5 / 15 秒）", "Restart fast (1 / 5 / 15 s)", "빠른 다시 시작(1 / 5 / 15초)");
        Add("慢速重启（1 / 5 / 15 分钟）", "Restart slow (1 / 5 / 15 min)", "느린 다시 시작(1 / 5 / 15분)");
        Add("清空操作", "Clear actions", "동작 지우기");
        Add("应用", "Apply", "적용");
        Add("正在保存…", "Saving…", "저장 중…");
        Add("恢复命令留空表示不运行程序；重启消息留空表示不显示提示。", "Leave the failure command empty to run no program; leave the reboot message empty to show no message.", "실패 명령을 비워 두면 프로그램을 실행하지 않고, 재부팅 메시지를 비워 두면 표시하지 않습니다.");
        Add("请输入有效的延迟秒数（0 或更大）。", "Enter a valid delay in seconds (0 or greater).", "유효한 지연 시간(초, 0 이상)을 입력하세요.");
        Add("请输入有效的重置周期分钟数。", "Enter a valid reset period in minutes.", "유효한 재설정 기간(분)을 입력하세요.");
        Add("已更新服务「{0}」的恢复策略。", "Updated the recovery policy for service \"{0}\".", "서비스 \"{0}\"의 복구 정책을 업데이트했습니다.");
        Add("高级恢复策略…", "Advanced recovery policy…", "고급 복구 정책…");
        Add("恢复操作最多支持 16 项。", "Recovery actions support at most 16 entries.", "복구 동작은 최대 16개까지 지원합니다.");
        Add("不支持的恢复操作类型。", "Unsupported recovery action type.", "지원하지 않는 복구 동작 유형입니다.");
        Add("失败命令或重启消息过长。", "The failure command or reboot message is too long.", "실패 명령 또는 재부팅 메시지가 너무 깁니다.");
        Add("重置（分钟）", "Reset (minutes)", "재설정(분)");
        Add("可选：失败时运行的程序或命令", "Optional: program or command to run on failure", "선택 사항: 실패 시 실행할 프로그램 또는 명령");
        Add("可选：重启前向用户显示的消息", "Optional: message shown to users before restart", "선택 사항: 다시 시작 전에 표시할 메시지");
        Add("每行延迟（秒）", "Delay per row (seconds)", "행별 지연(초)");
        Add("失败命令（仅“运行程序”动作时执行）", "Failure command (only run by the \"Run program\" action)", "실패 명령(\"프로그램 실행\" 동작에서만 실행)");
        Add("演示数据模式不会修改服务恢复策略。", "Demo mode does not modify service recovery policies.", "데모 모드에서는 서비스 복구 정책을 수정하지 않습니다.");
        Add("恢复策略无效。", "Invalid recovery policy.", "잘못된 복구 정책입니다.");
        Add("勾选或取消复选框即可启用/禁用启动项：Run 与启动文件夹写入 Explorer StartupApproved，应用包启动任务写入应用状态，非系统计划任务通过任务计划程序启用/禁用；删除会移除对应注册表值、启动文件、计划任务或标记应用任务。修改所有用户或系统项需要管理员权限。", "Toggle a checkbox to enable or disable a startup item: Run and Startup folder entries write Explorer StartupApproved, packaged-app tasks write app state, and non-system Scheduled Tasks are enabled/disabled through Task Scheduler. Delete removes the matching registry value, startup file, scheduled task or marks a packaged task. Changing all-users or system entries requires administrator access.", "확인란을 선택하거나 해제하여 시작 항목을 사용/사용 안 함으로 설정합니다. Run 및 시작 폴더는 Explorer StartupApproved에 쓰고, 패키지 앱 작업은 앱 상태에 쓰며, 비시스템 예약 작업은 작업 스케줄러를 통해 설정합니다. 삭제하면 해당 레지스트리 값, 시작 파일, 예약 작업이 제거되거나 패키지 작업이 표시됩니다. 모든 사용자 또는 시스템 항목을 변경하려면 관리자 권한이 필요합니다.");
        Add("当前用户与所有用户的 Run 注册表、启动文件夹、应用包启动任务和非系统计划任务。", "Run registry entries, startup folders, packaged-app startup tasks and non-system Scheduled Tasks for the current and all users.", "현재 사용자 및 모든 사용자의 Run 레지스트리, 시작 폴더, 패키지 앱 시작 작업 및 비시스템 예약 작업입니다.");
        Add("没有发现启动项", "No startup items found", "시작 항목을 찾을 수 없습니다");
        Add("• 系统：Windows 服务启停/重启/启动类型/删除/详情与恢复策略（无操作/快速/慢速预设及高级自定义：失败操作、失败命令、重启消息、重置周期、非崩溃失败标志）；Run、启动文件夹、应用包启动项与非系统计划任务（XML 解析 + schtasks 启停/删除）的启用/禁用/删除；TCP/UDP 连接与 IPv4 TCP 断开；Restart Manager 文件占用分析与文件/文件夹递归扫描（窗口拖放、最多 512 个文件、8 层）；支持替换 Windows 系统任务管理器（IFEO）。", "• System: Windows service start/stop/restart, start type, delete, details and recovery policy (none/fast/slow presets plus advanced custom actions, failure command, reboot message, reset period and non-crash failure flag); enable/disable/delete for Run, Startup folder, packaged-app items and non-system Scheduled Tasks (XML parsing + schtasks enable/disable/delete); TCP/UDP connections and IPv4 TCP disconnect; Restart Manager file-lock analysis plus recursive file/folder scanning (drag-and-drop, up to 512 files / 8 levels); optional Windows Task Manager replacement (IFEO).", "• 시스템: Windows 서비스 시작/중지/다시 시작, 시작 유형, 삭제, 상세 정보 및 복구 정책(없음/빠른/느린 프리셋과 고급 사용자 지정: 실패 동작, 실패 명령, 재부팅 메시지, 재설정 기간, 비충돌 실패 플래그); Run, 시작 폴더, 패키지 앱 항목 및 비시스템 예약 작업(XML 구문 분석 + schtasks 사용/사용 안 함/삭제)의 사용/사용 안 함/삭제; TCP/UDP 연결 및 IPv4 TCP 연결 끊기; Restart Manager 파일 잠금 분석과 파일/폴더 재귀 검색(끌어다 놓기, 최대 512개 파일 / 8단계); Windows 작업 관리자 교체(IFEO) 옵션.");
        Add("• 运行新任务：顶部进程页终端图标或“更多”菜单打开运行对话框，支持标准权限、UAC 管理员、SYSTEM（winlogon 令牌）、TrustedInstaller（按需启动服务并校验 SID）与其他用户（Windows 凭据提示），支持带引号的完整路径与参数。", "• Run new task: open the Run dialog from the terminal icon on the Processes page or the More menu; supports Standard, UAC Administrator, SYSTEM (winlogon token), TrustedInstaller (on-demand service with SID check) and Another user (Windows credential prompt), including quoted full paths and arguments.", "• 새 작업 실행: 프로세스 페이지의 터미널 아이콘이나 더보기 메뉴에서 실행 대화상자를 엽니다. 표준 권한, UAC 관리자, SYSTEM(winlogon 토큰), TrustedInstaller(필요 시 서비스 시작 및 SID 확인), 다른 사용자(Windows 자격 증명 프롬프트)를 지원하며 따옴표로 묶은 전체 경로와 인수를 지원합니다.");
        Add("• 当前未覆盖：MFT/USN 全局文件枚举、更多界面语言（当前简体中文 / English / 한국어）、发布包 Authenticode 代码签名证书（校验已内建，当前发布包未签名需确认），以及需要内核驱动或厂商接口的 CPU 封装功耗、风扇与 SMART 健康度；Windows ARM64 提供 CI 预览构建，安装/卸载由 scripts/install.ps1 提供；这些主要是后续迭代或需真实用户反馈优化的项。", "• Not yet covered: global MFT/USN file enumeration, more UI languages (Simplified Chinese / English / 한국어 currently), an Authenticode code-signing certificate for release packages (verification is built in; unsigned packages require confirmation), and CPU package power, fans and SMART health that need kernel drivers or vendor interfaces. Windows ARM64 has a CI preview build and scripts/install.ps1 provides install/uninstall; these remain future iterations or items to refine from real user feedback.", "• 아직 미지원: MFT/USN 전역 파일 열거, 더 많은 UI 언어(현재 중국어 간체 / English / 한국어), 릴리스 패키지용 Authenticode 코드 서명 인증서(검증은 내장되어 있으며 서명되지 않은 패키지는 확인 필요), 커널 드라이버나 공급업체 인터페이스가 필요한 CPU 패키지 전력, 팬 및 SMART 상태. Windows ARM64는 CI 미리보기 빌드를 제공하고 scripts/install.ps1이 설치/제거를 제공합니다. 이 항목들은 향후 반복 개발 또는 실제 사용자 피드백 기반 개선 대상입니다.");
        Add("• 发布：支持 NativeAOT / win-x64 单文件发布，platforms 工作流提供 Windows ARM64 预览构建；scripts/install.ps1 提供每用户安装/卸载与开始菜单快捷方式，scripts/sign-release.ps1 提供 Authenticode 签名钩子；详见仓库 README。", "• Distribution: NativeAOT / win-x64 single-file publishing, with a Windows ARM64 preview build in the platforms workflow; scripts/install.ps1 provides per-user install/uninstall and a Start Menu shortcut, while scripts/sign-release.ps1 provides the Authenticode signing hook; see the repository README.", "• 배포: NativeAOT / win-x64 단일 파일 게시를 지원하며 platforms 워크플로에서 Windows ARM64 미리보기 빌드를 제공합니다. scripts/install.ps1은 사용자별 설치/제거와 시작 메뉴 바로 가기를 제공하고 scripts/sign-release.ps1은 Authenticode 서명 훅을 제공합니다. 자세한 내용은 저장소 README를 참고하세요.");
    }
}
