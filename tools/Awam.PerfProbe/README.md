# Awam.PerfProbe

Open-source Windows performance probe for AWAM (MIT, same license as the main project). It does not contain or copy Argus source code.

## What it measures (v0.2.0)

- Startup wall time from process launch until AWAM's opt-in probe adapter sends `ready` (includes runtime init and adapter handshake; not interactive shell-ready latency).
- AWAM app snapshot stream: CPU %, sample duration, process/thread totals, memory/commit totals, disk/network rates and AWAM GPU %, after warm-up.
- Target process tree (root + children, Toolhelp snapshot every 500 ms): CPU % (delta of process CPU time normalized by all logical processors), **GPU Engine utilization per PID** (`PDH \GPU Engine(*)\Utilization Percentage`, busiest engine percentage via Win32 PDH with no WMI), private bytes, working set, peak working set, threads, handles.
- System CPU busy % (`GetSystemTimes` delta) and available/total physical memory (`GlobalMemoryStatusEx`).
- External target-window state via user32 (`EnumWindows` / `IsWindowVisible` / `IsForegroundWindow`): visible, foreground, minimized, client window rectangle. Sampled every `--interval-ms`.
- **Visible-window frame telemetry (`--visible`)**: AWAM's AwAUI `UIHost.FrameCompleted` / `HostFrameStatistics` in-process metrics — observed frames/sec, frame interval P50/P95/P99/max, UI frame work P50/P95 for Build / Paint / Layout / Style / Raster / Total ms, dropped frames, and whether each frame was visible/rendered. Hidden runs do not produce visible rendered frames.
- **Page navigation latency** (stress mode): probe sends `navigate` commands with ids; AWAM applies `AwamStore.Navigate` on its background adapter thread (the same thread-safety model as snapshot publication), and for a visible window acknowledges only after the next **visible rendered frame** completes. Report includes dispatch ms, navigation→render ms, end-to-end ms, rendered count and timeouts. Hidden windows acknowledge dispatch only (`rendered=false`).

## Explicitly missing / residual boundaries

These remain marked missing in every report:

- **External WGC / D3D framebuffer capture**: not implemented. FPS / frame interval P95 comes from AWAM's in-process AwAUI host frame statistics, not from Windows Graphics Capture or an external compositor hook; it cannot measure Argus frames or external presentation latency.
- **GPU hardware execution-only per-frame cost**: not measured (AwAUI does not expose GPU timestamp queries). Reports provide UI frame work (Build/Paint/Layout/Raster/Total wall time on the host thread) and per-process GPU Engine utilization instead. Raster ms in `--gpu` mode is the host-side raster/submit stage, not isolated GPU execution time.
- **Argus same-scenario external pairing**: not implemented. Argus `result.json` from the prior benchmark has `captureReady=false` / `observedFrames=null`, so there is no valid paired frame dataset against AWAM.
- Visible-window stress is short-duration (tens of seconds), runs on a shared interactive desktop, and is not a long soak/leak test. A/B remains single-machine directional evidence without statistical significance.

## Isolation and visible mode

Each run creates a temporary profile folder with its own `preferences.txt` (`--no-history`; hidden start unless `--visible`), a unique `--perf-probe-id` for the single-instance mutex, and a unique named pipe. `LOCALAPPDATA`/`APPDATA` are redirected to the child process.

Default mode stays hidden (window hides on `Opened`, verified 0 visible samples / 0 frames) and does not take focus; `reduceMotion=true` for the hidden profile. `--visible` shows/raises the window (`Topmost` + `Activate` during the run), sets `reduceMotion=false`, and is required for real frame metrics. Do not run `--visible` while someone is actively using the desktop. `--gpu` selects AWAM's D3D11 renderer; otherwise software rendering is used (`--software`). Outputs go under `--out` (`artifacts/perf-probe/...` by default): `results.json`, `report.html`, `samples.csv`, `frames.csv`, `navigation.csv`, per-run `run.json`, `samples.jsonl`, `pipe.jsonl`, `profile/`.

## Commands

```powershell
dotnet build src\Awam.App\Awam.App.csproj -c Release
dotnet publish src\Awam.App\Awam.App.csproj -c Release -r win-x64 -p:AwamNativeAot=true -o artifacts\perf-probe-target
dotnet run --project tools\Awam.PerfProbe -c Release -- --help

# Baseline collection (hidden window; default finds the Release Awam.exe)
dotnet run --project tools\Awam.PerfProbe -c Release -- collect --demo --warmup 2 --seconds 30 --out artifacts\perf-probe\baseline

# Visible-window collection: FPS / frame interval P95 / frame work + window state
dotnet run --project tools\Awam.PerfProbe -c Release -- collect --visible --demo --warmup 2 --seconds 12 --out artifacts\perf-probe\visible-demo

# Visible-window navigation stress (500 ms app sampling, 250 ms page cycle), software renderer
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --visible --demo --warmup 3 --seconds 15 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\visible-stress

# Same with D3D11 GPU renderer: verifies per-process GPU Engine counters
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --visible --gpu --demo --warmup 3 --seconds 12 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\visible-stress-gpu

# Hidden-window stress: verifies background sampling + dispatch without rendered frames
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --demo --warmup 2 --seconds 8 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\hidden-stress

# Alternating multi-pair A/B between two executables containing the probe adapter
dotnet run --project tools\Awam.PerfProbe -c Release -- ab --base artifacts\base\Awam.exe --candidate artifacts\candidate\Awam.exe --pairs 5 --seconds 30 --demo --out artifacts\perf-probe\ab
```

`ab` alternates base/candidate order every pair, records paired deltas and median deltas, and never claims statistical significance. Explain missing metrics in reports; never infer FPS from CPU time or GPU frame cost from utilization alone.

## Protocol notes

- AWAM bridge flags: `--perf-probe-pipe NAME --perf-probe-id ID --perf-probe-profile DIR [--perf-probe-demo] [--perf-probe-visible]`, plus normal `--gpu`/`--software`.
- The bridge polls `MonitorEngine.LastSnapshot` every 50 ms and drains a 4096-entry frame ring to pipe lines off the UI thread; it does not serialize frame telemetry on the sampler/render hot path.
- Commands: `ping`, `status`, `scenario`, `navigate` (id + page), `interval` (500/1000/2000/5000 ms via `AwamStore.SetInterval`), `stop` (normal exit). `navigate` applies `AwamStore.Navigate` on the adapter thread and records dispatch/render timings; visible acks wait for the next visible rendered frame (5 s timeout).
- A/B noise: single-machine paired runs are directional evidence only. Keep OS/DPI, data source, renderer, interval and app flags identical within a pair set.

## License

MIT. See the repository root `LICENSE` file. Argus is a separate AGPL-3.0-or-later project; none of its source, icons or images are copied here.
