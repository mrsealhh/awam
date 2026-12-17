# Awam · Awa Task Manager

**English** | [简体中文](README.md) | [한국어](README.ko.md)

> A desktop task manager built with AwAUI and [AwA.Arc](https://awaui.com/arc/llms.txt). Written in C# with a pure code-first UI and inspired by [Argus](https://github.com/Ray-lea/Argus).

![Awam process page in the default light theme, showing the app icon and commit memory column](https://github.com/mrsealhh/awam/releases/download/v0.13.0/processes-light.png)

## Overview

**Awam (Awa Task Manager)** is an independent **C# / AwAUI replica-validation project** of [Argus](https://github.com/Ray-lea/Argus). It is not Argus, and is not affiliated with or endorsed by Argus or the AwAUI team. Awam is released under the **MIT** license. It does not copy Argus source code, icons, or image assets: the app icon comes from the project's original green pulse PNG, UI icons come from `AwAUI.Icons.Lucide` and project-drawn SVG, and live process icons are extracted from local executable files through the Windows Shell / native APIs.

Current version: **v0.16.0** — adds **Windows Task Manager replacement** (optional setting backed by the IFEO `taskmgr.exe` `Debugger` entry, with admin checks, third-party configuration conflict protection and one-click restore); global **Shift + Space + Space** quick-open shortcut to show and activate the main window (double-tap Space, ignoring auto-repeat and Shift release); stronger **glass-theme flicker fix and eye-comfort palettes** (no background blur filter, backdrop-filter or page/transition animations; opaque root background and near-solid cards/floating surfaces with muted low-saturation glass palettes); optional **desktop card widget** (the tray trend card in a borderless, draggable, top-most window defaulting to the top-right work-area corner with persisted position, multi-monitor and DPI clamping); plus **startup and tab performance improvements** (deferred sampler with parallel warmup, background hardware discovery, native adapter fast path, static animation-free tab highlight), the v0.15.0 My Favorites page, and the v0.14.x card menus, hardware panel, frosted glass themes and pinned AwAUI 0.2.22 source submodule

- **v0.14.0 card menus, glass themes & frozen tab switching**: process and tray right-click menus are now compact card matrices with dynamic viewport clamping and auto-flip above the cursor; the local machine hardware panel (CPU/RAM/GPU/disks/network/OS) is restored in the process sidebar and toggled by the nav icon; 6 frosted glass themes (Aurora, Frost, Obsidian, Rose, Ocean, Mint) add configurable background style (theme/mesh/grid/solid/local image), color, opacity, blur and dim controls persisted in `preferences.txt`; AwAUI is now built from the pinned 0.2.22 source submodule; visible-window navigation stress shows tab-switch render median reduced from ~32 ms to ~14 ms with FPS up and p99 frame interval down.
- **v0.13.0 columns, devices & startup coverage**: dark-theme scrollbars now use thin theme-colored thumb/track styling; the process table adds **I/O** (read + write + other bytes/s) and **Network** (per-PID receive/send via a private ETW kernel-network session) columns plus an optional **Handles** column; the Performance sidebar groups individual physical disks and network adapters (each with its own sparkline and focused chart/detail view); Startup now lists Run keys, Startup-folder shortcuts and packaged app startup tasks (17 entries on the test machine) with real icons, friendly names, publishers, accurate locations and missing-target warnings.
- **v0.12.1 UI fix & performance**: the Performance page bottom stats now fill the card — the CPU page adds separate Disk (read/write) and Network (receive/send) sections, and Memory/Disk/Network/GPU stats span the full width without clipping; the device rail labels are simplified to Disk/Network. Includes chunk-wise History queries, much lower-allocation ProcessViewLogic application rows, and a smaller NativeAOT package (~14.9 MB to ~13.2 MB).
- **v0.12.0 process inspector**: new Handles and Fingerprint tabs in the process detail pane; handle enumeration resolves object types and safe names on demand, fingerprints compute SHA-256 and Authenticode metadata with a bounded 64-entry cache, and neither path touches periodic sampling; adds tests and an `Awam.Bench` inspector benchmark.
- **v0.11.0 multi-platform release**: Windows NativeAOT (`Awam.exe`), macOS `.app` (arm64 / x64, NativeAOT) and Linux x64 (`Awam-linux-x64.tar.gz`, NativeAOT, live `/proc` sampler) are published from one tag. Redesigned monitoring UI (metric rail with mini charts, windowed process table over 100 rows, bounded render caches and cached chart geometry), launch at login, start hidden, background low-power sampling when hidden/minimized, macOS menu-bar hover trend card with dock menu-bar-only mode, and click a CPU core to inspect its single-core chart. Keeps the v0.10.1 Atom-feed updater (no REST API 403).
- **Process page**: app grouping with parent/group aggregation, real exe process icons, **13 columns** (8 default: Name/PID/CPU/Memory/Disk read/Disk write/**I/O**/**Network**; optional Commit/GPU/Threads/**Handles**/Priority), sorting, drag-to-reorder, right-edge resizing, and a horizontal scrollbar when columns exceed the viewport. Per-process I/O combines read + write + other bytes; per-process network is attributed by PID from a private ETW kernel-network session and degrades to zero if ETW rights are unavailable.
- **Predictable resize**: beginning a resize freezes the flexible Name column at its measured rendered width so only the dragged boundary moves; pointer capture keeps dragging smooth outside the header.
- **Process multi-select & rules**: Ctrl/Shift+click selects a range or several processes; a selection bar ends selected processes, sets low/normal/high priority, toggles efficiency mode or clears selection (Delete/Esc shortcuts included). Right-click Startup rules save per-executable launch priority/efficiency mode to local `preferences.txt` and apply once to each new live process; Settings lists and removes rules. Windows global `Ctrl+Alt+Esc` shows/hides the main window.
- **v0.10.0 UI & memory fixes**: title-bar always-on-top pin; fixed custom tray icon (`ICONINFO` layout) so the green performance glyph renders correctly; ClearType subpixel text via `TextAntialiasingMode.Auto` and the software renderer by default (`--gpu` opts into Direct3D 11); workstation non-concurrent GC, `RetainVM=false` and `ConserveMemory=5` lower resident memory.
- **v0.10.1 auto-update 403 fix**: update checks now read the GitHub Releases Atom feed (`releases.atom`) by default, avoiding the unauthenticated REST API 60-requests/hour limit and HTTP 403 on shared IPs; the REST API remains only as a fallback. Atom parsing extracts the release tag, title, plain-text notes and deterministic `Awam.exe` download URL.
- **UI polish & C# optimizations**: default window is taller (1280×840), text uses grayscale antialiasing with opacity-only page transitions for sharper glyphs, Services / Startup / Connections / Files tables also support drag-reorder, right-edge resize and horizontal scroll, sampling curves scroll continuously at ~30 fps via paint-only invalidation, history storage is compacted to 22 bytes per sample (~57 MB for 30 days at 1 Hz), and NativeAOT drops to ~13.5 MiB.
- **Close behavior**: closing the main window minimizes to the system tray by default; Settings → Close behavior can switch to **Exit directly**. Tray → Exit always quits.
- **Tray hover widget**: hover the tray icon for a compact **Bento-grid mini trend card** in a macOS-widget / Linear-minimal style. CPU, memory, GPU, and network tiles show 60-second realtime sparklines with soft gradient fills, plus disk read/write in the footer. Supports Simplified Chinese, English, Korean, light and dark themes.
- **Header language switch**: a globe button (`中文` / `EN` / `한국어`) cycles languages from the main header and persists the choice.
- **macOS & Arc**: merged upstream PR #1 with AwAUI 0.2.19 + AwA.Arc Primitives 0.1.9, Arc design controls, native macOS monitoring (Mach / libproc / clang bridge), and artifact cleanup (generated screenshots and binaries are no longer tracked); package versions are centrally managed via `Directory.Packages.props`.
- **Other tools**: Performance, History (30-day local journal + CSV export), Services, Startup, Connections, Files, Settings, About, software update center, leak hints, context menus, diagnostics export, and NativeAOT publishing.
- **C# 15 skill & low-allocation optimizations**: vendored `.agents/skills/csharp-15` (`SKILL.md` + 8 references); uses C# 15 collection-expression arguments `[with(capacity: …)]` / `[with(comparer), …]` to pre-size hot lists and sets, labeled `continue` in PDH GPU instance scanning, and direct-to-array process filtering without an intermediate `List<T>`, with `<LangVersion>15</LangVersion>` and `.editorconfig` IDE0410 guidance.
- **.NET 11 evaluation**: managed micro-benchmarks improved ~15–25% on .NET 11, while the real native sampling path showed no stable end-to-end gain; Awam v0.8.0 keeps `net10.0-windows` as the target framework while compiling with the .NET 11 SDK / C# 15.

## Argus replica-validation notice

### Reproducible performance evaluation

The repository includes `scripts/compare-performance.ps1`. It reruns the AWAM Release sampler/core microbenchmarks locally, consumes `result.json` from Argus's official window probe, and produces a standalone HTML report:

```powershell
scripts/compare-performance.ps1 -ArgusResult F:\path\to\argus\target\native-validation\run\result.json -ArgusCommit <source commit SHA>
```

The report keeps AWAM sampler benchmarks separate from Argus UI-scene measurements. If an AWAM page-control adapter, matching fixture, or valid graphics capture is unavailable, paired A/B, FPS, and P95 are marked unpaired/missing rather than used to infer a winner. Build Argus and its probe from the official repository using its documentation; this repository does not include Argus source or binaries. See [`scripts/compare-performance.ps1`](scripts/compare-performance.ps1) and the [official Argus performance guide](https://github.com/Ray-lea/Argus/blob/main/docs/development/performance.md) for inputs and methodology.

- **Argus** is a modern Windows task manager by [Ray-lea](https://github.com/Ray-lea) built with **Rust + GPUI Kit** under **AGPL-3.0-or-later**: <https://github.com/Ray-lea/Argus>.
- **Awam** only references Argus's public product shape, page information architecture, and interaction layout for an independent implementation. No Rust source, icons, or image assets from Argus are copied into this repository. The name "Argus" and related links are used only to describe the replica target and give credit; all rights belong to their original author. If you are the Argus author and want the reference adjusted, please open an Issue.

## Screenshots

Headless previews are rendered by `tools/Awam.Preview` (1600×1000, `HeadlessPlatform + SoftwareRenderBackend`, deterministic demo data, AwAUI diagnostics **0 warnings / 0 errors**).

| Process page (default light · app icon + commit memory) | Process page (app context menu) |
| --- | --- |
| ![Process page light](https://github.com/mrsealhh/awam/releases/download/v0.13.0/processes-light.png) | ![App context menu](https://github.com/mrsealhh/awam/releases/download/v0.13.0/processes-context.png) |

| Tray hover mini trend card (Bento Grid preview) | Real desktop · tray hover card (NativeAOT window) |
| --- | --- |
| ![Tray hover card](https://github.com/mrsealhh/awam/releases/download/v0.13.0/tray-card.png) | ![Desktop tray hover card](https://github.com/mrsealhh/awam/releases/download/v0.13.0/desktop-tray-card.png) |

| Real desktop · narrow window horizontal scrollbar | Real desktop · demo window |
| --- | --- |
| ![Horizontal scrollbar](https://github.com/mrsealhh/awam/releases/download/v0.13.0/desktop-table-scroll.png) | ![Desktop demo](https://github.com/mrsealhh/awam/releases/download/v0.13.0/desktop-demo.png) |

| Korean settings | Software update center |
| --- | --- |
| ![Korean settings](https://github.com/mrsealhh/awam/releases/download/v0.13.0/settings-ko.png) | ![Update center](https://github.com/mrsealhh/awam/releases/download/v0.13.0/update-center.png) |

More headless previews (23 PNGs across Simplified Chinese, English, and Korean) are generated locally by `scripts/render-screenshots.ps1` under `artifacts/`.

## Quick start

### Windows

Requires Windows 10 22H2+ / Windows 11 and the **.NET 11 SDK** (C# 15; targets `net10.0-windows`, NativeAOT-capable).

```powershell
# Live system data (default)
dotnet run --project src/Awam.App -c Release

# Demo data with 24 h of synthetic history (great for quickly exploring charts/GPU)
dotnet run --project src/Awam.App -c Release -- --demo

# Apple silicon Macs default to Metal. Elsewhere use --gpu to opt in; --software always takes precedence.
dotnet run --project src/Awam.App -c Release -- --gpu

# Disable local history persistence
dotnet run --project src/Awam.App -c Release -- --no-history

# Specify UI language at startup: zh | en | ko (also zh-CN / en-US / ko-KR)
dotnet run --project src/Awam.App -c Release -- --lang ko
```

### macOS

Install the .NET 10 SDK and Xcode Command Line Tools (`xcode-select --install`):

```sh
dotnet run --project src/Awam.App -c Release -- --no-history
# Or build a self-contained locally signed .app
./scripts/package-macos.sh
open bin/osx-arm64/Awam.app
```

The script selects the current Mac architecture; Intel outputs to `bin/osx-x64/Awam.app`. Apple Silicon is the verified target. Local signing is for personal use; public distribution still requires Developer ID signing and Apple notarization. macOS updates open the release page rather than downloading the Windows package.

### Linux

The `Awam-linux-x64.tar.gz` release asset is a single NativeAOT binary for x64 and needs an X11 or Wayland desktop session with OpenGL ES 3 (standard on mainstream desktops):

```sh
tar -xzf Awam-linux-x64.tar.gz
./Awam --no-history
```

Linux live sampling reads `/proc` directly (processes, total and per-core CPU, memory, disk, network; no GPU or temperature sensors). Services, Startup, Connections and Files pages show an unsupported notice on Linux. Build with `dotnet publish src/Awam.App -c Release -r linux-x64 -p:AwamNativeAot=true`.

### Build, test, and verify

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release

# Release tests (132 cases)
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release

# One-shot verification: Release build → tests → perf gate → 23 headless screenshots
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1

# NativeAOT single-file publish (win-x64)
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:AwamNativeAot=true -o artifacts/publish-aot
```

Performance gate budgets: PDH ≤ 12 ms / 512 B per sample; native sampler ≤ 60 ms / 200 B per process (allocations are the primary gate; time budgets are generous to tolerate CI noise).

### Windows client performance probe and stress runner

The open-source probe lives in `tools/Awam.PerfProbe` (MIT, same as the project; no Argus code). It launches an isolated AWAM test instance (separate single-instance identifier, preference copy, `--no-history`) through AWAM's opt-in named-pipe adapter, and collects startup wall time, AWAM app snapshots or external process trees, target CPU / per-PID GPU Engine (Win32 PDH, no WMI) / private bytes / working set / threads / handles, system CPU/memory and external window visibility/foreground/size/title. Raw JSONL/CSV (`frames.csv`, `navigation.csv`, `wgc_frames.csv`), `results.json` and an inline bar-chart HTML report are written under `artifacts/perf-probe/`. Default hidden mode does not take focus. `--visible` raises/topmosts the test window and records AwAUI in-process frame telemetry (observed FPS, frame interval P50/P95/P99, Build/Paint/Layout/Raster/Total ms, dropped frames) plus navigation dispatch→first-rendered-frame latency; `--gpu` selects D3D11 (mutually exclusive with `--software`). **External WGC**: `Windows.Graphics.Capture` observes any visible target window (AWAM or an `external --exe ...` target such as Argus) for delivered frame cadence (`SystemRelativeTime`) plus a D3D11 staging-texture full-frame pixel hash for actual content-change FPS/interval, without injecting into the target.

```powershell
dotnet build Awam.slnx -c Release
dotnet publish src\Awam.App\Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -o artifacts\perf-probe-target

# Visible-window collection: internal AwAUI frame telemetry + automatic external WGC
dotnet run --project tools\Awam.PerfProbe -c Release -- collect --visible --demo --warmup 2 --seconds 12 --out artifacts\perf-probe\visible
# Visible-window cyclic navigation stress (software / D3D11)
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --visible --demo --warmup 3 --seconds 15 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\stress
dotnet run --project tools\Awam.PerfProbe -c Release -- stress --visible --gpu --demo --warmup 3 --seconds 12 --cycle-ms 250 --app-interval-ms 500 --out artifacts\perf-probe\stress-gpu
# External target + WGC (pair Argus without an AWAM adapter; use --args=... when value starts with --)
dotnet run --project tools\Awam.PerfProbe -c Release -- external --exe F:\gitlab\argus-benchmark\target\native-validation\argus-source-final\argus.exe "--args=--identifier dev.argus.taskmanager.test.pair --width 1280 --height 840 --stop-after 60" --warmup 3 --seconds 12 --out artifacts\perf-probe\external-argus
# Alternating multi-pair A/B between two AWAM executables containing the probe adapter
dotnet run --project tools\Awam.PerfProbe -c Release -- ab --base artifacts\base\Awam.exe --candidate artifacts\candidate\Awam.exe --pairs 5 --seconds 30 --demo --out artifacts\perf-probe\ab
```

Keep OS/DPI, sampling interval, data source, renderer and feature flags identical within an A/B set; external cross-app comparisons also align window size, theme, language, live page and interaction script. Reports record system/process load, window visibility/foreground samples, executable SHA-256, internal-frame and WGC delivered/content-change metrics and paired deltas; single-machine short runs and A/B are directional evidence only, never statistical-significance or overall-winner claims. **Still missing**: GPU hardware execution-only frame cost (no GPU timestamp queries; reports provide UI frame work, external WGC cadence and per-process GPU Engine utilization); per-frame pixel diff cannot attribute CPU/GPU cost or catch sub-refresh transients and staging copy adds probe overhead; single-shot 12–15s external pairings do not cover Argus page navigation/fixtures or long-soak leaks. `--visible`/`external` raise and foreground a window; do not run while the desktop is in active use. See [docs/PERF_PROBE_STRESS_REVIEW.md](docs/PERF_PROBE_STRESS_REVIEW.md).

## Architecture and data flow
## Architecture and data flow

- **Core (`src/Awam.Core`)**: platform samplers (`WindowsSystemSampler`, `MacSystemSampler`, demo sampler), `MonitorEngine`, immutable `MonitorSnapshot`, `HistoryStore` + 30-day `HistoryJournal`, `LeakTracker`, `ProcessCatalog`, localization, formatting, preferences, and the dependency-free update client (WinHTTP + tiny JSON reader).
- **App (`src/Awam.App`)**: AwAUI code-first components (`Shell`, pages, dialogs, charts, tray card/host), pure `State<T>` store, virtualized process table, custom chart renderer (`DrawingSystem`), `WindowsTraySurface` hover support, single-instance guard, and app icon pipeline.
- **Cross-platform**: `Directory.Build.props` selects the target framework; `Awam.Core/MacOS/Native.m` compiles into `libawam.dylib` on macOS and wraps Mach / libproc / network interfaces / icon reading.
- **ArcDesign**: unified theme, density, controls, and motion for desktop, headless preview, and tests; the "Reduce motion" setting disables Arc transitions.
- **Headless tooling**: `tools/Awam.Preview` renders deterministic screenshots; `tools/Awam.Bench` measures sampler/allocations; `tests/Awam.Tests` covers core logic, real event-level UI interaction, rendering smoke tests, and tray/single-instance behavior.

## Project structure

```text
src/Awam.Core/        sampling, history journal, leak detection, catalogs, localization, updates
src/Awam.App/         pure C# AwAUI UI, pages, charts, tray icon/card, title bar, settings
src/Awam.Core/MacOS/  Objective-C native bridge for Mach/libproc/network/icons
tests/Awam.Tests/     xUnit tests + headless session helpers + event-level UI tests
tools/Awam.Preview/   deterministic headless screenshot renderer
tools/Awam.Bench/     performance probe / allocation benchmarks
scripts/              verify, perf gate, screenshot renderer, macOS packaging
```

## Verification (v0.13.0)

| Item | Result |
| --- | --- |
| Automated tests | **132 / 132 passed** in Release and Debug (new tests cover I/O/network/handles sorting and aggregation, device history, PDH per-device arrays, ETW sampler safety, three-source startup catalog/friendly metadata, process column picker and performance grouping) |
| Localization audit | three-language `LocalizationTests` pass with `MissingKeys` empty (new startup locations/hints/errors, I/O, network, handles, grouped rail and missing-target/managed notes translated) |
| `scripts/verify.ps1` | Exit code 0; Release build 0 warnings 0 errors; perf gate PASSED (PDH **2.92 ms / 0 B** per sample; native **12.19 ms / 137.4 B per process**, **576 processes**); **23** headless screenshots with `warnings=0, errors=0` |
| NativeAOT (win-x64) | `artifacts/publish-aot/Awam.exe` — **13,450,752 bytes (~12.8 MiB)**, version 0.13.0.0; only **+289,280 B / +2.2%** vs v0.12.1 (the Startup manifest scanner is a tiny built-in tokenizer instead of `System.Xml.Linq`, avoiding ~3.7 MB of XML stack growth) |
| New sampling cost | PDH wildcard per-disk/per-adapter parsing remains **0 B/sample** (2.92–3.51 ms/sample, 12 ms budget); native sampling adds three double fields per process plus small device arrays: **112.6 → 137.4 B/process** (+24.8 B, 200 B budget); ETW runs on a separate below-normal-priority thread with local batching/256-event flushes and a once-per-tick shared-map drain. On this machine live probing attributed receive/send traffic across 12 PIDs at the same order of magnitude as system totals after the first flush |
| Live data check | **17 startup items** (13 Run + Startup folder `EmEditor.lnk` + 3 packaged tasks: Terminal/ChatGPT/Intel Graphics; names, publishers, icons, locations and the missing AutoGLM target warning verified); Performance rail shows 2 physical disks and 1 active adapter (with total entries retained when lists are empty) |
| Multi-platform release | `Awam-macos-arm64.zip`, `Awam-macos-x64.zip` (NativeAOT `.app`) and `Awam-linux-x64.tar.gz` (NativeAOT single binary) built by the `platforms` workflow and attached to the v0.13.0 release |
| GitHub Actions | `main` CI green; `platforms` workflow builds all three platforms |

### v0.12.1 verification (summary)

- 127 / 127 tests passed; `verify.ps1` perf gate PDH 2.69 ms / 0 B, native 11.12 ms / 112.6 B per process (569 processes); 23 screenshots 0 warnings/errors; NativeAOT 13,161,472 bytes, version 0.12.1.0.

## Roadmap

See the Chinese [README.md](README.md) for the full development history and the detailed optimization report, and [`docs/ARGUS_COMPARISON.md`](docs/ARGUS_COMPARISON.md) for the item-by-item Argus feature matrix plus C# low-memory / small-package plan. Near-term focus: reduced sampling overhead on the hot path, deeper Windows/macOS parity for hardware sensors, richer process/service actions, and packaging polish.

## License and acknowledgements

- **Awam source code**: MIT, see [LICENSE](LICENSE).
- **Argus**: [Ray-lea/Argus](https://github.com/Ray-lea/Argus), Rust + GPUI Kit, AGPL-3.0-or-later — independent replica target, not affiliated.
- **AwAUI**: <https://awaui.com/> · docs <https://awaui.com/docs/build-with-ai> · <https://awaui.com/llms.txt>.
- **AwA.Arc**: <https://awaui.com/arc/llms.txt>.
- NuGet packages and icons used by this project are provided by their respective authors (AwAUI, xUnit, Lucide, etc.); process icons are read from local executable files through Windows Shell APIs.
