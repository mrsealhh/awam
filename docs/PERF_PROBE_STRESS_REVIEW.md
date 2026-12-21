# AWAM 性能探针与压测评审 v0.3（补齐外部 WGC 与 Argus 同场景配对，2026-12-17）

> 范围：源代码公开探针 `tools/Awam.PerfProbe` v0.3.0（MITNC-1.0，不复制 Argus 源码）+ AWAM NativeAOT 目标 `artifacts/perf-probe-target/Awam.exe` + 外部 Argus 0.8.0+1879.g083380e（`F:\gitlab\argus-benchmark\target\native-validation\argus-source-final\argus.exe`，AGPL 独立程序，仅通过命令行启动做黑盒对照）。
> 环境：Windows 10.0.19045 / x64 / 16 逻辑处理器 / 约 31.7 GiB 物理内存（`GlobalMemoryStatusEx` = 34,088,599,552 B）/ Intel UHD Graphics 730（D3D11 硬件加速）+ 虚拟显示适配器 / DWM 控制台会话，125% DPI。共享主机后台有负载，未做 CPU 绑核/电源隔离。  
> AWAM 目标 SHA-256：`D3F3FF38969EFAA39D926053CA1FBC525C88239DDA15E65C8641C3C335D248BD`，13,502,976 B。验证：`scripts\verify.ps1 -SkipPreview` 在独立 worktree 通过（Release 0 warning / 0 error；145/145 tests；perf gate 通过）。

## 1. 本轮补齐的边界（v0.3）

- **外部 WGC 抓帧已真正接入**：探针使用 `Windows.Graphics.Capture` 的 `GraphicsCaptureItem`（`IGraphicsCaptureItemInterop.CreateForWindow`）、`Direct3D11CaptureFramePool.CreateFreeThreaded`、`Direct3D11CaptureFrame.SystemRelativeTime`：
  - **交付帧节拍**：WGC 帧到达间隔（当前显示器约 60 FPS，与目标应用是否变化无关）。
  - **内容变化节拍**：每帧通过 `IDirect3DDxgiInterfaceAccess.GetInterface(ID3D11Texture2D)` 取纹理，`GetDesc` 读取真实格式/尺寸后创建 D3D11 staging texture，`CopyResource` + `Map(READ)` 计算**全帧 BGRA 像素 FNV-1a 哈希**（无采样步长），仅当哈希变化时计为内容变化帧。光标捕获关闭。目标进程零注入。
  - 隐藏窗口 / 无可见窗口自动记录 `WGC not started` 或 0 帧；`review3-hidden-demo` 验证内部帧 0、WGC 0、窗口可见/前台 0/10。
- **外部目标模式 `external --exe EXE --args=...`**：无需 AWAM 命名管道适配器，可启动任意可见 GUI 程序（AWAM 或 Argus），独立 profile、前台/置顶目标窗口、采集进程树 CPU/GPU/Private/WS/线程/句柄、系统 CPU/内存、user32 窗口状态、自动 WGC 帧与内容变化；支持 `--seconds/--warmup/--interval-ms/--isolate-profile/--out`。`--args=` 等号形式支持以 `--` 开头的参数串。
- **Argus 同场景配对已实际采集**：以同一探针、同一屏幕/DPI、同为“可见窗口 + 实时默认进程页 + 零交互 + 3s 暖机 + 12s 测量”、同为 1280×840 逻辑窗口（WGC 物理内容区 AWAM 1600×1050 / Argus 1602×1051），分别跑软件与 D3D11 硬件两组（Argus 通过隔离 identifier + `settings.json` 的 `hardwareAcceleration` 切换软件/硬件；WAAM `--software` / `--gpu`）。
- **修复/实现细节**：D3D11 纹理描述由源纹理 `GetDesc` 决定（Argus GPUI 表面在硬编码格式 staging 下曾拷贝全 0，改用源描述后像素非零并正常检测变化）；WGC 直接从 `frame.ContentSize` 读取 1252×851/1600×1050 等真实内容尺寸；可见内部运行自动加挂 WGC，不依赖 `external`。

## 2. 内部帧遥测与 WGC 内容变化交叉验证（`artifacts/perf-probe/review3-*`）

可见内部运行（`collect`/`stress --visible`）同时得到 AWAM 进程内 AwAUI `UIHost.FrameCompleted` 帧与外部 WGC 全帧像素变化；二者独立观测、数量/节拍高度一致：

| 运行 | 内部 AwAUI 帧 / FPS / 帧间隔 P95 ms / 帧总耗时 P95 ms | WGC 交付帧数 / 交付 FPS / 交付间隔 P95 ms | WGC 内容变化帧数 / 变化 FPS / 变化间隔 P50/P95/P99 ms | 导航 发送/确认/渲染/超时；渲染延迟 P50/P95 ms |
| --- | --- | --- | --- | --- |
| review3-visible-demo（12s，demo，软件） | 50 / 4.1 / 364.9 / 13.66 | 740 / 60.0 / 16.7 | 50 / 4.0 / 216.9 / 367.0 / 375.7 | — |
| review3-visible-stress-demo（15s，250ms 轮切，软件） | 488 / 27.9 / 109.1 / 28.63 | 1067 / 60.0 / 16.8 | 433 / 24.7 / 33.3 / 116.7 / 278.4 | 56/56/56/0；16.3 / 249.2 |
| review3-visible-stress-live（12s，live，软件） | 369 / 25.4 / 137.5 / 27.83 | 891 / 60.0 / 16.8 | 325 / 22.3 / 33.3 / 147.7 / 456.8 | 45/45/45/0；20.7 / 275.1 |
| review3-visible-stress-gpu（12s，demo，D3D11） | 447 / 30.9 / 110.8 / 20.82 | 888 / 60.0 / 16.8 | 396 / 27.3 / 16.7 / 116.8 / 484.7 | 44/44/44/0；19.7 / 275.2 |
| review3-hidden-demo（8s，隐藏，demo） | 0 / — / — / — | 0 | 0 | — |

- 结论：WGC 内容变化 FPS 与 AwAUI 内部实际完成帧数同步（例如 idle demo 4.0 vs 4.1 FPS、压力 22–27 vs 25–31 FPS）；WGC 交付节拍始终约 60 FPS（1252→1600 像素宽度下间隔 P95 16.7–16.8 ms），证明只报 WGC 交付 FPS 会把静态窗口误报为 60 FPS，必须同时报**像素内容变化**。
- 进程树与系统（v0.3 复测）：visible-demo 树 CPU 中位/峰值 0.18/0.62%、GPU 0/0%、Private 57.4/59.3 MiB、WS 80.3/82.3；stress-demo 树 CPU 3.69/6.83%、GPU 0/0%、Private 142.0/197.1 MiB；stress-live 树 CPU 3.42/7.32%、GPU 0/0%、Private 162.0/192.1 MiB、采样耗时中位/P95 12.82/184.37 ms；stress-gpu 树 CPU 2.09/4.67%、**GPU 中位/峰值 12.33/17.09%**、Private 194.0/248.7 MiB；hidden-demo 树 CPU 0.00/0.17%、GPU 0/0%、Private 45.5/45.9 MiB、窗口可见/前台 0/10。
- 所有可见轮次窗口外部采样 visible/foreground 均全样本（13/13、18/18、15/15 等），退出码 0；隐藏轮次全部 0/N。
- GPU 利用率仅 1s 级引擎占用，不是 GPU 帧成本；帧工作耗时（Build/Paint/Raster/Total）来自 AwAUI 宿主线程 wall time，不是独立 GPU 硬件执行时间（见 §5）。

## 3. 同场景外部配对：AWAM vs Argus（`artifacts/perf-probe/pair2-*`）

方法：`external` 模式在同一台机器/同一会话依次运行，均为可见窗口、实时数据、默认进程页、无鼠标键盘交互、暖机 3s、测量 12s、采样间隔 1s、独立 profile/identifier 首次启动。AWAM AOT `--software` 或 `--gpu`；Argus `--identifier dev.argus.taskmanager.test.pair-<mode>-1 --width 1280 --height 840`，在隔离 APPDATA 下写 `settings.json` 切换 `hardwareAcceleration=false/true`。两程序 WGC 内容尺寸 AWAM 1600×1050 / Argus 1602×1051（≈0.1% 面积差），窗口前台采样：AWAM 14/14、Argus 13/13；外部 `CloseMainWindow` 因 close-to-tray 未退出，探针在等待 2.5s 后终止进程，因此两者 ExitCode 均 -1（同一外部关闭策略）。

| 组 / 样本 | 启动到可见窗口 ms | WGC 内容变化帧 / FPS / 间隔 P50/P95/P99 ms | 进程树 CPU 中位/P95 % | 进程树 GPU 中位/峰值 % | Private 中位/末次 MiB | WS 中位/末次 MiB | 线程 / 句柄峰值 | 系统忙碌中位 % |
| --- | ---: | --- | --- | --- | --- | --- | ---: | ---: |
| 软件组 · AWAM `--software` | 577 | 139 / 11.5 / 100.1 / 116.8 / 133.4 | 0.62 / 0.75 | 0.00 / 0.00 | 63.8 / 63.8 | 95.8 / 96.1 | 22 / 778 | 13.9 |
| 软件组 · Argus `hardwareAcceleration=false` | 271 | 26 / 2.1 / 150.2 / 1000.9 / 1038.9 | 0.36 / 1.43 | 0.90 / 12.63 | 164.5 / 166.4 | 195.4 / 197.7 | 48 / 1349 | 13.7 |
| 硬件组 · AWAM `--gpu`（D3D11） | 577 | 128 / 10.6 / 100.1 / 116.8 / 116.9 | 0.18 / 0.51 | 2.47 / 4.13 | 115.4 / 117.1 | 130.8 / 132.9 | 24 / 844 | 15.0 |
| 硬件组 · Argus 默认硬件加速 | 250 | 29 / 2.4 / 266.9 / 984.2 / 996.3 | 0.36 / 1.82 | 1.16 / 13.82 | 163.9 / 160.8 | 194.6 / 192.2 | 48 / 1344 | 11.5 |

配对观察（仅该场景/单次短跑，方向性证据）：

1. **视觉更新节拍**：同场景空闲实时进程页中，AWAM 约 **10.6–11.5 次内容变化/秒**、变化间隔 P50/P95 约 **100/117 ms**（CPU/内存/图表动效连续刷新）；Argus 约 **2.1–2.4 次/秒**、P95 约 **984–1001 ms**（主要是每秒采样更新带来的离散变化，另有少量过渡帧）。两者 WGC 交付节拍均约 60 FPS，差异不在合成器刷新，而在窗口内容实际变化频率。该指标反映“画面变更节拍”，不等同于动画流畅度、用户交互延迟或 GPU 单帧时间；Argus 也可能采用更低频刷新以节能。
2. **内存/句柄规模**：该场景下 AWAM Private 中位 63.8 MiB（软件）/115.4 MiB（D3D11），WS 95.8/130.8 MiB；Argus Private 约 164 MiB、WS 约 195 MiB（软件/硬件两轮接近），线程/句柄约 48/1344 对 AWAM 22–24/778–844。Argus 在软件配置下进程 GPU 仍有短时尖峰（峰值 12.63%），可能来自合成/初始着色器提交；不据此推断渲染模式。
3. **启动到可见窗口**：外部 user32 观测 AWAM AOT 约 **577 ms**，Argus 约 **250–271 ms**；这是“启动→首个可见顶层窗口”，不含交互就绪/首帧稳定，且本次 Argus 为原生 Rust/GPUI 程序；AWAM 在此项较慢，诚实记录，不宣称启动优势。
4. **进程树/GPU**：AWAM 硬件组逐进程 GPU 中位/峰值 2.47/4.13% 但 CPU 更低、常驻内存更低；Argus GPU 峰值更高（13.8%）、CPU P95 1.4–1.8%。系统忙碌中位相近（11.5–15.0%），背景波动明显。

配对边界：仅 1 次运行/模式、无交替多次配对，非显著性统计；只覆盖默认实时进程页空闲观察，不覆盖页面导航/搜索/滚动/大列表/托盘/不同 fixture；Argus 视觉设计/信息密度与 AWAM 不同，不能凭单一指标给整体功能或性能“胜负”排名。窗口物理内容尺寸相差 2×1 px，可忽略但不为零；Argus 启动于隔离测试数据目录（真实系统采样，非测试 fixture）。

## 4. 既有 v0.2 结论保留

- v0.2 驱动的可见窗口导航压测仍有效：`review3-visible-stress-demo/live/gpu` 导航确认 56/56、45/45、44/44，全部为可见渲染确认、超时 0；导航→首帧渲染 P50/P95 分别 16.3/249.2、20.7/275.1、19.7/275.2 ms；调度 <0.1 ms。隐藏压测（旧 `review2-hidden-stress-demo`）30/30 调度确认、0 渲染帧，0 可见/前台采样。
- 逐进程 GPU Engine 计数器由 Win32 PDH 直接采集（无 WMI），D3D11 压测中位/峰值 **12.33/17.09%**（v0.3 复测），软件/隐藏为 0；v0.2 软件 `review2-visible-stress-demo` 的 26.6 FPS / 帧总耗时 P95 27.65 ms 与 v0.3 27.9 FPS / 28.63 ms 一致，属于短时噪声范围。
- 隐藏窗口完全不可见（Opened 即 Hide），不产生内部或 WGC 帧；外部窗口可见/前台由 user32 每样本验证。`--visible`/`external` 会临时置顶/前台目标窗口，12–15s 后关闭，不应用于正在使用的桌面。

## 5. 仍明确缺测与残余限制

1. **GPU 硬件执行级单帧耗时仍缺测**：AwAUI/探针无 GPU timestamp queries，无法拆分每帧纯 GPU 执行时间；已有 UI 宿主线程帧工作耗时、WGC 交付/内容变化节拍、逐进程 GPU Engine 利用率，但不能互相替代，也不应从利用率反推单帧 GPU 成本。
2. **WGC 内容变化检测的粒度与开销**：以 WGC 每帧整帧 BGRA 哈希与上一帧相比，能检测任何可见像素变化（含动画/图表/表格），但无法区分 CPU/GPU 渲染成本或归因到具体层；完整帧率受显示器约 60Hz 以及 WGC/探针复制限制，亚 16ms 瞬态可能被漏采；staging 拷贝+全帧哈希会增加探针与系统负载（同一配对双方 相同开销，但非零）。
3. **Argus 配对仅单场景单次**：不是统计显著样本，不含 Argus 页面导航、搜索、高密度滚动、托盘插卡或固定 fixture；AWAM/Argus 视觉与产品实现不同，不能外推为整体 UI 性能排名。
4. **长时压测缺测**：12–15s 短跑不能替代小时级泄漏/降频/驻留测试；共享主机后台负载/其他窗口可能影响启动与 P95；外部启动关闭策略导致 ExitCode=-1（close-to-tray 后强制结束）。
5. **操作系统/硬件泛化**：仅本机 Windows 10 19045 / Intel UHD 730 / 125% DPI / 16 逻辑核；不同 GPU/驱动/显示器刷新率/WGC 版本可能改变结果。

## 6. 复现命令（v0.3）

```powershell
dotnet build Awam.slnx -c Release
dotnet publish src\Awam.App\Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -o artifacts\perf-probe-target

# 内部可见采集/压测（自动挂 WGC）
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe collect --exe artifacts\perf-probe-target\Awam.exe --demo --visible --warmup 2 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\review3-visible-demo
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --visible --warmup 3 --seconds 15 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review3-visible-stress-demo
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --visible --gpu --warmup 3 --seconds 12 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review3-visible-stress-gpu
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe collect --exe artifacts\perf-probe-target\Awam.exe --demo --warmup 2 --seconds 8 --interval-ms 1000 --out artifacts\perf-probe\review3-hidden-demo

# 外部配对：软件组 AWAM / Argus（先创建 Argus 隔离 settings.json: hardwareAcceleration=false/true）
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe external --exe artifacts\perf-probe-target\Awam.exe "--args=--perf-probe-id ext-awam-sw-1 --no-history --software" --isolate-profile --label "AWAM software live default" --warmup 3 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\pair2-sw-awam
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe external --exe F:\gitlab\argus-benchmark\target\native-validation\argus-source-final\argus.exe "--args=--identifier dev.argus.taskmanager.test.pair-sw-1 --width 1280 --height 840 --stop-after 60" --label "Argus 0.8 software live default" --warmup 3 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\pair2-sw-argus
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe external --exe artifacts\perf-probe-target\Awam.exe "--args=--perf-probe-id ext-awam-hw-1 --no-history --gpu" --isolate-profile --label "AWAM D3D11 live default" --warmup 3 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\pair2-hw-awam
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe external --exe F:\gitlab\argus-benchmark\target\native-validation\argus-source-final\argus.exe "--args=--identifier dev.argus.taskmanager.test.pair-hw-1 --width 1280 --height 840 --stop-after 60" --label "Argus 0.8 hardware live default" --warmup 3 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\pair2-hw-argus
```

## 7. 许可证与结论边界

- 探针与 AWAM 为 MITNC-1.0（MIT + NO CLAUDE，source-available）；Argus 为独立 AGPL-3.0-or-later 程序，本项目未复制其源码、图标或图片资源，仅以进程隔离方式启动其可执行文件并用公开操作系统接口（user32、PDH、WGC）黑盒观测。
- 结论边界：固定单机、单场景、短时；不能外推为跨机、长时、交互密集或不同 UI 页面的全面性能胜负结论；统计显著性未建立。
