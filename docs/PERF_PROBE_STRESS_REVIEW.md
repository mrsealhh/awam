# AWAM 性能探针与压测评审（2026-12-17）

> 范围：开源探针 `tools/Awam.PerfProbe`（MIT，同一许可证；未复制 Argus 源码）+ 本机 AWAM NativeAOT 目标（`artifacts/perf-probe-target/Awam.exe`）。  
> 机器：Windows 10.0.19045 / x64 / 16 逻辑处理器 / 约 31.7 GiB 物理内存（`GlobalMemoryStatusEx` = 34,088,599,552 B）。共享主机后台有负载，未做 CPU 绑核/电源策略隔离。  
> 目标 SHA-256：`99FB1E3DCC12C4A0A0D57F2DB80EA9E21992E970A7F0AE9D5E7F9516BA7CEE94`；体积 13,451,264 B。

## 1. 结论摘要

- 探针工作正常：能启动隔离的隐藏窗口 AWAM 测试实例（独立单实例 ID、偏好副本、`--no-history`、默认软件渲染），通过受控命名管道读取 AWAM 应用快照，并独立采集进程树与系统 CPU/内存。
- 隐藏窗口页面轮切 + 500ms 应用采样压测中：采样流持续、无崩溃、退出码 0、Private Bytes / Working Set 中位与末次基本稳定；但**隐藏窗口下导航确认明显落后于发送**（详见 §4），不能把确认率当作可见窗口交互性能通过结论。
- A/B 机制已验证：同一 AOT 可执行文件复制两份交替跑 3 对，启动耗时配对差值仍出现 −44.0% / −21.4% / +23.4% 的抖动（同二进制），证明单机单轮启动数据不可作为优化胜负证据；报告不宣称统计显著性。
- **明确缺测**：WGC/FPS/Frame P95/GPU 帧成本、逐进程 GPU 引擎计数器、可见窗口交互/渲染延迟、Argus 同场景配对结果。应用快照里的 `gpuPercent` 是 AWAM 自身采样值，不是帧率。
- `scripts/verify.ps1 -SkipPreview` 通过：Release 构建 0 warning / 0 error；132/132 tests；perf gate passed（最终复跑：PDH 2.46 ms / 0 B per sample；native 11.39 ms / 137.5 B per process，600 processes；此前一次同样通过）。

## 2. 探针测量口径

| 指标 | 口径 | 备注 |
| --- | --- | --- |
| 启动 wall time | 从 `Process.Start` 到 AWAM 探针适配器发送 `ready` | 包含运行时初始化与适配器握手，不含用户看到可交互窗口的时间 |
| 应用快照 | AWAM 命名管道输出的 `MonitorSnapshot` 摘要（暖机后统计） | 隐藏窗口下运行；demo 数据来自 `DemoSnapshotFactory`，为合成值 |
| 目标进程树 | 根进程 + Toolhelp 快照发现的子进程；每 500ms 刷新成员 | CPU% 为进程累计 CPU 时间差 /（采样间隔 × 逻辑处理器数），超过 100% 截断为 100%；短命进程可能漏采 |
| 系统 CPU / 内存 | `GetSystemTimes` 差分 busy%；`GlobalMemoryStatusEx` 可用/总物理内存 | 非 WMI 高频轮询，避免探针自身明显加负 |
| 缺失 | WGC/D3D 帧时间、FPS、P95、GPU 帧成本、逐进程 GPU 引擎计数器、可见窗口交互延迟 | 每份报告与 HTML 内均显示缺测说明 |

探针自身开销未单独做精确剥离测量，属残余边界：桥接轮询 50ms、进程树扫描 500ms、系统采样默认 1000ms。

## 3. 正式采集结果（隐藏窗口，暖机 2s，间隔 1s）

原始目录：`artifacts/perf-probe/{review-demo,review-live,review-stress-*}`；每轮含 `report.html`、`results.json`、`run.json`、`samples.jsonl`、`samples.csv`、`pipe.jsonl`。

| 运行 | 启动 ms | 样本/快照 | App CPU 中位 % | 采样耗时中位/P95 ms | 进程树 CPU 中位/峰值 % | Private 中位/末次 MiB | WS 中位/末次 MiB | 线程/句柄峰值 | 退出码 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| review-demo（20s，演示数据） | 1196.1 | 20 / 23 | 40.54（合成） | 0.335 / 0.370 | 0.00 / 0.44 | 47.4 / 48.4 | 69.7 / 71.2 | 36 / 455 | 0 |
| review-live（20s，真实采样） | 707.4 | 20 / 23 | 14.38 | 11.657 / 19.767 | 0.09 / 2.82 | 66.0 / 67.8 | 94.5 / 96.3 | 40 / 696 | 0 |
| review-stress-demo（30s，250ms 轮切） | 315.9 | 66 / 70 | 41.22（合成） | 0.330 / 0.370 | 0.00 / 1.03 | 50.4 / 50.5 | 73.9 / 74.0 | 17 / 380 | 0 |
| review-stress-demo-500（20s，500ms 轮切） | 409.8 | 45 / 49 | 41.24（合成） | 0.330 / 0.370 | 0.00 / 0.46 | 49.0 / 49.6 | 71.6 / 72.9 | 20 / 383 | 0 |
| review-stress-live（20s，250ms 轮切） | 442.0 | 45 / 50 | 9.94 | 10.829 / 20.159 | 0.19 / 2.24 | 66.5 / 66.5 | 94.7 / 95.1 | 22 / 617 | 0 |

说明：
- demo 模式的应用快照 CPU/内存/速率是 AWAM 演示采样器的确定性合成值，不可当作真实机器负载；其进程树 Private/WS 仍是真实被测进程值。
- live 模式真实 Windows 采样下，隐藏窗口软件渲染进程的采样耗时中位约 11.7ms（P95 19.8ms），进程树 CPU 中位 0.09%（全 16 逻辑处理器口径，约等于单核 1.4%）；中位与峰值差异来自启动/采样瞬时波动。
- 各轮启动耗时为单次样本，共享主机下波动很大（见 §5 同二进制 A/B 的 242–733ms），不应当作启动优化结论。

## 4. 压测评审：隐藏窗口页面轮切 + 500ms 应用采样

命令（示例）：

```powershell
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --warmup 2 --seconds 30 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review-stress-demo
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --warmup 2 --seconds 20 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review-stress-live
```

- 压测通过 AWAM 命名管道适配器发送 `interval`（设置为 500ms，收到 1 次 interval-ack）并在 9 个页面间循环发送 `navigate`；窗口保持隐藏，不抢桌面焦点。
- 发送/确认：demo 250ms 轮切 **118 发送 / 94 确认**（30s）；demo 500ms 轮切 **43 / 18**（20s）；live 250ms 轮切 **81 / 56**（20s）。确认事件严格按页面循环顺序到达，无乱序；但隐藏窗口下 UI 调度确认速率明显低于命令发送速率，退出前 2.5s 排空窗口仍无法追平队列。
- 采样连续性：stress-demo 30s 收到 66 条暖机后快照（约 2.2 条/s，对应请求的 500ms 间隔），stress-live 收到 45 条（约 2.25 条/s）；全部 `ExitCode=0`，`PipeSnapshots` 与 `Samples` 一致（少量暖机/启动样本差异）。
- 资源趋势：stress-demo Private 50.4 → 50.5 MiB、WS 73.9 → 74.0 MiB；stress-live Private 66.5 → 66.5 MiB、WS 94.7 → 95.1 MiB；无崩溃、无持续增长信号（30s 短窗口，不能替代长时泄漏测试）。
- 评审边界：确认率低反映隐藏窗口调度/退出时积压，不等同于页面功能失败，也不能证明可见窗口导航耗时或帧率；可见窗口交互/渲染压测与 WGC 帧指标仍缺测。若后续需要可见窗口压测，应提供显式 opt-in 并在独立桌面会话执行，避免抢焦点。

## 5. A/B 探针机制验证（同二进制噪声基线）

将同一 AOT 二进制复制为 base / candidate 两份，3 对交替（每对 6s，暖机 2s，demo）：

| Pair | 顺序 | 启动 ms base / candidate | App CPU 中位 % base / candidate | 采样耗时中位 ms base / candidate | Private 中位 MiB base / candidate | WS 中位 MiB base / candidate |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 1 | base → candidate | 733.2 / 410.3 | 40.55 / 40.62 | 0.33 / 0.34 | 47.1 / 46.7 | 71.0 / 69.5 |
| 2 | candidate → base | 308.0 / 242.1 | 40.62 / 40.62 | 0.34 / 0.34 | 47.0 / 47.0 | 69.4 / 69.4 |
| 3 | base → candidate | 257.7 / 318.0 | 40.62 / 40.62 | 0.34 / 0.34 | 47.1 / 47.0 | 69.3 / 69.4 |

配对差值（candidate 相对 base）：启动 −44.0% / −21.4% / +23.4%；采样耗时 +3.0% / 0.0% / 0.0%；Private −0.7% / −0.1% / −0.1%。  
结论：探针的逐对交替、原始记录和配对汇总工作正常；但启动 wall time 在同二进制上也有几十个百分点波动，A/B 报告只提供方向性证据，不做显著性/胜出宣称。产物：`artifacts/perf-probe/review-ab/`（`report.html`、`results.json`、`pair-0x-*`）。

## 6. 复现命令

```powershell
dotnet build Awam.slnx -c Release
dotnet publish src\Awam.App\Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -o artifacts\perf-probe-target
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\verify.ps1 -SkipPreview

tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe collect --exe artifacts\perf-probe-target\Awam.exe --demo --warmup 2 --seconds 20 --interval-ms 1000 --out artifacts\perf-probe\review-demo
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe collect --exe artifacts\perf-probe-target\Awam.exe --warmup 2 --seconds 20 --interval-ms 1000 --out artifacts\perf-probe\review-live
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --demo --warmup 2 --seconds 30 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review-stress-demo
tools\Awam.PerfProbe\bin\Release\net10.0-windows\Awam.PerfProbe.exe stress --exe artifacts\perf-probe-target\Awam.exe --warmup 2 --seconds 20 --cycle-ms 250 --app-interval-ms 500 --interval-ms 1000 --out artifacts\perf-probe\review-stress-live
```

## 7. 许可证与残余限制

- 探针与 AWAM 同为 MIT；Argus 为独立项目（AGPL-3.0-or-later），本项目未复制其源码、图标或图片资源；不把 AWAM 进程级采样与 Argus UI 场景数据直接比较或排名。
- 不能从本报告推导：可见窗口 FPS/帧耗时、GPU 帧成本、可见页面切换延迟、长时间（小时级）内存泄漏、不同 OS/DPI/GPU 的结论、统计显著性。
- 后续建议：有独立安静测试机时补齐可见窗口 WGC/ETW 帧指标、长时驻留与真实用户交互场景，并固定电源计划/CPU 绑核；隐藏窗口压测如需接近真实 UI 调度，应改为显式可见窗口模式。
