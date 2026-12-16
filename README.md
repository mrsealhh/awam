# Awam · Awa Task Manager

> 基于 AwAUI 和 [AwA.Arc](https://awaui.com/arc/llms.txt) 的桌面任务管理器。界面用 C# 编写，参考 [Argus](https://github.com/Ray-lea/Argus)。

## macOS 快速启动

安装 .NET 10 SDK 与 Xcode Command Line Tools（`xcode-select --install`）。在项目根目录执行：

```sh
dotnet run --project src/Awam.App -c Release -- --no-history
# 或构建包含运行时、本地临时签名的 .app
./scripts/package-macos.sh
open bin/osx-arm64/Awam.app
```

脚本选择当前 Mac 的架构。Intel 输出路径为 `bin/osx-x64/Awam.app`；目前实机验证的是 Apple Silicon。本地签名用于自用，公开分发还需 Developer ID 签名和 Apple 公证。默认实时采样；`--demo` 查看演示数据，`--software` 切换软件渲染。`--no-history` 关闭本地历史写入。macOS 更新入口打开发布页面，不会下载安装 Windows 包。

### 数据流与组件

- `Directory.Build.props` 根据构建主机选择目标框架，`Awam.App` 加载对应的 AwAUI 桌面后端。`Awam.Core/MacOS/Native.m` 在 Mac 上由 clang 编译为 `libawam.dylib` 并随应用复制，封装 Mach、libproc、网络接口与图标读取。
- `SystemSamplerFactory` 选择 `MacSystemSampler`、`WindowsSystemSampler` 或演示采样器。`MonitorEngine` 将不可变 `MonitorSnapshot` 写入内存历史，`AwamStore` 分发 UI 状态并管理日志、泄漏趋势与动作确认。高频采样不启动外部命令。
- `ArcDesign` 为桌面、无头预览和测试统一主题、密度、按钮及动效。设置里的“减少动态效果”会关闭 Arc 动效与页面、弹窗过渡；页面按路由切换，普通采样不重播入场动画。进程表保留原有虚拟化和列拖动。
- 服务、启动配置、连接与文件查询通过各自的 Catalog 按需执行。Mac 列出当前会话 `launchctl list`、本机和用户 LaunchAgents 与本机 LaunchDaemons 配置，以及当前权限可见的 `lsof` 结果。配置存在不等于已启用。服务、启动配置和网络连接只读；不提供 Windows 优先级、EcoQoS 或自动安装功能。
- Mac 系统内存使用量估算为物理内存减空闲页和文件页。进程内存用 physical footprint，不可用时回退 RSS；占用量与 Windows 的 private commit 不能横向比较。CPU 百分比按全机容量归一化；磁盘读写是可读取进程的 I/O 合计，不等于物理盘吞吐。网络排除回环和点对点接口。GPU 使用率、磁盘活动率和基准频率缺少可靠来源时显示不可用。

验证：`dotnet test Awam.slnx -c Release`；实时探测：`dotnet run --project tools/Awam.Bench -c Release -- live`；界面预览：`dotnet run --project tools/Awam.Preview -c Release -- --page settings --dark --frames 24 --out /tmp/awam-settings.png`。

## Windows 版本与历史验证记录


- 名称：**Awam**（Awa Task Manager 的短名，读作 “A-wam”）
- 许可证：[MIT](LICENSE)
- 界面框架：AwAUI 0.2.19 · 纯 C# code-first · 无 XAML / 无 `.awaui` 标记 · 包版本由 `Directory.Packages.props` 集中管理
- 运行环境：Windows 10 22H2+ / Windows 11 · .NET 10（`net10.0-windows`）· 支持 NativeAOT 发布
- 仓库：<https://github.com/mrsealhh/awam>
- 当前版本：**v0.7.0** —— 对标 Argus 的进程图标全量异步解析（实时模式全部可访问 exe 的真实图标，不再只有应用根行）、裁边后的全幅青绿脉冲应用图标、单实例限制（再次启动唤醒并前置已有窗口）、任务栏托盘实时状态图标（CPU 负载条 + 基础性能 tooltip）与右键菜单（显示主窗口、CPU/内存/GPU/磁盘/网络、暂停/继续、设置、退出）

![Awam 进程页（默认浅色主题 · 演示数据源）](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-light.png)

> 真实桌面运行截图：`artifacts/desktop-demo.png`（NativeAOT `--demo` 无边框自绘窗口）与 `artifacts/desktop-live.png`（NativeAOT 实时数据，展示所有可访问进程的真实 exe 图标）。

---

## Argus 复刻验证声明

- **Argus** 是 [Ray-lea](https://github.com/Ray-lea) 使用 **Rust + GPUI Kit** 开发的现代 Windows 任务管理器，遵循 **AGPL-3.0-or-later**，项目地址：<https://github.com/Ray-lea/Argus>。
- **Awam** 是独立的 **C# / AwAUI 复刻验证项目**（非 Argus 官方，也不隶属于 Argus 或 AwAUI 团队），以 **MIT** 许可证发布。
- Awam 仅参考 Argus 公开的产品形态、页面信息架构与交互布局进行独立实现；**不包含复制 Argus 的 Rust 源代码、图标或图片资源**。原始 Argus 仓库中的任何资源均未复制进本仓库；应用图标来自项目提供的原创青绿脉冲 PNG（非 Argus 资源）并转换为 PNG/ICO；界面图标来自 `AwAUI.Icons.Lucide`（Lucide，ISC/MIT）与项目内自绘 SVG；进程表实时模式通过 Windows Shell 在后台线程按可执行文件路径提取本机 exe 图标（所有可访问进程，包括应用子进程与后台进程），演示行、受保护/无路径与提取失败时才使用项目内自绘语义矢量图标，不使用文件名首字母徽章。
- 项目名称“Argus”与相关链接仅用于说明复刻对象与致谢，相关权利归其原作者所有。若你是 Argus 作者并认为此处引用方式需要调整，请通过 Issue 联系。

---

## 界面预览

所有页面截图均由仓库内置的无头预览工具生成（`tools/Awam.Preview`，1600×1000，`HeadlessPlatform + SoftwareRenderBackend`，确定性演示数据，AwAUI 诊断 **0 警告 / 0 错误**）。

| 进程页（默认浅色 · 应用父行汇总） | 进程页（应用右键菜单） |
| --- | --- |
| ![进程页默认浅色](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-light.png) | ![应用右键菜单](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-context.png) |

| 进程页（疑似内存泄漏详情） | 进程页（深色主题） |
| --- | --- |
| ![泄漏提示](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-leak.png) | ![深色主题](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-dark.png) |

| 进程页（English） | 进程页（한국어） |
| --- | --- |
| ![进程页英文](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-en.png) | ![进程页韩文](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-ko.png) |

| 设置页（한국어 · 语言切换） | 软件更新中心（更新日志与默认开关） |
| --- | --- |
| ![韩文设置](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/settings-ko.png) | ![软件更新中心](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/update-center.png) |

| 真实桌面（演示数据 · AOT 默认窗口） | 真实桌面（实时数据 · 全进程真实 exe 图标） |
| --- | --- |
| ![真实桌面演示](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/desktop-demo.png) | ![真实桌面实时](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/desktop-live.png) |

| 性能 · CPU 与每逻辑处理器 | 历史回溯（单击曲线回看时刻） |
| --- | --- |
| ![CPU 性能](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/performance-cpu.png) | ![历史](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/history.png) |

| 服务 | 启动项 |
| --- | --- |
| ![服务](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/services.png) | ![启动项](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/startup.png) |

| 连接与端口 | 文件占用 |
| --- | --- |
| ![连接](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/connections.png) | ![文件](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/files.png) |

| 设置（含默认浅色说明） | 关于（复刻声明） |
| --- | --- |
| ![设置](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/settings.png) | ![关于](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/about.png) |

其他截图：`artifacts/performance-overview.png`、`performance-memory.png`、`performance-disk.png`、`performance-network.png`、`performance-gpu.png`、`processes-1360.png`（1360×820 紧凑窗口）、`update-center.png`、`desktop-demo.png`、`desktop-live.png`（两张真实桌面窗口裁剪，NativeAOT）。全部 23 张无头截图（覆盖简体中文 / English / 한국어）与 2 张真实桌面截图均由本项目代码生成。

---

## v0.7.0 更新（对标 Argus：全量真实图标 · 单实例 · 托盘状态与右键基础性能）

### 1. 对标 Argus 的实现调研

- **进程图标（Argus）**：`crates/argus-core/src/meta.rs` 的 `MetaStore` 以可执行文件路径为键缓存 `FileMeta`，由低优先级后台 `argus-meta` worker 初始化 COM STA 后调用 `SHGetFileInfoW`（`\\?\` 路径回退 `SHDefExtractIconW`），经 `GetIconInfo` + `GetDIBits` 读取颜色/掩码位图生成 32-bit straight-alpha RGBA/PNG，按路径与 PNG 内容去重，空闲 10 分钟回收；`src-gpui/src/frontend/process_icons.rs` 再按 LRU 预算管理解码/GPU atlas。**每条有可访问 exe 路径的进程（包括应用子进程、后台进程）都显示真实图标**，SVG/占位只在无路径/失败时使用。
  - **Awam v0.6 的缺口**：只有 `ProcessCategory.Application`（有可见窗口的根进程）同步调用图标提取，应用子进程（如 WebView2/dbx 子进程）与后台进程全部落到通用矢量图标，所以看起来“应用程序图标显示不全”。v0.7 改为 Argus 式按路径解析。
- **单实例（Argus）**：`src-gpui/src/instance.rs` 持有会话内命名互斥体（不是检查名字是否存在）；第二个进程向已有实例发送激活请求后立即退出，已有实例恢复/前置窗口（Argus 用 hidden window + `WM_COPYDATA` 与权限交接）。Awam v0.7 在纯 C# 中采用 per-session 命名 Mutex + 命名 AutoReset `EventWaitHandle` + `IDispatcher.Post` 调用 `Window.BringToFront()`；启动早期到达的激活请求会保留，窗口就绪后补执行。
- **托盘/任务栏状态（Argus）**：`src-gpui/src/shell/tray_icon.rs` 在 `SM_CXSMICON` 尺寸实时栅格化 CPU 负载图标（trend/share/number/runner），tooltip 提供基础读数，右键默认打开 quick panel（CPU/内存/GPU/网络卡片、Top 进程与 Open/Pause/Settings/Exit）或切换为普通菜单。Awam v0.7 通过 AwAUI 0.2.19 `TrayIconProvider`（`Win32TrayIcon`：`Shell_NotifyIconW` + 原生 `NativeMenu`）实现：实时绘制青绿圆角底板 + 5 根 CPU 负载条（小尺寸 4 根，绿色正常 / 琥珀 ≥70% / 红色 ≥90%，暂停时灰化），tooltip 显示 CPU、内存、GPU、磁盘读写、网络收发，右键菜单展示同样的基础性能并提供显示主窗口、暂停/继续采样、设置、退出。
  - **简化差异（如实说明）**：AwAUI 0.2.19 的 `TrayIcon` 只暴露点击/双击事件与原生菜单，没有 hover card 或自绘 quick panel 窗口 API；因此本轮右键为“原生性能菜单”而非 Argus 的自绘 quick panel，也未实现 runner 猫动画与 hover 悬浮卡片。

### 2. 全量真实进程图标（后台 worker，缓存去重）

- 新增 `ProcessIcons` 后台图标 worker：低优先级后台线程初始化 `CoInitializeEx(STA)`，从有界工作队列按 `(PID, 创建时间)` 解析 `QueryFullProcessImageName` 路径，提取 `SHGetFileInfoW`（失败时 `SHDefExtractIconW`）图标到 32×32 DIB，再转 straight-alpha RGBA `ImageSource`；按路径缓存图像（大小写不敏感）、按 `(PID, 创建时间)` 缓存路径防止 PID 复用，路径缓存超过 4096 条自动收紧。
- 实时模式所有类别进程（应用、应用子进程、后台、系统可访问路径）都先尝试真实 exe 图标；演示数据、受保护进程（无路径/拒绝访问）与提取失败保留项目自绘语义矢量图标。图标在异步解析完成后由 `AwamStore` 合并为 110 ms 内的单次 `LayoutVersion` 刷新，不阻塞采样/UI 帧；真实图标按 23px/34px 完整槽位绘制。
- 实测 NativeAOT 实时窗口 `artifacts/desktop-live.png`：`dbx` 根/子进程、Microsoft Edge WebView2 子进程、EmEditor、node64 等所有可见行都显示真实 exe 图标（此前子进程与后台行均为通用蓝色窗口图标）。

### 3. 应用图标裁边（显示完整、小尺寸更清晰）

- 原 1254×1254 PNG 的圆角主体只占画布约 78%，透明留白使 16/22px 标题栏与任务栏图标偏小、看起来“显示不全”。v0.7 按 alpha 边界（136,142..1116,1106）裁出 1031×1031 方形（加约 2.5% 安全留白）后重建 `awam.ico`（16/24/32/48/64/128/256 共 7 尺寸，180,348 B）与 `awam-icon.png`（128×128，37,477 B）；窗口图标、自绘标题栏 22px 图标、关于页 56px Logo 与任务栏按钮图标均完整饱满。

### 4. 单实例限制（再次启动唤醒已有窗口）

- 新增 `SingleInstanceGuard`：`Local\Awam.SingleInstance.v1.mutex` 持有的第一个进程成为 owner；后续进程 `WaitOne(0)` 失败后向 `Local\Awam.SingleInstance.v1.activate` 发送 `Set()` 并立即以退出码 0 退出，不再创建第二个主窗口/托盘图标/采样器。
- 第一实例监听线程等待命名事件（启动期间到达的信号会保留），通过 `AwamStore.ShowMainWindow()` 经 `PlatformBackend.Dispatcher` 调用 `Window.BringToFront()`：还原最小化、重新显示隐藏窗口并激活到前台；若窗口尚未创建则挂起 pending，平台挂接后执行。此前未附加参数/语言等二次启动参数合并（仅唤醒已有实例）。
- 真实 AOT 实测：启动第一实例后最小化，再启动第二个 `Awam.exe --demo --no-history`；第二个 **约 122 ms 内退出（exit 0）**，系统中 `Awam` 进程数保持 **1**，第一实例窗口从最小化恢复且 `GetForegroundWindow()` 等于主窗口。

### 5. 任务栏托盘状态图标与右键基础性能菜单

- 新增 `TrayStatus` + `TrayIconRenderer`：通过 `PlatformBackend.GetService<TrayIconProvider>()` 创建托盘图标（真实桌面在 `Awam.App` 的 `ConfigureHost` 中由 `store.AttachPlatform(ctx.Platform)` 挂接；无头测试/预览不创建真实托盘）。
  - **动态图标**：按 `SM_CXSMICON/SM_CYSMICON`（16–64px，高 DPI 自适应）4× 超采样绘制深青绿圆角底板 + 绿色描边 + 5 根（<22px 为 4 根）CPU 负载柱，最近 5 个采样从右向左滚动；≥70% 变琥珀、≥90% 变红色，暂停时柱体灰化；只有量化视觉键变化时才重绘/更新 HICON，tooltip/menu 仍随每帧数据更新。
  - **Tooltip**：`Awam · CPU x% · 内存 x% · GPU x% · 磁盘 ↓… ↑… · 网络 ↓… ↑…`（暂停时加“（已暂停）”；无样本时显示等待/暂停提示），三语本地化。
  - **右键原生菜单**：第一项 **显示主窗口**，分隔线后是只读基础性能 4 行（CPU/GPU、内存使用/总量、磁盘读/写、网络↓/↑），随后 **暂停采样/继续采样**、**设置...**、分隔线、**退出 Awam**。左键/双击托盘图标同样恢复并前置主窗口；设置会跳转设置页并显示窗口；退出会调用应用生命周期关闭并移除托盘图标。语言切换即时刷新 tooltip 与菜单文字。
- 该菜单在无头测试中用 `HeadlessTrayIconProvider` 验证：图标非空且随新快照变化、tooltip/菜单数值更新、暂停/继续、显示窗口请求计数、设置跳转、退出/销毁清理，以及 English 下 `Show main window / Settings... / Exit Awam` 即时切换。

### v0.7.0 验证结果

| 项目 | 结果 |
| --- | --- |
| 自动化测试 | **88 / 88 通过**（Release 与 Debug；新增 `TrayAndInstanceTests` 4 项：单实例信号/释放、托盘状态与菜单动作、图标渲染像素、后台 worker 解析非 Application 进程真实图标；`LocalizationTests` 增加托盘三语断言） |
| 静态词条检查 | 源码使用 key 639 个，词典 789 条，缺失 **0**；English/Korean 全页面、更新弹窗与托盘 tooltip/菜单 `MissingKeys` 为空 |
| `scripts/verify.ps1` | 退出码 0；Release 构建 0 警告 0 错误；性能门禁 PASSED（本次验证 PDH **2.34 ms / 0 B 每样本**；原生 **13.13 ms / 112.6 B 每进程**，573 进程；均低于 12 ms / 60 ms 上限，分配与采样降频逻辑未变，耗时受共享主机负载波动）；**23 张**无头截图全部 `warnings=0, errors=0` |
| 真实单实例 | NativeAOT 双启动实测：第二实例 122 ms 退出、进程数 1、最小化主窗口恢复并成为前台窗口 |
| 真实进程图标 | NativeAOT 实时窗口截图 `artifacts/desktop-live.png` 显示所有可见应用/子进程/后台行真实 exe 图标 |
| 托盘验证 | HeadlessTrayIcon 覆盖动态图标、tooltip 基础性能、右键菜单动作与三语刷新；AOT 实测 `Shell_NotifyIcon` 托盘挂接不崩溃（图标位于系统托盘溢出区/通知区，可由用户拖出固定） |
| NativeAOT | `artifacts/publish-aot/Awam.exe` **13,891,584 字节（约 13.2 MiB）**，文件版本 **0.7.0.0**，win-x64 单文件（较 v0.6.0 +138,240 B，主要来自裁边后 256px 图标资源与图标/tray/单实例 worker 代码） |

---

## v0.6.0 更新（应用图标 · 真实进程图标 · 可拖拽列 · 仓库与更新中心 · 性能/AOT 裁剪）

### 1. 青绿脉冲应用图标与真实进程图标

- **应用图标**：使用提供的青绿脉冲监控 PNG 生成 `src/Awam.App/Assets/awam.ico`（16/24/32/48/64/128/256 多尺寸，129,203 B）与 `src/Awam.App/Assets/awam-icon.png`（128×128，26,340 B）；csproj 设置 `ApplicationIcon` 并把 PNG 嵌入为托管资源。NativeAOT 窗口 `WindowOptions.Icon`、自绘标题栏品牌图标与关于页 56px Logo 均改用该图标。
- **真实进程图标**：进程表与详情面板不再显示文件名首字母/字母徽章。实时模式下应用行通过 `SHGetFileInfoW` + `DrawIconEx` 把 exe 图标绘制到 32×32 DIB 并转成位图，按 `(PID, 创建时间)` 缓存路径、按路径缓存图像（防止 PID 复用后串图标，同时避免每帧查壳）；演示、后台、系统进程与提取失败时回退到按进程类型映射的自绘矢量图标（浏览器/文件夹/终端/聊天/音乐/游戏/画图/记事本/服务等），不出现字母或文件名首字。
- 行内图标 23px、详情头部 34px，与 32px 固定行高对齐；无外部图标资源依赖。

### 2. 列可自由拖拽换位与调宽

- 新增不可变 `ProcessTableLayout`：9 列（名称、PID、CPU、内存、磁盘读取、磁盘写入、GPU、线程、优先级）可任意顺序与像素宽度；默认宽度重新调校为 226/56/64/84/86/86/56/62/76 + 3px 间距，在 1260×700 默认逻辑窗口与 1360×820 紧凑窗口下都能完整显示全部 9 列。
- **拖拽换位**：按住表头左右拖动，按列平均宽度换算目标索引并实时重排表头与所有行；**拖拽调宽**：每个表头右侧 6px `th-resizer` 手柄拖动调宽（名称 150–520px，其余 46–280px）。名称列默认用 `minmax(w,1fr)` 吸收宽屏余量；一旦用户拖动名称列手柄即切换为精确像素宽度（尾部 `1fr` 占位），因此名称列也可真正缩窄/加宽。
- 拖动排序后会抑制紧随其后的表头点击排序，普通点击表头仍正常切换排序方向；`ResetUiDefaults` 恢复默认列序与宽度。新增真实指针 UI 测试覆盖拖拽换位、内存列调宽、名称列调窄、拖动后点击仍排序与 9 单元格完整性。

### 3. 顶部仓库入口与软件更新中心

- 自绘标题栏右侧新增两个小图标入口：**GitHub 仓库**（`open-repo`，通过 `Root.Launcher` 用默认浏览器打开 <https://github.com/mrsealhh/awam>）与**软件更新中心**（`open-updates`，有可用更新时高亮）。
- 更新中心弹窗包含：当前版本与仓库、状态/错误提示、可滚动更新日志、检查更新、打开发布页面、下载 `Awam.exe`（实时百分比进度）、应用更新并重启、关闭按钮；以及两个开关：
  - **默认自动更新**（默认开启）：启动时自动检查更新，并在后台下载可用更新包到本机更新目录；
  - **允许后续更新**（默认开启）：检查更新时同时考虑预发布版本与后续主版本；关闭后只选择稳定版本。
- **偏好持久化**：`UserPreferences` 把语言、浅色/深色、上述两个更新开关保存到 `%LocalAppData%\Awam\preferences.txt`；`--lang` 启动参数与设置页切换也会写回偏好，下次启动恢复。无头测试/预览不会加载或写入该文件。
- **联网实现**：`UpdateService`（Awam.Core）调用 GitHub Releases API（自动跟随重定向、使用系统自动代理），用内置 `MiniJsonReader` 解析发布 JSON 与 `Awam.exe` 资产；下载走 WinHTTP 流式读取并报告进度。已在本机真实联网验证：成功获取 `v0.5.0` 发布信息并完整下载 13,602,304 B 的 `Awam.exe` 到临时目录。
- **应用更新**：更新包保存到 `%LocalAppData%\Awam\updates\Awam-<tag>.exe`；程序目录可写时通过隐藏 PowerShell 助手等待当前进程退出后替换并带当前语言重启；目录不可写时明确提示打开发布页面手动替换。

### 4. 性能优化、依赖清理与 AOT 体积裁剪

- **采样降频**：GPU 通配 PDH 查询从每 2 个采样点一次降到**每 4 个采样点一次**；可见窗口枚举（`EnumWindows`）从每帧一次降到**每 2 个采样点一次**，两次之间沿用上一次结果；高频 PDH 核心/磁盘/网络计数器仍每 tick 采集。
- **实测（`Awam.Bench profile`，本机 Release，波动范围）**：PDH 1/4 GPU 采样 **2.60–2.91 ms/样本**（v0.5.0 门禁 3.11 ms，约 −6~16%），分配 **0 B/样本**；原生整帧 **10.59–12.48 ms/样本**（v0.5.0 11.94 ms；最终 verify 门禁 11.43 ms，受共享主机负载影响），分配维持 **112.6 B/进程**（约 63 KB/帧，561–564 进程）。分段显示瓶颈已集中在 `NtQuerySystemInformation`（约 7.1–8.6 ms），GPU 重查询约 3.2–3.7 ms 但每 4 tick 才执行一次。
- **依赖清理**：移除 `AwAUI` 元包引用，仅显式引用实际使用的四个包：`AwAUI.UI`、`AwAUI.Themes.Fluent`、`AwAUI.Desktop.Windows`、`AwAUI.Icons.Lucide`（均 0.2.16）；开启 `PublishTrimmed`、`InvariantGlobalization`、`EventSourceSupport=false`、`MetadataUpdaterSupport=false`、`EnableUnsafeUTF7Encoding=false`。
- **避免引入重型 BCL**：更新功能初版使用 `HttpClient` + `System.Text.Json` 时 AOT 体积一度增至 16,042,496 B；改为 WinHTTP + 内置轻量 JSON 解析器后降到 13.8 MB 级。最终 AOT 产物 `artifacts/publish-aot/Awam.exe` 为 **13,753,344 字节（约 13.1 MiB）**，相对 v0.5.0 的 13,602,304 B 仅增加 **151,040 B（+1.11%）**；而新增 ICO+PNG 图标资源合计 155,543 B，说明代码/依赖经裁剪后净减约 4.5 KB。

### v0.6.0 验证结果

| 项目 | 结果 |
| --- | --- |
| 自动化测试 | **84 / 84 通过**（Release 与 Debug；新增 `UpdatesTests` 4 项 + 列拖拽/名称缩窄/更新弹窗/仓库更新图标/三语更新弹窗断言等） |
| 静态词条检查 | 使用 key 622 个，词典 770 条，缺失 0；English / Korean 全部页面+更新弹窗 `Localizer.MissingKeys` 为空 |
| `scripts/verify.ps1` | 退出码 0；Release 构建 0 警告 0 错误；性能门禁 PASSED（最终一次：PDH **2.64 ms / 0 B 每样本**；原生 **11.43 ms / 112.6 B 每进程**，563 进程；此前多次运行 2.61–2.91 ms / 10.59–12.48 ms）；**23 张**无头截图全部 `warnings=0, errors=0` |
| 真实桌面验证 | NativeAOT `Awam.exe --demo --no-history` 默认窗口 1575×875 物理像素（1260×700 逻辑，125% 缩放）裁剪截图 `artifacts/desktop-demo.png`；标题栏/关于页显示新图标，9 列完整显示，顶部仓库/更新/刷新按钮可见 |
| 真实更新联网验证 | GitHub Releases API 返回 `v0.5.0` 及 `Awam.exe`（13,602,304 B），WinHTTP 跟随跳转完整下载成功 |
| NativeAOT | `artifacts/publish-aot/Awam.exe` **13,753,344 字节**，文件版本 **0.6.0.0**，win-x64 单文件 |

---

## v0.5.0 更新（国际化：简体中文 / English / 한국어）

- **三语界面**：新增 `Localizer`（Awam.Core）与响应式 `Loc`（Awam.App），支持 **简体中文（默认）、English、한국어**，覆盖全部页面（进程、性能、服务、启动项、连接、历史、文件、设置、关于）、自绘标题栏、右键菜单、确认对话框、Toast 通知、工具提示、服务/连接状态、进程目录名称与描述、诊断/导出对话框等。
- **即时切换**：设置 → **语言与区域 / Language & Region / 언어 및 지역** 提供 `简体中文 / English / 한국어` 三个按钮；点击后通过 AwAUI `State<T>` 立即重绘整个界面，无需重启，不改变采样与系统设置；`ResetUiDefaults` 会恢复到简体中文。
- **CLI 参数**：`--lang zh|en|ko`（也接受 `zh-CN` / `en-US` / `ko-KR`）可在启动时指定界面语言；无头预览工具同样支持 `--lang`，用于生成三语截图。
- **可扩展语言包**：采用“中文源文本作为 key + 单表多语言列”的轻量 AOT 友好方案，不依赖卫星资源程序集或运行时反射；后续增加语言只需：
  1. 在 `AppLanguage` 枚举追加一种语言；
  2. 在 `Localization.cs` 中为 `Add(zh, en, ko)` 增加一列；
  3. 在 `Localization.Strings.cs` 按同样格式补齐该语言列。
  缺少词条会自动回退到中文源文本，不会崩溃或显示 key。
- **进程目录本地化**：`ProcessCatalog` 在语言切换时清理缓存并重新生成友好名称与描述（如 `Windows 资源管理器` → `Windows Explorer` → `Windows 파일 탐색기`、`记事本` → `Notepad` → `메모장`）；品牌名如 Chrome / Edge / VS Code 保持原样。
- **核心格式本地化**：优先级名称、运行时长、启动时间未知占位、网络速率未知、服务状态/启动类型、连接 TCP 状态与各类错误提示均接入 `Localizer`。
- **Pixel 宽度适配**：进程表固定列宽为英文/韩文表头加宽（PID / CPU / Memory / Disk read / Disk write / GPU / Threads / Priority），并保留 1600×1000、1360×820 截图验证。

### v0.5.0 验证结果

| 项目 | 结果 |
| --- | --- |
| 自动化测试 | **77 / 77 通过**（Release 与 Debug；新增 `LocalizationTests` 2 项 + 设置页语言切换真实指针测试 1 项） |
| 多语言渲染 | 9 个页面在 English 与 Korean 下均经无头渲染，`Localizer.MissingKeys` 为空；真实右键菜单与泄漏详情亦无缺词条 |
| `scripts/verify.ps1` | 退出码 0；Release 构建 0 警告 0 错误；性能门禁 PASSED（PDH 3.11 ms / 0 B 每样本；原生 11.94 ms / 112.7 B 每进程，585 进程）；22 张无头截图全部 `warnings=0, errors=0` |
| 截图 | 新增 `artifacts/processes-en.png`、`processes-ko.png`、`settings-ko.png`；原有中文截图重新生成 |
| NativeAOT | 重新发布为 0.5.0.0（win-x64，`artifacts/publish-aot/Awam.exe`，13,602,304 字节 ≈ 13.0 MiB） |

---

## v0.4.0 更新（内存口径、右键菜单、默认浅色自绘窗口）

这一版针对实际使用反馈修正了内存展示误区，补齐进程/应用右键交互，并把主窗口改为默认浅色、无系统边框的自绘窗口与图标化按钮。

### 1. 内存显示口径（明确区分三种指标）

| 指标 | 采集来源 | 展示位置与用途 |
| --- | --- | --- |
| **专用工作集（Private Working Set）** | `SYSTEM_PROCESS_INFORMATION.WorkingSetPrivateSize`（x64 偏移 8） | 进程表的**内存列**、应用父行/分类分组汇总、概览与历史占比。它是进程独占且驻留物理内存的部分，可跨进程/子树相加而不会重复计算共享页；悬停内存单元格可看到三项数值与合计说明。 |
| **提交内存（Private Commit）** | `PrivatePageCount / PagefileUsage`（x64 偏移 200） | 进程详情明确标注为“提交内存（Private Commit）”，包含已换页到磁盘的私有提交；悬停内存单元格、右键菜单标题、应用“应用整体”合计、复制详细信息与诊断报告都包含该值。 |
| **完整工作集（Full Working Set）** | `WorkingSetSize`（x64 偏移 144） | 仅在详情和悬停说明中作为辅助口径（含共享页），不再作为可排序/可求和的进程内存列，避免把共享页重复累加成“内存”。 |

- **应用父行汇总并按真实应用大小排序**：按应用视图中，顶层应用行显示其自身及全部后代的 CPU / GPU / 专用工作集 / 提交内存 / 磁盘 / 线程 / 句柄合计，附 `N 个进程` 标识；按内存、CPU、磁盘、GPU、线程列排序时使用应用汇总值，而非根进程单个数值。父行可点击箭头或右键折叠/展开；折叠后仍保留汇总值与子进程数量。
- **详情面板一致**：选中应用父行时，右侧除了根进程信息，还新增“应用整体（N 个进程）”区块，给出专用工作集、提交内存、完整工作集、CPU/GPU、磁盘、线程/句柄合计；说明“应用内存按子进程专用工作集合计，不重复计入共享页”。
- **演示数据同样区分三项**：演示采样器生成 `专用工作集 < 提交内存 < 完整工作集` 的确定性数值，便于验证口径与汇总。

### 2. 疑似资源泄漏提示

- 新增 `LeakTracker`（每 30 秒记录一次，保留最近 60 分钟）：至少观察 **10 分钟**后，把窗口按时间五等分，要求每段最低值（floor）不下降、总抬升达到绝对阈值且不少于起始值的一半、线性趋势解释度 r² ≥ 80%，才判定为疑似泄漏；一次性缓存增长或单步跳变不会被误报。
- 检测两类：**提交内存持续增长**（最小增长 64 MB 且 ≥ 起始 floor 的 50%）与**句柄泄漏**（≥ 1,000 且满足 growth 条件，或 ≥ 100,000 立即提示；System 除外）。
- 行内名称后显示琥珀色“疑似内存泄漏 / 句柄泄漏”标签；表头工具条显示“疑似泄漏 N”；详情顶部给出依据与处理建议；诊断导出包含泄漏列表。
- **演示模式说明**：演示数据源会为 Microsoft Teams 生成一条明确标注为“演示数据模拟”的泄漏示例，便于立即看到标签、详情与截图；切换实时数据后清空演示示例并只使用真实 10 分钟以上观察结果。

### 3. 进程/应用右键菜单

- 在进程行、应用父行或分类分组行上右键打开自绘 Portal 菜单（定位到指针处，自动避开窗口边缘；点击外部或 Esc 关闭）：
  - **进程/应用行**：结束任务、结束进程树（单进程）、结束应用全部 N 个进程（多进程应用，确认框只出现一次）、设置优先级子菜单（高 / 高于正常 / 正常 / 低于正常 / 低）、开启/关闭效率模式、复制名称 / PID / 进程路径 / 详细信息、打开文件位置。
  - **应用父行 / 分类分组**：折叠/展开子进程或分组，随后是上述可用操作（分类分组只有折叠/展开）。
  - 复制走 AwAUI 平台 `Clipboard`，复制失败会给出通知；打开文件位置使用 `explorer.exe /select`。
- 尚未复刻的右键项：表头列菜单/选择列对话框、多选批量操作、进程“窗口”子菜单（置前/最小化/最大化/关闭）、暂停与恢复进程、I/O 与内存优先级、创建转储/调试、添加规则/观察进程；这些列入后续方向。

### 4. 默认浅色主题、自绘窗口与图标

- 默认主题改为**浅色**（`ResetUiDefaults` 同样恢复浅色；深色主题仍可一键切换并用于图表配色）。
- 主窗口改用 `WindowDecorations.None` **无系统边框**：自绘标题栏（品牌、状态胶囊、拖动区、最小化/最大化或还原/关闭按钮），窗口四边与四角提供自绘 resize 边缘，调用 AwAUI `IWindowChrome.BeginDragMove / ToggleMaximize / Minimize` 与 `BeginDragResize`。已在本机实测标题栏拖动、最大化/还原（贴合工作区）与关闭按钮。默认逻辑窗口 1260×700，适配 1366×768 及更高分辨率/DPI 缩放。
- 引入 `AwAUI.Icons.Lucide` 0.2.16 并补充少量项目内 Lucide 风格 SVG：顶部刷新/暂停/继续/主题/设置按钮改为图标按钮（含 tooltip 与 aria-label）；导航、视图切换、表头排序、分组/应用折叠箭头、详情操作、设置/历史/诊断按钮与右键菜单使用图标；主要文字操作（结束任务、导出等）保留图标 + 文字。

### v0.4.0 验证结果

| 项目 | 结果 |
| --- | --- |
| `scripts/verify.ps1` | 退出码 **0**；Release 构建 **0 警告 0 错误**；**74 / 74** 测试通过（Debug/Release）；性能门禁 **PASSED**；**19** 张无头截图全部 `warnings=0, errors=0` |
| 新增测试 | 12 项：`LeakTracker` 3 项、演示内存/模拟泄漏 2 项、应用父行聚合/排序/折叠/内存口径 3 项、真实右键菜单/标题栏/默认主题 UI 交互 4 项 |
| 性能门禁（最新） | PDH **2.87 ms / 0 B 样本**；原生 **12.08 ms / 112.6 B 每进程**，554 进程（预算 60 ms / 200 B） |
| NativeAOT | `artifacts/publish-aot/Awam.exe` **13,450,752 字节（约 12.8 MiB）**，版本 0.4.0.0 |
| AOT 启动（3 次，`--demo`） | 719 / 449 / 432 ms，中位数 **449 ms**（窗口句柄出现） |
| 真实桌面验证 | 自绘窗口在 2560×1440 桌面居中显示；标题栏拖动 Δ(-120,-60) 生效；最大化贴合工作区 (0,50)-(2560,1440)；关闭按钮退出进程；截图 `artifacts/desktop-demo.png` |

---

## v0.3.0 稳定对照版更新（P1–P2 落地）

这一版把此前路线图中的 **P1（功能复刻深化）** 与 **P2（工程/测试）** 里不依赖内核驱动的项目落成可验证实现，冻结为后续对比的稳定基线。

### P1 · 功能

| 功能 | 实现 |
| --- | --- |
| **历史磁盘持久化（30 天）** | 新增 `HistoryJournal`：真实样本按 UTC 日分片写入 `%LocalAppData%\Awam\history\history-yyyyMMdd.bin`，8 字节魔数 `AWAMH1\0\0` + 36 字节/样本小端记录（Int64 时间戳 + 7 个 float：CPU/内存/磁盘/网络/GPU/网络收/网络发）。默认每 15 个样本批量 flush（约 15 秒），切换数据源/退出时强制 flush；启动时按文件顺序加载保留期样本，自动清理过期分片并容忍崩溃造成的尾部截断记录。演示快照永不写入磁盘。可用 `--no-history` 完全关闭。 |
| **历史 CSV 导出** | 历史页工具栏新增“导出 CSV”：对当前时间范围/指标粒度的 320 桶降采样结果调用 `HistoryCsv.Build(frame)`，通过 `StorageProvider.SaveFileAsync` 让用户选择保存位置（UTF-8 BOM，UTC ISO 时间 + unix_ms + 5 项指标 + 网络收/发）。 |
| **诊断信息导出** | 设置 → 采样与性能新增“导出诊断信息”：生成纯文本报告（版本、数据源、主题、采样间隔、硬件、上一帧所有指标、原生采样 `SampleProfile` 分段、历史缓冲/磁盘日志状态与错误），同样通过原生保存对话框手动保存。 |
| **EcoQoS 效率模式** | 进程详情新增“开启/关闭效率模式”按钮，原生调用 `GetProcessInformation / SetProcessInformation(ProcessPowerThrottling)`；继续沿用 PID ≤ 4 与当前进程保护。Windows 11 22H2+ 可用；Windows 10 等不支持的系统返回明确提示并禁用按钮，不崩溃。 |
| **历史/设置状态文案同步** | 历史页、设置页根据实时/演示数据源动态显示“磁盘日志已启用 / 演示历史不写入 / --no-history”及日志错误；隐私说明同步改为“实时历史本地落盘、可关闭、无上传”。 |

### P2 · 工程与测试

| 项目 | 实现 |
| --- | --- |
| **真实指针/键盘事件级无头 UI 测试** | 新增 `UiInteractionTests`（5 个用例），通过 `SingleViewApplicationLifetime.Host.Root.RootElement` 查找真实元素，用 `HeadlessWindow.SendPointer` / `SendText` / `TypeKey` 驱动：点击 CPU 表头切换排序、点击应用分组折叠/展开、切换列表视图；点击搜索框输入 `edge` 过滤并点击“清除”恢复；点击进程行显示详情、点击“结束任务”打开 Portal 模态框并取消/确认；`Ctrl+2` / `Ctrl+Tab` / `Ctrl+Shift+Tab` / `Ctrl+F` 输入 / `Ctrl+L` 主题切换；导航点击 + 历史页时间范围与指标切换。 |
| **分配预算回归门禁** | 单测新增 `PdhSample_AllocationBudget_IsNearZeroAfterWarmup`（≤ 512 B/样本，实测 0 B）与 `NativeSampler_AllocationPerProcess_IsUnderStableBaselineBudget`（≤ 200 B/进程，实测约 105 B/进程；未优化基线约 350 B/进程）。新增 `scripts/perf-gate.ps1`，解析 `Awam.Bench profile` 并在超出预算时以非零退出码失败（分配为主门禁，耗时为宽松上限以适配 CI 波动）。 |
| **一键验证脚本** | `scripts/verify.ps1` 顺序执行 Release 构建 → Release 测试 → 性能门禁 → 17 张无头截图渲染；支持 `-SkipBench` / `-SkipPreview`。`scripts/render-screenshots.ps1` 与 `scripts/perf-gate.ps1` 可单独运行。 |
| **GitHub Actions CI** | `.github/workflows/ci.yml`：`windows-latest` 上 setup-dotnet 10 → Release 构建 → Release 测试 → 分配预算门禁 → 确定性截图渲染并上传 artifact；独立 `native-aot` job 发布 `win-x64` `Awam.exe` 并上传 artifact。 |
| **稳定对照基线** | 版本号提升到 **v0.3.0**；最终验证结果：**62 / 62 测试通过**（含 12 个渲染 Smoke + 5 个真实事件交互测试）、Release 构建 **0 警告 0 错误**、性能门禁 **PASSED**、17 张截图 **0 警告 0 错误**。 |

### v0.3.0 最终实测（本机 Release / NativeAOT）

| 项目 | 结果 |
| --- | --- |
| `scripts/verify.ps1` | 退出码 0，构建/测试/门禁/截图全部通过（完整日志：`artifacts/verify-output.txt`） |
| 性能门禁 | PDH 2.95–3.17 ms / **0 B/样本**（预算 12 ms / 512 B）；原生采样 11.85–12.11 ms / **104.6 B/进程**，555–556 进程（预算 60 ms / 200 B） |
| NativeAOT | `Awam.exe` 13,225,984 字节（约 **12.6 MiB**） |
| 窗口句柄出现时间（3 次，`--demo`） | NativeAOT：653 / 436 / 422 ms，**中位数 436 ms**；JIT Release：1185 / 1210 / 1061 ms，中位数 1185 ms |
| 稳态 CPU（AOT `--demo`，4 秒稳定后测 5 秒） | 62 ms / 5 秒 ≈ **1.2% 单核**；工作集 95.9→100.2 MB |
| 稳态 CPU（AOT 实时，4 秒稳定后测 5 秒） | 156 ms / 5 秒 ≈ **3.1% 单核**；工作集 123.1→125.4 MB |
| 真实历史持久化端到端 | 实时运行 19 秒后生成 `history-20261215.bin`，大小 548 字节 = 8 字节头 + **15 条 × 36 字节**记录；重启加载路径由 `Journal_Load_IsInvokedByStoreForLiveEngine_AndNotForDemoEngine` 测试覆盖 |
| 真实桌面截图 | `artifacts/desktop-demo.png`（2560×1399，2560×1440 屏幕、150% 缩放，NativeAOT 最大化窗口） |

> 说明：v0.3.0 的桌面 CPU 数据来自最终 AOT 版实测，存在正常波动；严格对照仍以固定探针 `bench-profile-before.txt` / `bench-profile-after.txt` 与 `bench-profile-gate.txt` 为准。测试总数由 49 增至 **62**（新增 Journal 3、CSV 2、诊断 1、预算 2、真实 UI 交互 5）。

---

## 相对上一版的更新（v0.2.0）

### 1. 更名与开源合规

- 产品名由 “Argus AwAUI” 改为 **Awam（Awa Task Manager）**；品牌名、窗口标题、页脚、关于页、程序集与命名空间全部统一为 `Awam.*`，NativeAOT 产物为 `Awam.exe`。
- 新增 **MIT `LICENSE`**；README 与“关于”页显著说明 Awam 是 Argus 的独立复刻验证项目，并给出原始 Argus 仓库链接与非官方声明。
- 移除未使用的 `AwAUI.Icons.Lucide` 包引用；无外部图片/图标资源依赖，截图均由本项目代码生成（v0.4.0 因图标按钮重新引入 `AwAUI.Icons.Lucide` 0.2.16）。

### 2. 逐进程 GPU 利用率（功能进一步复刻）

- Windows 原生采样器从 PDH `GPU Engine(*)\Utilization Percentage` 的实例名中解析 `pid_<PID>_..._engtype_<type>`，按 **(PID, 引擎类型)** 求和，再对每个 PID 取各引擎类型的最大值并限幅到 100%，与设备总 GPU 的统计口径一致。
- 进程表新增 **GPU 列**（9 列：名称、PID、CPU、内存、磁盘读取、磁盘写入、GPU、线程、优先级），支持点击 GPU 表头排序；应用/后台/系统分组行显示组内 GPU 合计；进程详情面板新增 GPU 利用率。
- 演示采样器同步生成按进程分配的 GPU 负载（Edge、Chrome、VS Code、Teams、DWM 等），无头截图与桌面 `--demo` 中均可直接验证列渲染、排序和分组汇总。

### 3. 键盘快捷键（操作体验复刻）

在 Awam 窗口获得焦点时生效（不注册系统级全局热键）：

| 快捷键 | 动作 |
| --- | --- |
| `Ctrl+F` | 聚焦顶部搜索框（通过 `Ref<Element>` 调用 `Input` 元素 `Focus()`） |
| `Ctrl+1 … Ctrl+9` | 切换到第 1–9 个页面（进程 / 性能 / 服务 / 启动 / 连接 / 历史 / 文件 / 设置 / 关于） |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | 下一个 / 上一个页面（循环） |
| `F5` | 立即采样一次 |
| `Ctrl+P` | 暂停 / 恢复采样 |
| `Ctrl+L` | 切换深色 / 浅色主题 |

实现方式：根 `Div` 设置 `TabIndex=0` 并在 `OnMount` 中 `Focus()`；按键从焦点控件冒泡到根组件 `OnKeyDown`，统一交给 `AwamStore.HandleShortcut(KeyEvent)` 处理并 `PreventDefault()`。设置页新增“键盘快捷键”说明卡片。

### 4. 性能优化（含优化前后实测对比）

完整分析与后续路线见独立报告：`C:\Users\Administrator\Desktop\AICoding\awa-wtm\Awam-Awa-Task-Manager-Argus复刻验证-性能优化与功能报告.md`；原始对比数据保存在：

- 优化前：`artifacts/bench-profile-before.txt`
- 优化后：`artifacts/bench-profile-after.txt`
- 核心微基准：`artifacts/bench-core.txt`
- 真实采样探针：`artifacts/bench-live.txt`

---

## 性能提升方案与实际效果

### 4.1 瓶颈定位（优化前）

用 `Awam.Bench profile` 在同一台 Windows 机器（Intel Core i5-13400 10C/16T，31.7 GiB，.NET 10.0.16，共享且负载较高）上测得的基线：

| 指标（优化前） | 实测值 |
| --- | --- |
| PDH 单次采样（统一查询：磁盘 + 网络 + 缓存 + GPU） | **3.82 ms/样本**，**965 B/样本** 分配 |
| 原生采样器整帧 `Sample()`（5 次平均，含 NtQuerySystemInformation、每核 CPU、PDH、进程解析） | **12.99 ms/样本**，**191,841 B/样本** 分配 |
| 其中分段耗时（最后一次） | NtQuery 4.95 ms、PDH 3.23 ms、进程解析循环 0.16 ms、窗口枚举 0.23 ms |

**定位到三个可优化点**

1. **进程清单每帧堆分配过高（~192 KB/样本）**：`List<ProcessInfo>` 从 384 扩容到 768、`ToArray()` 再复制一次（大数组 LOH 分配），每个进程每帧都 `new string` 进程名并做一次 `ProcessCatalog.Get` 字典查找；每秒一次会产生持续的 GC 压力和间歇性卡顿。
2. **PDH GPU 通配查询最重且不需要 1 秒更新**：`GPU Engine(*)` 含 500+ 实例，统一查询每秒执行一次；同时实例名 `Marshal.PtrToStringUni` 对活跃实例分配字符串。
3. **功能扩展（逐进程 GPU）不能靠增加采样开销实现**：必须在同一份 GPU 数据上顺便解析 PID 与引擎类型，且不引入逐实例字符串分配。

### 4.2 实施的三项优化

| 优化 | 做法 | 预期收益 |
| --- | --- | --- |
| **A. PDH 查询拆分 + GPU 查询降频** | `PdhTelemetry` 拆成 `_coreQuery`（磁盘读/写/空闲、网络收/发、缓存）与 `_gpuQuery`（GPU Engine + GPU Adapter Memory）两个预热查询。`WindowsSystemSampler` 每个采样点都采集核心查询；GPU 查询 **v0.6.0 起改为按 `(_sequence & 3) == 0` 每 4 个采样点执行一次**（默认 1 秒采样时 GPU 每 4 秒更新一次；中间 tick 复用上一次 GPU 值，窗口枚举则每 2 tick 刷新一次）。 | 每次 GPU 重查询成本只在 1/4 tick 支付 |
| **B. PDH 名称零字符串解析** | 网络实例过滤与 GPU 实例解析改为直接扫描原生 UTF-16 `char*`：`ReadOnlySpan<char>` 子串忽略大小写匹配；GPU 引擎类型映射到 8 个固定槽位；字典键改为 `ulong ((uint)pid << 32) | slot`，只复用 `Dictionary` 桶，不分配字符串。 | PDH/样本分配趋近 0 B；降低 GC 压力 |
| **C. 原生进程解析：名称/元数据复用 + scratch 数组** | `PrevProcess` 增加 `Name` 与 `Meta`；PID 与创建时间均未变的进程直接复用上一帧字符串与 `ProcessMetadata`；用 1024 容量的 `ProcessInfo[]` scratch 数组顺序写入，结束时只做一次精确大小的 `new ProcessInfo[count]` + `Array.Copy`，移除 `List` 扩容与 `ToArray()` 中间数组。 | 稳态每帧只保留一个进程数组分配；元数据查找从每进程一次降为仅新进程一次 |

同时，逐进程 GPU 的数据在优化 B 的同一遍扫描中产出，不再额外遍历 PDH 数组。

### 4.3 优化前后实测对比（同一探针、同一机器、直接运行 Release 产物）

数据来源：`artifacts/bench-profile-before.txt` 与 `artifacts/bench-profile-after.txt`。

| 指标 | 优化前 | 优化后 | 变化 |
| --- | --- | --- | --- |
| PDH 采样耗时（GPU 每 tick / 交替） | 3.82 ms/样本 | **2.76 ms/样本**（交替）；core-only 2.47 ms，GPU-heavy 3.13 ms | **−27.7%**（交替口径） |
| PDH 采样分配 | 965 B/样本 | **0 B/样本** | **−100%** |
| 原生采样器整帧耗时（5 次平均） | 12.99 ms/样本 | **10.75 ms/样本** | **−17.2%** |
| 原生采样器整帧分配 | 191,841 B/样本 | **56,696 B/样本** | **−70.4%** |
| 原生采样最后分段（PDH / 进程解析） | 3.23 ms / 5.37 ms | 3.77 ms / 6.26 ms（分段随系统负载波动） | 波动 |
| 逐进程 GPU 数据 | 无 | v0.6.0 起每 4 秒随 GPU 查询更新，0 额外遍历、0 字符串分配 | 新增功能 |

**如何解读这组数据（诚实说明）**

- **分配量是确定性的**：无论系统忙闲，优化后每帧少分配约 **135 KB**（约 −70%）。按 1 Hz 计算，从约 **11.2 MB/分钟** 降到 **3.3 MB/分钟**，稳态只保留一个 `ProcessInfo[]` 快照及很小的对象；这对高频运行的任务管理器是最可复现的收益。
- **耗时受共享环境影响明显**：本机 NtQuery 本身在 5–40 ms 间波动，PDH 采集也有 ±1 ms 抖动。多次优化后探针的 PDH 交替值在 **2.76–2.87 ms**、整帧在 **10.75–11.31 ms**；基线为 3.82 ms / 12.99 ms。方向一致，但报告按保存的原始文件给出，不夸大为数量级提升。
- **更大的桌面端实际收益来自 NativeAOT + 更轻的稳态分配 + 更合理的默认窗口**：

| 桌面实测（v0.3 时同一台机器，Awam NativeAOT `Awam.exe`；体积/截图已更新到 v0.7.0） | 结果 |
| --- | --- |
| 首次出现窗口句柄时间（3 次，`--demo`） | **中位数 436 ms**（首次冷启动 653 ms；JIT Release 同机中位数 1185 ms） |
| AOT 可执行文件（当前 v0.7.0） | `artifacts/publish-aot/Awam.exe`，**约 13.2 MiB**（13,891,584 字节） |
| 稳态 CPU（演示数据源，5 秒窗口） | **约 1.2% 单核**（62 ms CPU 时间 / 5 秒）；工作集 95.9→100.2 MB |
| 稳态 CPU（实时数据源，5 秒窗口） | **约 3.1% 单核**（156 ms CPU 时间 / 5 秒）；工作集 123.1→125.4 MB |
| 真实桌面截图（当前 v0.7.0） | `artifacts/desktop-demo.png`（AOT 演示默认窗口）与 `artifacts/desktop-live.png`（实时窗口，全部可见行真实 exe 图标）；均为 1260×700 逻辑窗口、125% 缩放 1575×875 物理像素裁剪 |

> 上一版（v0.1.0）桌面稳态是用 Debug 构建、不同窗口尺寸测得的（演示约 6.2% 单核 / 实时约 22.2% 单核），与最终 AOT 数据不是严格同条件对照，因此仅作趋势参考；严格的性能前后对照以上表“同一探针 Release 前后”的数字为准。

### 4.4 核心微基准（最终代码，`artifacts/bench-core.txt`）

| 项目 | 实测结果 |
| --- | --- |
| `HistoryStore.AppendMany` 100,000 样本 | 约 5.1 ms（约 50.6 ns/样本，分块值类型写入；不同轮次约 16–51 ns） |
| `HistoryStore.Query`（60 秒窗口、240 桶） | 约 8.6 µs/次（约 7–9 µs） |
| `HistoryStore.Query`（24 小时窗口、320 桶、86,400 范围样本） | 约 1.69 ms/次（约 1.1–1.7 ms） |
| `ProcessViewLogic` 640 进程列表按 CPU 排序 | 约 0.18 ms/次 |
| `ProcessViewLogic` 640 进程应用聚合 + `chrome` 过滤 + 排序 | 约 0.35 ms/次 |
| `DemoSnapshotFactory.Create` | 约 6.7 µs/帧，约 4.6 KB/帧分配 |
| 演示历史预载（24 小时按 5 秒 + 64 秒按 1 秒 = 17,331 点） | 约 130 ms，缓冲约 1.55 MiB |
| 原生采样探针（真实 542 进程） | 约 9.4–15.1 ms/帧；PDH 约 3.0–3.7 ms |
| 服务 / 启动项 / 连接枚举 | 321 个服务约 121 ms；13 个启动项约 1.2 ms；610 个连接约 11 ms |
| 自动化测试 | **88 / 88 通过**（Debug 与 Release 均通过；包含页面/弹窗渲染 Smoke、真实指针/键盘/右键/表头拖拽/调宽/更新弹窗交互测试、`UpdatesTests` 4 项、`TrayAndInstanceTests` 4 项与 `LocalizationTests` 2 项）；Release 构建 **0 警告 0 错误** |

---

## 功能清单（对照 Argus）

| 模块 | Awam 已实现 | 相对 Argus 的简化或未实现 |
| --- | --- | --- |
| 进程 | 应用聚合（顶层应用拥有全部后代；**父行显示整棵应用子树的专用工作集/提交内存/CPU/GPU/磁盘/线程汇总**并可按真实应用大小排序；可折叠）、进程树、平铺列表；名称/精确 PID 搜索；9 列排序（含 GPU）；9 列可拖动表头换位与拖拽右缘调宽；实时模式按 exe 路径在后台 worker 解析所有可访问进程（含子进程/后台）的真实图标并缓存去重，演示/受保护/失败回退自绘矢量；分类分组折叠；CPU/内存/GPU 热区；详情面板（专用工作集、提交内存、完整工作集、CPU/GPU、磁盘读写、线程、句柄、优先级、父进程、会话、启动时间、路径）；疑似内存/句柄泄漏标签与依据 | 未显示逐进程网络、电源使用趋势；无自定义列显隐/右键列菜单；列布局暂不跨进程持久化；受保护系统进程可能因无权限读取路径而使用矢量回退 |
| 进程操作 | 结束任务、结束进程树、应用全部子进程；右键菜单（结束、优先级子菜单、效率模式、复制名称/PID/路径/详情、打开文件位置、折叠/展开）；确认对话框；PID ≤ 4 与当前进程硬保护；校验创建时间防 PID 复用误杀；EcoQoS 效率模式开关（Windows 11 22H2+，旧系统优雅禁用并提示） | 未实现“运行新任务”、重启资源管理器、UWP 挂起；未实现多选批量操作、窗口子菜单、暂停/恢复、I/O 与内存优先级、转储/调试 |
| 性能 | 5 张顶部概览卡 + 自绘 sparkline；总览、CPU、内存、磁盘、网络收发双曲线、GPU 六个设备页；每逻辑处理器小曲线；悬停十字线零重建；60 秒历史 | 无 CPU 温度/功耗/每核实时频率（需内核传感器）；GPU 逐进程利用率仅在进程表与详情中，尚未在 GPU 设备页列出 GPU 进程排行 |
| 历史 | 分块惰性环形缓冲（30 天、1 秒采样容量 2,592,000 点）；7 个时间范围；5 指标；单击曲线选时刻 + 高亮 + 回到最新；最忙进程 Top 5 快照；真实样本按 UTC 日分片持久化到本机日志（`AWAMH1`，36 字节/样本，30 天，15 样本批写，`--no-history` 可关），重启自动恢复；当前窗口降采样 CSV 导出 | Top 进程快照不落盘，只覆盖当前会话最近 17,280 个样本（约 4.8 小时、1 秒采样）；暂无历史文件压缩/导入/跨版本迁移工具；演示历史不写入磁盘 |
| 服务 | SCM 枚举 Win32 服务、状态、启动类型、PID；搜索 / 过滤；启动 / 停止（确认 + 异步刷新） | 不支持改启动类型、恢复策略、驱动服务 |
| 启动 | HKCU / HKLM（含 32 位视图）Run 项；读取/写 `StartupApproved\Run`；启用/禁用/删除（确认 + 权限失败提示） | 未包含启动文件夹、计划任务 |
| 连接 | TCP/UDP IPv4/IPv6 端点表；状态/进程/PID；每 2.2 秒刷新；搜索、过滤；IPv4 TCP 断开（确认 + 权限提示） | IPv6/UDP 不断开；无流量/延迟；无按应用分组 |
| 文件 | Restart Manager 查询占用进程；`Root.StorageProvider` 原生文件选择器或手动输入；占用进程可确认后结束 | 仅文件不支持文件夹；不支持窗口拖放 |
| 设置 / 关于 | **语言与区域（简体中文 / English / 한국어，即时切换）**；**默认浅色主题**/深色切换；语言/主题/更新偏好持久化到 `preferences.txt`；单实例（再次启动唤醒已有窗口）；任务栏托盘实时 CPU 负载条图标与基础性能 tooltip；右键菜单（显示主窗口、CPU/内存/GPU/磁盘/网络只读性能、暂停/继续采样、设置、退出）；无系统边框自绘标题栏、窗口控制与顶部 GitHub 仓库/更新中心入口；更新日志、检查/下载/应用更新、默认自动更新与允许后续更新（预发布）开关；Lucide 图标按钮；0.5/1/2/5 秒采样间隔；暂停/继续；立即采样；实时/演示数据源；诊断状态与**诊断信息文本导出**；历史日志状态/错误；恢复默认；窗口内快捷键；参考链接（`Root.Launcher`） | 未实现托盘 hover 卡片/自绘 quick panel 与 runner 动画（AwAUI 0.2.19 TrayIcon 仅原生菜单）、无系统级全局热键、激活/失焦自动切换窗口背景色（浅色 #EEF4F9 / #F3F3F3）/无系统强调色、无安装器；更新仅覆盖单文件 `Awam.exe` |
| 验证工具 | **88 个自动测试**（历史/日志/CSV/诊断/预算/视图逻辑/内存口径/泄漏检测/原生集成/更新解析与偏好/单实例/托盘图标与菜单/后台图标 worker/Store/AwAUI 渲染 Smoke/真实指针键盘/右键/表头拖拽调宽/更新弹窗交互/三语词条与切换）；基准探针（core/live/profile）；分配预算门禁脚本；一键验证脚本；GitHub Actions CI + NativeAOT 流水线；23 张确定性截图预览（含英文/韩文与更新中心）+ 2 张真实桌面截图 | 仍需补充右键列菜单、窗口拖放文件、系统级热键等的自动化；无真实 D3D11 GPU 帧率 CI 门禁（GPU 路径靠本地桌面实测） |

> **演示模式说明**：演示数据源仅替换**进程、性能与历史**为确定性合成遥测（预载 24 小时合成历史，含逐进程 GPU 合成值）；**服务、启动项、连接、文件占用**页面仍只读浏览本机实时系统。演示模式不会结束任何进程或修改系统设置。

---

## 快速开始

### 环境

- Windows 10 22H2（19045）及以上 / Windows 11，x64
- .NET SDK 10 或 11（开发/验证：.NET SDK 11.0.101 + .NET Runtime 10.0.16，目标框架 `net10.0-windows`）

### 运行

```powershell
# 实时系统数据（默认）
dotnet run --project src\Awam.App -c Release

# 演示数据（预载 24 小时合成历史，适合快速查看界面/曲线/GPU 列）
dotnet run --project src\Awam.App -c Release -- --demo

# 强制软件渲染（默认优先 GPU / Direct3D 11）
dotnet run --project src\Awam.App -c Release -- --software

# 禁用真实历史磁盘持久化（仅保留内存环形缓冲）
dotnet run --project src\Awam.App -c Release -- --no-history
```

> 实时模式下，默认每 15 个真实样本批量写入 `%LocalAppData%\Awam\history\history-yyyyMMdd.bin`（UTC 日分片，保留 30 天）；`--demo` 的合成历史永不写入磁盘。

已发布的 NativeAOT 可执行文件位于 `artifacts\publish-aot\Awam.exe`（约 13.2 MiB，可独立运行，无需预装 .NET 运行时）：

```powershell
.\artifacts\publish-aot\Awam.exe --demo
```

### 构建、测试、基准

```powershell
dotnet build Awam.slnx -c Release
dotnet test tests\Awam.Tests\Awam.Tests.csproj -c Release

# 核心微基准（历史/视图逻辑/演示采样）
dotnet run --project tools\Awam.Bench -c Release -- bench
# 原生采集探针（硬件、逐帧分段耗时、服务/启动项/连接/文件占用）
dotnet run --project tools\Awam.Bench -c Release -- live
# 分配与耗时对照探针（PDH 每 4 tick GPU 重查询、原生采样整帧分配）
dotnet run --project tools\Awam.Bench -c Release -- profile

# NativeAOT 发布
dotnet publish src\Awam.App -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -o artifacts\publish-aot

# 一键验证：Release 构建 → 88 测试 → 分配预算门禁 → 23 张无头截图（含三语与更新中心）
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\verify.ps1

# 单独运行分配预算门禁（PDH ≤ 512 B/样本，原生 ≤ 200 B/进程；耗时为宽松上限）
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\perf-gate.ps1 -Configuration Release
```

> 若在自动化脚本里通过 `dotnet run` 管道读取 stderr，本机 .NET 主机偶尔会输出与业务无关的噪声；直接运行构建产物 exe 可得到干净的退出码 0。GitHub Actions（`.github/workflows/ci.yml`）在 `windows-latest` 上执行同样的构建/测试/门禁/截图，并独立发布 NativeAOT `Awam.exe` artifact。

### 无头预览（确定性截图）

```powershell
dotnet run --project tools\Awam.Preview -c Release -- --page processes --out artifacts\processes-dark.png
dotnet run --project tools\Awam.Preview -c Release -- --page processes --select 12120 --out artifacts\processes-selected.png
dotnet run --project tools\Awam.Preview -c Release -- --page processes --light --out artifacts\processes-light.png
dotnet run --project tools\Awam.Preview -c Release -- --page performance --perf 1 --out artifacts\performance-cpu.png
dotnet run --project tools\Awam.Preview -c Release -- --page history --out artifacts\history.png
dotnet run --project tools\Awam.Preview -c Release -- --page services --frames 10 --out artifacts\services.png
```

参数：`--page processes|performance|services|startup|connections|history|files|settings|about`、`--perf 0..5`、`--select <pid>`、`--menu <pid>`（打开真实右键菜单做预览）、`--update`（打开软件更新中心做预览）、`--lang zh|en|ko`（界面语言）、`--light`（默认）/ `--dark` / `--theme light|dark`、`--width`、`--height`、`--frames`、`--out`。

批量重渲染全部 23 张无头截图（含英文、韩文与更新中心示例）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\render-screenshots.ps1 -Configuration Release
```

---

## 项目结构

```text
Awam.slnx
├─ src/
│  ├─ Awam.Core/                        # 无 UI 依赖：原生采集、领域模型、历史、纯视图逻辑、演示采样
│  │  ├─ Interop.cs                     # P/Invoke：ntdll/kernel32/psapi/iphlpapi/pdh/advapi32/rstrtmgr/user32（含 Set/GetProcessInformation）
│  │  ├─ PdhTelemetry.cs                # 双查询 PDH（核心/GPU 拆分）、零字符串实例解析、逐进程 GPU 聚合
│  │  ├─ WindowsSystemSampler.cs        # 原生采样器 + SampleProfile 分段耗时 + 名称复用 + scratch 数组
│  │  ├─ Telemetry.cs                   # 窗口枚举、硬件信息、物理核心数
│  │  ├─ ServiceCatalog.cs / StartupCatalog.cs / Connections.cs / FileLocksAndActions.cs（含 EcoQoS 效率模式）
│  │  ├─ HistoryStore.cs                # 分块惰性环形缓冲 + 降采样 + Top 进程环
│  │  ├─ HistoryJournal.cs              # 真实历史按 UTC 日分片追加日志（AWAMH1，36 B/记录，30 天清理，容忍截断尾部）
│  │  ├─ HistoryCsv.cs                  # 当前窗口 320 桶降采样结果 → CSV 文本
│  │  ├─ LeakTracker.cs                 # 提交内存/句柄每 30s 采样、60min 保留、10min 五段低值 + 线性趋势泄漏判定
│  │  ├─ Localization.cs                # AppLanguage 枚举 + 轻量 AOT 友好 Localizer、回退与缺词条记录
│  │  ├─ Localization.Strings.cs        # 中文源文本 → English / 한국어 词条表（新增语言加一列）
│  │  ├─ Updates.cs                     # UserPreferences、UpdateService（WinHTTP + MiniJsonReader 解析 GitHub Releases、版本比较、下载）
│  │  ├─ ViewLogic.cs                   # 应用聚合/树/列表、过滤、排序、应用子树汇总、专用工作集口径（纯函数）
│  │  ├─ DemoSnapshotFactory.cs         # 确定性合成遥测（含逐进程 GPU 与专用工作集/提交/完整工作集）
│  │  ├─ Monitoring.cs                  # IMonitorSampler、DemoSystemSampler、CoreUsageHistory、MonitorEngine
│  │  └─ Models.cs / ProcessCatalog.cs / Formatting.cs / AssemblyInfo.cs
│  └─ Awam.App/                         # WinExe，纯 C# code-first AwAUI 应用
│     ├─ Program.cs                     # AwAppBuilder + 自绘无边框主窗口与窗口状态同步（--demo/--software/--no-history/--lang）
│     ├─ AwamStore.cs                   # UI State<T>、语言切换、确认/通知、数据源切换、历史日志、泄漏状态、右键菜单、操作编排、快捷键
│     ├─ Loc.cs                         # 响应式本地化包装（读取 State<AppLanguage> 自动触发重绘）
│     ├─ Shell.cs                       # 根组件、自绘 TitleBar、Header、Nav、OverviewStrip、Footer、Modal、Toast
│     ├─ ContextMenus.cs                # 进程/应用/分组 Portal 右键菜单（优先级子菜单、复制、效率模式、结束）
│     ├─ ProcessPage.cs                 # 9 列进程表 + 可拖拽/调宽网格 + 应用父行汇总/折叠 + 详情（三项内存/应用整体/泄漏）+ 本机配置
│     ├─ ProcessTableLayout.cs          # 不可变列顺序/宽度模型与 CSS grid 模板
│     ├─ ProcessIcons.cs                # 后台低优先级 worker 按 exe 路径提取全量进程真实图标（Shell + DIB、缓存去重）与自绘矢量回退
│     ├─ TrayStatus.cs                   # 任务栏托盘动态 CPU 负载条图标、tooltip 基础性能与右键菜单
│     ├─ SingleInstance.cs               # 命名互斥体 + 激活事件（再次启动唤醒并前置已有窗口）
│     ├─ AppIcon.cs / Assets/            # 裁边青绿脉冲 ICO/PNG 图标资源加载
│     ├─ UpdateDialog.cs                # 软件更新中心弹窗（更新日志、检查/下载/应用、默认自动更新与后续更新开关）
│     ├─ UpdateInstaller.cs             # 下载后的单文件更新替换与带语言重启助手
│     ├─ PerformancePage.cs             # 设备栏 + 总览 tiles + 各设备详情 + 核心网格
│     ├─ HistoryPage.cs / ServicesPage.cs / StartupPage.cs / ConnectionsPage.cs / FilesPage.cs
│     ├─ SettingsPage.cs / AboutPage.cs
│     ├─ DiagnosticsReport.cs           # 设置页诊断文本（硬件、采样分段、历史日志、内存口径与泄漏）
│     ├─ FileExport.cs                  # 基于 StorageProvider 的 CSV/文本保存对话框封装
│     ├─ Charting.cs                    # DrawingSurface 自绘折线/面积/网格/悬停十字线/选中标记
│     ├─ UiIcons.cs                     # Lucide 图标子集 + 自绘图标（暂停/播放/叶子/最大化/网络等）
│     ├─ AppStyles.cs                   # 全局 CSS（变量、深/浅主题、标题栏、右键菜单、动画-safe 图标按钮）
│     └─ Ui.cs
├─ tests/Awam.Tests/                    # 88 个测试：历史/视图逻辑/内存口径/泄漏/日志/CSV/预算/原生集成/更新/单实例/托盘/Store/无头渲染/真实事件交互/列拖拽/本地化
├─ tools/Awam.Bench/                    # bench / live / profile 基准与探针
├─ tools/Awam.Preview/                  # 无头确定性截图工具（默认浅色，支持 --dark/--menu/--update/--lang）
├─ scripts/
│  ├─ verify.ps1                        # 一键验证（构建→测试→性能门禁→截图）
│  ├─ perf-gate.ps1                     # 分配预算门禁（写 artifacts/bench-profile-gate.txt）
│  └─ render-screenshots.ps1            # 批量渲染 23 张确定性截图（含 zh/en/ko 与更新中心）
├─ .github/workflows/ci.yml             # GitHub Actions：构建/测试/门禁/截图 + NativeAOT artifact
├─ artifacts/                           # 最终截图、前后对比与基准文本、验证日志、NativeAOT 发布输出
├─ LICENSE                              # MIT
├─ Directory.Build.props
└─ README.md
```

### 数据流

```text
Windows API / DemoSnapshotFactory
        │   (后台线程，默认 1 Hz；每 4 个 tick 做一次 GPU 重查询，每 2 tick 刷新窗口枚举)
        ▼
WindowsSystemSampler / DemoSystemSampler ──► MonitorEngine
        │                                      ├─ HistoryStore.Append (值类型分块环形缓冲)
        │                                      ├─ CoreUsageHistory.Append
        │                                      ├─ HistoryStore.AppendTop(BuildTopSet)
        │                                      └─ AwamStore.OnEngineSnapshot ──► HistoryJournal.Enqueue (仅真实样本)
        │                                                            └─ 15 样本/批 → %LocalAppData%\Awam\history\history-yyyyMMdd.bin
        ▼
MonitorSnapshot (不可变 record，ProcessInfo[] 含 GpuPercent)
        │  State<MonitorSnapshot>.Value = snapshot  (后台写入由 State 调度器投递到 UI 线程)
        ▼
AwamStore (State<T>：页面、查询、排序、选择、主题、弹窗、通知…)
        │  ├─ TrayStatus.Update(snapshot) 经 UI Dispatcher → 动态托盘图标/tooltip/右键性能菜单
        │  └─ ProcessIcons 后台 worker（exe 路径 → 真实图标缓存）→ 110 ms 合并刷新 LayoutVersion
        ▼
AwamApp 根组件（只订阅 页面/主题/弹窗/通知 等结构状态；根元素可聚焦并处理快捷键）
  ├─ HeaderView / NavView
  ├─ 当前页面组件（订阅所需状态子集；1 Hz 不重建 Shell）
  │    ├─ OverviewStrip / ProcessPage / PerformancePage / HistoryPage …
  │    └─ ChartRenderer (DrawingSurface) ── 指针移动只 InvalidatePaint，零 State 写入
  └─ FooterView
```

---

## AwAUI 验证结论

**正面**

- 纯 C# code-first（`AwAUIUseMarkup=false`）在 0.2.19 上能够独立完成完整桌面工具；对象初始化器 + 集合表达式写界面树可读、可重构。
- CSS Flex/Grid、变量、`:hover`、`:focus-within`、圆角、阴影足以复刻 Argus 风格；浅色主题仅切换 CSS 变量与图表调色板。
- `DrawingSurface` + `DrawingContext` 的 `FillRect` / 渐变 `FillPath` / `StrokePath` / `FillRoundRect` 自绘折线、面积、网格与十字线很自然；`DrawingSurfaceElement.InvalidatePaint()` 的零重建悬停路径工作正常。
- `Input` 受控输入、内建 `Button`、`Portal` 覆盖层、`State<T>` 后台写入调度、`GlobalStyleSheet`、根元素 `TabIndex + OnKeyDown` 键盘事件冒泡、`Ref<Element>.Focus()` 都按预期工作。
- `AwAUI.Headless` + `SoftwareRenderBackend` + `ManualUIClock` 的确定性渲染非常适合 CI 截图回归；本次 23 张页面/弹窗截图（含 zh/en/ko 与更新中心）、渲染 Smoke 与 13 个真实指针/键盘/右键/表头拖拽/调宽/更新弹窗交互用例以及 HeadlessTrayIcon/TrayIconRenderer 用例均基于它。
- `WindowDecorations.None` + `IWindowChrome`（`BeginDragMove` / `Minimize` / `ToggleMaximize`）与 `BeginDragResize` 可实现可用的无边框自绘窗口；`AwAUI.Icons.Lucide` 0.2.19 的 `Icon` / `Svg` 渲染路径正常，`Portal` 弹出层需自行复制 CSS 变量作用域（本项目用 `.app-scope`）。
- `AwAUI.Platform.TrayIconProvider`（Win32 后端 `Shell_NotifyIconW`）与 `NativeMenu` 在 0.2.19 可用：支持动态 `Bitmap` 图标、tooltip、左键/双击事件及右键原生菜单；限制是只有原生菜单，没有 hover card/quick panel 自绘浮层 API，托盘身份也未暴露 GUID（因此新图标默认在系统溢出区，需用户手动固定到任务栏）。
- NativeAOT 发布链路可用：`Awam.exe` 约 13.2 MiB，窗口句柄出现中位数约 0.45 s，稳态 CPU 明显低于 JIT/Debug 版本；改用显式四个 AwAUI 包 + WinHTTP/MiniJson 后控制住了增长，v0.7.0 含全量图标 worker、托盘状态与单实例仍为 13.2 MiB。

**注意点 / 文档缺口**

1. 0.2.19 的 `ClassValue` / `StyleValue` 在 `AwAUI.UI` 命名空间（不是 `AwAUI.Css`）；安装到的 `awaui-csharp` 模板仍写 `ComponentStyleSheet`，实际应使用 `GlobalStyleSheet`，建议官方同步模板。
2. `DrawingSurface` 作为 replaced 元素需要**确定高度**：弹性容器内 `height: 100%` 曾导致高度 0（曲线不显示），显式像素高度（如 `.chart-h200`）正常；建议在自定义控件文档中作为首要注意事项。
3. NuGet 包未带手写组件的 Props 源生成器；本项目用 **Context + 无参子组件 + 静态投影方法** 规避手写 `PropsEqual/AdoptProps`，也在一定程度上减少了模板代码。
4. 同一元素上组件类（如 `card` 的 `flex-direction: column`）与布局覆写类（如 `about-hero`）合并时，覆写类必须显式写出 `flex-direction: row` 才会恢复横向；文档可补一个例子。
5. 列表行建议固定行高（进程行 32 px、系统行 38 px），否则两行文本/单行按钮混排会出现行高不一致。
6. 根元素键盘处理的可行模式：`Div { TabIndex = 0, Ref = _rootRef, OnKeyDown = ... }` + `OnMount` 聚焦 + `e.PreventDefault()`；子控件按键会冒泡到根组件处理。

---

## 后续改进方向（v0.7.0 之后）

### 已在 v0.7.0 完成

- 对标 Argus 的进程图标全量异步解析：低优先级后台 worker 初始化 COM STA，按 `(PID, 创建时间)` 解析 exe 路径并用 `SHGetFileInfoW`/`SHDefExtractIconW` 提取 32×32 真实图标，按路径缓存去重；所有实时进程类别（含应用子进程/后台）优先真实图标，演示/受保护/失败回退矢量；合并 110 ms 刷新。
- 应用图标按 alpha bbox 裁边重建 7 尺寸 ICO 与 128 PNG，标题栏/任务栏/关于页图标完整饱满。
- 单实例：会话内命名 Mutex + 激活 EventWaitHandle；第二实例立即退出（实测 122 ms），第一实例经 Dispatcher `Window.BringToFront()` 恢复最小化/隐藏窗口并前置。
- 托盘基础状态：手动 4× 超采样绘制青绿圆角 CPU 负载柱图标（1/5 根、绿/琥珀/红、暂停灰化）、基础性能 tooltip、右键原生菜单（显示主窗口、CPU/内存/GPU/磁盘/网络只读行、暂停/继续、设置、退出），三语即时刷新。
- 新增 `TrayAndInstanceTests` 4 项与托盘三语断言，测试总数 88；新增真实桌面实时截图 `artifacts/desktop-live.png`。

### 已在 v0.6.0 完成

- 青绿脉冲应用图标（ICO + 128px PNG）接入窗口图标、自绘标题栏与关于页；进程表实时应用行提取真实 exe 图标，演示/后台/系统行使用自绘语义矢量图标，不再显示首字母徽章。
- 9 列可拖动表头换位与拖拽右缘调宽（含名称列精确宽度切换）；真实指针测试覆盖。
- 顶部 GitHub 仓库与软件更新中心图标入口；更新日志、检查/下载/应用重启、默认自动更新、允许后续更新（预发布）开关及 `preferences.txt` 偏好持久化；WinHTTP + 轻量 JSON 解析器避免引入 HttpClient/System.Text.Json。
- 采样优化：GPU 重查询改为每 4 tick 一次、窗口枚举每 2 tick 一次；移除 AwAUI 元包，仅保留 4 个显式包，增加裁剪属性，AOT 13.1 MiB。

### 已在 v0.5.0 完成

- 国际化：简体中文 / English / 한국어 三语界面、全部页面与弹层/通知/状态/目录本地化、设置页语言切换真实指针测试、`--lang` 启动参数、三语无头截图；新增语言只需追加枚举值与词条列。

### 已在 v0.4.0 完成

- 内存口径：内存列改为专用工作集，应用父行按子进程汇总并按真实应用大小排序，详情区分专用工作集/提交内存/完整工作集。
- 泄漏提示：提交内存与句柄每 30 秒采样的 10 分钟趋势检测，行内标签、详情依据、表头计数；演示模式有明确模拟示例。
- 右键菜单：进程/应用/分类分组的 Portal 菜单（结束全部、优先级、效率模式、复制、打开文件位置、折叠/展开）。
- 界面：默认浅色主题、无系统边框自绘标题栏与缩放边缘、Lucide + 自绘图标按钮。

### 已在 v0.3.0 完成（P1–P2 已落地）

- P1：真实历史 30 天磁盘持久化（分片追加 + 启动恢复 + 过期清理 + 截断容错）、当前窗口 CSV 导出、诊断信息导出、EcoQoS 效率模式开关、相关隐私/状态提示。
- P2：真实指针/键盘事件无头交互测试、分配预算单测 + `perf-gate.ps1` 门禁、`verify.ps1` 一键验证、`render-screenshots.ps1`、GitHub Actions CI + NativeAOT artifact。

### P3 · 下一阶段建议（按性价比排序）

1. **硬件传感器**：CPU 温度/封装功耗/每核实时频率、GPU 温度与功耗（Argus 通过 PawnIO 与厂商寄存器表）；可先做传感器插件接口 + LibreHardwareMonitorLib 可选桥接，再逐步原生实现。
2. **历史数据增强**：持久化最忙进程 Top 快照（当前仅当前会话最近约 4.8 小时）；对旧日志做分桶压缩与校验/修复工具；导入/导出与跨版本格式迁移；可选 SQLite 索引。
3. **进程体验完善**：运行新任务（多运行身份，需安全处理凭据）、重启 Windows 资源管理器、多选与批量操作、表头列菜单/选择列对话框、列布局偏好持久化、窗口子菜单（前沿/最小化/最大化/关闭）、I/O 与内存优先级、暂停/恢复、创建转储与调试、添加规则。
4. **右键菜单增强**：表头/列右键菜单、应用/进程多选、移动端/触屏长按、子菜单浮层（当前优先级子菜单为内联展开）；以及右键菜单的方向键/焦点可访问性完整化。
5. **文件占用增强**：文件夹递归占用（Restart Manager 多文件登记）、窗口拖放（`IWindowDragDropEvents`）、NTFS USN/MFT 全盘反查（管理员权限 + 索引）。
6. **服务 / 启动项 / 连接**：修改服务启动类型与恢复策略、驱动服务；启动文件夹与计划任务（读取 `%SystemRoot%\System32\Tasks` XML 或 Task Scheduler）；UDP/IPv6 断开、按应用分组、逐进程网络（ETW，成本较高）。
7. **系统集成**：托盘 hover 卡片/自绘 quick panel（若 AwAUI 后续提供浮层或改用自管托盘窗口）、托盘图标样式切换与固定到任务栏（GUID 身份）、系统级全局热键（`RegisterHotKey` / AwAUI 平台服务）、系统强调色跟随、其他语言包（日/繁中等）、安装器/增量更新；均需 NativeAOT 验证。
8. **性能深化**：GPU 重查询移出进程采样关键路径并做前台/最小化自适应采样；评估将 PDH 核心/磁盘/网络采样也移出关键路径或改用更低成本原生计数器；进程快照双缓冲/池化减少剩余约 63 KB/帧；静态进程字段按帧分层刷新；泄漏跟踪器在大量长时间进程下的内存上限优化。
9. **工程深化**：为自绘画布补充可访问性摘要；GitHub Actions 增加 win-arm64 构建、真实 D3D11 截图冒烟（如 runner 支持）与 Release 自动生成；按需接入签名；继续跟踪 AwAUI 的 Props 源生成器、`DrawingSurface` 尺寸解析、Portal CSS 变量继承与无头事件 API 更新。
### 持续跟踪 AwAUI 演进

- 关注后续版本是否提供手写组件 Props 源生成器、`DrawingSurface` 弹性尺寸改进、以及 `AwAUI.Headless` 更完整的交互测试宿主 API；这些会直接降低本项目的样板代码并增强自动化能力。

---

## 许可证与致谢

- **Awam 源码与文档**：MIT，见 [LICENSE](LICENSE)。
- **原始 Argus**：[Ray-lea/Argus](https://github.com/Ray-lea/Argus)，Rust + GPUI Kit，AGPL-3.0-or-later。Awam 是独立的 C# / AwAUI 复刻验证项目，非官方；不包含复制其源代码或图片资源。
- **AwAUI**：<https://awaui.com/>（文档入口：<https://awaui.com/docs/build-with-ai>、<https://awaui.com/llms.txt>）。
- 本项目使用的 NuGet 包及其许可证由各自作者提供（AwAUI 0.2.19、xUnit 等）；截图与基准结果均由本仓库代码生成。
