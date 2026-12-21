# Awam.PerfProbe

Source-available Windows performance probe for AWAM and arbitrary visible Windows programs (MITNC-1.0, MIT + NO CLAUDE, same license as the main project; MIT-style terms excluding Anthropic/Claude). It does not contain or copy Argus source code.

## What it measures (v0.3.0)

- Startup wall time from process launch until AWAM's opt-in probe adapter sends `ready` (includes runtime init and adapter handshake; not interactive shell-ready latency). For `external`, launch→first visible top-level HWND via user32.
- AWAM app snapshot stream: CPU %, sample duration, process/thread totals, memory/commit totals, disk/network rates and AWAM GPU %, after warm-up.
- Target process tree (root + children, Toolhelp snapshot every 500 ms): CPU % (delta of process CPU time normalized by all logical processors), **per-PID GPU Engine utilization** (`PDH \GPU Engine(*)\Utilization Percentage`, busiest engine percentage via Win32 PDH, no WMI), private bytes, working set, peak working set, threads, handles.
- System CPU busy % (`GetSystemTimes` delta) and available/total physical memory (`GlobalMemoryStatusEx`).
- External target-window state via user32 (`EnumWindows` / `IsWindowVisible` / `IsForegroundWindow` / `GetWindowTextW` / window rect): visible, foreground, minimized, rectangle, title, HWND. Sampled every `--interval-ms`.
- **Visible-window in-process frame telemetry (`--visible`)**: AwAUI `UIHost.FrameCompleted` / `HostFrameStatistics` — observed frames/sec, frame interval P50/P95/P99/max, Build / Paint / Layout / Style / Raster / Total ms, dropped frames. Hidden runs produce 0 visible rendered frames.
- **External WGC capture (automatic for visible targets, internal or external mode)**: `Windows.Graphics.Capture` `Direct3D11CaptureFramePool.CreateFreeThreaded` for the target top-level HWND. Records (a) WGC delivered frame cadence from `Direct3D11CaptureFrame.SystemRelativeTime`, and (b) content-change cadence by copying each frame to a D3D11 staging texture (descriptor from `ID3D11Texture2D::GetDesc`) and comparing a full-frame BGRA pixel hash. Cursor capture is disabled. No code is injected into the target. Hidden/no-visible-window runs have 0 WGC frames with explicit reason.
- **Page navigation latency** (stress mode): `navigate` commands carry ids; AWAM applies `AwamStore.Navigate` on its background adapter thread (same thread-safety model as snapshot publication). For a visible window, an ack is sent only after the next visible rendered frame completes; reports show dispatch ms, navigation→first-frame ms, end-to-end ms, rendered count and timeouts. Hidden windows acknowledge dispatch only (`rendered=false`).

## Explicitly missing / residual boundaries

- **GPU hardware execution-only per-frame cost**: not measured (AwAUI does not expose GPU timestamp queries). Reports provide host UI frame work (Build/Paint/Layout/Raster/Total wall time), external WGC delivered/content-change cadence, and per-process GPU Engine utilization instead.
- **Argus same-scenario pairing**: now supported as same-machine spot-check via `external` + WGC (live, visible default Processes page, matched window size); single-shot short runs are directional, not statistically powered, and do not cover Argus page navigation/fixtures.
- **GPU frame cost attribution**: WGC full-frame pixel hash detects any visual change at WGC delivery resolution (~monitor refresh); it cannot attribute cost to CPU/GPU or detect sub-refresh transients. The probe's staging texture copy/hash adds its own GPU/CPU measurement overhead (same for both compared apps, but not zero).
- Visible-window tests are short (seconds), run on a shared interactive desktop, raise/foreground the target window, and are not long soak/leak tests. A/B remains single-machine directional evidence without statistical significance.

## Isolation and visible mode

Each AWAM run creates a temporary profile folder with its own `preferences.txt` (`--no-history`; hidden start unless `--visible`), a unique `--perf-probe-id` for the single-instance mutex, and a unique named pipe. `LOCALAPPDATA`/`APPDATA` are redirected to the child process.

Default AWAM mode stays hidden (window hides on `Opened`, verified 0 visible samples / 0 frames) and does not take focus; `reduceMotion=true` for the hidden profile. `--visible` shows/raises/topmosts the window (`reduceMotion=false`) and is required for internal frame metrics. `--gpu` selects AWAM's D3D11 renderer; otherwise software rendering (`--software`) is used. Do not run `--visible` or `external` while someone is actively using the desktop.

`external --exe EXE --args="..."` launches any visible GUI EXE (AWAM, Argus, etc.) with a redirected profile if `--isolate-profile` is given, foregrounds/topmosts its main visible window for measurement, samples its process tree/system/GPU/window state and auto-starts WGC capture, then closes/kills it after the run. Outputs go under `--out` (`artifacts/perf-probe/...` by default): `results.json`, `report.html`, `samples.csv`, `frames.csv`, `navigation.csv`, `wgc_frames.csv`, per-run `run.json`, `samples.jsonl`, `pipe.jsonl`, `profile/`.

## Commands

```powershell
dotnet build src\Awam.App\Awam.App.csproj -c Release
dotnet publish src\Awam.App\Awam.App.csproj -c Release -r win-x64 -p:AwamNativeAot=true -o artifacts\perf-probe-target
dotnet run --project tools\Awam.PerfProbe -c Release -- --help

# Baseline collection (hidden window; default finds the Release Awam.exe)
dotnet run --project tools\Awam.PerfProbe -c Release -- collect --demo --warmup 2 --seconds 30 --out artifacts\perf-probe\baseline

# Visible-window collection: internal AwAUI frame telemetry + automatic external WGC
dotnet run --project tools\Awam.PerfProbe -c Release -- collect --visible --demo --warmup 2 --seconds 12 --out artifacts\perf-probe\visible-demo

# Visible-window navigation stress (500 ms app sampling, 250 ms page cycle), software / D3D11
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --visible --demo --warmup 3 --seconds 15 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\visible-stress
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --visible --gpu --demo --warmup 3 --seconds 12 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\visible-stress-gpu

# External visible target with WGC (e.g. Argus isolated identifier; use --args= when value starts with --)
dotnet run --project tools\Awam.PerfProbe -c Release -- external --exe F:\gitlab\argus-benchmark\target\native-validation\argus-source-final\argus.exe "--args=--identifier dev.argus.taskmanager.test.pair --width 1280 --height 840 --stop-after 60" --warmup 3 --seconds 12 --out artifacts\perf-probe\external-argus

# Alternating multi-pair A/B between two executables containing the AWAM probe adapter
dotnet run --project tools\Awam.PerfProbe -c Release -- ab --base artifacts\base\Awam.exe --candidate artifacts\candidate\Awam.exe --pairs 5 --seconds 30 --demo --out artifacts\perf-probe\ab
```

`--args=` (equals form) is required when the argument value itself starts with `--`. `ab` alternates base/candidate order every pair, records paired deltas and median deltas, and never claims statistical significance. Explain missing metrics in reports; never infer FPS from CPU time or GPU frame cost from utilization alone.

## Protocol notes

- AWAM bridge flags: `--perf-probe-pipe NAME --perf-probe-id ID --perf-probe-profile DIR [--perf-probe-demo] [--perf-probe-visible]`, plus normal `--gpu`/`--software`.
- The bridge polls `MonitorEngine.LastSnapshot` every 50 ms and drains a 4096-entry frame ring to pipe lines off the UI thread; it does not serialize frame telemetry on the sampler/render hot path.
- Commands: `ping`, `status`, `scenario`, `navigate` (id + page), `interval` (500/1000/2000/5000 ms via `AwamStore.SetInterval`), `stop`. Visible navigation acks wait for the next visible rendered frame (5 s timeout).
- A/B noise: single-machine paired runs are directional evidence only. Keep OS/DPI, data source, renderer, interval and app flags identical within a pair set.

## License

MITNC-1.0 (MIT + NO CLAUDE, `LicenseRef-MITNC-1.0`, source-available; see the repository root `LICENSE` file). Argus is a separate AGPL-3.0-or-later project; none of its source, icons or images are copied here. `external` launches a user-supplied executable without linking or copying its code.
