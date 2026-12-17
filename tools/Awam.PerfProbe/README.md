# Awam.PerfProbe

Open-source Windows performance probe for AWAM (MIT, same license as the main project). It does not contain or copy Argus source code.

## What it measures

- Startup wall time from launch until AWAM's opt-in probe adapter sends `ready` (includes runtime init and adapter handshake; not interactive shell-ready latency).
- AWAM app snapshot stream: CPU %, sample duration, process/thread totals, memory/commit totals, disk/network rates and AWAM GPU %, after warm-up.
- Target process tree (root + children, Toolhelp snapshot): CPU % (delta of process CPU time normalized by all logical processors), private bytes, working set, peak working set, threads, handles.
- System CPU busy % (`GetSystemTimes` delta) and available/total physical memory (`GlobalMemoryStatusEx`).

Missing in v1 (reported explicitly in every report):

- WGC / D3D frame timing: FPS, frame P95, GPU frame cost.
- Per-process GPU engine counters.
- Visible-window interaction/render latency. Hidden-window navigation stress is not a frame-rate benchmark.

## Isolation

Each run creates a temporary profile folder with its own `preferences.txt` (`--no-history`, hidden start), a unique `--perf-probe-id` for the single-instance mutex, and a unique named pipe. `LOCALAPPDATA`/`APPDATA` are redirected to the child process. The test window is hidden and normally does not take focus. Outputs go under `--out` (`artifacts/perf-probe/...` by default): `results.json`, `report.html`, `samples.csv`, per-run `run.json`, `samples.jsonl`, `pipe.jsonl`, `profile/`.

## Commands

```powershell
dotnet build Awam.slnx -c Release
dotnet run --project tools\Awam.PerfProbe -c Release -- --help

# Baseline collection (default finds the Release Awam.exe)
dotnet run --project tools\Awam.PerfProbe -c Release -- collect --demo --warmup 2 --seconds 30 --out artifacts\perf-probe\baseline

# Hidden-window navigation stress: 500 ms app sampling + cyclic page navigation
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --demo --warmup 2 --seconds 30 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\stress

# Alternating multi-pair A/B between two executables containing the probe adapter
dotnet run --project tools\Awam.PerfProbe -c Release -- ab --base artifacts\base\Awam.exe --candidate artifacts\candidate\Awam.exe --pairs 5 --seconds 30 --demo --out artifacts\perf-probe\ab
```

`ab` alternates base/candidate order every pair, records paired deltas and median deltas, and never claims statistical significance. Explain missing metrics in reports; never infer FPS from CPU time.

## Protocol notes

- AWAM bridge flags: `--perf-probe-pipe NAME --perf-probe-id ID --perf-probe-profile DIR [--perf-probe-demo]`. Probe launches with `--no-history --software` (or `--gpu`).
- The bridge polls `MonitorEngine.LastSnapshot` every 50 ms and writes JSON lines asynchronously; it does not serialize on the sampler thread.
- Commands: `ping`, `status`, `scenario`, `navigate` (page), `interval` (500/1000/2000/5000 ms; applied through `AwamStore.SetInterval`), `stop` (requests normal exit).
- Stress mode: hidden window, cyclic navigation over 9 pages, configurable cycle and sampling interval; report shows commands sent/acknowledged, interval acknowledgements, snapshots and resource metrics.
- A/B noise: single-machine paired runs are directional evidence only. Keep OS/DPI, data source, renderer, interval and app flags identical within a pair set.

## License

MIT. See the repository root `LICENSE` file. Argus is a separate AGPL-3.0-or-later project; none of its source, icons or images are copied here.
