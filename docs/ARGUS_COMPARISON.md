# Awam × Argus 逐项功能对标与 C# 低内存 / 高性能 / 小体积方案

> 对标对象：[Ray-lea/Argus](https://github.com/Ray-lea/Argus)（Rust + GPUI Kit，AGPL-3.0-or-later）。
> Awam 是独立的 C# / AwAUI 复刻验证项目（MITNC-1.0，MIT + NO CLAUDE，source-available 非 OSI 开源），非 Argus 官方，未复制 Argus 的源码、图标或图片资源。
> 更新时间：2026-12-22；对应 Awam v0.23.8（功能表已同步到当前版本；第 2–3 节保留 v0.10–v0.13 的历史实现与基准记录，最新验证数据以 README、Release Notes 与 `artifacts/` 为准）。

## 1. 逐项功能对比

状态说明：✅ 已实现；🟡 部分实现/有明确简化；❌ 尚未实现。Argus 能力以公开 README / 文档描述为准，不推测其内部实现。

| 模块 | Argus 公开能力 | Awam 现状 | 结论 / 差距 |
| --- | --- | --- | --- |
| 进程视图 | 按应用、进程树、列表查看；搜索、排序、结束进程树 | ✅ 应用/树/列表、搜索、**13 列**可选与排序（默认 8 列含 **I/O 读+写+其他** 与 **网络收+发**，可选提交内存/GPU/线程/**句柄**/优先级；应用父行按子树聚合 CPU/内存/磁盘/I/O/网络/线程/句柄）、结束任务/进程树/应用全部进程、Ctrl/Shift 多选与批量结束/优先级/效率模式/复制所选；右键启动规则、复制、打开文件位置与重启资源管理器；端口/文件占用详情页签 | 已覆盖核心；网络列依赖 ETW 权限，拒绝时降级为 0；拖拽多选未做 |
| 进程列定制 | 表格列可调 | ✅ 进程页 **13 列**（8 列默认 + 提交内存/GPU/线程/句柄/优先级在列选择器中开启）拖拽换位、右缘调宽、横向滚动；列顺序、宽度与显隐保存到本机 `preferences.txt`；服务/启动/连接/文件页同样支持拖拽换位、调宽、横向滚动，并按表持久化布局 | 主表格与副表能力对齐 |
| 进程多选 | 多选进程批量结束/调优先级 | ✅ Ctrl/Shift+单击多选与范围选择；选中条支持结束所选、批量低/正常/高优先级、效率模式开关、复制所选（TSV）、清除选择；Delete 结束、Esc 清除；用 `HashSet<int>` 仅存 PID，选中行高亮并保留主进程详情 | 已覆盖批量结束/优先级/效率模式/批量复制；拖拽多选未做 |
| 进程规则 | 右键添加规则，下次启动自动应用优先级/效率模式 | ✅ 右键“启动规则”为 exe 保存启动时优先级与/或效率模式；`preferences.txt` 以 `rule=exe\|priority\|eco` 持久化；实时采样对首次出现的 `(PID, CreateTime)` 应用一次；设置页可查看/删除；演示数据源不执行系统操作 | 按可执行文件名匹配，不支持路径/命令行参数条件 |
| 进程图标 | 真实 exe 图标 | ✅ 后台低优先级 worker + COM STA 提取真实图标、路径缓存、有界图片缓存；演示/受保护回退矢量图标 | 能力对齐；有界缓存避免长会话膨胀 |
| 进程启动控制 | 运行新任务（5 种身份）、重启资源管理器 | ✅ 进程页终端图标/“更多”菜单打开**运行新任务**对话框：标准权限、管理员（UAC `runas`）、**SYSTEM**（复制 `winlogon` 令牌、切活动会话并 `CreateProcessWithTokenW`）、**TrustedInstaller**（按需启动服务、校验 SID `S-1-5-80-956008885-…` 后使用其令牌）与**其他用户**（`runasuser` 凭据提示）；支持引号完整路径与参数；右键 `explorer.exe` 支持**重启资源管理器**（确认提示，兼容 AutoRestartShell 与手动拉起） | 高权限身份需要管理员运行 Awam；真实凭据/UAC 交互留给用户现场验证 |
| 性能总览 | CPU/内存/磁盘/网络/GPU，曲线随屏幕刷新率连续流动 | ✅ 5 张概览曲线 + 性能页侧栏 5 类总项，并在「磁盘」「网络」分组下逐物理磁盘、逐网络适配器列出（每项独立 sparkline、速率与选中详情/历史曲线）+ 每逻辑核心 sparkline；30fps 连续滚动插值 | 曲线平滑度与设备分类已对齐；按 UI 时钟仅失效重绘表面，隐藏/最小化/暂停自动降频 |
| CPU 详情 | 每核心、频率、温度、功耗 | 🟡 每核心曲线、动态频率、PDH 温度；无 CPU 封装功耗/风扇 | 封装功耗/风扇依赖内核驱动或厂商接口，当前保持纯用户态 |
| 内存详情 | 物理内存/提交/缓存 | ✅ 物理内存、提交上限/使用、缓存、内存组成与 30 天历史 | 已覆盖 |
| 磁盘详情 | 吞吐、活动时间、健康/SMART | 🟡 吞吐、活动时间、物理磁盘列表；无 SMART/健康 | 需要 NVMe/ATA 原生查询，可作为独立只读模块 |
| 网络详情 | 适配器、收发明细、峰值 | ✅ 总吞吐/接收/发送、逐适配器列表与历史曲线 | 已覆盖 |
| GPU 详情 | GPU 引擎/显存 | ✅ GPU 利用率、专用/共享显存、温度、功率（NVIDIA NVML / AMD ADL2 / Intel IGCL 与 PDH 回退）、GPU 历史与逐进程 GPU | 已覆盖用户态可读范围；按 GPU 分项视图可用 |
| 历史回溯 | 默认保留 30 天，回看任意时刻最忙进程 | ✅ 环形历史 30 天、1 分钟~30 天窗口、点击曲线选时刻、Top 5 最忙进程（约 4.8h）、CSV 导出；真实样本按天写入 `AWAMH1` 本机日志 | 能力对齐；22 B/样本分块存储，30 天满容量约 57 MB |
| 资源泄漏 | 疑似句柄/内存泄漏提示 | ✅ 至少 10 分钟五段 floor/趋势 r² 判定；演示模式可展示模拟泄漏；句柄/提交内存两类 | 已覆盖 |
| 服务 | 启停、删除服务、修改启动类型 | ✅ 列表/搜索/详情，启停、重启、启动类型（含延迟自动）、删除、转到进程、打开位置与复制；**恢复策略预设与高级自定义**（无操作、1s/5s/15s、1m/5m/15m，以及失败操作×3（不操作/重启服务/运行程序/重启计算机 + 延迟）、失败命令、重启消息、重置周期、非崩溃失败标志；经 `SERVICE_CONFIG_FAILURE_ACTIONS` / `_FLAG` 读写） | 写入需要管理员权限 |
| 启动项 | 启用/禁用/删除，含非系统计划任务、位置筛选 | ✅ Run（HKCU/HKLM/HKLM32）、当前/所有用户启动文件夹、打包应用 StartupTask 的启用/禁用/删除；**非系统计划任务**：读取 `System32\Tasks` XML，跳过 `\Microsoft\Windows` 系统树及 `\Microsoft` 下 Windows 组件，保留登录/开机触发且含 Exec 动作的任务，按当前用户/所有用户/其他用户/SYSTEM 分类，通过 `schtasks` 启停/删除；中文位置标签、真实图标/发行者/友好名称与缺失目标警告，状态写入 Explorer `StartupApproved` | 任务枚举为 XML 解析而非 COM；修改系统任务需要管理员权限 |
| 连接与端口 | 按端口搜索、断开连接 | ✅ TCP/UDP 端点、搜索/状态筛选、IPv4 TCP 断开（需权限提示）、2.2s 刷新 | 与 Argus 权限边界一致；UDP/IPv6 系统限制已说明 |
| 文件占用 | 拖入文件/文件夹，列出占用进程 | ✅ 文件/文件夹选择器与路径输入、**窗口任意位置拖放文件或文件夹**；文件夹递归扫描（最多 512 个文件、8 层，按 64 个文件分批 Restart Manager 会话合并去重，**批失败二分隔离并把单文件失败计入未检查数**）；**用户态句柄扫描**：一次 `NtQuerySystemInformation(SystemExtendedHandleInformation)`，以探针文件句柄发现 File 对象类型索引过滤句柄，`PROCESS_DUP_HANDLE` 复制后用 `GetFinalPathNameByHandleW`（1024 栈缓冲 + 32K 动态长路径缓冲）及 `FILE_ID_INFO` 硬链接 FileId 匹配解析，补充 Restart Manager 未报告的共享打开、目录/后代/当前目录句柄与硬链接别名（保护进程跳过，2.5s/条目预算）；结果列出来源，FilesPage/MCP 返回未检查文件、跳过/拒绝句柄计数 | USN/MFT 全局反查未做（Argus 亦无 MFT 枚举） |
| 托盘与监控 | 托盘 CPU 图标、菜单、桌面/任务栏常驻读数 | ✅ 动态 CPU 图标/tooltip/右键性能菜单；悬停 Bento 迷你趋势卡（CPU/内存/GPU/网络 sparkline + 磁盘）；可选桌面 Bento 趋势挂件；关闭到托盘/直接退出可选 | 已提供常驻读数；Mica/强调色见窗口外观 |
| 全局热键 | `Ctrl+Alt+Esc` 显示/隐藏窗口 | ✅ Windows 全局显示/隐藏热键（`RegisterHotKey` + `MOD_NOREPEAT`，默认 `Ctrl+Alt+Esc`，注册失败回滚并提示）与双击快速呼出（低级键盘钩子，默认 Shift 按住连按两次 Space）；设置页可编辑任意 `Modifier+Key` 组合、支持启停、标准化显示并持久化到 `preferences.txt`；窗口内快捷键完整 | 默认热键仅 Windows 全局；其他平台窗口内快捷键可用 |
| 替换系统任务管理器 | 响应 Ctrl+Shift+Esc、替换入口 | ✅ 设置页启用/恢复 Windows 任务管理器替换（IFEO `taskmgr.exe` Debugger，需管理员，冲突检测且仅清理自身写入值）；`--task-manager` 启动直接显示主窗 | 需管理员权限 |
| 窗口外观 | Mica、跟随系统强调色/深浅主题 | ✅ 自绘无边框窗口（拖动/缩放/最小化/最大化/关闭）、默认浅色、深/浅主题、6 款玻璃主题、Lucide 与自绘图标；**跟随 Windows 个性化强调色**（读取 DWM 注册表/DwmGetColorizationColor，生成 `--accent*` 内联变量）；**Windows 11 Mica 背景材质开关**（隐藏背景层、标题栏/导航/页脚透明透出系统材质，按能力检测与失败回滚） | 需 Windows 11 22H2+ 与支持 `SystemBackdrop` 的窗口后端；不支持的平台安全禁用 |
| 多语言 | 14 种 locale 界面语言 | 🟡 **7 种**：简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español（页面、托盘、卡片、更新弹窗、进程目录与对话框全量覆盖；`Localization.Translated.cs` 存放新增 4 种语言的 1545 条全量翻译，设置页/右键语言切换/preferences `language=zh-tw|ja|de|es` 持久化） | Argus 为 14 种；尚余法语、葡萄牙语、俄语、土耳其语、阿拉伯语、希伯来语、乌克兰语 |
| 软件更新 | 稳定/测试通道、后台下载、更新说明 | ✅ GitHub Releases Atom 源检查（避免未认证 API 403 限流）、发布说明、下载/进度/应用重启、自动更新与预发布开关、本地偏好；**下载后 Authenticode 校验**：有效签名直接应用，无效/不受信任/无法校验拒绝，未签名需二次确认并提示状态；WinHTTP + 轻量解析 | 需官方 Authenticode 代码签名证书后发布包才能免确认；macOS 仅跳转发布页 |
| 权限与隐私 | 标准权限查看全部进程；特权按需开启；无遥测 | ✅ 无遥测/无崩溃上传；仅本机历史日志；受保护进程拒绝操作并提示；部分数据依赖系统权限 | 与 Argus 原则一致 |
| 硬件传感器 | PawnIO 内核驱动扩展温度/功耗/风扇/SMART | 🟡 不加载内核驱动；用户态已有 CPU 温度（PDH Thermal Zone）、GPU 温度/功耗（WDDM/NVML/ADL2/IGCL 与 PDH）、CPU 动态频率与核显能耗计数；**新增磁盘健康只读探测**：NVMe SMART/Health log（`IOCTL_STORAGE_QUERY_PROPERTY`）与 ATA SMART READ DATA（`IOCTL_ATA_PASS_THROUGH` / `SMART_RCV_DRIVE_DATA` 回退），带后台线程 + 180ms 取消超时（`CancelSynchronousIo`），在硬件面板显示健康度/温度/通电小时/累计写入（控制器不支持时静默省略）；CPU 封装功耗、风扇未做 | 完整 SMART 需部分控制器/驱动支持；CPU 封装功耗与风扇需内核驱动或厂商接口 |
| AI 访问 | 本机 MCP 只读查询（默认关闭） | ✅ **显式 `--mcp` 启动 stdio JSON-RPC 只读 MCP 服务**（默认关闭，不监听端口、无修改工具）：`initialize`/`tools/list`/`tools/call`，**13 个只读工具**：`list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections`、`find_file_holders` + 历史 `list_history_metrics`/`get_history_series`/`find_history_events`/`get_history_moment`/`get_history_processes`；默认脱敏路径/账户/启动参数/远端地址/机器名，`includeSensitive:true` 显式返回原始值；同实例短 TTL 复用最近快照；历史查询只读本机 `AWAMH1` 日分片（最多 90 天/200 点/400 万条扫描） | ✅ stdio 显式启用，无网络监听、无写操作；逐进程历史尚未持久化（工具明确返回 `available:false` 与原因）；桌宠 AI 阈值分析仍保留 |
| 安装与分发 | 安装版/便携版、签名、ARM64 | 🟡 win-x64 NativeAOT 单文件约 18.3 MiB；Linux x64 tar.gz；macOS arm64/x64 `.app`（CI 构建）；`platforms` 的 Windows ARM64（`windows-11-arm`）预览构建作为 `Awam-win-arm64.exe` 随发布包提供；**Inno Setup 安装包 `Awam-Setup.exe`**（`installer/Awam.iss`，`platforms` 的 windows-x64 作业下载 Inno Setup 6.7.4 编译，当前用户安装到 `%LOCALAPPDATA%\Programs\Awam`、开始菜单/可选桌面快捷方式、卸载项）；`scripts/install.ps1` 提供无安装器安装/卸载，`scripts/sign-release.ps1` 提供 signtool 签名/校验钩子；更新包签名校验已内建 | 未配置 Authenticode 证书（发布包仍未签名）、macOS Developer ID 签名与公证未做；无非 x64 安装包 |
| 性能测量 | 页面切换 28–52ms、冷启动 739ms（官方数据） | ✅ 自带 `scripts/verify.ps1` / `perf-gate.ps1`：Release 构建、全量测试、分配预算门禁（PDH ≤ 32 B、原生采样 ≤ 96 B/进程、引擎/设备历史 ≤ 64 B/样本）、50 张无头截图、NativeAOT 实测；v0.21.0 稳态实测 PDH **~2.3–2.9 ms / 0 B**、原生 **~9–14 ms / 288 B/样本（约 0.6 B/进程，466 进程）**、引擎/设备历史 **0 B/样本**；`ProcessInfo`/设备数组 8 代池化、设备采样改值类型，慢速 PDH 传感器 1/4 降频 | 不直接比较不同机器的绝对耗时；Awam 以分配预算与可重复探针为门禁 |
| UI 技术路线 | Rust + windows-rs + GPUI Kit | ✅ 纯 C# AwAUI 0.2.22 code-first + AwA.Arc Primitives 0.1.9 + NativeAOT | 自研轻量表格/曲线避免引入大型 UI 包 |

## 2. 界面与体验修复记录（v0.10–v0.13 历史）

1. **默认窗口加高**：默认逻辑窗口从 `1260×700` 调整为 `1280×840`，最小高度 `640`，一屏可展示概览条 + 更多进程行；125% 缩放下实机窗口 `1600×1050`。
2. **字体渲染清晰度（v0.10.0 更新）**：主窗口与托盘卡片改用 `TextAntialiasingMode.Auto`，默认采用软件渲染以启用 Win32 ClearType 子像素 LCD 文本；经检查 AwAUI 0.2.19 仅软件后端实现 `ISoftwareLcdTextSurface`，D3D11 GPU 后端仅灰度字形，故默认软件渲染、`--gpu` 可选。页面切换过渡改为纯透明度淡入，去掉 `translateY` 造成的文字亚像素位移。
3. **其它页表格列**：新增通用 `DataTableLayout` / `DataTableWidget`（不改动进程页既有行为），服务、启动项、连接、文件占用四页均支持：
   - 表头左右拖动换位；
   - 右侧手柄拖拽调宽，使用指针捕获；
   - 首次调宽时按实测渲染宽度冻结全部列，之后只移动被拖拽边界，不挤压邻列；
   - 列宽总和超出视口时显示横向滚动条；
   - 每个页面的布局状态保存在 `AwamStore`，切换页签后保留，`ResetUiDefaults` 一并恢复。
4. **采样曲线连续流动**：对标 Argus “曲线随屏幕刷新率连续流动”：
   - 新增 `ChartMotionTicker`：通过 `UIRoot.Clock.Schedule` 约 30fps 调度，只调用 `DrawingSurfaceElement.InvalidatePaint()`，**不重建组件树**；
   - 新增 `ChartScroll`：按“距最新采样点经过时间 / 时间窗口宽度”计算右缘滚动相位，所有曲线按真实时间连续左移，并在右缘延展最新值，到下个采样点无缝衔接；
   - 覆盖进程页 5 条概览 sparkline、性能页设备条/详情/每核心 sparkline、历史页曲线、托盘悬停 Bento 卡片 4 条 sparkline；
   - 暂停采样、查看历史选中时刻、窗口隐藏到托盘、窗口最小化时不再重绘；静止时调度降为 160ms 仅检查状态，避免后台空转。
5. **进程多选与批量操作**：进程行支持 Ctrl 单击切换选择、Shift 单击范围选择（按当前可见行顺序），普通单击保持原单选切换；选中 2 个以上进程时表格上方出现批量操作条，可一次结束所选（保护进程自动跳过并确认）、设置低/正常/高优先级、开启/关闭效率模式或清除选择；工具栏“结束任务”在单选时结束当前进程、多选时结束所选；支持 Delete 结束、Esc 清除多选。选中集合仅保存 PID（`HashSet<int>`），每次采样会剔除已退出 PID，避免状态泄漏。
6. **启动规则**：进程右键菜单新增“启动规则”分组，可为当前可执行文件保存启动时优先级（5 档）与/或效率模式；规则以 `rule=chrome.exe|64|1` 形式写入本机 `preferences.txt`，兼容已有偏好文件。实时 Windows 采样发现匹配规则的新 `(PID, CreateTime)` 时只应用一次（记录集合上限 4096 并清理失效项），失败静默忽略；设置页新增“启动规则”卡片可查看/删除；演示数据不执行系统调用。
7. **Windows 全局热键**：`WindowsTraySurface` 在已有隐藏消息窗口上注册 `Ctrl+Alt+Esc`，按下时在窗口可见/已最小化与隐藏到托盘之间切换主窗口；注册失败不崩溃。设置页快捷键说明与提示同步更新。

## 3. C# 底层低内存 / 高性能 / 小体积优化（历史基准记录）

### 3.1 历史环形缓冲：紧凑分块存储

- 原实现每个 `HistorySample`（Int64 + 7 个 float）在 8 字节对齐下约占 40 B，30 天 1 Hz（2,592,000 点）约 104 MB。
- 新实现 `HistoryStore` 使用惰性分块 `SampleChunk`：
  - 时间戳 `long`（8 B，保证环形回绕时精确无基准漂移）；
  - CPU / 内存 / GPU 百分比量化到 `ushort` 的 1/100 单位（各 2 B，精度 0.01%）；
  - 磁盘/网络/收发速率使用 `Half` IEEE 半精度（各 2 B）；
  - 合计 **22 B/样本**，30 天满容量约 **57.2 MB**，较原实现降低约 **45%**；未采样时仅按需分配 4096 样本块（约 90 KB/块）。
- `FullyGrownEstimatedBytes` 单测断言 30 天容量 < 60 MB；环形回绕、时间范围、CSV、日志回读和查询测试全部保持通过。

### 3.2 历史查询分配减半

- `HistoryStore.Query` 原实现每桶分配 7 个累加数组 + 7 个输出数组 + counts 数组（共 15 个数组）；新实现直接在 7 个输出数组上累加、原地归一化并前移补空桶，`counts` 使用 `ArrayPool<int>.Shared` 复用。
- 空数据帧按桶数缓存共享（`HistoryFrame` 只读消费），不再每次刷新分配 7 个 NaN 数组。
- 新测试 `HistoryStore_UsesCompactStorage_AndQueryAllocatesOnlyOutputArrays` 验证 180 桶查询分配不超过“7 个输出数组 + Frame 对象 + 2KB 余量”的预算。

### 3.3 进程表与图标缓存

- `ProcessPage` 行构建不再为每行分配 `Dictionary<ProcessSortColumn, Node>`，改为固定 10 槽 `Node?[]`，按枚举索引取用，减少每帧数百个小对象与哈希桶分配。
- `ProcessIcons` 图标/路径缓存设置上限：进程路径缓存 FIFO 上限 8192（原先 >4096 直接整表清空，会触发全量图标重解析风暴），图片缓存上限 384；长时间运行不会无界增长。

### 3.4 UI 绘制与动画开销

- 曲线动画只失效 `DrawingSurface` 的录制/绘制，不触发组件 Build；无新增定时器线程，统一挂在 AwAUI `UIClock` 上。
- 窗口隐藏/最小化/暂停时通过 `IsWindowVisibleForAnimation` / `IsActive` 降频并跳过失效，不产生后台重绘。
- 页面过渡去掉 `translateY`，减少合成层与文字重采样；字体字重/色彩层级保持不变。

### 3.5 包体积（NativeAOT）

- 依赖收敛：`AwAUI.Arc` 伞包（会带入 `AwAUI.Arc.Charts` / `Tables` / `Extras`）替换为实际使用的 `AwAUI.Arc.Primitives`（传递引入 Core/Primitives，仍保留 Arc 按钮/开关/进度/分段控件与主题能力）；没有引入 Arc Charts/Tables 等大体积包（自带轻量 `ChartRenderer` / `DataTableWidget`）。
- 发布启用 AwAUI AOT `SizeOptimized=true`（`PublishAot=true` 时生效）：去符号、关闭堆栈跟踪/指标/启动钩子、折叠相同方法体、关闭诊断/HotReload/DesignMode 运行时开关，同时保持 `OptimizationPreference=Speed` 不牺牲曲线渲染性能。
- 实测 NativeAOT win-x64 单文件（本机 .NET 11 SDK 编译 `net10.0-windows`，含多选/规则/全局热键、C# 15、v0.10 UI/GC 与 v0.10.1 Atom 更新解析后的最终体积）：
  - 优化前：`16,185,344` 字节（约 15.4 MiB）；
  - 优化后：`14,182,400` 字节（约 13.5 MiB）；
  - 减少 **2,002,944 字节（−12.4%）**；相对 14,115,840 B 的 SizeOptimized 基线共增加约 65 KB。

### 3.6 后续可选优化路线与本机验证（2026-12）

本节区分已测收益与待验证假设。`Awam.Bench` 使用 Release / .NET 10.0.16；源代码评测为同机同 runner 的 base/current 交替 6 轮；系统有后台负载，真实 sampler 和 UI 渲染仍需安静环境复测。

#### 已验证：进程视图构建与长历史查询

- `ProcessViewLogic` 由 `Dictionary<int, ProcessInfo>` 改为 PID→数组索引，cluster key 用与快照数组对齐的 `int[]`；应用成员索引只为正数 application cluster 建表，减少 struct 复制、standalone 的字典/list 分配和重复成员数组；未过滤时成员数组原地排序复用，过滤时一次精确裁剪。
- 同一份 Release runner，基线 HEAD `8898846` 与优化后代码交替 6 轮：640 进程 `List` 中位 **167,164 → 162,558 ns/call（−2.8%，范围重叠）**，可视作持平；640 进程 Applications + `chrome` filter **292,522 → 41,496 ns/call（−85.8%）**。
- 追加相同 Release runner 下进程规模 A/B 8 轮（中位数/范围，合成数据）：Applications+filter 500 / 2k / 10k 时间 **359 / 1,096 / 14,894 µs → 152 / 373 / 1,522 µs**（约 −58% / −66% / −90%）；分配 **435 / 1,767 / 8,536 KB → 88 / 335 / 1,715 KB**（约 −80%）。Applications 全量 10k **19.79 → 5.41 ms**（−72.7%），分配 **14.26 → 5.03 MB**（−64.7%）。List 500 / 2k / 10k 中位时间约 **674 / 774 / 4,862 µs → 684 / 863 / 4,683 µs**；各自范围重叠，时间没有稳定收益；分配约降低 2% / 7% / 7%。详细逐轮记录：`artifacts/bench-ab-summary-extra.jsonl` 与 `artifacts/bench-ab2-{base,current}-1..8.txt`。所有数据为合成快照与本机 Quickest-of-3 场景测量，2k List 当前分布较宽；不能直接等同实时桌面帧耗时。
- `HistoryStore.Query` 改为按 chunk 连续扫描，减少长时间窗口逐 sample 的 `% capacity`、除法与 chunk lookup。6 轮同 runner：60s/240 buckets **11,533 → 4,238 ns/query（−63.3%）**；24h/320 buckets **1.495 → 0.875 ms/query（−41.5%）**。新增回归测试覆盖容量 5000（非 ChunkSize 4096 整数倍）跨界 + 环回与乱序时间戳在 `newestTs` 处截断边界，确认提前终止语义与旧实现一致；结果仍基于单机 synthetic history，应同时以 10k+ tests 与真实历史密度复核。
- 新增 chart 桶数分配画像：44/52/180/320 buckets 每次约 **1,504 / 1,728 / 5,312 / 9,232 B**；三读者+单写者 synthetic 锁竞争的 P95 多轮约 0.05–0.13ms，写入 P99 波动明显。当前证据支持减少 query 扫描成本，但不足以支持重写同步模型或默认复用输出数组（HistoryFrame 消费方会持有数组）。

#### 已验证：NativeAOT 体积配置（2026-12）

- 先前把 `<SizeOptimized>true</SizeOptimized>` 写在 `Awam.App.csproj` 主体中对 0.2.19 AwAUI buildTransitive props 不生效：NuGet props 先于项目主体求值，预设从未应用（ILC 响应文件仍是 `--stacktracedata`、`UseSystemResourceKeys=false`、`Runtime.VxsortDisabled.lib`）；`IlcOptimizationPreference=Size` 也是无效参数。本轮把 `SizeOptimized=true` 移到 `Directory.Build.props`（先于 NuGet props 求值），并在 `Awam.App.csproj` 的 `PublishAot=true` 条件下显式设置 `StackTraceSupport=false` 与 `IlcDehydrate=true`。当前发布响应文件确认：`--Ot`（Speed 代码生成）、`--dehydrate`、`--methodbodyfolding:all`、`UseSystemResourceKeys=true`、无 `--stacktracedata`、`Runtime.VxsortEnabled.lib`。`OptimizationPreference=Size` 仍是正确的大小代码生成开关（`--Os`、`--dehydrate`）。
- 同机同源码 clean publish 体积（本机 .NET 11 SDK / `net10.0-windows` / win-x64）：v0.12.0 已发布 `Awam.exe` **14,912,512 B**；修复前配置本机重编 **14,907,392 B**；v0.12.1 最终默认配置（含性能页 UI 改动）**13,161,472 B**，较同源码基准减少 **约 11.7%**。可选 `-p:OptimizationPreference=Size` 得到 **12,123,136 B**（较 v0.12.0 减少约 18.7%，较默认配置再减 1,038,336 B / 约 7.9%），但真实 UI/SIMD 光栅吞吐尚未在安静设备上验证，保留为优先包体的可选发布档，不改为默认。
- 速度门槛证据：同源码 AOT 编译的 `Awam.Bench`（旧 default 对比 adopted preset）交替 5 轮 `bench` + 3 轮 `profile`，中位数均落在噪声范围内（List 640 330.7→327.5 µs、Apps filter 71.2→72.0 µs、24h Query 1.2→1.2 ms、PDH core 2.8→2.6 ms、GPU-heavy 3.4→3.7 ms、native sampler 10.8→13.6 ms 但范围重叠）；多次启动/工作集/私有内存中位数差异在约 13 ms / 3 MB 的负载噪声内。采用该 profile 的 AOT `Awam.exe` 已通过真实桌面 `--demo`/live/窄窗口/托盘卡片截图冒烟；23 张 Headless 截图 AwAUI 诊断 0 warning / 0 error。`OptimizationPreference=Size` 目前仅完成 Headless 预览与 AOT 核心 bench 对照（未见一致回退），不默认启用。

#### C# 15 / AwAUI 选型复核

- C# 15 已用在容量表达式、带标签 continue 等高频代码中；语法本身不构成加速承诺。项目锁定 `net10.0(-windows)` 是为了和 AwAUI 0.2.19 runtime/API/AOT 行为兼容；未发现值得为当前监控热路径迁入 Preview union/closed 或改用扩展索引器的证据。
- AwAUI 0.2.19 由 NuGet 锁定；`F:\gitlab\arc` checkout 是 `feat/toast-max-height`，不是 0.2.19 发布 commit（包元数据 commit `f55664328f89284358560378fc9c0b763b7dd84c`），因此本轮未把未对应源码快照的 Arc 工作树改动推断为本项目优化机会。

#### 仍为假设、未默认落地

1. History 日志 v2：在保留 v1 reader 的情况下增加紧凑写入格式，降低磁盘空间；需验证崩溃恢复、跨版本读取和 30 天滚动。
2. 分层历史保留：24h 原始点 + 30 天分钟汇总可能显著降低内存，但会影响查询与回溯语义，须另做格式/业务设计和长时间检验。
3. 普通 List 视图路径、WGC GPU/FPS/P95、托盘隐藏与 1h 长驻泄漏测试尚未得到稳定的跨应用配对数据；不以仿真微基准代替桌面实测。
4. 后续若继续优化，应优先用 `Awam.Bench` 扩到代表性进程规模 + allocations，再以 `scripts/verify.ps1` 测试/门禁和 Size/Speed AOT profile 对照闭环。统一报告绝对量、配对差、中位数、P90、极差、CPU 噪声、构建 SHA 和功能配置。

### 3.7 C# 15 技能与低内存优化（.NET 11 SDK / `net10.0-windows`）

- 仓库内置上游技能副本 `.agents/skills/csharp-15/`（`SKILL.md` 与 `references/` 8 篇：union/closed/集合表达式参数/扩展索引器/标签 break-continue/静态接口成员/内存安全预览/迁移清单），并新增 `.editorconfig` 启用 `csharp_style_prefer_labeled_jump_statements = true`（IDE0410 suggestion）。
- 项目配置 `<LangVersion>15</LangVersion>`，继续以 `net10.0-windows` 为目标以兼容 AwAUI 0.2.19 / Arc 0.1.9；CI 安装 .NET 11 SDK + .NET 10 目标包/运行时，NativeAOT 仍以 .NET 10 目标发布。
- 落地优化（仅使用 net10 运行时可直接降级的 C# 15 GA 语法；未启用 preview 内存安全模型，也未引入需要 net11 运行时的 union/closed 依赖）：
  - **集合表达式参数 `[with(...)]`**：`ViewLogic` 的 `BuildRows`/`BuildTreeRows`/`BuildApplicationRows`/`AddStandaloneGroup`/`TryGetApplicationCluster` 与 `AwamStore` 的多选集合、规则集合、应用规则存活集改用 `[with(capacity: …)]` / `[with(StringComparer.Ordinal), …]`，按上界/容量一次分配，减少 List 扩容与拷贝。
  - **带标签 `continue`**：`PdhTelemetry.ContainsIgnoreCase` / `LastIndexOfIgnoreCase` 用 `continue scan;` 替代内层 `break` + 外层长度判断，简化 PDH GPU 实例名（`engtype_`）解析热循环。
  - **减少中间数组/字典查找**：`FilterAndSort` 直接写入结果数组（无过滤时不产生 `List<T>` + `ToArray` 两份数组）；`ComputeClusterOf` 去掉每跳冗余的 `ContainsKey`；`AddStandaloneGroup` 复用单一 `members.ToArray()` 结果。
- 同机 `Awam.Bench bench` 单次对照（640 进程合成快照）：`ProcessViewLogic(List, sort CPU)` **208,296 ns/call → 5 次中位 145,573 ns/call**（5 次范围 137,637–227,489 ns）；`ProcessViewLogic(Apps, filter+"chrome", sort CPU)` **390,020 ns/call → 5 次中位 318,309 ns/call**（188–433 µs，共享主机抖动较大，仅作方向性参考）；`DemoSnapshotFactory.Create` 未改动（≈9.7–10.6 µs/frame，4,936 B/frame 不变）。

### 3.8 v0.10.0 UI / 文本 / GC 优化

- **窗口置顶**：标题栏新增 `title-pin` 按钮与 `.title-btn.active` 状态，`AwamStore.ToggleTopmost()` 同步 AwAUI `Window.Topmost`；三语 tooltip 与真实点击测试通过。
- **托盘图标**：修正 `WindowsTraySurface.IconInfo` 缺失 `xHotspot`/`yHotspot` 的 P/Invoke 布局（x64 `ICONINFO` 32 字节），`CreateIconIndirect` 返回有效 HICON，自定义绿色性能条图标正常显示。
- **清晰文本根因**：AwAUI 0.2.19 仅软件后端通过 `ISoftwareLcdTextSurface` 使用 ClearType 亚像素字形；D3D11 GPU 后端为灰度 Alpha mask。主窗口/托盘卡改用 `TextAntialiasingMode.Auto`，默认软件渲染（`--gpu` 可选 D3D11）。
- **GC 与常驻内存**：工作站 GC、禁用并发 GC、`RetainVM=false`、`ConserveMemory=5`（ILC `--runtimeknob` 验证）；NativeAOT demo 软件路径 WorkingSet ~92–102 MB / Private ~65–74 MB，对比 D3D11 路径 ~137–147 MB / ~128–137 MB（修复前基线 136.9 MB / 132.5 MB）。

### 3.9 v0.10.1 自动更新 403 修复

- 根因：更新检查默认调用未认证 GitHub REST API `https://api.github.com/repos/mrsealhh/awam/releases?per_page=10`；共享公网 IP 的 60 次/小时限额耗尽后返回 `HTTP 403`（`X-RateLimit-Remaining: 0`）。
- 修复：`UpdateService` 默认改用不限该配额的 `https://github.com/mrsealhh/awam/releases.atom`，新增 `ParseLatestAtomRelease` / XML+HTML 实体与标签剥离解析；从 Atom entry 提取 tag、标题、纯文本更新日志、更新时间并构造确定性下载地址 `https://github.com/mrsealhh/awam/releases/download/{tag}/Awam.exe`。REST API 仅保留为 Atom 失败时回退；`WinHttp.Get` 对 `.atom` 请求发送 Atom/xml Accept 头。已本地实测 0.9.0→v0.10.0 检查成功且不再出现 403。

### 3.10 v0.13.0 新采样与 UI 特性性能评估

- **PDH 每设备数据（零新增分配）**：`PdhTelemetry` 将磁盘读取/写入/空闲改为 `PhysicalDisk(*)` 通配数组，并从同一次读取同时得到 `_Total` 汇总与逐物理磁盘值；网络继续使用 `Network Interface(*)` 数组并同时输出逐适配器值。实例名只在首次出现时分配字符串并缓存匹配，稳态采样 `0 B/sample`。实测 `Awam.Bench profile`：PDH core-only 2.59–3.21 ms，1-in-4 GPU 平均 2.69–3.51 ms/sample（门禁 12 ms），分配 0 B（门禁 512 B）。
- **进程 I/O 与网络**：I/O 直接复用 `NtQuerySystemInformation(SystemProcessInformation)` 已读取的读/写计数并补读 offset 248 的 OtherTransferCount，仅按 PID 在 `ProcessInfo` 追加 3 个 double（每进程 +24 B）；每样本精确大小 `ProcessInfo[]` 的分配实测由 112.6 B/进程升至 137.4 B/进程（+24.8 B/进程，含设备数组，门禁 200 B）。进程网络由 `KernelNetworkSampler` 开启私有 ETW 内核网络会话（失败回退 Microsoft-Windows-Kernel-Network manifest provider），低于正常优先级消费线程本地累加，每 256 事件或缓冲区回调批量合并到共享字典；监控线程仅每 tick 清空一次字典并计算速率，无每包锁/分配。本机 `Awam.Bench live` 实测 576 进程时账户级收/发与系统 PDH 总量同量级且首个 flush 后 12 个 PID 有非零流量；不可用时安全降级为 0。
- **性能页分组与历史**：侧栏为每块物理磁盘/每个网络适配器各渲染一个 `DrawingSurface`（本机 2 磁盘 + 1 适配器 + 5 个总项），`DeviceHistoryStore` 用固定 180 点 × 4 通道 ring 记录每设备历史（每个设备约 2.9 KiB），只在采样 tick 追加，不进入热采样循环；`HistoryStore` 仍只存聚合 60s/30 天历史，无额外磁盘日志格式变更。23 张无头截图 0 warning / 0 error。
- **启动项按需读取**：`StartupCatalog.Load` 只在打开/刷新启动页时在后台线程运行，本机（101 个注册包）读取并解析 3 个含 StartupTask 的清单、17 项启动项耗时约 0.15–0.24 s；为控制 NativeAOT 体积，用内置轻量 XML 标记扫描器替代 `System.Xml.Linq`，将新增大小从约 +4.0 MB 降到 **+289,280 B**（最终 `Awam.exe` 13,450,752 B / 约 12.8 MiB，较 v0.12.1 +2.2%）。
- **验证**：Release/Debug 各 132/132 测试通过；三语 `LocalizationTests` 无缺失键；`scripts/verify.ps1` 退出码 0（构建 0 警告 0 错误；性能门禁 PASSED：PDH 2.92 ms/0 B，原生 12.19 ms/137.4 B/进程，576 进程）；真实桌面 AOT 截图为 `artifacts/desktop-*.png`；本机真实验证启动项 17 项、性能侧栏 2 磁盘/1 活动适配器。

### 3.11 v0.20.8 采样性能压榨

- **快照数组 8 代池化**：新增 `SnapshotArrayPool<T>`，对 `ProcessInfo[]`、`CpuPerCore`、`DiskDeviceSample[]`、`NetworkDeviceSample[]`、`GpuDeviceSample[]` 按“最近 8 个样本代”保留热数组（保证近期发布的 `MonitorSnapshot` 仍可安全读取），8 代之后按精确长度回收复用；空闲池上限 24 个数组（每长度最多 4 个）控制常驻内存。`WindowsSystemSampler` 将 `ParseProcesses` 从逐样本 `new ProcessInfo[]` 改为写入复用 scratch 后复制进池化数组；磁盘/网络/GPU 设备标签字符串与 GPU id 缓存一次，GPU 临时计算数组复用；PDH 温度/Energy Meter 拆入慢速查询，每 4 个核心采样刷新一次（中间保持上次值）。
- **实测（`scripts/perf-gate.ps1`，v0.20.8）**：PDH **2.39 ms/样本，0 B/样本**（此前 2.84 ms）；原生采样 **8.71 ms/样本，568 B/样本**，437 进程 → **1.3 B/进程**（此前 13.85 ms / 66,982 B/样本 / 139.3 B/进程）；进程 `NtQuery` 仍是主要内核开销（约 5.6 ms），窗口枚举/解析循环仅约 0.24 ms。性能门禁预算保持 PDH 12 ms/512 B、原生 60 ms/200 B。
- **回归测试**：新增 `V0208FeatureTests` 3 项：池保留最近 8 代并在第 9 代复用、不同长度不串用；Windows 稳态采样分配低于 40 KB/样本门槛并保持进程列表自洽。总测试数 258。

### 3.12 v0.20.9 采样稳态分配、UI 派生缓存与文件占用/磁盘健康加固

- **采样与引擎稳态分配**：`DiskDeviceSample`/`NetworkDeviceSample`/`GpuDeviceSample` 改为 `readonly record struct`（省去每样本每设备对象分配）；`MonitorEngine.SampleOnce` 去掉 `snapshot with { Sequence = ... }` 整对象克隆（改为直接写回 `Sequence`）；`DeviceHistoryStore` 按类型拆分字典，追加样本不再拼接 `disk:`/`net:`/`gpu:` 键字符串。`Awam.Bench profile` 新增探针：空采样器下 `MonitorEngine.SampleOnce` **0 B/样本**、`DeviceHistoryStore.Append`（演示设备数组）**0 B/样本**。
- **性能门禁收紧**：`scripts/perf-gate.ps1` 默认预算从 PDH 512 B / 原生 200 B/进程、无引擎探针，收紧为 PDH **32 B**、原生 **96 B/进程**、引擎与设备历史各 **64 B/样本**，并解析新增探针行。实测 PDH **2.33–2.93 ms / 0 B**；原生稳态 **288 B/样本、466 进程 → 0.6 B/进程**（负载波动时 8.85–14.42 ms/样本）；若 5 个测量帧中进程数发生变化，`ProcessInfo[]` 新长度池化数组会带来一次性约 65 KB 分配，摊薄约 28 B/进程（仍低于 96 B 门禁）。
- **UI 热路径**：`SettingsPage` 将依赖 `Snapshot.Value` 的采样/历史统计 8 行 KV 拆为独立 `SettingsSamplingStatsView` 子组件，1 Hz 快照只重建该小块，不再每秒重建主题卡、滑块、热键与 7 语言 chips；`ProcessPage` 缓存 `ProcessViewLogic.BuildRows/BuildFavoriteRows` 派生行模型与缺失关注项，以 `Snapshot` 引用、模式、查询、排序列/方向、关注版本与折叠状态校验失效，选中/列宽拖动/右键刷新时复用，不跨代持有池化数组。
- **文件占用补齐**：Restart Manager 批扫描失败改为递归二分隔离，单文件失败计入 `UncheckedFiles` 而不拖垮整次查询（会话启动失败仍作为全局错误）；句柄扫描新增 `GetFileInformationByHandleEx(FileIdInfo)` 按卷序列号 + 128 位 FileId 匹配硬链接别名，`GetFinalPathNameByHandleW` 使用 1024 字符栈缓冲并在超长时按需扩容到最多 32768 字符；统计未检查文件、跳过句柄、拒绝访问（`UncheckedFiles`/`HandleScanSkipped`/`HandleScanDenied`）并接入 FilesPage 提示与 MCP `find_file_holders` JSON。
- **磁盘健康探测加固**：修复 `StorageHealthProbe.TryProbeDisk` 中超时路径提前 Dispose `ManualResetEventSlim` 与后台线程 `Set()` 的竞态（仅在 worker 完成并 Join 后释放，超时留给 GC）；虚拟总线（bus 14/15）跳过无意义的 SMART 探测；NVMe 温度原始 Kelvin 越界（0 或超出 273–423）返回 `null` 而不 clamp 成 0°C，`percentageUsed` 显式 clamp 0–100；ATA 解析容忍截断载荷并只读取完整属性条目，ATA PASS_THROUGH 校验完整返回长度，NVMe 偏移校验避免整数溢出。确认传统 ATA `SENDCMDOUTPARAMS.bBuffer` 偏移仍为 16（`ntdddisk.h`），未误改既有布局。
- **验证（v0.20.9）**：Release/Debug 各 **276/276 测试通过**（新增 `V0209CorePerformanceTests`、`V0209UiOptimizationTests`、`V0209FileLockTests`、`V0209StorageHealthTests` 共 18 项）；Release/Debug 构建 0 警告 0 错误；`scripts/verify.ps1` 通过，`perf-gate.ps1` PASSED（PDH 2.33 ms/0 B，原生 14.42 ms/0.6 B/进程、466 进程，引擎与设备历史 0 B/样本）；50 张无头截图全部 0 warning/0 error（新增 FilesPage 诊断计数文案覆盖 7 语言）。NativeAOT 自测 `Awam.exe` 20,083,712 B（较 v0.20.8 +18,432 B），`Awam.PerfProbe` 可见窗口 A/B 启动/运行正常（3 对 15s：软件渲染 demo 稳态无崩溃，帧耗时受共享环境软件光栅化波动主导，Build P95 0.67→0.72 ms 属噪声级，UI 缓存正确性由事件测试覆盖）。

### 3.13 v0.21.0 稳定止血、可信更新与诊断能力

- **更新链路止血**：`UpdateRelease` 解析 GitHub API 资产摘要（可选尾部 `AssetDigest`）；新增 `UpdateIntegrity` 做大小与 SHA-256 校验（空摘要/0 大小表示不检查），下载后失败会删除临时/目标文件并抛出明确 `InvalidDataException`；`WinHttp.Get` 改为临时文件 + `File.Move(overwrite:true)` 原子落盘。`UpdateInstaller` 应用前再次校验完整性（`ApplyAndRestart(exe, release)`），隐藏 PowerShell 脚本启用 `$ErrorActionPreference='Stop'`、等待旧进程退出（20s 超时）、复制到同目录唯一暂存文件、替换前复核大小/SHA-256、目标重命名为 `.update-backup` 后原子移动、失败自动恢复旧版，错误写入 `%LOCALAPPDATA%\Awam\logs\update-error.log`；重启 `--lang` 保留全部 7 种语言（`Localizer.LanguageCode`：zh/zh-tw/en/ko/ja/de/es）。非 Windows 更新对话框统一只打开发布页/下载说明，不再显示无效下载/应用按钮；只读/Program Files 目录给出明确手动替换指引。
- **本地错误可观测与恢复（无遥测）**：新增 `ErrorLog`（内存 100 条环形 + `%LOCALAPPDATA%\Awam\logs\errors.log` 文件最多 200 行、线程安全、记录失败绝不抛出），Program 注册 `AppDomain.UnhandledException` 与 `TaskScheduler.UnobservedTaskException`（`SetObserved` 防级联）；采样失败、历史日志失败、更新/偏好错误均记录。`HealthStatusView` 作为独立子组件订阅 `Snapshot.Value`，仅当 `snapshot.Warning` 非空时显示 `sampling-warning` 警告条与「导出诊断」按钮，不重建 Shell；`DiagnosticsReport` 新增 `[update]` 与 `[recent_errors]` 区块且不包含 API Key；偏好保存失败通过 `LastSaveError` 上报并提示，加载损坏行/异常记录日志但不崩。窗口标题与 About 改为独立产品表述「Awam · Awa Task Manager / 独立实现与致谢」，保留许可证、非 Argus 官方与未复制源码/资源声明。
- **MCP v2（只读、隐私优先）**：工具 8→**13**，新增 `list_history_metrics`、`get_history_series`、`find_history_events`、`get_history_moment`、`get_history_processes`（逐进程历史尚未持久化，明确返回 `available:false` 与原因，不伪造）；只读解析本机 `AWAMH1` 36B/条日分片（支持环境变量/构造覆盖目录、`FileShare.ReadWrite|Delete`、损坏尾部/坏 magic/短文件容错，时间范围最大 90 天、series ≤200 点、单次扫描 ≤400 万条）。相关工具新增 `includeSensitive`（默认 false）：默认脱敏用户主目录路径、机器名/用户名、启动项命令参数、连接远端地址，显式 opt-in 才返回原始值；错误串同样脱敏；stdout 保持纯 JSON-RPC。`McpServer` 同实例短 TTL（1500ms）复用最近采样快照与硬件缓存，连续工具调用不再重复原生采样。
- **桌宠 AI 安全**：新增 `PluginSecretStore`，Windows 上使用 DPAPI（CurrentUser + 应用熵，`dpapi:v1:` 前缀）加密保存 API Key，旧明文可读并下次保存自动迁移；解密/损坏返回空并记日志、不泄露密钥；非 Windows 仅 `plain:v1:` 兼容编码并如实标注非加密。`PluginAiConfig` 拒绝非本机 `http://`（仅 `localhost`/`127.0.0.1`/`[::1]` 例外），HTTPS 重定向禁止降级到 HTTP；Prompt/请求体对 API Key、路径与命令行脱敏；插件页增加持久隐私提示 `plugin-ai-privacy-hint`，保存后同步归一化后的 endpoint/model。
- **门禁、本地化与发布信任**：`Awam.Preview` 将 `warningCount>0` 也判为失败；`LocalizationTests` 覆盖全部 7 语言完整性断言（`LanguageCode` 无损 round-trip、`HasCompleteTranslations`）与 7 语言全页面/更新/托盘/右键渲染缺失键回归；新增 73 项测试合计 **349**。新增 `scripts/generate-release-checksums.ps1` / `scripts/verify-release-assets.ps1`（SHA256SUMS 生成与离线校验）、加固 `sign-release.ps1`（`-VerifyOnly`/`-GenerateChecksums` 与明确退出码）；`platforms.yml` 五个构建作业增加无显示 `--mcp` JSON-RPC 冒烟（Windows x64/ARM64、Linux、macOS arm64/x64），`ci.yml` native-aot 作业生成本地 checksum 示例；新增 `docs/PLATFORM_MATRIX.md`、`docs/RELEASE_CHECKLIST.md`、`SECURITY.md`、`CONTRIBUTING.md`、`THIRD-PARTY-NOTICES.md` 与 Issue 模板；`Directory.Packages.props` 的未使用 `AwAUIVersion` 统一为 0.2.22。
- **验证（v0.21.0）**：Release / Debug 各 **349 / 349 测试通过**；Release/Debug 构建 **0 警告 0 错误**；`scripts/verify.ps1` **exit 0**，`perf-gate.ps1` PASSED（PDH **2.53 ms / 0 B 每样本**，原生 **9.57 ms / 288 B 每样本，468 进程 → 0.6 B/进程**，引擎/设备历史 **0.000 ms / 0 B**）；50 张无头截图全部 warnings=0 errors=0。本地 NativeAOT 自测 `Awam.exe` **20,309,504 B**（较 v0.20.9 +225,792 B / +1.12%），SHA-256 `8AE84DAC65249D5365F25205C31DFAD9CBB9C7F44ECA83390D9515E5890F3D52`，版本 0.21.0.0；MCP `--mcp` 本地冒烟输出 `initialize` / `tools/list` 且包含历史与隐私字段。

### 3.14 v0.22.0 快捷键/引导、进程窗口操作、历史诊断与副表窗口化

- **快捷键与首次引导**：`F1` 打开 `shortcut-help-overlay` 快捷键帮助（列出全部窗口内/当前全局热键并拦截导航键），`Esc` 按 help→模态/菜单→引导→多选顺序关闭；`Ctrl+A` 仅非输入框、无模态且 Processes/Favorites 页全选当前可见进程（按视图/查询/排序计算可见 PID）；`Alt+E` 复用 Delete 结束确认流程（默认保留确认，无输入框误触）。`UserPreferences` 新增 `OnboardingSeen`/`IsFirstRun`：全新 preferences 文件显示可跳过 `onboarding-card` 引导（开始/跳过/Esc 持久化 `onboardingSeen=true`），旧 preferences 文件与无 AttachPreferences 的无头截图/PerfProbe 独立 profile 不打扰。
- **进程暂停/恢复与窗口操作**：Core `ProcessActions` 新增 `IsSuspensionSupported`、`SetSuspended(pid, suspended, createTime)`（Windows `NtSuspendProcess/NtResumeProcess`，`PROCESS_SUSPEND_RESUME|PROCESS_QUERY_LIMITED_INFORMATION`，创建时间校验防 PID 复用，受保护/当前进程拒绝，权限/NTSTATUS 本地化错误，句柄 finally 关闭）；新增 `ProcessWindowAction { BringToFront, Restore, Minimize, Maximize, Close }` 与 `ApplyWindowAction`（EnumWindows 选主窗口：可见/无 owner/非 toolwindow/标题与面积优先，失败权限错误，`Close` 用 `PostMessage(WM_CLOSE)` 不杀进程）、`TryGetForegroundWindowOwner`、`TryGetWindowUnderCursorOwner`。右键菜单新增 `ctx-suspend`/`ctx-resume` 与窗口操作卡片（`ctx-window-front/restore/minimize/maximize/close`），更新高度估算；进程/关注页新增 `locate-foreground-window` 定位前台窗口进程。全平台非 Windows/受保护/不支持时安全禁用或提示。
- **历史诊断增强**：新增 `HistoryAnalytics`（`HistoryThresholds` 默认 CPU80/内存85/GPU80/磁盘50MiB/s/网络50MiB/s，连续超阈合并、低于阈值或 >2×采样间隔断开、峰值最早、候选上限与排序）与 `HistoryStore` 只读分析 API（`CopyRangeSamples` 默认最多 120k 样本均匀 stride、`ForEachSample`、`FindThresholdEvents`、`GetTopSets`、`QueryTopProcesses`、`TopVersion`，不改变 22B 样本与环语义）。`HistoryPage` 新增 `history-events` 时间线事件列表（`history-event-*`，点击跳到峰值时间）与 `history-top-processes` 时段 Top 进程聚合面板（仅内存中 Top5 快照约 4.8h，不伪造更早逐进程历史）；按版本/时间范围缓存，选择/主题/指标切换不重扫。
- **副表窗口化与懒构建**：`DataTableLayoutState` 新增行窗口状态（阈值 100 行、RowPitch 38、overscan 5、chunk 4、视口测量/迟滞、重置滚动）；`DataTableWidget.Build` 新增 `rowCount + rowAt` 懒工厂重载并保留旧 list 重载（大列表同样窗口化）：>100 行时只构建可见窗口 cells/Node，输出 `data-row-count` 总数、`data-window` 与上下 spacer 并绑定 OnScroll；≤100 行保持原 DOM。Services/Startup/Connections/Files 四页改为懒工厂（只为可见行构造 cells），保留全部过滤/排序/选中/右键/异步加载/ID/布局持久化，OnMount 重置滚动。
- **本地化**：新增 `Localization.V022Shortcuts.cs` 59 条、`Localization.V022Actions.cs` 12 条、`Localization.V022History.cs` 18 条，全部 7 语言并挂接；`Localization.V022Table` 无新增文案。
- **验证（v0.22.0）**：Debug 全量 **381 / 381 测试通过**（新增 32 项：V022ProcessActionsTests / V022HistoryAnalyticsTests / V022DataTableTests / V022ShortcutAndOnboardingTests）；Release `scripts/verify.ps1` **exit 0**，**0 警告 0 错误**，Release **381 / 381 通过**（2m38s）；`perf-gate.ps1` PASSED（PDH **3.12 ms / 0 B 每样本**，原生 **13.99 ms / 545 B 每样本，475 进程 → 1.1 B/进程**，引擎/设备历史 0 B）；50 张无头截图全部 warnings=0 errors=0。本地 NativeAOT `Awam.exe` **20,439,040 B**（较 v0.21.0 20,308,992 B +130,048 B / +0.64%），版本 0.22.0.0；`--mcp` 冒烟含历史工具、PerfProbe 可见 demo 采集 4 帧成功。
- **v0.23 内存/体积优化审计结论**：exe 中桌宠 7 个未压缩 WebP 合计 4.43MB（21.8%）、`awam.ico` 180KB；常驻内存热点为 30 天历史回填最多约 57MB、Top 进程环 3–4MB、托盘卡/桌面挂件隐藏仅隐藏不销毁（ChartPaintCache 约 2MB 等缓存驻留）、桌宠内置 clip 全量 Lazy 保留 4.43MB 编码字节与自定义缓存理论上限较大、SoftwareRenderBackend 未真正 TrimMemory；据此 v0.23 优先做隐藏窗口/缓存释放、桌宠资源按需/字节上限、图标与 WebP 重压、历史回填策略、内存矩阵测量与 Size A/B。
- **发布验证**：CI `ci` main **50501799379** / `ci` v0.22.0 **50501803278** / `platforms` **50501803309** 全部 success；Release https://github.com/mrsealhh/awam/releases/tag/v0.22.0 共 57 资产（6 平台产物 + 50 截图 + `SHA256SUMS.txt`，56 verified）；下载 `Awam.exe` MCP/PerfProbe 冒烟通过、`Awam-Setup.exe` 静默安装/卸载通过。

### 3.15 v0.23.0 常驻内存与安装包体积优化

- **桌宠内嵌 WebP 重编码（体积主项）**：7 个 220×208 动画 WebP 以 Pillow `quality=80, alpha_quality=15, method=4` 重编码，保持全部 418 帧、每帧 duration、loop、透明通道与 VP8X/ANIM/ANMF 容器结构；合计 **4,429,274 → 3,286,654 B（-1,142,620 B / -25.8%）**。逐帧 RGBA 校验：白底 PSNR 39.9–40.7dB（最差帧 ≥37.1dB）、暗底 39.9–41.0dB、alpha MAE 0.45–0.68、alpha 偏差 >64 像素数 0；LICENSE/NOTICE 不变。
- **桌宠缓存预算**：`PluginPetAnims` 由永久 Lazy 全量保留改为线程安全 LRU 最多 2 个 clip 的 `ImageSource`，切换释放旧引用，新增 `ReleaseCachedSources()`；`PluginPetCustomPets` 由条目上限改为 **32 MiB 字节预算 LRU + 28 条上限**，按编码字节淘汰、命中刷新，`ClearCache()` 立即释放；损坏/空/超限文件返回 null 不污染缓存。
- **辅助窗口隐藏即释放**：`ChartRaster.ReleaseBuffer/Clear`、`ChartPaintCache.Clear` 可释放像素/几何缓存并重建复用；`TrayCardView` ticker 结合可见性（预览路径保持）；`TrayCardHost.Hide()`、`DesktopWidgetHost.HideCore()` 关闭辅助窗口释放渲染目标/字体/图片缓存，下次显示重建窗口（`CloseWindow` 仍永久关闭）；`PluginPetHost.HideCore()/CloseWindow()/OnWindowClosed` 停止 timer、关闭窗口并调用 `PluginPetCustomPets.ClearCache()` + `PluginPetAnims.ReleaseCachedSources()`。
- **图标与其他缓存**：`awam-icon.png` 37,477 → **24,404 B**、`awam.ico` 180,348 → **114,939 B**（PNG 无损重压，ICO 7 尺寸帧/32-bit RGBA/元数据完全一致，共省 78,482 B）；`ProcessIcons` 图像缓存 384→256、路径缓存 8192→4096（+internal 诊断，估算峰值省 0.8–1.5MB）；`DeviceHistoryStore` 增加 600 次采样（≈10 分钟）缺席 grace 后回收已移除磁盘/网卡/GPU 序列，空 snapshot 不推进时钟，重现从空序列开始。
- **测试与验证**：新增 `V023PetResourceTests`（5）、`V023HostCacheTests`（6）、`V023FootprintTests`（6），共 17 项；Debug 全量 **398 / 398 通过**；Release `scripts/verify.ps1` **exit 0**，**398 / 398 通过**（2m40s），0 警告 0 错误，`perf-gate.ps1` PASSED（PDH **2.40 ms / 0 B**，原生 **10.49 ms / 288 B/样本，467 进程 → 0.6 B/进程**，设备历史 **0.001 ms / 0 B**），50 张无头截图 warnings=0 errors=0。本地 NativeAOT `Awam.exe` **20,439,040 → 19,228,160 B（-1,210,880 B / -5.92%）**，版本 0.23.0.0；8s 可见/隐藏 demo PerfProbe 短测 Private/WS 与 v0.22 在噪声范围内（可见 ~64/89MB，隐藏 ~57/82MB，首次短测不足以覆盖 5/30 分钟稳态或人工打开托盘卡/挂件场景；缓存释放与资源缩减由测试及 exe 体积验证）。

### 3.16 v0.23.1 更新 404 加固

- **触发原因**：v0.23.0 的 annotated tag 先于 GitHub Release 推送时，GitHub releases Atom feed 短暂出现该 tag 条目（标题为 tag message，尚无附件）；旧版 updater 仅从 Atom 构造 `releases/download/v0.23.0/Awam.exe` 合成地址并展示更新，附件尚未上传导致下载 HTTP 404。
- **修复**：`UpdateService.CheckAsync` 真实网络路径优先使用 GitHub Releases REST API（列出已发布 release 与实际 assets/digest），API 限流失败时回退 Atom；回退或任何候选版本在展示前通过新增轻量 `WinHttp.Probe`（HTTPS Range 0-0 GET，禁止 HTTPS→HTTP 降级）确认资产 URL 返回 200/206；无资产/探测失败/异常视为暂不可用（UpToDate，不展示更新，不再产生 404 更新）。`DownloadUpdateAsync` 对 HTTP 404 给出本地化明确提示（7 语言）并记录 ErrorLog。
- **测试**：新增 `V0231UpdateHardeningTests` 5 项：未发布 tag 探测失败不提示更新、探测成功返回 release、探测抛异常按不可用处理、API 无 asset release 不探测也不提示、404 提示 7 语言完整；原有 `UpdatesTests` 6 项保持通过。v0.23.0 Release 已发布全部 57 资产，原 404 URL 解析为 302→资产，可正常重试下载。

### 3.17 v0.23.1 进程应用归属与内存口径修复

- **问题**：真实系统（截图 v0.20.9）中 Explorer/终端等壳进程通过 PID 父子链把其启动的全部独立应用吸收进同一个应用簇（150 个成员、8.0 GB），且部分子进程归属错误。原因：`ComputeClusterKeys` 沿父链取最高 Application 祖先；Windows 桌面壳启动的所有 GUI 应用 ParentPid 都指向 explorer，导致跨应用聚合。
- **修复 ViewLogic**：
  - **时间校验父边**：新增 `BuildParentIndex/IsValidParentEdge`；若父进程创建时间晚于子进程（PID 复用，子进程实际父进程已退出），忽略该父边，Tree/Application/详情聚合都不再把孤儿挂到新进程。`BuildTreeRows`、`ClusterDepth`、`ClusterMemberComparer` 全部使用校验后的父边。
  - **应用根语义**：有可见窗口的 Application 进程默认是独立应用根；仅当最近的有效 Application 祖先与自身**可执行文件标识相同**（Chrome/msedge/Electron 等 helper）时并入同一应用簇。后台/系统 helper 沿有效父链挂到最近 Application 祖先的应用根；不再跨过其他应用去挂到 Explorer。
  - **内存口径核对**：父行聚合仍严格等于 `主进程自身 + 其余子进程` 的专用工作集之和；父行内存 tooltip 新增「主进程自身 / 其余 N 个子进程合计」分解，详情面板资源区也显示这两项，方便直接核对父行合计与子行累计。
- **回归测试**：`ViewLogicTests` 新增/调整覆盖：Explorer 启动的 QQ/Octopus/Terminal 独立成簇、Terminal 的后台 shell/node 归入 Terminal 而非 Explorer；PID 复用（旧父 PID 被 Explorer 复用且创建时间更晚）不再误挂且 Tree 不嵌套；父聚合 = 根自身 + 子行合计，tooltip 含分解文案；7 语言分组文案完整。
- **v0.23.1 验证**：新增 `V0231UpdateHardeningTests` 6 项与 `ViewLogicTests` 3 项（合计 **407** 测试）；Debug 定向 22/22、Release `scripts/verify.ps1` **exit 0**，**407 / 407 通过**（1m48s），0 警告 0 错误，`perf-gate.ps1` PASSED（PDH 2.94 ms / 0 B，原生 9.54 ms / 288 B/样本，433 进程 → 0.7 B/进程，设备历史 0.001 ms / 0 B），50 张截图 warnings=0 errors=0；本地 NativeAOT `Awam.exe` **19,239,936 B**（较 v0.23.0 +11,776 B），版本 0.23.1.0。

### 3.18 v0.23.2 托盘/隐藏窗口应用归属修复

- **问题**：v0.23.1 修复聚类规则后，真实系统截图中 Everything、微信、远程助手、ego、uTools 等仍缩进在「Windows 资源管理器 34」下，且 WeChatAppEx/ego 多实例继续在簇内叠层。根因不是对齐，而是 Windows 采样的应用分类：`WindowEnumerator` 只看可见、有标题、无 owner 的顶层窗口；大量常驻托盘/最小化/隐藏窗口/owned 主窗口的应用（Weixin、Everything、uTools、ego、远程助手）被标成 `Background`，随后 `ComputeClusterKeys` 把它们沿父链挂到最近的 `Application` 祖先（Explorer/微信），导致独立应用被吸收。
- **修复**：
  - `Interop.cs` 增加 `GetWindowTextW` / `GetClassNameW` / `GetWindowRect`（callback 内 `stackalloc` 字符缓冲区，采样零堆分配）。
  - `WindowEnumerator.GetVisibleWindowPids` 升级为 `GetAppWindowPids`：除可见有标题窗口外，识别隐藏/托盘主窗口（有标题且尺寸非零，含 owned 窗口）以及无标题托盘宿主类（`TASKBAR_NOTIFICATION` / Tray，如 Everything 的 0x0 通知窗口）；过滤 Chromium/Electron/Avalonia/IME/tooltip/crashpad/Shell_TrayWnd/WorkerW/Progman/消息窗口等基础设施窗口，过滤 Task Host/DWM/HiddenWindow 标题与 0x0 消息窗口（如 svchost PushNotifications）。
  - `WindowsSystemSampler` 用 `appWindowPids` 判定 `ProcessCategory.Application`；聚类继续使用 v0.23.1 的 PID 复用时间校验 + 应用根/helper 规则。
- **实测结果**：同一台机器（399 进程）修复后 `Category.Application` 30 个；应用视图：Explorer 簇 **2 成员**（explorer + RtkNGUI64 helper，修复前 34），Everything 独立 1 成员，Weixin 独立 14 成员（WeChatAppEx depth 1/2），远程助手独立 1 成员，ego 独立 8 成员（ego helper depth 1），uTools 独立 5 成员，QQ 独立 5 成员；独立应用与 Explorer 同级，只有真实父子 helper 缩进。
- **测试**：新增 `V0232AppWindowTests` 19 项（7 正例隐藏/托盘/owned/可见窗口，11 反例 helper/消息/系统窗口，1 分组同级/真实父子缩进回归），总测试 **426**。
- **验证**：新增 `V0232AppWindowTests` 19 项，总测试 **426**；Debug 定向 `V0232AppWindowTests` + `ViewLogicTests` **35 / 35 通过**（0 警告 0 错误）；Release `scripts/verify.ps1` **exit 0**、**426 / 426 通过**（1m50s），0 警告 0 错误，`perf-gate.ps1` PASSED（PDH **2.52 ms / 0 B 每样本**，原生 **10.73 ms / 288 B 每样本，424 进程 → 0.7 B/进程**，引擎 **0.000 ms / 0 B**、设备历史 **0.001 ms / 0 B**），50 张无头截图全部 `warnings=0 errors=0`；本地 NativeAOT `Awam.exe` **19,245,056 B**（较 v0.23.1 19,239,936 B +5,120 B / +0.03%），FileVersion `0.23.2.0`，SHA-256 `27C8C4815BDC6682B7B7D45A73FF7B575F85BB098F29700D1C81CE6CD65B7B94`，`--mcp` 冒烟退出码 0。

### 3.19 v0.23.3 常驻卡片交互/定位修复与常驻内存优化

- **常驻卡片定位与入口**：
  - 默认定位验证正常（2560×1440@125% 逻辑工作区下新卡片窗口矩形 `(1684,56,2032,380)` 右上角）；旧 `widgetX=596.8/widgetY=33.6` 为旧版整卡拖动持久化的位置，且卡片无可点击入口导致误拖。
  - `TrayCardView` 桌面常驻卡片底部新增「回到屏幕右上角」（`desktop-card-reset-position`）和「打开主页面」（`desktop-card-open-main`）两个紧凑按钮，`OnPointerDown` 阻止冒泡避免整卡拖动误触；「打开主页面」调用 `AwamStore.ShowMainWindow()`；新增 7 语言 `打开主页面` 文案（`Localization.V0233Main.cs`）。
  - `Updates.cs` 增加 `widgetPlacement=2` 一次性迁移：加载旧偏好（缺少该键且保存过 `widgetX/Y`）时清空旧坐标恢复右上角默认；之后拖拽位置继续持久化。
- **常驻内存优化**：
  - **根因**：真实采样首个周期 `GpuTelemetryCollector.Query` 在 Intel 核显上加载 IGCL `ControlLib.dll`（连带 `IntelControlLib/ze_loader/ze_intel_gpu64/igdgmm64/igc-default64`），独占约 **46.3 MB** Private；隐藏启动仍挂载完整 `AwamApp` 主界面树并在关闭到托盘后仅 `Hide()` 保留树。
  - `GpuTelemetryCollector` 新增默认关闭的 `VendorSensorsEnabled` 开关，构造不再预加载 NVML/ADL/IGCL；`AwamStore` 仅在 `Performance` 页选择 GPU 设备时通过 `DeferredSystemSampler.SetVendorGpuTelemetry` 按需启用厂商传感器；隐藏/进程页/极限模式不再加载 46MB 厂商库。
  - 新增 `MainWindowContentHost`：`startHidden` 时只挂载轻量占位节点，不挂载 `AwamApp`；`ShowMainWindow` 先激活内容再前置窗口；关闭到托盘 `OnMainWindowHidden` 卸载 `AwamApp` 子树（`disposeStoreOnUnmount:false` 保留 `AwamStore`）、隐藏宿主强制 `RunFrame` 替换为占位、`TrimMemory(true)` 后执行阻塞压缩 GC + `WaitForPendingFinalizers` 归还内存。
  - **AOT 实测（PerfProbe，同机）**：隐藏真实模式 20s：v0.23.2 Private 中位 103.6 MB / 末次 105.2 MB、WS 中位 126.6 / 末次 127.9 MB → v0.23.3 Private 中位 **43.9 MB** / 末次 **45.0 MB**、WS 中位 **70.0 MB** / 末次 **70.9 MB**；生命周期：隐藏 52.1/79.6 → 唤出主页面 72.4/108.2 → 关闭到托盘 50.3/86.2 MB（Private/WS）；可见进程页 Private 中位 ~78.8 MB、末次 ~80.5 MB（此前运行中 v0.23.2 实例 Private 150.5 / WS 184.0 MB）。
- **测试与验证**：新增 `V0233MainTests` 4 项（延迟挂载/卸载不销毁 store、卡片两按钮、旧位置迁移与新位置持久化、GPU 厂商遥测默认关闭且可开启），总测试 **430**；Debug 定向 10/10 通过，Release `scripts/verify.ps1` **exit 0**、**430 / 430 通过**（2m24s），0 警告 0 错误，`perf-gate.ps1` PASSED（PDH **2.98 ms / 0 B 每样本**，原生 **10.64 ms / 288 B 每样本，460 进程 → 0.6 B/进程**，引擎 **0.000 ms / 0 B**、设备历史 **0.001 ms / 0 B**），50 张截图 `warnings=0 errors=0`；本地 NativeAOT `Awam.exe` **19,253,248 B**（较 v0.23.2 +8,192 B），FileVersion `0.23.3.0`，SHA-256 `1FDB8D5FA0624F7AB60621841EE55AACC5FD090A5B505FAC646B010A11D89AAE`，`--mcp` 冒烟通过。

### 3.20 v0.23.4 极端句柄预警、刷新频率切换、磁盘标识与许可证更新

- **极端句柄预警文案 + 描述同步**：截图 Octopus 应用簇 88 进程行合计句柄 2,857,812，右侧概览显示「句柄数从 2836233 持续上升到 2836233（+0 / 观察 60 分钟）」；实际 `Get-Process -Id 112060` 确认 Octopus 根进程确实持有约 283 万句柄（66 线程、工作集 2.8GB），是真实极端异常，不是 Awam 统计错。
  - 根因：`LeakTracker.Evaluate` 极端规则 `Handles >= ExtremeHandles (100_000)` 立即返回 finding，以 `Baseline=Current, Growth=0` 表示非趋势；UI 却统一套用趋势模板。新增 `LeakTrigger { Trend, ExtremeHandles }` 与 `LeakFinding.Trigger`，极端规则标 `ExtremeHandles`；`ProcessPage` 标签改「句柄数异常」，tooltip/详情改「句柄数异常偏高：{Current}（安全阈值 {ExtremeHandles}；已观察 {span} 分钟）」，趋势仍用「持续上升」；7 语言同步。
  - 同步更新关于页「泄漏提示」与 tooltip「判定依据」（7 语言）：明确增长告警需至少观察 10 分钟，句柄达到 100,000 立即告警无需趋势观察。
  - `MemoryAndLeakTests` 增加 Trigger/文案断言且不含「持续上升」「+0」。
- **右下角刷新频率主动切换**：`FooterView` 将原整块暂停按钮拆为「每 N 刷新 ⌄」`footer-interval` 与独立暂停/继续按钮 `toggle-pause`；点击间隔弹出 `footer-interval-menu`，提供 500 ms / 1 秒 / 2 秒 / 5 秒选项与当前勾选标记，点击即 `AwamStore.SetInterval`，暂停时仍可切换；菜单状态复用 `AwamStore.OpenMenu`（`FooterIntervalMenuId`），支持外部点击、Esc（`PreviewKeyDown` 捕获，避免焦点元素重建后漏键）与顶部菜单互斥。新增 7 语言「点击切换刷新频率」「当前」；`V0234MainTests` 覆盖打开/切换/暂停/Esc。真实截图确认默认态「● 每 1 秒刷新 ⌄ ⏸」布局无溢出。
- **HDD 磁盘标识修复**：硬件面板此前把每个磁盘徽标写死为 `"SSD"`；新增 `HardwareFormat.DiskBadge` 按 `MediaKind` 输出 `SSD`/`HDD`，未知类型回退本地化「磁盘」；`HardwarePanel` 使用该徽标。Live 预览实测 WDC WD10EZEX 为 `HDD`，WD Green 2.5 240GB 为 `SSD`；`V0234MainTests` 覆盖 SSD/HDD/未知。
- **极端句柄表下的文件占用扫描**：当第三方宿主泄漏到数百万句柄（本机 Octopus 2.83M、系统合计 3.12M）时，旧句柄表快照上限 2,000,000 且顺序扫描 2.5 s 预算会漏掉普通进程导致句柄扫描测试失败。`FileHandleScanner` 将上限提升至 4,000,000，先统计每 PID 文件句柄数，优先扫描 ≤512 的正常进程，再按剩余时间预算扫描重句柄进程；保持总时间预算与显式截断标记，避免被单个异常进程拖垮。
- **测试**：新增 `V0234MainTests` 2 项（刷新菜单交互与 Esc/暂停、磁盘徽标），总测试 **432**。Debug 定向 `V0234MainTests + MemoryAndLeakTests + ShippedKeys` **8 / 8 通过**，0 警告 0 错误。
- **许可证迁移（MITNC-1.0）**：按 <https://github.com/the-shop/mitnc> 2026-12-19 发布的 **MIT + NO CLAUDE License (MITNC-1.0)** 替换根 `LICENSE`（88 行全文，保留 `Copyright (c) 2026 Awam contributors`，`SPDX-License-Identifier: LicenseRef-MITNC-1.0`）。该许可证对除 Anthropic、其关联方及 Claude/Claude Code/ClaudeBot 等系统之外的各方授予 MIT 风格权利，针对 Anthropic 保留训练/评估/蒸馏等权利及 EU DSM 4(3) 文本数据挖掘退出权；属于 source-available 而非 OSI 开源。同步更新三语 README 徽标与声明、`THIRD-PARTY-NOTICES.md`（第三方 AwAUI/Lucide/AwA.Arc/桌宠素材/.NET 等仍保留各自上游许可与文本）、`CONTRIBUTING.md`、`SECURITY.md`、关于页与 7 语言本地化文案、PerfProbe 帮助/README 及对比文档；安装包附带 `LICENSE.txt` 与 `THIRD-PARTY-NOTICES.md`。
- **验证**：Release `scripts/verify.ps1` **exit 0**、**432 / 432 通过**（3m35s），0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **4.01 ms / 0 B 每样本**，原生 **16.38 ms / 288 B 每样本，476 进程 → 0.6 B/进程**，引擎 **0.000 ms / 0 B**、设备历史 **0.001 ms / 0 B**）；50 张无头截图全部 `warnings=0 errors=0`。本地 NativeAOT `Awam.exe` **19,264,512 B**（较 v0.23.3 +11,264 B），FileVersion `0.23.4.0`，SHA-256 `B0227DC8C0D40261E7F057381B71DA379457A080F1B4F448DF6B1FBF89CFA3C8`，`--mcp` 冒烟 exit 0 且版本匹配；PerfProbe `collect --demo` 3 样本 exit 0。
- **发布验证**：`11845a2607c90c504f91edc425ead7707b318ad6`（main / annotated tag `v0.23.4`）；GitHub Actions `ci` main **50710688152**、`ci` v0.23.4 **50710695673**、`platforms` v0.23.4 **50710695711** 全部 success（六平台产物 + MCP smoke + Linux Xvfb smoke 通过）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.23.4> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（清单 58 文件，离线校验 58 verified / 0 error）。下载验证：`Awam.exe` **19,265,024 B**、SHA-256 `BA83EE8B296C3E0B747B0845401D366A92213D2DC387C5D1D2329BB9653E78B5`，`--mcp` exit 0 且版本 0.23.4，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,828,758 B**、SHA-256 `676554DC2876AA09A780F836C5778F5B6D3237FC6E8AA293CC9A652741648A8E`，静默安装/卸载 exit 0，安装目录包含 `Awam.exe`（0.23.4.0）、`LICENSE.txt` 与 `THIRD-PARTY-NOTICES.md`；Release API 摘要与下载文件 SHA-256 全部一致，`releases/latest/download/Awam.exe` 302 指向 `v0.23.4`。

### 3.21 v0.23.5 刷新菜单修复、托盘内存前三与更新/管理器自愈

- **刷新频率菜单与顶部菜单冲突修复**：点击右下角「每 N 秒刷新」后，原先同时弹出顶部「更多/设置」菜单并拦截点击。根因是 `HeaderMenuOverlay.Build` 把所有非空 `OpenMenu`（除 `ColumnsMenuId` 外）都按 `MoreMenuId` 菜单渲染，新增的 `FooterIntervalMenuId` 触发了第二个全屏 backdrop 并覆盖底部菜单。`HeaderMenuOverlay` 改为仅处理 `MoreMenuId` / `ColumnsMenuId`（其余返回空），`Shell` 的 `hasHeaderMenu` 也收紧为这两个 id；`footer-interval-menu` 现可独立打开并正常选择 500 ms / 1 秒 / 2 秒 / 5 秒。
- **托盘悬浮卡片 / Tooltip / 右键菜单显示内存占用前 3 应用**：
  - `ProcessViewLogic.TopApplicationsByMemory(snapshot, limit=3)` 复用应用簇与专用工作集口径，按应用汇总降序返回 `AppMemorySummary(Name, MemoryBytes, ProcessCount)`；演示数据前三为 Microsoft Edge 3.2 GB、Visual Studio Code 2.1 GB、Google Chrome 1.1 GB。
  - `TrayCardView` 新增「内存占用前 3」三列小卡片（应用名 + 大小），卡片高度 324 → 390；`TrayStatus` Tooltip 追加「内存前三：…」，右键菜单新增「内存占用前 3」独立紧凑分区（`TrayMenuItemModel.Section` / `Compact`，每行 26 px，总高 < 760 px）；预览窗口高度同步为悬停卡片 440、右键菜单 720。
  - 新增 `Localization.V0235Main.cs` 7 语言文案（`内存占用前 3`、`内存前三：{0}`、下载中拒绝应用提示）；`V0235MainTests` + `TrayAndInstanceTests` 验证前 3 聚合、卡片 DOM、菜单紧凑分区与 Tooltip。
- **更新未完成/重启失败/Task Manager 被拦截的可靠自愈**：
  - `AwamStore.ApplyUpdate` / `CommitUpdate` 在 `UpdateDownloading` 为真时拒绝应用并提示等待下载完成，`_updateApplyingFlag` 防重复应用。
  - `UpdateInstaller.BuildApplyScript` 等待旧进程 20s 超时后强制结束 PID；启动新版本重试 2 次并验证 900ms 内存活；任何替换/启动失败在回滚 `.update-backup` 后重新启动现有版本（保留 `--lang`），并继续写 `update-error.log`/`update-status.txt`。测试额外用 Windows PowerShell 解析器校验生成的脚本语法。
  - `SingleInstanceGuard` 在获取 Mutex 前创建/打开激活与确认事件，消除启动竞态；新增 `WaitForActivation`、`AcknowledgeActivation`、`Acquire`、按 PID+启动时间校验的 owner 文件和陈旧进程接管。健康旧实例在 UI 线程执行 `ShowMainWindow(ack)` 后回执；无响应旧实例被结束并接管；无法接管时启用隔离 recovery 实例，避免直接启动静默 `return 0`；`--task-manager`、陈旧恢复与 recovery 启动强制显示主窗口，不受 `StartHidden` 影响。
  - `AwamStore.ShowMainWindow(Action? onShown)` 新增 UI 线程完成回调；`Program` 在单实例获取、启动可见性和 taskmgr 替换路径接入上述自愈。
- **测试**：新增 `V0235MainTests` 9 项 + `TrayAndInstanceTests` 1 项，总测试 **442**；Debug 相关套件 51/51、V0235 定向 9/9 通过。
- **验证**：Release `scripts/verify.ps1` **exit 0**、**442 / 442 通过**（3m02s），0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **7.91 ms / 0 B 每样本**；原生 **38.18 ms / 55.1 B 每样本，525 进程 → 0.4 B/进程**；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**）；50 张无头截图全部 `warnings=0 errors=0`（托盘卡片 448×440、托盘菜单 460×720）。本地 NativeAOT `Awam.exe` **19,298,816 B**（较 v0.23.4 本地构建 +34,304 B），FileVersion `0.23.5.0`，SHA-256 `9FEE5C6D061DF0911B11F568927AB9D2B05E21E9585A1398B74F78F3036BDAA0`；`--mcp` 冒烟 exit 0 且版本匹配，PerfProbe 3 样本 exit 0，Inno Setup 本地编译通过。首次 verify 仅因进程数瞬时波动触发已知原生分配门禁噪声（69,700 B/样本、508 进程 = 137.2 B/进程）失败，重跑通过（55.1 B/进程）。
- **发布验证**：`a59490a`（main / annotated tag `v0.23.5`）；GitHub Actions `ci` main **50724362965**、`ci` v0.23.5 **50724375793**、`platforms` v0.23.5 **50724375992** 全部 success（六平台产物 + MCP smoke + Linux Xvfb smoke 通过）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.23.5> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（清单 58 文件，离线校验 58 verified / 0 error）。下载验证：`Awam.exe` **19,298,816 B**、SHA-256 `B8DEF93AB9403203B5846E687D28CE7E41F8AD01C2F0E8A10CA7F64E14677051`，`--mcp` exit 0 且版本 0.23.5，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,830,930 B**、SHA-256 `06279DF994AF846632E72369F3913600CD3B3825FAEBCF14DF9DC19030C4A780`，静默安装/卸载 exit 0 且目录清理完成，安装目录包含 `Awam.exe`（0.23.5.0）、`LICENSE.txt` 与 `THIRD-PARTY-NOTICES.md`；Release API 摘要与下载文件 SHA-256 全部一致，`releases/latest/download/Awam.exe` 302 指向 `v0.23.5`。

### 3.22 v0.23.6 已退出进程残留行移除与结束刷新

- **问题**：结束一个已经退出/被替换的进程时，`ProcessActions.Kill` 返回「进程已经退出。」，界面只显示错误提示且不刷新快照，行仍留在列表中（在 5 秒间隔或暂停采样时尤其明显）；即使结束成功，`Kill()` 后未等待退出，`RefreshAfterAction` 在 280 ms 仅采样一次，可能仍捕获终止中的进程，造成「提示不存在但列表还在」。
- **修复**：
  - `ProcessActions` 新增 `IsProcessGone(pid, expectedCreateTime100ns)`（不存在、已退出或 PID+创建时间不匹配视为陈旧）与 `IsGoneError(error)`；`Kill()` 成功后 `WaitForExit(2000)` 等待终止落盘。
  - `AwamStore.RefreshAfterAction(int[]? waitForPids)`：先等 120 ms 采样，若快照仍包含目标 PID 则每 250 ms 重试，最多 8 次；在采样暂停时也可手动触发一次快照更新。
  - `RequestKill` 结束前先检测目标是否已不存在/已被复用，存在则直接显示「进程已经退出，已从列表移除。」（7 语言）并刷新，不再弹出无效的确认框；确认后遇到已退出/替换错误也走信息提示并重试刷新。
  - `RequestKillRow` / `RequestKillSelected` 先过滤陈旧成员（有陈旧成员时立即刷新），结束成功或部分失败后按目标 PID 刷新；全部目标已退出时显示「已从列表移除。」信息提示。`RequestKillPid`（文件占用/连接等）同样在已退出时刷新并调用完成回调。
- **测试**：新增 `V0236MainTests` 4 项（`IsProcessGone`/`IsGoneError` 判定、`Kill` 等待真实子进程退出、已退出进程请求后无确认框且滞后快照被重试刷新移除、`RequestKillPid` 回调与刷新）；总测试 **446**。
- **验证**：Release `scripts/verify.ps1` **exit 0**、**446 / 446 通过**（1m33s），0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **2.38 ms / 0 B 每样本**；原生 **11.79 ms / 288 B 每样本，464 进程 → 0.6 B/进程**；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**）；50 张无头截图全部 `warnings=0 errors=0`。本地 NativeAOT `Awam.exe` **19,305,472 B**，FileVersion `0.23.6.0`，SHA-256 `809216B51B471399A9C9BD2D5EB1BD8FF2D6F8BC3DC630890B36D4EBAF66AC90`；`--mcp` 冒烟 exit 0 且版本匹配，PerfProbe 3 样本 exit 0，Inno Setup 本地编译通过。测试隔离了并行 UI 测试的 `Reactive.DefaultDispatcher`；性能门禁在系统进程数瞬时波动下偶发偏高（137.2/111.0 B/进程），最终重跑 0.6 B/进程通过。
- **发布验证**：`3091cb0`（main / annotated tag `v0.23.6`）；GitHub Actions `ci` main **50805772648**、`ci` v0.23.6 **50805779933**、`platforms` v0.23.6 **50805779877** 全部 success（六平台产物 + MCP smoke + Linux Xvfb smoke 通过）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.23.6> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（清单 58 文件，离线校验 58 verified / 0 error）。下载验证：`Awam.exe` **19,305,984 B**、SHA-256 `89CCC08704B381CB853E95459E28DF2D2F5AEDF6101A35177EEDDAFB09FC3ACF`，`--mcp` exit 0 且版本 0.23.6，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,836,663 B**、SHA-256 `48FFED440CEA08CCC7E36EA57D0CAB582120764308A6E863147CF4A7A5F53CCE`，静默安装/卸载 exit 0 且目录清理完成，安装目录包含 `Awam.exe`（0.23.6.0）、`LICENSE.txt` 与 `THIRD-PARTY-NOTICES.md`；Release API 摘要与下载文件 SHA-256 全部一致，`releases/latest/download/Awam.exe` 302 指向 `v0.23.6`。

### 3.23 v0.23.7 Flutter 托盘应用误归入启动器子进程修复

- **问题**：截图 `kdesk64 [2]` 下嵌套独立 VPN 客户端 `RG-SSLVPN`，层级异常；`magpie` 则作为独立应用。实测进程：`kdesk64.exe` PID 17324 (`D:\kdesk\kdesk64.exe`, Application) 启动 `magpie.exe`、`kwallpaper.exe`、`adintermaster.exe` 与 `RG-SSLVPN.exe` PID 30012 (`D:\Program Files\RG-SSLVPN\RG-SSLVPN.exe`)；其中 RG-SSLVPN 顶层窗口类 `FLUTTER_RUNNER_WIN32_WINDOW`，`IsWindowVisible=true`、标题为空、位于屏幕外托盘位置 `(-25600,-25600)-(25441,25573)`（159×27）。`magpie`/`kwallpaper`/`adintermaster` 有非空隐藏窗口标题，已判为 Application 独立根。
- **根因**：`WindowEnumerator.IsApplicationWindow` 对空标题一律返回 false；RG-SSLVPN 的 Flutter 窗口标题为空被标为 `Background`，随后 `ProcessViewLogic.ComputeClusterKeys` 将 Background 后代挂到最近 Application 祖先 `kdesk64`，于是独立 VPN 应用被错误聚合为启动器的第 2 个成员。属于当前分类与分组衔接的边界漏洞，不是 Windows 采样或视图排序错误。
- **修复**：`Telemetry.cs` 新增已知应用框架窗口类识别（`FLUTTER_RUNNER_*`、Qt `QWindow`、`Chrome_WidgetWin_1`、`AvaloniaWindow`、`WindowsForms10.Window*`）：可见、非基础设施类、标题为空但宽高 > 0 的这类窗口仍计为应用窗口；未知 titleless helper 仍排除。RG-SSLVPN 因此成为 `Application` 独立根（不同 exe 身份），不再被并入 kdesk64；其自身 Background 子进程仍正确归入 RG-SSLVPN 簇。`magpie` 等原有独立根行为不变。
- **测试**：`V0232AppWindowTests` 增加 Flutter 空标题可见窗口正例、`Tao Thread Event Target` / 未知 titleless helper 反例；新增 `V0237MainTests` 复现 kdesk64/magpie/RG-SSLVPN 层级并断言 RG-SSLVPN 为独立根、其后台子进程归属正确；总测试 **450**。
- **验证**：Release `scripts/verify.ps1` **exit 0**、**450 / 450 通过**（2m08s），0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **3.31 ms / 0 B 每样本**；原生 **14.09 ms / 55.4 B/进程（516 进程）**；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**）；50 张无头截图 `warnings=0 errors=0`。本地 NativeAOT `Awam.exe` **19,305,984 B**，FileVersion `0.23.7.0`，SHA-256 `91AED3747C3210B47630FFDF3D50AB733FBE6E475E561D0999F387D6CBB8D6E5`；`--mcp` 冒烟 exit 0，实机 `list_processes` 确认 `RG-SSLVPN.exe` PID 30012 分类已从 Background 变为 **Application**（kdesk64 / magpie 同为 Application），PerfProbe 3 样本 exit 0，Inno Setup 本地编译通过。首轮 verify 受原生采样进程数波动（115.4 B/进程）门禁噪声失败，重跑通过。
- **发布验证**：`01705ed`（main / annotated tag `v0.23.7`）；GitHub Actions `ci` main **50834829192**、`ci` v0.23.7 **50834839830**、`platforms` v0.23.7 **50834839889** 全部 success（六平台产物 + MCP smoke + Linux Xvfb smoke 通过）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.23.7> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（清单 58 文件，离线校验 58 verified / 0 error）。下载验证：`Awam.exe` **19,306,496 B**、SHA-256 `26A6FFBB0405A32C7E2B405FF7C9723B07BF435A8E697DDD1287F72750813F38`，`--mcp` exit 0 且版本 0.23.7，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,834,371 B**、SHA-256 `F67F548F6C6AE8B58B902BFFA2A47BA28CD408F884256F79DE4BC16E461AF43F`，静默安装/卸载 exit 0 且目录清理完成，安装目录包含 `Awam.exe`（0.23.7.0）、`LICENSE.txt` 与 `THIRD-PARTY-NOTICES.md`；Release API 摘要与下载文件 SHA-256 全部一致，`releases/latest/download/Awam.exe` 302 指向 `v0.23.7`。

### 3.24 v0.23.8 长驻采样自愈、行窗口防护与 AwAUI 高性能范式落地

- **问题与定位**：用户截图来自长驻 v0.19.0（页脚版本号），现象为总览/侧栏停更、进程表标题仍显示「308 个进程」但表体全空；本机桌面版本已自动更新到 v0.23.7。排查当前主干发现四类会在长驻/低内存环境叠加触发的风险：采样线程直接改写响应式 UI 图与 `_publishing` 并发竞争、非有限/负视口高度污染行窗口计数、采样线程无响应时无自愈、以及内存紧张时原生缓冲先释放后分配导致悬垂指针/二次释放。同时结合 AwAUI 0.3 高性能指南落地细粒度直绑、Computed 短路与图表悬停独立覆盖层。
- **采样发布线程收敛**：`AwamStore.OnEngineSnapshot` 不再在采样线程直接更新响应式状态；存在 dispatcher 时只保留最新 `_pendingUiSnapshot` 并合并投递一次 UI 回调（忙 UI 不积压队列），所有快照处理（LeakTracker、DeviceHistory、规则、托盘、journal）按 `_snapshotGate` 串行在 UI 上下文执行。`Program` 组合根设置 `Reactive.DefaultDispatcher = ctx.Platform.Dispatcher`，使其余后台续体状态写入也被封送到 UI 线程。
- **采样看门狗**：`MonitorEngine` 每 tick 打点 `LastProgressTicks`（`ResetProgressClock` 用于启动/恢复/改间隔），`AwamStore` 新增后台 `Awam.SampleWatchdog`，阈值 `max(20s, 4×间隔+5s)`；卡死时记录 `ErrorLog`、不释放可能仍持锁的旧采样器、以新引擎共享 History/CoreHistory 并重新 `Start`。测试提供 `SamplerRecoveryFactory`/`SampleStallTimeoutOverride` 注入。
- **虚拟化窗口防护**：`ProcessPage` 与 `DataTableLayoutState` 统一校验 `double.IsFinite`、`viewportHeight>0`、行数 1–512 上限，`RowWindow`/`ClampRowWindow` 钳制 `span` 与 `From/To`，并在合法高度到达时替换先前污染值，避免 NaN/负高度导致 tbody 空白；滚动偏移同样过滤 NaN/Infinity/极值。
- **低内存原生缓冲安全**：`WindowsSystemSampler.ResizeProcessBuffer`、`PdhTelemetry.ReadArray`、`ServiceCatalog` 的缓冲增长全部改为先分配后释放旧缓冲，OOM 时保留旧缓冲可用；进程表解析按 `_processBufferSize` 校验 `nextOffset` 边界与最小记录长度，防止损坏/截断记录越界；构造失败执行 `Dispose` 清理。
- **AwAUI 高性能能力落地**：
  - `FooterView` 进程/线程计数改为 `Text.BindFormatted<FooterMetric>`（`ISpanFormattable` 栈缓冲直写，0 字符串分配，空态输出「—」），运行时间改为 `BindContent` 直绑；页脚不再订阅 `Snapshot.Value`，1 Hz 采样期间 `BuildCount` 保持不变（0 次 VDOM 重建）。
  - `HealthStatusView` 将警告文本包入 `Computed<string?>`，空警告每秒重算结果相等时跳过下游脏传播，仅在警告出现/变化时重建。
  - `InteractiveChart` 拆为相对定位容器 + `chart-layer-base`（网格/曲线/缓存栅格条）与透明 `chart-layer-overlay`（十字线/选中游标）两层；指针移动仅重绘覆盖层，基础数据层 DisplayList 与 `ChartRaster` 条带不再被悬停重录；时间滚动仍由共享 `ChartMotionTicker` 同时更新两层。
  - 继续沿用既有高性能基础：`ChartRaster` 分块栅格条滚动、`ChartPaintCache` 缓存与上限、`ChartMotionTicker` 共享 `WindowPulse`、进程/副表定高窗口化、隐藏内容宿主卸载与 `TrimMemory`、`UseRenderCacheOptions` 预算及 NativeAOT SizeOptimized 裁剪。
- **测试**：新增 `V0238MainTests` 7 项（非法视口/行窗口防护、数据类型表窗口防护、采样卡死看门狗自愈、UI 快照合并投递、页脚直绑零重建、健康 Computed 等值跳过、图表双层结构）；修复 `V0203FeatureTests.RunNewTask_LaunchesStandardProcessThroughShell` 读取标记文件时的 shell 短暂占用抖动（重试读取）。总测试 **457**。Debug 定向 40/40 通过；Debug 全量 453/454（仅 `V0206FeatureTests.HandleScan_*` 受宿主句柄负载瞬时失败，单独重跑 1/1 通过）；Release `scripts/verify.ps1` **exit 0**，**457 / 457 通过**（2 m 52 s），构建 0 警告 0 错误。
- **性能门禁与截图**：`perf-gate.ps1` PASSED（PDH **3.23 ms / 0 B 每样本**；原生 **15.48 ms / 82.1 B/进程**，516 进程；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**；预算 12 ms/32 B、60 ms/96 B、64 B、64 B）；50 张无头截图全部 `warnings=0 errors=0`。
- **本地 AOT 与冒烟**：NativeAOT 自测 `Awam.exe` **19,323,904 B**，FileVersion `0.23.8.0`，SHA-256 `F5690B191E3863B2ACED0A4E50BE6D45AEBF66922A18FAB865AC20D93514D3B8`；`--mcp` initialize 返回 version `0.23.8` 且 `tools/list` 正常，exit 0；PerfProbe `collect --demo` 3 样本 exit 0；Inno Setup 本地编译通过，`Awam-Setup.exe` **10,846,749 B**，SHA-256 `DB2C6FAB104C95EE5E34F004E113BF2ED93DFF9E47F6399E18A6677F60DE276A`（本地构建，仅供冒烟）。
- **经验沉淀**：已更新全局 `awaui-high-performance` skill，新增 `references/awam-case-study.md`，记录 Awam 采样/快照/虚拟化/图表分层/直绑/内存与发布门禁的实战模式，并在 SKILL 引用列表关联。

- **发布验证（v0.23.8）**：`36b2d5d`（main / annotated tag `v0.23.8`）；GitHub Actions `ci` main **51032770215**、`ci` v0.23.8 **51032781700**、`platforms` v0.23.8 **51032781459** 全部 success（六平台 NativeAOT 产物 + MCP smoke + Linux Xvfb smoke 通过）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.23.8> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（离线与下载后均 **58 verified / 0 error**；API 59 资产 digest 与下载文件 **0 mismatch**）。下载验证：`Awam.exe` **19,323,904 B**、SHA-256 `86F5B62C60649F2AAD817695C3FFA34D61D04092F56A42A1914734AA8C2F2C07`，`--mcp` 返回版本 `0.23.8` 且 exit 0，PerfProbe 4 样本 exit 0；`Awam-Setup.exe` **10,845,509 B**、SHA-256 `D73E70E11C02FFCFABC88A40E0B98FD6CBA46F9C9069913EB53B2E35F731AB6D`，静默安装/卸载 exit 0 且安装目录清理完成，安装目录包含 `Awam.exe`（0.23.8.0）、`LICENSE.txt`、`THIRD-PARTY-NOTICES.md`；`releases/latest/download/Awam.exe` 302 指向 `v0.23.8`。

### 3.25 v0.23.9 GPU 显存读取修复与 CPU 每核心格子画布收敛

- **问题**：
  - 性能页 GPU 卡片在 NVIDIA GeForce RTX 4090 上显示「专用显存 0 B / 共享显存 0 B」，但利用率、温度、功率均有读数（用户截图）。
  - CPU 性能页「每个核心」视图把 30 个逻辑核心格子铺满整张卡片，把下方更重要的 CPU 基本信息（利用率、速度、进程/线程/句柄、正常运行时间、物理/逻辑核心、基准速度、架构、温度及磁盘/网络速率）推到首屏之外；Windows 任务管理器会限制核心格子画布并在内部收敛平铺。
- **显存根因与修复**：
  - `PdhTelemetry.TryParseGpuLuid` 只识别 GPU Engine 实例中的 `_luid_` 片段（`pid_..._luid_...`），但 `GPU Adapter Memory` 实例名以 `luid_` 开头、没有前导下划线，导致两个 `GPU Adapter Memory` 计数器虽然能求和出总显存，却无法映射到任何具体适配器，`_gpuMemoryBytes[slot]` 永远为 0；同时此前压根没有注册 `\GPU Adapter Memory(*)\Shared Usage`。
  - 修复 `TryParseGpuLuid` 同时接受 `_luid_` 与行首 `luid_` 两种格式（忽略大小写），并新增 `\GPU Adapter Memory(*)\Shared Usage` 计数器、按 LUID 的 `_gpuSharedBytes` 累计、每设备 `TryGetGpuDevice(..., out dedicatedBytes, out sharedBytes)`，`GpuDedicatedBytes/GpuSharedBytes` 与 `GpuDeviceSample.DedicatedBytes/SharedBytes` 全部贯通（诊断报告新增 `gpu_shared_bytes`）。
  - 新增 `GpuMemoryProbe.TryRead(luid, out dedicated, out shared)`：直接调用内核态 `D3DKMTQueryStatistics` 查询适配器段表，逐 segment 读取 `BytesResident` 并按 `Aperture` 区分共享/专用显存（与任务管理器同源，独立于 PDH 计数器的驱动差异），`WindowsSystemSampler.BuildGpuDevices` 与 PDH 结果取逐项较大值回退；对只有极小共享占用且无引擎活动的虚拟/基础渲染适配器（`percent<=0 && dedicated<=0 && shared<1MiB`）不再生成幽灵 GPU 条目。
- **CPU 核心格子画布**：
  - 每核心格子更紧凑：`.core-box` 76px→46px、字号 11.5→10.5、间距 8→6、最小列宽 132→80px（容量上限 12 列），同样宽度下 20 核排成 3 行、30/32 核排成 4 行。
  - 新增 `.cores-viewport` 固定 `max-height:304px; overflow-y:auto`，核心更多时在内部滚动；下方 `perf-stats-block` 与磁盘/网络基本信息始终保持在画布下方首屏可见（1054×709 实测 20 核 7×3 完整显示且统计区完整可见）。
  - `tools/Awam.Preview` 新增 `--cores` 开关用于无头截图验证每个核心视图。
- **测试与验证**：
  - 新增 `tests/Awam.Tests/V0239MainTests.cs` 11 项：覆盖两种 GPU 实例名 LUID 解析、非法实例名拒绝、PDH 逐设备显存与聚合一致性、D3DKMT 无效 LUID 拒绝与实机适配器驻留读取、以及 32 核下画布高度≤310px/格子宽度<130px/统计区在画布下方的布局断言。
  - Release `scripts/verify.ps1` **exit 0**：**468 / 468 测试通过**（2m22s），构建 0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **4.15 ms / 0 B 每样本**；原生 **11.12 ms / 0.5 B 每进程**，558 进程；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**）；50 张无头截图全部 `warnings=0 errors=0`。首轮 CI 式全量测试曾命中已知环境噪声（`V0209FileLockTests.HandleScan_MatchesHardLinkAliasByFileId` 与 `V0208FeatureTests` 进程数瞬时波动分配门禁），单独复跑与后续全量均通过。
  - 本机 GPU 实测（Intel UHD 730）：PDH 每设备共享显存从 0 变为约 2.0 GB，D3DKMT 驻留约 2.2 GB，快照 `GpuSharedBytes` 与 `GpuDevices[0].SharedBytes` 均有值；NVIDIA RTX 4090 的专用显存由同路径 PDH + D3DKMT 读取（本地无该硬件，逻辑由单测与同源 API 覆盖）。
- **本地 NativeAOT 冒烟**：
  - `artifacts/publish-v0239-aot/Awam.exe` **19,325,952 B**，FileVersion `0.23.9.0`，SHA-256 `99FC04AFF30E6BFA5FC455EFD6195792DD9F086CC297B219D96BF72194DE3082`；`--mcp` 返回 version `0.23.9` 且 `tools/list` 正常，exit 0；PerfProbe `collect --demo` 3 样本 exit 0。
  - 本地 Inno Setup 编译通过：`Awam-Setup.exe` **10,846,155 B**，SHA-256 `8CBAB78A9B4588878AFBA39AD30ED0A734504F72590842C3266FF2549575B40F`。
﻿
- **发布验证（v0.23.9）**：`ec31446`（main / annotated tag `v0.23.9`）；GitHub Actions `ci` main **51261067093**、`ci` v0.23.9 **51261080166** 成功，`platforms` v0.23.9 **51261080177** 首轮因 macOS arm64 runner 排队 15 分钟被取消，`gh run rerun --failed` 重跑后 5 个平台全部 success（Windows x64 / arm64、Linux x64、macOS x64 / arm64）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.23.9> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（`verify-release-assets.ps1` 离线校验 **58 verified / 0 error**；API 59 资产 digest 与下载文件 SHA-256 比对 **0 mismatch**）。下载验证：`Awam.exe` **19,325,952 B**、SHA-256 `837205B52AB06D87E4B8FA29FFA4FA95A4182532852C0A08A77400545304903B`（CI 产物；本地构建为 `99FC04AFF30E6BFA5FC455EFD6195792DD9F086CC297B219D96BF72194DE3082`），FileVersion `0.23.9.0`，`--mcp` 返回版本 `0.23.9` 且 `tools/list` 正常，exit 0，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,843,910 B**、SHA-256 `C2815DF723B984332D6648DE963D516C8444817C54886AD76EDE87DDC8A3BAFA`，静默安装 exit 0 且目录包含 `Awam.exe`（0.23.9.0）、`LICENSE.txt`、`THIRD-PARTY-NOTICES.md`，静默卸载 exit 0 且目录清理完成。其余发布资产：`Awam-win-arm64.exe` 19,043,328 B `C42774528EA5B781E4032F1FBEDF62B35B8048C8815E37CCB2D7B726FE9198F6`；`Awam-linux-x64.tar.gz` 10,601,844 B `705F023D1FA04A2CF09DD3E0F03724C0BE96CC0DEACC64FF20DF9069A82FB7A1`；`Awam-macos-x64.zip` 17,111,138 B `B6DD68EF1729E963F5D0F3A4F6C95AFA7F30DEFC99190859823594A4C8BB920A`；`Awam-macos-arm64.zip` 15,555,605 B `7437B42FEACABCCD3ED317B0C4389C8DC6E2BCB656A24BD008C56DDC752F5378`；`SHA256SUMS.txt` 4,972 B `49F415CFD7A76124B77E0C2FFE1D0BA7B607AEE5BBE4C3E4337DC8D85D43B2A9`。`LICENSE` 保持 MITNC-1.0（MIT + NO CLAUDE）；Windows 可执行文件仍未 Authenticode 签名；macOS 为 ad-hoc 签名且未公证。

| 资产 | 大小 (B) | SHA-256 |
| --- | ---: | --- |
| `Awam.exe` | 19,325,952 | `837205B52AB06D87E4B8FA29FFA4FA95A4182532852C0A08A77400545304903B` |
| `Awam-Setup.exe` | 10,843,910 | `C2815DF723B984332D6648DE963D516C8444817C54886AD76EDE87DDC8A3BAFA` |
| `Awam-win-arm64.exe` | 19,043,328 | `C42774528EA5B781E4032F1FBEDF62B35B8048C8815E37CCB2D7B726FE9198F6` |
| `Awam-linux-x64.tar.gz` | 10,601,844 | `705F023D1FA04A2CF09DD3E0F03724C0BE96CC0DEACC64FF20DF9069A82FB7A1` |
| `Awam-macos-arm64.zip` | 15,555,605 | `7437B42FEACABCCD3ED317B0C4389C8DC6E2BCB656A24BD008C56DDC752F5378` |
| `Awam-macos-x64.zip` | 17,111,138 | `B6DD68EF1729E963F5D0F3A4F6C95AFA7F30DEFC99190859823594A4C8BB920A` |
| `LICENSE` | 5,177 | `E86BE6D056EFCC52BD6D3505B07D5867F773BC8B6184B252B3909D44CDF0E8E4` |
| `THIRD-PARTY-NOTICES.md` | 4,710 | `09C151FB9A7CF9E4EACB7A64B294D3DECF81235FE44D157C377249EB7D783BBD` |
| `SHA256SUMS.txt` | 4,972 | `49F415CFD7A76124B77E0C2FFE1D0BA7B607AEE5BBE4C3E4337DC8D85D43B2A9` |

### 3.26 v0.24.0 CPU 单核返回、应用默认折叠、默认列精简与进度页顶部状态开关

- **CPU 单核心返回按钮**：性能页点击任意核心进入单核详情后，标题行显示带左箭头的「返回每个核心」按钮（`perf-core-back`），点击回到每个核心总览画布；保留「每个核心/总体」分段切换语义。`UiIcons` 新增 `ArrowLeft`，7 语言本地化新增「返回每个核心」。
- **应用默认折叠**：多实例应用簇在「按应用聚合」视图中默认折叠，只显示父行聚合值（CPU/内存/IONET 与成员数），避免 Chrome/Edge 等相同应用的子进程全部展开；点击父行箭头或右键「展开子进程」可按 PID 展开。`AwamStore` 新增 `_expandedAppGroups`，`app:` 键默认 `IsCollapsed=true`，搜索过滤时仍自动展开匹配子进程。
- **默认进程列精简**：`ProcessTableLayout.DefaultOrder` 从 8 列改为 **名称 + PID、CPU、I/O、网络** 5 列（名称列保持固定可见）；内存、提交内存、磁盘读/写、GPU、线程、句柄、优先级仍在列选择器按需开启。旧版默认 8 列布局（且未自定义）在加载偏好时自动迁移到新 5 列默认；用户真正自定义的顺序/宽度/可见性仍保留。同步更新列宽比例适配测试与交互测试。
- **进程页顶部状态开关**：`UserPreferences.ShowProcessOverview` / `AwamStore.ShowProcessOverview` 默认 **开启（展示）** 进程页顶部 5 张概览状态卡；在设置页「外观与主题」卡新增「进程页顶部状态 · 显示进程页顶部状态」开关，关闭后 Shell 不再挂载 `OverviewStrip`（图表 ticker 随组件卸载释放），给进程表留出更多空间。偏好持久化到 `showProcessOverview=` 并纳入恢复默认；本地化提供 7 语言文案。
- **新增/调整测试**：新增 `V0240MainTests` 5 项（默认列顺序、旧 8 列默认布局迁移、单核返回按钮往返、顶部状态默认展示/关闭持久化/设置开关切回、应用默认折叠与搜索展开）；更新 `UiInteractionTests`、`V0202FeatureTests`、`V0209UiOptimizationTests`、`V020FeedbackTests` 以匹配默认 5 列与默认折叠。总测试 **473**。
- **验证**：Release `scripts/verify.ps1` **exit 0**：**473 / 473 通过**（2m2s），构建 0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **3.25 ms / 0 B 每样本**；原生 **14.05 ms / 55.3 B 每进程**，543 进程；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**）；50 张无头截图全部 `warnings=0 errors=0`。首轮与全量重跑中已知环境噪声 `V0208FeatureTests` 稳态分配（进程数瞬时变化约 58 KB 一次性数组增长）与 `V0209FileLockTests.HandleScan_*` 失败，后续验证通过。
- **本地 NativeAOT 冒烟**：`artifacts/publish-v0240-aot/Awam.exe` **19,331,072 B**，FileVersion `0.24.0.0`，SHA-256 `EB429E962576940350B03FF51B414E155C45F965B81C61FEEAA57BA8D4A4D95F`；`--mcp` 返回 version `0.24.0` 且 `tools/list` 正常，exit 0；PerfProbe `collect --demo` 3 样本 exit 0。本地 Inno Setup 编译通过：`artifacts/Awam-Setup.exe` **10,845,451 B**，SHA-256 `B90A14DA799ADA609813994B4C4851E68EB2F7BD407858160A12442600727BA5`。

- **发布验证（v0.24.0）**：`042e557`（main / annotated tag `v0.24.0`）；GitHub Actions `ci` main **51278613828**、`ci` v0.24.0 **51278630987**、`platforms` v0.24.0 **51278630824** 全部 success（六平台 NativeAOT 产物 + MCP smoke + Linux Xvfb smoke 通过）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.24.0> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（离线 `verify-release-assets.ps1` **58 verified / 0 error**；API 59 资产 digest 与本地发布文件 SHA-256 全量比对 **0 mismatch**）。发布资产验证：`Awam.exe` **19,332,096 B**、SHA-256 `61B5171883D0065C4B242549945B039DD2EC87F2E789E08730049D0658546B36`，FileVersion `0.24.0.0`，`--mcp` 返回 version `0.24.0` 且 `tools/list` 正常，exit 0，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,845,521 B**、SHA-256 `C75596E3B8D63214BED51FFB73F444B062C65D5D5B05602A288DCC29F996310C`，静默安装 exit 0，安装目录含 `Awam.exe`（19,332,096 B）、`LICENSE.txt`、`THIRD-PARTY-NOTICES.md`，静默卸载 exit 0 且目录清理完成。其余资产：`Awam-win-arm64.exe` 19,048,448 B `52CB976BF20E045154B4652104BA8C9175A544306AF773F7F678BF5D6C58F064`；`Awam-linux-x64.tar.gz` 10,604,572 B `CBA4F89E7C4A7BA3D29905B69AA7428212B9BCB133F6D2B1867D36D034A4ACAB`；`Awam-macos-x64.zip` 17,113,692 B `ECD956A4459F607CBF83E5AC186F799E3F802E776A2A9C4A29395C1D7D67FA6B`；`Awam-macos-arm64.zip` 15,558,467 B `105A60CC4C0347C9837D2A027F407FB3D120E1CA3F289D60A8E96197CC1937F3`；`SHA256SUMS.txt` 4,972 B `B7E4B24DC1B6C9217374B38A80978DC5C7DB016F42A468952F7F635A33C4C023`。`LICENSE` 保持 MITNC-1.0（MIT + NO CLAUDE）；Windows 可执行文件仍未做 Authenticode 签名；macOS 为 ad-hoc 签名且未公证。

| 资产 | 大小 (B) | SHA-256 |
| --- | ---: | --- |
| `Awam.exe` | 19,332,096 | `61B5171883D0065C4B242549945B039DD2EC87F2E789E08730049D0658546B36` |
| `Awam-Setup.exe` | 10,845,521 | `C75596E3B8D63214BED51FFB73F444B062C65D5D5B05602A288DCC29F996310C` |
| `Awam-win-arm64.exe` | 19,048,448 | `52CB976BF20E045154B4652104BA8C9175A544306AF773F7F678BF5D6C58F064` |
| `Awam-linux-x64.tar.gz` | 10,604,572 | `CBA4F89E7C4A7BA3D29905B69AA7428212B9BCB133F6D2B1867D36D034A4ACAB` |
| `Awam-macos-arm64.zip` | 15,558,467 | `105A60CC4C0347C9837D2A027F407FB3D120E1CA3F289D60A8E96197CC1937F3` |
| `Awam-macos-x64.zip` | 17,113,692 | `ECD956A4459F607CBF83E5AC186F799E3F802E776A2A9C4A29395C1D7D67FA6B` |
| `LICENSE` | 5,177 | `E86BE6D056EFCC52BD6D3505B07D5867F773BC8B6184B252B3909D44CDF0E8E4` |
| `THIRD-PARTY-NOTICES.md` | 4,710 | `09C151FB9A7CF9E4EACB7A64B294D3DECF81235FE44D157C377249EB7D783BBD` |
| `SHA256SUMS.txt` | 4,972 | `B7E4B24DC1B6C9217374B38A80978DC5C7DB016F42A468952F7F635A33C4C023` |

### 3.27 v0.25.0 小图细线、GPU 显存/硬件属性/引擎图表与 Windows 原版性能页

- **小图细线**：`ChartRenderer.DrawSparkline` 对高度 ≤64px 或宽度 ≤160px 的迷你图使用 1.0px 细线（原 1.8px），并调整 `DrawWidgetSparkline` 为 1.35px；CPU 核心网格与左侧轨道缩略图线条不再糊成一片。
- **纯色面积填充**：`SeriesGeometry.AreaPaint` 从“顶部色 → 底部透明/白色”的纵向渐变改为单一纯色半透明填充（缓存仅由颜色与 alpha 决定）；折线图/迷你图不再出现渐变到白底像没画的情况，各图面积透明度统一为 0.10–0.17。
- **GPU 不再左右抽搐**：根因是 `DeviceHistoryStore` 的设备历史只有值没有时间戳，而 GPU/磁盘/网络设备图错误复用了全局 60s `ChartScroll`，导致静态几何被每秒 ±1/60 宽度的 `scrollFraction` 平移并在新样本时回弹。现在 `DeviceHistoryStore.Series` 记录每个样本的 Unix ms 时间戳，提供按窗口截取的 `GetSeries(key, channel, windowMs, out times)` 与 `GetGpuEngineSeries`；`PerformancePage` 为每个设备/引擎图表构造匹配样本时间的 `ChartScroll`（`ScrollFor`），GPU、磁盘/网络子设备、左侧缩略图均使用自身时间轴，动画连续且无回跳。
- **GPU 显存与硬件属性补齐**：
  - `GpuHardwareInfo` 新增 `SharedMemoryBytes`、`DriverVersion/DriverDate/DirectXVersion`、PCI 总线/设备/功能与 `HardwareReservedBytes`；新增 `GpuHardwareDetails` 通过注册表显示类键读取驱动版本/日期，通过 `D3DKMTQueryAdapterInfo`（`GETSEGMENTSIZE`/`ADAPTERADDRESS`）读取共享显存总量、PCI 位置与硬件保留显存（KMT 专用总量 − DXGI 专用量），通过 `D3D12CreateDevice` 探测 DirectX Feature Level（本机 Intel UHD 730 实测 `32.0.101.6129 / 10-18-2024 / 12 (FL 12.1) / PCI 0-2-0 / 15.9 GB 共享`）。
  - `GpuDeviceSample` 新增 `Engines`（8 个 PDH 引擎槽固定值结构，零堆分配）、`DedicatedTotalBytes/SharedTotalBytes`、`MemoryClockMHz/FanRpm`；`GpuTelemetryCollector.Query` 扩展从 WDDM perf data 读取显存频率与风扇 RPM。
  - GPU 详情页新增 `gpu-stats-grid`，逐项展示：利用率、温度、功率、专用 GPU 内存 `used / max`、共享 GPU 内存 `used / max`、GPU 内存（合计 `used / max`）、显存频率、风扇转速、驱动版本、驱动日期、DirectX 版本、物理位置、为硬件保留的内存（不可用显示 `—`）。
- **GPU 可选择图表**：`PdhTelemetry.GetGpuEngines` 暴露每个 GPU 的 8 类引擎利用率；`DeviceHistoryStore` 为 GPU 额外保存 8 通道引擎历史（`GpuEngineValues`），并新增 GPU 内存通道 4=共享 MB、5=合计 MB（`ChannelCount` 6）。现代 GPU 卡片标题行新增下拉按钮 `perf-gpu-engine-toggle` 与浮层菜单 `perf-gpu-engine-0..8`（总体、3D、Copy、视频解码、视频编码、视频处理、计算、叠加、其他），选中项切换图表序列并显示对应百分比；`Awam.Preview` 新增 `--classic` 用于原版视图截图。
- **Windows 原版风格性能页**：`UserPreferences.PerformanceClassic` / `AwamStore.PerformanceClassic`（默认关闭）持久化到 `performanceClassic=`；性能页导航栏右侧新增「现代风格 / 原版风格」切换（`perf-style-modern` / `perf-style-windows`），设置页新增「性能页风格」开关。原版模式下：
  - 左侧轨道缩略图移到文字左侧、Windows 风格小方图；
  - CPU 卡片保留总利用率主图 + 紧凑核心网格 + 基础信息；
  - GPU 卡片按 Windows 任务管理器布局展示 2 列引擎曲线网格（当前有数据的引擎，2 列 + 每图 `%` 与标签）、主显存使用量图（离散 GPU 显示专用显存，集成 GPU 显示共享显存，标题栏标 `used / max`）以及完整硬件属性网格；
  - 现代模式下保留 Awam 现有卡片与新增 GPU 引擎下拉选择。
- **左侧名称溢出**：`.rail-title` 增加 `overflow:hidden; text-overflow:ellipsis`（基础与覆盖样式两处），过长的磁盘/网络/GPU 名称不再压到缩略图上。
- **测试与验证**：新增 `V0250MainTests` 5 项（纯色填充缓存、设备历史时间戳/引擎/显存通道、GPU 硬件属性与引擎切换、原版风格引擎网格/显存图与切换、偏好往返）；总测试 **478**。Release `scripts/verify.ps1` **exit 0**：**478 / 478 通过**（2m18s），构建 0 警告 0 错误；`perf-gate.ps1` PASSED（PDH **3.62 ms / 0 B 每样本**；原生 **15.91 ms / 82.1 B 每进程**，569 进程；引擎 **0.000 ms / 0 B**；设备历史 **0.001 ms / 0 B**）；50 张无头截图全部 `warnings=0 errors=0`。首轮全量测试命中已知环境噪声 `V0208FeatureTests` 稳态分配（进程数瞬时波动）失败，重跑通过。实机硬件探测确认 Intel UHD 730 属性读取正确。
- **本地 NativeAOT 冒烟**：`artifacts/publish-v0250-aot/Awam.exe` **19,383,296 B**，FileVersion `0.25.0.0`，SHA-256 `49E53BB1458E72921B8183758C0767E8BBD120E93BD8D701CD1ED28F618866BF`；`--mcp` 返回 version `0.25.0` 且 `tools/list` 正常，exit 0；PerfProbe `collect --demo` 3 样本 exit 0。本地 Inno Setup 编译通过：`artifacts/Awam-Setup.exe` **10,857,774 B**，SHA-256 `3E8EAE850C781FB903854A2CA1BB478DC3188C8686B9B7EB9C4E38BC0C5C31BA`。

- **发布验证（v0.25.0）**：`8a50b05`（main / annotated tag `v0.25.0`）；GitHub Actions `ci` main **51309170507**、`ci` v0.25.0 **51309189071** 成功；`platforms` v0.25.0 **51309189020** 首轮 macOS arm64 runner 排队取消，`gh run rerun --failed` 重跑后成功并产出 `Awam-macos-arm64.zip`（其余 4 平台首轮已成功）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.25.0> 已设为 **Latest**，共 **59 资产** = 6 平台产物 + 50 截图 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（离线 `verify-release-assets.ps1` **58 verified / 0 error**；API 59 资产 digest 与文件 SHA-256 全量比对 **0 mismatch**）。发布资产验证：`Awam.exe` **19,384,320 B**、SHA-256 `9965C36F6B2F02C66B78FFE1FD19CFE7ED373476FF9106FF474DE09505B2B7EF`，`--mcp` 返回 version `0.25.0` 且 `tools/list` 正常，exit 0，PerfProbe 3 样本 exit 0；`Awam-Setup.exe` **10,862,351 B**、SHA-256 `8158C0C3DB62DA068475249430FD9096EF1CBA0F561990D7C65FD81980BF3AD5`，静默安装 exit 0，目录含 `Awam.exe`（19,384,320 B）、`LICENSE.txt`、`THIRD-PARTY-NOTICES.md`，静默卸载 exit 0 且目录清理完成。其余资产：`Awam-win-arm64.exe` 19,102,208 B `CD091680EA99540F55A6D8AA5B27487D23455BB8A4E5DE9596EFCA1C1B042B60`；`Awam-linux-x64.tar.gz` 10,623,965 B `97CEA8D751DEC4E47D33F342C95DF9DE78E486CE6B564EEA5626C58EC2597FC4`；`Awam-macos-x64.zip` 17,147,310 B `D30F8EE5ECFD0C6391746B92772837B0F801D8087955B6B95B0DE2D29DA86C28`；`Awam-macos-arm64.zip` 15,591,855 B `7CF515351AB8B44D80BAF1AF6662B912132C0C61CE9DA22D3FFF13924240CF10`；`SHA256SUMS.txt` 4,972 B `089D5ED9DDDB5B9788393993D941EF120A30DC22260C19549E11F06B96D2FEE7`。`LICENSE` 保持 MITNC-1.0（MIT + NO CLAUDE）；Windows 可执行文件仍未做 Authenticode 签名；macOS 为 ad-hoc 签名且未公证。

| 资产 | 大小 (B) | SHA-256 |
| --- | ---: | --- |
| `Awam.exe` | 19,384,320 | `9965C36F6B2F02C66B78FFE1FD19CFE7ED373476FF9106FF474DE09505B2B7EF` |
| `Awam-Setup.exe` | 10,862,351 | `8158C0C3DB62DA068475249430FD9096EF1CBA0F561990D7C65FD81980BF3AD5` |
| `Awam-win-arm64.exe` | 19,102,208 | `CD091680EA99540F55A6D8AA5B27487D23455BB8A4E5DE9596EFCA1C1B042B60` |
| `Awam-linux-x64.tar.gz` | 10,623,965 | `97CEA8D751DEC4E47D33F342C95DF9DE78E486CE6B564EEA5626C58EC2597FC4` |
| `Awam-macos-arm64.zip` | 15,591,855 | `7CF515351AB8B44D80BAF1AF6662B912132C0C61CE9DA22D3FFF13924240CF10` |
| `Awam-macos-x64.zip` | 17,147,310 | `D30F8EE5ECFD0C6391746B92772837B0F801D8087955B6B95B0DE2D29DA86C28` |
| `LICENSE` | 5,177 | `E86BE6D056EFCC52BD6D3505B07D5867F773BC8B6184B252B3909D44CDF0E8E4` |
| `THIRD-PARTY-NOTICES.md` | 4,710 | `09C151FB9A7CF9E4EACB7A64B294D3DECF81235FE44D157C377249EB7D783BBD` |
| `SHA256SUMS.txt` | 4,972 | `089D5ED9DDDB5B9788393993D941EF120A30DC22260C19549E11F06B96D2FEE7` |

### 3.28 v0.25.1 性能图帧同步顺滑化 + 原版风格 Task Manager 化

- **性能图卡顿根因修复**：
  - `ChartRaster.CanAppend` 原先要求被转出的最旧样本必须完全滚出窗口+延迟+guard 之外，否则整条 tile strip 全量重建；60 秒设备历史恰好每秒丢掉一个紧贴左缘的样本，导致所有实时图每秒卡顿重建一次。现在已烘焙在左侧保留 strip 中的旧样本随滚动偏移自然离开视口，只有尾部增量 tile 重绘（`V0251MainTests.ChartRaster_RollingWindow_AppendsTailWithoutFullTileRebuild` 锁定 FullRedraws=1 / AppendRedraws 递增）。
  - `ChartMotionTicker` 改为每 surface 独立到期时间，混合 100ms 概览、32ms 平静细节与 16ms 快速细节不再按整数桶跳帧；细节图在真实桌面宿主接入 `UIHost.FrameCompleted` 垂直同步帧脉冲（每个刷新只重绘到期 surface），概览小图仍走 `UIClock` 定时器，避免进程页概览卡片被拖入 60fps 循环。
  - 侧栏缩略图与 CPU 每核心 sparkline 改为随 1 Hz 采样刷新（静态绘制、无终点圆点），仅主图/细节图逐帧动画；`InteractiveChart` 的透明悬停/光标叠层仅在已有选中光标或指针悬停时注册动画，减少无效 surface 失效。
  - 细节图垂直位移较大时由 32ms 提至 16ms，滚动偏移继续使用真实墙钟 `ChartScroll.Fraction()`，节奏与时间一致。
- **Windows 原版风格（原版风格 = 系统经典任务管理器）**：
  - 侧栏直接列出 CPU、内存、每块磁盘、每个网卡、每块 GPU，不再显示 CPU/磁盘/网络/GPU 分组标题或“总计”聚合行（原版没有分组，设备直接排列）。
  - `perf-classic-app` 固定为经典浅色 Windows Task Manager 表面（深色应用主题下也不出现白底白字），方角 0px 圆角 + 1px 立体边框/凹陷图表框 + 细斜线渐变按钮；搜索框、导航下划线、状态栏胶囊、内存组成卡片和进度条都统一为方角。
  - 原版调色板回归经典：CPU/GPU 蓝、内存紫、磁盘绿、网速橙，缩略图描边按类别着色；选中行改为整行浅灰 `#e5e5e5`，缩略图 84×48、侧栏 266px，首屏可直接点选设备。
  - GPU 原版详情底部改为“两列大号指标 + 右侧紧凑硬件规格列”（利用率/专用 GPU 内存/温度，共享 GPU 内存/GPU 内存/功率，驱动版本/日期/DirectX/物理位置/显存频率/风扇/保留内存），贴近参考截图的层次与留白。
- **测试与验证**：新增 `tests/Awam.Tests/V0251MainTests.cs` 5 项（滚动窗口增量 append、原版调色板/方角 CSS、原版侧栏直列无分组、细节图走宿主帧脉冲且不创建定时器、32ms/16ms 对齐）；`V0250MainTests` 的原版 GPU 断言更新为 `classic-gpu-stats`。Release `scripts/verify.ps1` **exit 0**：**483 / 483 通过**（3m09s，失败 0/跳过 0）；`perf-gate.ps1` PASSED（PDH **3.63 ms / 0 B 每样本**，原生 **12.39 ms / 28.0 B 每进程**，483 进程，engine **0.000 ms / 0 B**，设备历史 **0.001 ms / 0 B**）；50 张预览截图全部 `warnings=0 errors=0`。
- **本地 NativeAOT / MCP / PerfProbe / 安装器冒烟**：`artifacts/publish-v0251-aot/Awam.exe` **19,410,944 B**，FileVersion `0.25.1.0`，SHA-256 `955939198D5BEAA4DD051451CF1CE8ACB00013DB7CAE292B26C7198EEE4FD17C`；`--mcp` initialize 返回 version `0.25.1` 且 tools/list 正常 exit 0；`Awam.PerfProbe collect --demo` 6 样本 exit 0；Inno Setup 产物 `artifacts/Awam-Setup.exe` **10,864,525 B**，FileVersion `0.25.1.0`，SHA-256 `7D27230BBEDF3F96B0DBB4D668B9612E9E55B466E7227265CDBB04B1FB60B531`，静默安装 exit 0（`Awam.exe`、`LICENSE.txt`、`THIRD-PARTY-NOTICES.md` 齐全）且静默卸载 exit 0 目录清理完成。

- **发布验证（v0.25.1）**：`042b8ed`（main / annotated tag `v0.25.1`）GitHub Actions `ci` main **51365094624**、`ci` v0.25.1 **51365106353**、`platforms` v0.25.1 **51365106373** 全部 success（6 平台 NativeAOT 构建 + MCP smoke + Linux Xvfb smoke）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.25.1> 已设为 **Latest**。后续清理把 50 张截图从 Release 移除，README 图片改为仓库内 `docs/images/` 相对路径；当前 Release 精简为 **9 资产** = 6 平台产物 + `LICENSE` + `THIRD-PARTY-NOTICES.md` + `SHA256SUMS.txt`（安装包发布只留运行包与许可/校验文件，不再附带截图；发布检查清单、CI 产物与平台矩阵已同步更新）。本地 `verify-release-assets.ps1` **8 verified / 0 error**，GitHub API 9 资产 digest 与本地产物 SHA-256 全部一致 **0 mismatch**，`releases/latest/download/Awam.exe` 302 指向 `v0.25.1`。下载的 CI 产物复验：`Awam.exe` **19,410,944 B** `BF17659327E3E78A4AF4D820EDB967DD4C2237D3D1819D79E556FED02998A553`（`--mcp` 返回 version `0.25.1` 且 `tools/list` 含 `list_processes`）、`Awam-Setup.exe` **10,867,410 B** `0FDC167B474979ADFD74AB618A7A7A461CF5636F18E1D10469E955EC99BF3B9E`（静默安装/卸载 exit 0 目录清理完成）、`Awam-win-arm64.exe` **19,128,832 B** `5E49C2E860D144D1E130561BFC931FD6CC12756399AE266109EDA78A7348DB23`、`Awam-linux-x64.tar.gz` **10,629,940 B** `770E1FC883153E052D36FCC0F34EDBA81705251DEFB2ED3C37A6806381102995`、`Awam-macos-arm64.zip` **15,598,894 B** `7C0E111039FD098CAF0115C944092D38EB9F9B48CC336A235791278A0BDE7F82`、`Awam-macos-x64.zip` **17,154,834 B** `50D608565D04368899CB981B84EE01BAD015D45042459D1C07F51C2E47F1B72B`；`SHA256SUMS.txt` **664 B** `65560C07744028A9DA07CCF902B61745C6050C93957450109294DAB1FB798B64`（清理截图后重新生成、8 文件清单），`LICENSE` **5,177 B** `E86BE6D056EFCC52BD6D3505B07D5867F773BC8B6184B252B3909D44CDF0E8E4`（MITNC-1.0 = MIT + NO CLAUDE），`THIRD-PARTY-NOTICES.md` **4,710 B** `09C151FB9A7CF9E4EACB7A64B294D3DECF81235FE44D157C377249EB7D783BBD`；Windows 可执行文件未做 Authenticode 签名，macOS 为 ad-hoc 签名且未公证。

| 资产 | 大小 (B) | SHA-256 |
| --- | ---: | --- |
| `Awam.exe` | 19,410,944 | `BF17659327E3E78A4AF4D820EDB967DD4C2237D3D1819D79E556FED02998A553` |
| `Awam-Setup.exe` | 10,867,410 | `0FDC167B474979ADFD74AB618A7A7A461CF5636F18E1D10469E955EC99BF3B9E` |
| `Awam-win-arm64.exe` | 19,128,832 | `5E49C2E860D144D1E130561BFC931FD6CC12756399AE266109EDA78A7348DB23` |
| `Awam-linux-x64.tar.gz` | 10,629,940 | `770E1FC883153E052D36FCC0F34EDBA81705251DEFB2ED3C37A6806381102995` |
| `Awam-macos-arm64.zip` | 15,598,894 | `7C0E111039FD098CAF0115C944092D38EB9F9B48CC336A235791278A0BDE7F82` |
| `Awam-macos-x64.zip` | 17,154,834 | `50D608565D04368899CB981B84EE01BAD015D45042459D1C07F51C2E47F1B72B` |
| `LICENSE` | 5,177 | `E86BE6D056EFCC52BD6D3505B07D5867F773BC8B6184B252B3909D44CDF0E8E4` |
| `THIRD-PARTY-NOTICES.md` | 4,710 | `09C151FB9A7CF9E4EACB7A64B294D3DECF81235FE44D157C377249EB7D783BBD` |
| `SHA256SUMS.txt` | 664 | `65560C07744028A9DA07CCF902B61745C6050C93957450109294DAB1FB798B64` |

### 3.29 v0.25.2 窗口启动卡加载修复 + 日志捕获与 issue 定位

- **现象与定位**：用户下载 v0.25.1 后窗口停在“正在采集系统数据…”/“正在检测硬件…”，但后台采样与历史日志持续写入；复现进程（Desktop `Awam.exe`，hash `BF17…`）强制 `InvalidateRect` + `UpdateWindow` 后立即可见 533 个进程与硬件信息，说明数据/状态正常，问题在渲染唤醒链偶发停摆。修复不依赖清偏好设置。
- **渲染停滞恢复**：新增 `RenderStallWatchdog` + `WindowRepaint`。桌面主窗口在“可见且非最小化”时，若已有帧后连续 2 秒无帧而快照仍在刷新，或窗口可见 3 秒仍从未完成首帧，就由后台定时线程经 UI 调度器调用 `InvalidateRect + UpdateWindow` 强制重绘并写 `[render]` 日志；`window.Activated` 时也主动 `InvalidateRect`，避免窗口被遮挡/切回后停在旧画面。
- **日志捕获**：启动时把 `AWAUI_WIN32_LOG` 指向 `%LOCALAPPDATA%\Awam\logs\awaui-win32.log`；`Program` 写 `[app]` 启动面包屑，`Root.Diagnostic`（Error 级）与 `Root.UnhandledError` 写入 `[ui]`，渲染恢复写入 `[render]`；现有 `errors.log` 保留。`DiagnosticsReport` 新增 `[logs]`、`errors.log` 与 `awaui-win32.log` 原文尾部，导出文件可直接上传 issue。
- **客户可见入口**：设置 → 采样与性能新增“日志与诊断”行，显示 `日志目录：<path>`，提供“导出诊断信息 / 复制日志路径 / 打开日志目录”按钮；新增 6 条七语翻译（`Localization.V0252Main.cs`）。新增无界面 CLI：`Awam.exe --export-diagnostics [outputPath]`，默认写 `%LOCALAPPDATA%\Awam\logs\awam-diagnostics.txt`，窗口打不开时也能一键收集版本/OS/日志路径/错误日志。
- **测试与验证**：新增 `V0252MainTests` 3 项（首帧缺失强制重绘与重试节流、活跃快照时陈旧帧检测与不可见/采样停止不触发、诊断日志路径与内容导出+CLI bundle+设置入口）；累计 **486** 项。本地 `scripts/verify.ps1` 测试 484/486 通过，仅 `V0209FileLockTests.HandleScan_MatchesHardLinkAliasByFileId` 与 `V0206FeatureTests.HandleScan_FindsSharedOpenOutsideRestartManager` 受当前宿主句柄负载影响失败（未改动句柄扫描代码；干净 CI 通过）；`perf-gate.ps1` PASSED（PDH 3.30 ms / 0 B；原生 14.52 ms / 54.7 B 每进程，550 进程）；50 张本地视觉回归截图全 `warnings=0 errors=0`。本地 AOT `Awam.exe` 19,436,544 B、0.25.2.0、SHA-256 `E05FEC861884602180D29A574ECB263986D2BCA910D5276132888A0DCD1C04C2`；`--mcp` 返回 0.25.2，`--export-diagnostics` 产出包含 version/logs/errors 内容，live 启动实测正常显示；本地安装器 10,876,798 B、SHA-256 `53A6548CA519C31B6843FDDAB46E191898E26831678AC82E70458433EA37FFA5`。
- **发布验证（v0.25.2）**：`7b6231f`（main / annotated tag `v0.25.2`）GitHub Actions `ci` main 与 `ci` v0.25.2 **51752381552**、`platforms` v0.25.2 **51752381575** 全部 success（CI 干净 runner 上 **486 / 486 测试通过**）。Release <https://github.com/mrsealhh/awam/releases/tag/v0.25.2> 已设为 **Latest**，按精简策略仅 **9 资产**：`Awam.exe` 19,437,568 B `538164E5D0E87F29C73B134D792AB01157A262D632F5FA5BAC473B099A938D38`、`Awam-Setup.exe` 10,875,608 B `F99E50D96CB99DAC80CF03BA7AFDF6C10F0C82E75AD7F6E0868CEBBB09B69383`、`Awam-win-arm64.exe` 19,155,968 B `4CAABA87AEDA45546ECC6E5FBB911DBCE47BE240C1FBA22CA3EA808DB7773729`、`Awam-linux-x64.tar.gz` 10,643,871 B `5BECAD190FE9E2D9E05257BB9DEAA816A29C24B1AE722FF2482FCAD561AE1BC6`、`Awam-macos-arm64.zip` 15,614,867 B `16158B808A6009B0C0BCC7171AAD840402D3DD619309320902F99551040BDEF2`、`Awam-macos-x64.zip` 17,173,385 B `6023D44DFF0E21538C60CB5B509068C8712FF79CF912C55FAB0E2142C2EE98FF`、`LICENSE` 5,177 B、`THIRD-PARTY-NOTICES.md` 4,710 B、`SHA256SUMS.txt` 664 B `2559477A53B06004DA526611F2F640F6731B20662B762BF74F5F8433B25C78AC`（8 文件清单，本地 `verify-release-assets.ps1` 8 verified / 0 error）；GitHub API 9 资产 digest 与本地 SHA-256 全部一致 **0 mismatch**；下载的 CI `Awam.exe` `--mcp` 返回 version `0.25.2` 且 tools/list 通过，`--export-diagnostics` 正常产出诊断包。
### 3.30 v0.26.0 版本升级体验优化 + 内存占用优化（对标低占用任务管理器）

- **版本升级体验优化**：
  - 新版本发布遵循“Release 仅附件安装包”策略：更新解析同时识别 `Awam-Setup.exe`（优先）与旧版 `Awam.exe`（兼容回退），Atom 回退默认探测 `Awam-Setup.exe`；`PackageFileName` 区分 `Awam-Setup-<tag>.exe` 与旧版 `Awam-<tag>.exe`。
  - 下载缓存复用：`TryReuseVerifiedDownload` 仅当本机缓存文件的大小 / SHA-256 与 Release 元数据一致时复用，不再每次启动重复下载更新包；缓存损坏或缺少元数据时自动丢弃重下。`CleanupOldDownloads` 清理旧版本 `Awam-*.exe`、`Awam-Setup-*.exe` 与残留 `.download` / `.tmp`，下载异常时删除半成品目标文件。
  - 真实下载进度：默认 WinHTTP 下载传入 Release `AssetSize`，Atom 回退读取 HTTP `Content-Length`；更新弹窗同时显示百分比与实际已下载 / 总大小。SHA-256 校验、缓存校验与 Authenticode 检查全部通过 `Task.Run` 移出 UI 线程。
  - 安装包更新：`UpdateInstaller.UsesInstaller` 识别 `Awam-Setup.exe`；`BuildSetupApplyScript` 等待旧进程退出、二次校验大小/SHA-256，静默运行 Inno Setup (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR=<当前用户安装目录>`)，校验安装器退出码后启动新版本并确认存活；失败恢复 `.update-backup` 旧版本并重新启动；成功写入 `update-status.txt` 并删除下载缓存。旧版 `Awam.exe` 仍走原子替换脚本。
  - 升级结果回传：`UpdateInstaller.ConsumeStatus` 读取一次性状态标记；`AwamStore.BeginUpdateStatusWatch` 在新版本启动后约 2.2 秒检查，失败时直接以通知提示并写入 `update-error.log`。开启自动更新且已发现新版本时立即触发后台下载；不复用不完整/无元数据缓存。
- **内存占用优化**：
  - `HistoryStore.DefaultMemoryCapacity = 86_400`（24h 1Hz）：实时模式下环形缓冲常驻内存上限约 **1.9 MB**，不再随 30 天历史增长到约 **57 MB**；启动时 `HistoryJournal.Load(... DefaultMemoryWindow)` 仅回填最近 24 小时，日志文件仍保留 30 天。
  - `HistoryJournal.QueryFromDisk` 按日分片流式聚合 7/30 天历史（固定小缓冲 + `ArrayPool<int>`），`HistoryPage` 对超过内存窗口范围的 7/30 天窗口异步按需读盘并缓存；24 小时及以内图表继续使用内存环形缓冲，页面设置可平滑回退到内存数据。
  - 隐藏到托盘（`OnMainWindowHidden`）和最小化窗口时，在 `TrimMemory(true)`、`GC.Collect(... Aggressive, compacting)` 后调用 `WorkingSetTrim.TrimCurrent()`（`SetProcessWorkingSetSize(-1,-1)`）收缩工作集。
  - 全局 `Loc.LanguageState` 创建时清空线程/默认调度器捕获，避免本地化全局状态首次在某个 headless UI 线程初始化后被其他 UI 线程读取而抛跨线程 State 异常。
- **测试与验证**：
  - 新增 `V026UpdateOptimizationTests`（安装包/旧版单文件解析优先、缓存复用与清理、下载进度/失败清理、状态标记消费、Setup 静默更新脚本与 PowerShell 语法解析）与 `V026MemoryOptimizationTests`（24h 内存窗口、磁盘流式聚合、常驻容量预算）；累计 **500** 项测试。
  - 本地 Debug 全量测试 **499/500** 通过，仅 `V0208FeatureTests.WindowsSampler_SteadyStateAllocationsAreReducedAndSnapshotsRemainCoherent` 受宿主进程瞬时波动影响（已知环境噪声，静态 Release `scripts/verify.ps1` **495/495** 通过；CI 全套 500 项通过）。`perf-gate.ps1` PASSED（PDH 2.78 ms / 0 B；原生 12.59 ms / 83.3 B 每进程，491 进程；engine 0.000 ms / 0 B；device history 0.001 ms / 0 B），50 张无头截图全 `warnings=0 errors=0`。
  - 本地 AOT `artifacts/publish-v026-aot/Awam.exe` **19,471,360 B**，FileVersion `0.26.0.0`，SHA-256 `EF40AADF0381D7E3EB1117805A89A0F902550100A01C5EC555E2EACB10149004`；同机 live 启动 Private 约 **81–83 MB**（旧版运行中进程约 115 MB，环境存在差异仅作方向参考）。
- **发布验证（v0.26.0）**：`25f884b`（内存与更新优化）→ `436b93e`（安装包更新支持拖尾；main / annotated tag `v0.26.0`）；GitHub Actions `ci` main **52510150223**、`ci` v0.26.0 **52510167263**、`platforms` v0.26.0 **52510167170** 全部 success。Release <https://github.com/mrsealhh/awam/releases/tag/v0.26.0> 已设为 **Latest**，共 **2 个资产**：`Awam-Setup.exe` **10,884,213 B** `51A25DC0AB62D93AEB92C19110CBD9DA8FC173347D5A4BA0BB17BB43D1614318`；以及为修复 v0.25.2 自动更新临时附带的一次性过渡资产 `Awam.exe` **19,472,384 B** `C72C61492693698156F05619419947D70DFC8B346D50C9C6543090CE7CC80F33`（v0.25.2 内置更新只识别 `Awam.exe` 资产，缺少时检查更新会显示无结果；后续版本不再附带独立 exe，应用内更新走 `Awam-Setup.exe`）。**v0.25.2 端到端兼容验证**：使用 `artifacts/publish-v0252-aot/Awam.exe` 实机启动，成功发现并下载 `%LOCALAPPDATA%\Awam\updates\Awam-v0.26.0.exe`（19,472,384 B，SHA-256 `C72C61...` 与发布资产一致），证明旧版内置检查更新和自动下载链路恢复。README 下载表已同步以 Windows 安装包为主；Linux / macOS / Windows ARM64 构建由 `platforms` 工作流产出入库。

### 3.31 v0.26.1 可见态渲染缓存预算收紧（小幅内存优化）

- **目标**：在不牺牲视觉与交互的前提下，把可见稳态私有工作集向 75–80 MB 再压一点；上一版已移除 30 天历史常驻这一最大项。
- **变更**：`Program.cs` 将渲染缓存上限收紧并抽为可测试常量：GPU 资源 **16 → 8 MB**、软件光栅图片缓存 **8 → 4 MB**、字形缓存 **4 → 2 MB**、图片解码保留 **4 → 2 MB**（`RenderGpuResourceBudgetBytes` / `RenderRasterImageBudgetBytes` / `RenderGlyphBudgetBytes` / `ImageRetainedDecodedBudgetBytes`）；并新增 `V026MemoryOptimizationTests.RenderCacheBudgets_StayTightForVisibleSteadyState` 防回退。
- **实测**：本机同环境 AOT live 启动 Private 约 **80.1 MB**（v0.26.0 同机约 81–83 MB，约降 1–3 MB；软件渲染缓存本身有上限，收益小于历史常驻移除）；提交内存仍明显低于 C++ 对比版本。
- **验证**：本地 `scripts/verify.ps1` **exit 0**：Release 构建、**501** 项测试、性能分配门禁 PASSED（PDH 4.03 ms / 0 B；原生 15.21 ms / 55.5 B 每进程，522 进程；engine 0.000 ms / 0 B；device history 0.001 ms / 0 B），50 张无头视觉回归截图全 `warnings=0 errors=0`。GitHub Actions `ci` main **52540585037**、`ci` v0.26.1 **52540593469**、`platforms` v0.26.1 **52540593446** 全部 success。
- **发布验证（v0.26.1）**：annotated tag `v0.26.1`（`534e967`）；Release <https://github.com/mrsealhh/awam/releases/tag/v0.26.1> 已设为 **Latest**，共 **2 个资产**：`Awam-Setup.exe` **10,882,042 B** `E6AE06F6308955828575C1AE9249E1C65894BCA6E7EC1033B7CCD156001926A5`；`Awam.exe`（v0.25.2 自动更新兼容过渡，仍建议后续择机移除）**19,472,384 B** `41D9A6CFC7B11D1422793BB35A38146A10AA6B6CC100E1EDD7C3599BDBE3591D`。GitHub API digest 与本地一致。

### 3.32 v0.26.2 静置分配抖动治理与常驻增长收紧

- **监控结论（当前运行实例 6 分钟采样，22:43:23–22:49:24）**：Awam v0.26.1 提交内存 96.4→77.1 MB（22:43:43 一次 GC 释放约 16 MB，此后 75.8–79.3 MB 波动），Working Set 136.3→115.6 MB，句柄 763–770、线程 17–19 稳定，空闲 CPU 4.4% 单核；同窗口 KTaskManager 提交内存 107.8→110.6 MB、Working Set 125.1→128.2 MB、句柄 796–814、线程 16–21、CPU 9.3% 单核。结论：Awam 稳态绝对值已低于 C++ 对标程序，但每秒全量重建进程行/视图及 UI 节点带来明显的托管堆锯齿；另有数处小时级缓慢常驻增长。
- **实施优化**：
  - **失焦低功耗**：`Program.MainWindow` 新增 `window.Deactivated` 处理，窗口可见但失去激活（被其他窗口遮挡）时复用 `BackgroundLowPower` 的 5 秒采样节奏；重新激活立即恢复，减少静置时每秒 UI 重建。
  - **进程视图临时缓冲复用**：`ProcessViewLogic.ProcessViewScratch` 复用 PID 字典、`parentOf/appRoot/clusterOf` 数组、过滤排序缓冲、`clusterMembers` 列表池、`AppCluster` 对象池和 `appRows` 列表；`ProcessPage` 持有实例传入 `BuildRows`，避免每秒重复分配这些大数组/字典/列表。
  - **`LeakTracker` 样本压缩**：30 秒样本记录改为 `CommitBytes(long)+TimeSec(int)+Handles(int)` 16 字节（相对 `Instance.TimeBaseMs` 秒偏移），较原 24 字节降低约 33%，减少首小时每进程 60 分钟历史的常驻增长。
  - **`ProcessCatalog` 缓存上限 512**：仅在未命中工厂内检查容量并清理，命中热路径不增加 `ConcurrentDictionary.Count` 开销（实现期间曾把 Count 放在命中路径上导致测试初始化 850k 次查询显著变慢，已立即修正）。
- **验证**：本地 Debug 全量 **502 / 502** 通过；`scripts/verify.ps1` **exit 0**：Release 构建、502 项测试、性能分配门禁 PASSED、50 张无头视觉回归截图全 `warnings=0 errors=0`。
- **发布验证（v0.26.2）**：commit `7dcf508`，annotated tag `v0.26.2`；GitHub Actions `ci` main **52554816696**、`ci` v0.26.2 **52554826011** 成功。Release <https://github.com/mrsealhh/awam/releases/tag/v0.26.2> 已设为 **Latest**，共 **2 个资产**：`Awam-Setup.exe` **10,885,213 B** `56B38FF75ABBACC9D645CE65138C3E23A3F996BB7B1CC9860A172E2488E9737C`；`Awam.exe`（v0.25.2 自动更新兼容过渡）**19,474,432 B** `1B001A34ADCCA51CD9B9CFB7345155BD5B09F9CB35C37B9C2FAADED31CCBCCEB`。`platforms` v0.26.2 **52554826016** 中 Windows x64/ARM64、Linux x64、macOS x64 成功，macOS arm64 首次 runner 被取消后已触发重跑。
