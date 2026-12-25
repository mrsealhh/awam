# Awam 平台支持矩阵

> 口径：基于仓库当前实现（`src/`）、`.github/workflows/ci.yml`、`.github/workflows/platforms.yml`、`README.md` 与 `docs/ARGUS_COMPARISON.md`。未在对应平台实机验证的能力不在此处宣称“已验证”；发布前按 [`RELEASE_CHECKLIST.md`](RELEASE_CHECKLIST.md) 补齐 smoke 与人工核验。

## 总览

| 平台 | 发布产物 | 构建与 CI | 支持级别 | 签名 / 分发状态 |
| --- | --- | --- | --- | --- |
| Windows 10 22H2+ / 11 x64 | `Awam.exe`（便携单文件）、`Awam-Setup.exe`（Inno Setup 安装器） | `platforms.yml` `windows-x64`；`ci.yml` `native-aot`（win-x64） | **完整功能**，主要验证平台 | 默认未 Authenticode 签名；可用 `scripts/sign-release.ps1` 签名 |
| Windows 11 ARM64 | `Awam-win-arm64.exe` | `platforms.yml` `windows-arm64`（`windows-11-arm`，`continue-on-error: true` 预览作业） | **预览**（NativeAOT CI 构建与 MCP smoke；无 ARM64 安装器） | 默认未签名；`Awam-Setup.exe` 仅支持 x64 |
| Linux x64 | `Awam-linux-x64.tar.gz`（内含 `Awam`） | `platforms.yml` `linux-x64`（Ubuntu 24.04） | **基础支持**：`/proc` 采样 + 无显示 MCP smoke + Xvfb 演示 smoke | 未签名；tar.gz 分发 |
| macOS Apple Silicon（arm64） | `Awam-macos-arm64.zip`（内含 `Awam.app`） | `platforms.yml` `macos-arm64`（`macos-15`） | **构建 + 无显示 MCP smoke**；README 标注实机验证平台 | 仅 ad-hoc 签名（`codesign --sign -`），未 Developer ID 签名、未公证 |
| macOS Intel（x64） | `Awam-macos-x64.zip`（内含 `Awam.app`） | `platforms.yml` `macos-x64`（`macos-15-intel`） | **构建 + 无显示 MCP smoke** | 仅 ad-hoc 签名，未 Developer ID 签名、未公证 |

## 功能矩阵

图例：✅ 支持 / 可读取；⚠️ 受限或只读；❌ 不支持 / 显示不支持提示；— 不适用。权限不足、受保护进程或系统策略限制仍可能影响可读取的数据。

| 能力 | Windows x64 | Windows ARM64（预览） | Linux x64 | macOS arm64 / x64 |
| --- | --- | --- | --- | --- |
| 实时进程 / CPU / 内存 / 磁盘 / 网络 | ✅ 原生采样（NtQuerySystemInformation、PDH、IP Helper 等） | ✅ 同 x64（CI 预览构建） | ✅ `LinuxSystemSampler` 读取 `/proc/stat`、`/proc/meminfo`、`/proc/diskstats`、`/proc/net/dev`、`/proc/<pid>/*` | ✅ Mach / libproc 原生桥；内存列使用物理内存占用，无法读取时回退常驻内存；磁盘速率为可见进程读写合计 |
| GPU 遥测 / 温度 / 功耗 / SMART | ✅ WDDM D3DKMT、NVML / ADL2 / IGCL、NVMe / ATA SMART（取决于设备与权限） | ✅ 同 x64（按设备支持） | ❌ 无 GPU 遥测与温度 | ⚠️ Apple Silicon Mac 默认使用 Metal 渲染；无 Windows 同款 GPU 计数器/温度与 SMART 采集 |
| 历史、CSV 导出、诊断信息导出 | ✅ | ✅ | ✅ | ✅（历史仅保存在本机） |
| 服务页面 | ✅ SCM 枚举与启停/重启/恢复策略等操作（需权限） | ✅ 同 x64 | ❌ 返回平台不支持提示 | ⚠️ 只读列出当前会话 `launchd` 服务；不支持启停/配置 |
| 启动项页面 | ✅ Run 键、启动文件夹、打包应用、非系统计划任务 XML 等 | ✅ 同 x64 | ❌ 返回平台不支持提示 | ⚠️ 只读列出当前用户 / 所有用户 `LaunchAgents` 与 `LaunchDaemons` 配置；不表示已启用 |
| 连接页面 | ✅ TCP/UDP 枚举，IPv4 TCP 断开需权限 | ✅ 同 x64 | ❌ 返回平台不支持提示 | ⚠️ 只读刷新当前账户可见的 TCP/UDP 端点（`lsof`），无法断开连接 |
| 文件占用 / 句柄 | ✅ Restart Manager + 用户态句柄扫描、文件夹递归扫描（最多 512 文件 / 8 层） | ✅ 同 x64 | ❌ 返回平台不支持提示 | ⚠️ 只读查询当前账户可见的文件持有者（`lsof`）；不支持文件夹递归扫描 |
| 进程操作（结束/暂停/恢复/优先级/效率模式/窗口操作/运行新任务/重启资源管理器等） | ✅ 依权限而定；新增暂停/恢复、窗口置前/还原/最小化/最大化/关闭、定位前台窗口（Windows；受保护进程拒绝） | ✅ 同 x64（Windows 预览构建） | ⚠️ 仅平台已实现的操作；Windows 专属操作提示不支持 | ⚠️ 仅平台已实现的操作；Windows 专属操作提示不支持 |
| 托盘、Bento 托盘卡片、桌面挂件、全局热键、Mica、任务管理器替换 | ✅（全局热键、Mica、任务管理器替换为 Windows 专属） | ✅（Windows 专属能力同 x64） | 桌面窗口由 AwAUI Linux 后端提供；Windows 专属能力不可用 | 桌面窗口由 AwAUI macOS 后端提供；Windows 专属能力不可用 |
| 自动更新与安装 | ✅ Windows 自动更新（Atom 源检查、SHA-256/大小与 Authenticode 校验、暂存原子替换/失败回滚、7 语言重启保留） | ✅ 同 x64 | ❌ 无自动安装更新；通过发布页手动下载 | ❌ 更新中心仅跳转发布页，不支持自动安装 |
| 只读 MCP（`--mcp`，stdio JSON-RPC） | ✅ 13 个只读工具（见下） | ✅ 同 x64 | ✅ 可启动并响应 `initialize` / `tools/list`；平台不支持的工具会返回说明 | ✅ 可启动并响应 `initialize` / `tools/list`；平台不支持的工具会返回说明 |
| 主题 / 7 种界面语言 / 字体缩放 / 演示模式 | ✅ | ✅ | ✅（演示模式与 MCP 不依赖显示） | ✅（演示模式与 MCP 不依赖显示） |

## 只读 MCP 服务

- 仅在命令行显式传入 `--mcp` 时启动，使用 stdio 单行 JSON-RPC；不启动 UI、不监听网络端口、无修改类工具。
- 工具（13 个只读）：`list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections`、`find_file_holders`、`list_history_metrics`、`get_history_series`、`find_history_events`、`get_history_moment`、`get_history_processes`（逐进程历史暂未持久化，返回明确说明）。
- 默认隐私脱敏：用户目录路径、机器名/用户名、启动参数、连接远端地址默认替换为占位符；显式传 `includeSensitive: true` 才返回原始值；历史查询读取本机 `AWAMH1` 日志且不隐式触发额外采样（同实例 1.5s 内复用最近快照）。
- CI 无显示 smoke（各平台作业均执行）：发送 `initialize`、`notifications/initialized`、`tools/list`，要求退出码为 `0`，输出包含 `jsonrpc`、`serverInfo`、`tools`。Linux 在打包前对 `artifacts/publish-linux-x64/Awam` 执行 `chmod +x` 后验证；macOS 执行 `bin/osx-<arch>/Awam.app/Contents/MacOS/Awam --mcp`。
- `windows-arm64` 作业保持 `continue-on-error: true` 预览属性；其 smoke 日志需要发布前人工确认。

## 渲染后端与图形依赖

- Apple Silicon Mac 默认使用 Metal；其他平台默认使用软件渲染，可通过 `--gpu`（Windows 为 D3D11）或 `--software` 覆盖（见 `src/Awam.App/Program.cs` 与关于页）。
- Linux 桌面运行需要 X11 / Wayland 与 OpenGL ES 3 环境；CI 的 Xvfb 演示 smoke 会安装 `xvfb`、Mesa GL/EGL/GLES 与 X11 运行库，并以 `timeout 10s ... --demo --no-history` 检查进程存活（预期退出码 124，见 `platforms.yml`）。
- macOS `.app` 由 `scripts/package-macos.sh` 生成 `Info.plist`、`Awam.icns`，并执行 ad-hoc `codesign --force --deep --sign -` 与本地 `codesign --verify --deep --strict`。这不等于 Developer ID 签名或 Apple 公证。

## 签名、校验与信任现状

| 项目 | 当前状态 |
| --- | --- |
| Windows 二进制（`Awam.exe`、`Awam-Setup.exe`、`Awam-win-arm64.exe`） | 仓库不包含签名证书，默认发布包**未 Authenticode 签名**。维护者可通过 `scripts/sign-release.ps1` 使用自有 PFX 或证书指纹签名/校验；脚本不创建证书。应用内更新会校验签名：无效/不受信任的签名拒绝应用，未签名包需要用户二次确认。 |
| macOS `.app` | `scripts/package-macos.sh` 仅做本地 ad-hoc 签名；公开分发仍需 Developer ID 签名与公证。 |
| Linux tar.gz | 未签名；解压后 `chmod +x Awam` 运行。 |
| `SHA256SUMS.txt` | 由 `scripts/generate-release-checksums.ps1` 在**签名完成后**生成，`scripts/verify-release-assets.ps1` 离线校验文件存在性与 SHA-256 匹配（大小写不敏感）。校验和用于完整性校验，**不是**真实性签名；请从官方 GitHub Release 获取。 |
| CI 权限 | `ci.yml` 与 `platforms.yml` 均为 `permissions: contents: read`，不申请写权限、不发布 Release、不注入签名密钥。 |

## CI 流程与产物来源

- `ci.yml`（push `main` / tag `v*` / PR / 手动）：Release 构建 → 全量测试 → 分配预算门禁 `scripts/perf-gate.ps1` → 本地 50 张确定性视觉回归截图 `scripts/render-screenshots.ps1`（0 warning / 0 error，任一非零即失败；截图不作为上传产物）→ 上传性能门禁输出 `awam-perf-gate`；`native-aot` 作业额外发布 win-x64 AOT 并演示本地生成/校验发布校验和，上传 `awam-win-x64-aot` artifact。
- `platforms.yml`（push tag `v*` / 手动）：6 个作业分别生成 `awam-win-x64`、`awam-windows-installer`、`awam-win-arm64`、`awam-linux-x64`、`awam-macos-arm64`、`awam-macos-x64` artifacts，并运行 MCP smoke（Windows x64/ARM64、Linux x64、macOS arm64/x64）与 Linux Xvfb 演示 smoke。
- 发布用的 6 个平台产物需要从对应 tag 的 `platforms` 工作流 artifacts 下载，并按 [`RELEASE_CHECKLIST.md`](RELEASE_CHECKLIST.md) 与 `LICENSE`、`THIRD-PARTY-NOTICES.md` 一起收集为 8 个文件（再生成 `SHA256SUMS.txt` 共 9 个 Release 资产）：`Awam.exe`、`Awam-Setup.exe`、`Awam-win-arm64.exe`、`Awam-linux-x64.tar.gz`、`Awam-macos-arm64.zip`、`Awam-macos-x64.zip`。截图不再随 Release 发布，README 图片使用仓库内 `docs/images/`。

## v0.22 界面/诊断增强补记

- 快捷键：`F1` 快捷键帮助面板（列出窗口内/全局快捷键）、`Ctrl+A` 全选当前可见进程、`Alt+E` 走与 Delete 相同的结束确认流程、`Esc` 关闭帮助/引导优先。
- 首次引导：全新 preferences 环境（无历史文件）显示可跳过的引导卡；升级用户与无头截图/预览不显示；偏好保存 `onboardingSeen`。
- 历史诊断：History 页新增阈值事件时间线（CPU/内存/GPU/磁盘/网络，连续超阈合并、点击跳到峰值时刻）与所选时段 Top 进程聚合面板（仅基于内存中约 4.8 小时的 Top 5 快照，不伪造更早逐进程历史）。
- 副表窗口化：Services/Startup/Connections/Files 的 `DataTableWidget` 对超过 100 行走廊化窗口渲染与行懒工厂，只为可见行构建 cells/Node；保留 `data-row-count`、拖拽列与布局持久化。
- 进程操作：右键菜单新增暂停/恢复进程与窗口操作子卡片（置前/还原/最小化/最大化/关闭），进程页/关注页新增「定位前台窗口」；均先校验 PID 创建时间且对受保护/当前进程拒绝。
