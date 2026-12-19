namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0206Strings()
    {
        Add("句柄扫描", "Handle scan", "핸들 검사");
        Add("来源", "Source", "출처");
        Add("查找正在占用文件或文件夹的进程 · Restart Manager + 句柄扫描", "Find processes holding a file or folder · Restart Manager + handle scan", "파일 또는 폴더를 점유 중인 프로세스 찾기 · Restart Manager + 핸들 검사");
        Add("合并 Restart Manager 与用户态句柄扫描：列出登记占用以及共享打开、目录当前目录句柄的进程；受保护进程或无权限句柄可能被跳过。分析只读；结束进程前仍需确认。可直接把文件或文件夹拖到窗口；文件夹递归扫描（最多 512 个文件、8 层）。", "Combines Restart Manager with a user-mode handle scan: lists registered holders plus processes with shared opens or directory/current-directory handles; protected processes or inaccessible handles may be skipped. Analysis is read-only; ending processes still needs confirmation. Drop a file or folder anywhere on the window; folders are scanned recursively (up to 512 files / 8 levels).", "Restart Manager와 사용자 모드 핸들 검사를 결합합니다. 등록된 점유자와 공유 열기, 디렉터리/현재 디렉터리 핸들을 가진 프로세스를 표시합니다. 보호된 프로세스나 접근할 수 없는 핸들은 건너뛸 수 있습니다. 분석은 읽기 전용이며 프로세스 종료 전 확인이 필요합니다. 창 아무 곳에나 파일/폴더를 끌어다 놓을 수 있으며 폴더는 최대 512개 파일, 8단계까지 재귀 검색합니다.");
        Add("本机只读 MCP（默认关闭）", "Local read-only MCP (off by default)", "로컬 읽기 전용 MCP(기본 꺼짐)");
        Add("仅在命令行显式传入 --mcp 时启动 stdio JSON-RPC（MCP）只读服务，不监听网络端口；提供进程、系统摘要、硬件、服务、启动项、连接与文件占用查询，不包含任何修改类工具。默认启动界面时不会运行该服务。", "Starts a stdio JSON-RPC (MCP) read-only server only when --mcp is passed explicitly on the command line; it listens on no network port and exposes process, system summary, hardware, service, startup, connection and file-holder queries with no mutating tools. Normal UI launches never start it.", "명령줄에 --mcp를 명시적으로 전달한 경우에만 stdio JSON-RPC(MCP) 읽기 전용 서버를 시작합니다. 네트워크 포트를 수신하지 않으며 프로세스, 시스템 요약, 하드웨어, 서비스, 시작 항목, 연결, 파일 점유 조회만 제공하고 수정 도구는 없습니다. 기본 UI 실행에서는 이 서버가 시작되지 않습니다.");
        Add("适合接入支持 stdio MCP 的本地 AI 客户端；每个请求按需采样或读取，输出单行 JSON，错误写入标准错误。", "Suitable for local AI clients that support stdio MCP; each request samples or reads on demand, emits one JSON line per response and writes errors to stderr.", "stdio MCP를 지원하는 로컬 AI 클라이언트에 적합합니다. 요청마다 필요할 때 샘플링하거나 읽고 응답을 한 줄 JSON으로 출력하며 오류는 표준 오류로 보냅니다.");
        Add("• 本机只读 MCP：显式传入 `--mcp` 时在 stdio 上提供单行 JSON-RPC 服务（默认不启动、不监听端口、无修改工具），暴露 `list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections` 与 `find_file_holders` 只读工具；文件占用合并 Restart Manager 与用户态句柄扫描（共享打开与目录句柄）。", "• Local read-only MCP: passing `--mcp` explicitly starts a single-line JSON-RPC server on stdio (off by default, no listening port, no mutating tools) exposing the read-only tools `list_processes`, `get_process`, `system_summary`, `get_hardware`, `list_services`, `list_startup`, `list_connections` and `find_file_holders`; file occupancy combines Restart Manager with a user-mode handle scan (shared opens and directory handles).", "• 로컬 읽기 전용 MCP: `--mcp`를 명시적으로 전달하면 stdio에서 한 줄 JSON-RPC 서버를 시작합니다(기본 꺼짐, 수신 포트 없음, 수정 도구 없음). `list_processes`, `get_process`, `system_summary`, `get_hardware`, `list_services`, `list_startup`, `list_connections`, `find_file_holders` 읽기 전용 도구를 제공하며 파일 점유는 Restart Manager와 사용자 모드 핸들 검사(공유 열기 및 디렉터리 핸들)를 결합합니다.");
        Add("健康 {0:0}%", "Health {0:0}%", "건강 {0:0}%");
        Add("健康警告", "Health warning", "건강 경고");
        Add("健康度 {0:0}%", "Health {0:0}%", "건강도 {0:0}%");
        Add("通电 {0} 小时", "Power-on {0} h", "전원 켜짐 {0}시간");
        Add("累计写入 {0}", "Written {0}", "누적 쓰기 {0}");
        Add("来源：{0}", "Source: {0}", "출처: {0}");
        Add("• 性能：CPU 总览与每逻辑处理器曲线、动态频率与温度、内存组成、逐物理磁盘、逐网络适配器收发双曲线、GPU 利用率/温度/功耗、可用时的磁盘健康度（NVMe/ATA SMART）；概览卡与 5 个设备页。", "• Performance: CPU overview and per-logical-processor charts, dynamic frequency and temperature, memory composition, per-physical-disk and per-adapter send/receive charts, GPU utilization/temperature/power, and drive health (NVMe/ATA SMART) when available; overview tiles and 5 device pages.", "• 성능: CPU 개요와 논리 프로세서별 차트, 동적 주파수와 온도, 메모리 구성, 물리 디스크별·네트워크 어댑터별 송수신 차트, GPU 사용률/온도/전력, 사용 가능한 경우 디스크 건강도(NVMe/ATA SMART); 개요 카드와 5개 장치 페이지.");
    }
}
