# AWAM 性能探针与压测评审（v0.2 补齐边界，2026-12-17）

> 范围：开源探针 `tools/Awam.PerfProbe`（MIT，同一许可证；未复制 Argus 源码）+ 本机 AWAM NativeAOT 目标 `artifacts/perf-probe-target/Awam.exe`。  
> 环境：Windows 10.0.19045 / x64 / 16 逻辑处理器 / 约 31.7 GiB 物理内存（`GlobalMemoryStatusEx` = 34,088,599,552 B）/ Intel UHD Graphics 730 + 虚拟显示适配器 / DWM 控制台会话。共享主机后台有负载，未做 CPU 绑核/电源策略隔离。  
> 目标 SHA-256：`D3F3FF38969EFAA39D926053CA1FBC525C88239DDA15E65C8641C3C335D248BD`；体积 13,502,976 B（来自干净 worktree `F:\gitlab\awa-wtm-worktrees\probe-boundaries`，基线 `18035b8` + 探针边界补齐修改）。
> 验证：`scripts/verify.ps1 -SkipPreview` 通过（Release 构建 0 warning / 0 error；145/145 tests；perf gate PDH 3.11 ms / 0 B per sample，native 9.40 ms / 137.5 B per process，545 processes）。

## 1. 结论摘要（v0.2）

- **已补齐并可复现的边界**
  - 逐进程 GPU Engine 计数器：探针直接调用 Win32 PDH `\GPU Engine(*)\Utilization Percentage`（无 WMI/零额外包），按 PID 取最忙引擎百分比；`--visible --gpu` 压测下目标进程 GPU 中位/峰值 **13.03% / 20.28%**，软件渲染与隐藏运行下为 **0.00% / 0.00%**。
  - 可见窗口帧遥测：通过 AWAM 进程内 AwAUI `UIHost.FrameCompleted` / `HostFrameStatistics` 采集帧数、FPS、帧间隔 P50/P95/P99/max、Build/Paint/Layout/Style/Raster/Total 帧工作耗时与 DroppedFrames；外部 `user32` 每样本验证窗口可见/前台/最小化与 1280×840 窗口矩形。可见采集全部采样 `可见 13/13`、`前台 13/13`；隐藏运行 `可见 0/13`、帧数 0。
  - 可见窗口页面轮切压测：9 页循环 `Navigate` 后仅在下一帧可见 Rendered 帧完成后 ack；报告给出导航命令数、确认数、超时数、调度 P95、导航→首帧渲染 P50/P95、端到端 P95。
  - 隐藏窗口压力复测：隐藏压测 30/30 非超时 ack（`rendered=false`）、0 个可见渲染帧，后台采样持续、退出码 0。
- **仍明确缺测的边界（不伪造、不推断）**
  1. **外部 WGC / D3D 截屏抓帧**：未接入。FPS / 帧间隔 P95 来自 AWAM 进程内 AwAUI 主机帧遥测，不是 Windows Graphics Capture 或外部合成器呈现数据；无法测量 Argus 窗口帧或外部呈现延迟。
  2. **GPU 硬件执行级单帧耗时**：未测（AwAUI 未暴露 GPU timestamp query）。报告提供 UI 帧工作耗时（Build/Paint/Layout/Style/Raster/Total 主机线程时间）与逐进程 GPU Engine 利用率；GPU 模式下 `RasterMs` 含主机侧提交/光栅阶段，不等于独立 GPU 执行时间。
  3. **Argus 同场景外部配对**：未实现。既有 Argus 源码 `result.json` 中 `captureReady=false`、`observedFrames=null`，没有可与 AWAM 帧遥测配对的帧数据集；仍不能把 AWAM 进程级采样与 Argus UI 场景数据直接排名。
  4. 可见窗口压测为 12–15s 短压测、共享桌面环境；不是小时级泄漏/稳定性结论；A/B 仍为单机方向性证据，无统计显著性。

## 2. 探针实现要点与修复

- 隐藏窗口真正隐藏：`AwamDesktopApplication` 增补 `probeStartHidden`，在窗口 `Opened` 时 `Hide()`；外部 `EnumWindows` 采样验证可见样本 0。
- 可见窗口模式（`--visible`）：探针向 AWAM 传 `--perf-probe-visible`，测试 profile 设 `reduceMotion=false`，窗口 `Opened` 时 `Topmost=true` + `Activate()` + `BringToFront()`；采样记录外部窗口可见/前台/最小化/尺寸。
- 帧遥测：`AwamPerfProbeBridge.AttachHost(UIHost)` 订阅 `FrameCompleted` 写入 4096 帧环形缓冲区，后台 50ms 轮询线程统一写命名管道，避免在 UI 渲染线程同步写 IPC；内容字段含 `visible/rendered/buildMs/paintMs/layoutMs/styleMs/rasterMs/totalMs/droppedFrames`。
- 导航延迟：`navigate` 指令携带 id；适配器线程直接调用线程安全的 `AwamStore.Navigate(page)`（与后台快照发布同一线程安全模型，避免隐藏/非前台窗口下 dispatcher 队列被帧循环饿死导致延迟失真），记录调用时刻；可见窗口收到下一帧 `visible && rendered && Ticks >= AppliedTicks` 后写 `navigate-ack`（`rendered=true`），隐藏窗口只回 `rendered=false`，5s 超时标记 `timedOut=true`。
- GPU 采样修复：探针原先把 `--software` 与 `--gpu` 同时传给 AWAM，导致 `--gpu` 永不生效；现改为互斥 `--no-history (--gpu | --software)`。`PdhGpuSampler` 每 `--interval-ms` 采样一次并按 PID 取最忙引擎；`--gpu` 压测验证到真实 D3D11 GPU 利用率。
- 输出补齐：HTML 增加窗口状态列、FPS/帧间隔 P95/帧总耗时 P95、目标树 GPU 中位/峰值、导航延迟与缺测说明；新增 `frames.csv`、`navigation.csv` 原始明细。

## 3. 正式采集结果（v0.2，`artifacts/perf-probe/review2-*`）

原始目录逐轮包含 `report.html`、`results.json`、`run.json`、`samples.jsonl/csv`、`frames.csv`、`navigation.csv`、`pipe.jsonl`。暖机 2–3s，系统采样间隔 1s，应用采样默认 1s（压测请求 500ms）。

| 运行 | 窗口可见/前台样本 | 样本 | 帧数 / FPS / 帧间隔 P95 ms / 帧总耗时 P95 ms | App CPU 中位 % | 采样耗时中位/P95 ms | 目标树 CPU 中位/峰值 % | 目标树 GPU 中位/峰值 % | Private 中位/末次 MiB | WS 中位/末次 MiB | 退出码 |
| --- | --- | ---: | --- | ---: | --- | --- | --- | --- | --- | ---: |
| review2-hidden-demo（12s） | 0/13 / 0/13 | 12 | 0 / — / — / — | 40.53（合成） | 0.33 / 0.37 | 0.00 / 0.09 | 0.00 / 0.00 | 45.7 / 46.3 | 69.4 / 70.5 | 0 |
| review2-visible-demo（12s） | 13/13 / 13/13 | 14 | 53 / 4.1 / 365.5 / 9.37 | 40.54（合成） | 0.33 / 0.37 | 0.18 / 0.62 | 0.00 / 0.00 | 57.5 / 59.5 | 80.3 / 82.4 | 0 |
| review2-visible-live（12s） | 13/13 / 13/13 | 13 | 64 / 5.2 / 305.8 / 14.05 | 14.82 | 11.97 / 17.16 | 0.27 / 0.62 | 0.00 / 0.00 | 64.2 / 66.1 | 92.3 / 93.7 | 0 |
| review2-visible-stress-demo（15s，250ms 轮切，软件） | 18/18 / 18/18 | 35 | 459 / 26.6 / 137.7 / 27.65 | 41.34（合成） | 0.33 / 0.36 | 3.42 / 6.77 | 0.00 / 0.00 | 171.6 / 171.6 | 200.8 / 200.8 | 0 |
| review2-visible-stress-live（12s，250ms 轮切，软件） | 15/15 / 15/15 | 28 | 401 / 28.6 / 100.8 / 22.27 | 12.34 | 10.48 / 221.95 | 3.89 / 5.25 | 0.00 / 0.00 | 110.4 / 158.9 | 141.2 / 189.7 | 0 |
| review2-visible-stress-gpu（12s，250ms 轮切，--gpu） | 15/15 / 15/15 | 30 | 448 / 30.9 / 97.8 / 20.62 | 41.36（合成） | 0.33 / 0.37 | 1.52 / 5.17 | 13.03 / 20.28 | 202.0 / 269.5 | 215.5 / 283.1 | 0 |
| review2-hidden-stress-demo（8s，250ms 轮切） | 0/10 / 0/10 | 21 | 0 / — / — / — | 40.55（合成） | 0.33 / 0.36 | 0.00 / 0.10 | 0.00 / 0.00 | 45.5 / 45.9 | 68.9 / 69.3 | 0 |

补充：
- 可见采集（demo/live）空闲时观测帧率约 4–5 FPS（帧间隔 P95 306–366ms），因为 AwAUI 只在数据更新/按需动画刻度请求帧；可见压测持续轮切页面时约 **26.6–28.6 FPS（软件）/ 30.9 FPS（D3D11）**，帧间隔 P95 **97.8–137.7ms**，DroppedFrames 峰值均为 0。不要把空闲采集 FPS 当作显示器刷新率。
- 帧工作耗时 P95：软件 demo 压测 Build 2.98ms / Raster 10.82ms / Total 27.65ms；GPU 压测 Build 2.10ms / Raster 3.83ms / Total 20.62ms。这只是 UI 主机线程每帧工作耗时，不含独立 GPU 执行时间。
- review2-visible-stress-live 出现采样耗时 P95 221.95ms 尖峰与 Private 110.4→158.9 MiB 变化（12s 短压测，页面/渲染缓存变化；不能据此判定泄漏）。demo/GPU 压测 Private 中位=末次保持稳定；GPU 模式常驻内存高于软件渲染（269.5 MiB 末次 Private）。
- review2-visible-stress-gpu 的逐进程 GPU 引擎中位/峰值为 13.03% / 20.28%（每 `interval-ms` 取 PID 最忙引擎）；软件渲染与隐藏运行均为 0.00%。该值是 GPU 引擎利用率，不是 GPU 单帧时间。

## 4. 可见压测导航延迟与隐藏模式（`navigation.csv` / `report.html`）

| 运行 | 导航发送 / 非超时确认 / 渲染确认 / 超时 | 渲染延迟 P50 / P95 ms（导航→首帧） | 端到端 P95 ms | 说明 |
| --- | ---: | ---: | ---: | --- |
| review2-visible-stress-demo | 55 / 54 / 54 / 0 | 18.0 / 191.0 | 191.0 | 9 页轮切；软件渲染；最后 1 条在退出排空窗内未确认 |
| review2-visible-stress-live | 44 / 44 / 44 / 0 | 44.6 / 236.2 | 236.2 | 真实采样；软件渲染 |
| review2-visible-stress-gpu | 45 / 45 / 45 / 0 | 43.0 / 263.0 | 263.0 | D3D11 渲染；GPU Engine 13.03% 中位/20.28% 峰值 |
| review2-hidden-stress-demo | 30 / 30 / 0 / 0 | — | — | 隐藏窗口不产生渲染帧，仅确认调度（rendered=false） |

调度 P95 均 < 0.1ms（命令由适配器线程直接应用线程安全的 `AwamStore.Navigate`）；可见窗口的端到端延迟 = 调度 + 等待下一帧 AwAUI Rendered 完成。隐藏模式 v0.1 曾因 dispatcher 排队导致确认落后，v0.2 改用直接状态更新后隐藏确认 30/30、可见 54/55 与 44/44/45/45；历史 `review-*` 数据仍保留作对照。

## 5. A/B 机制复测（`review2-ab`，同一 AOT 二进制两份复制）

| Pair | 顺序 | 启动 ms base/candidate | Private 中位 MiB base/candidate | WS 中位 MiB base/candidate | 样本数 base/candidate |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | base → candidate | 542.1 / 304.1 | 45.4 / 45.4 | 69.1 / 69.1 | 5 / 5 |
| 2 | candidate → base | 282.3 / 256.7 | 45.4 / 45.5 | 68.8 / 68.7 | 5 / 5 |

同一可执行文件两份复制的启动 wall time 仍出现约 -44% / +10% 方向波动；Private/WS 基本一致（±0.1–0.3 MiB）。A/B 报告只给出配对差值与中位差值，不宣称统计显著或优化胜负。

## 6. 复现命令

```powershell
dotnet build Awam.slnx -c Release
dotnet publish src\Awam.App\Awam.App.csproj -c Release -r win-x64 -p:AwamNativeAot=true -o artifacts\perf-probe-target
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\verify.ps1 -SkipPreview

# 隐藏采集（0 可见帧、0 GPU）
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe collect --exe artifacts\perf-probe-target\Awam.exe --demo --warmup 2 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\review2-hidden-demo
# 可见采集（帧遥测 + 外部窗口状态）
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe collect --exe artifacts\perf-probe-target\Awam.exe --demo --visible --warmup 2 --seconds 12 --interval-ms 1000 --out artifacts\perf-probe\review2-visible-demo
# 可见轮切压测（软件 / D3D11 GPU）
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --visible --warmup 3 --seconds 15 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review2-visible-stress-demo
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --visible --gpu --warmup 3 --seconds 12 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review2-visible-stress-gpu
# 隐藏压测
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --warmup 2 --seconds 8 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review2-hidden-stress-demo
```

## 7. 许可证与残余限制

- 探针与 AWAM 同为 MIT；Argus 为独立项目（AGPL-3.0-or-later），未复制其源码、图标或图片资源；不把 AWAM 进程级采样与 Argus UI 场景数据直接比较或排名。
- 残余缺测与限制：外部 WGC/截屏抓帧、GPU 硬件执行级单帧耗时、Argus 同场景外部配对、小时级长驻/泄漏测试、其他 OS/DPI/GPU 的泛化结论、统计显著性。`--visible` 会短暂置顶测试窗口并可能抢占焦点；仅应在可接受交互桌面占用时运行；隐藏模式不能代表可见渲染帧率。
