# Awam · Awa Task Manager

**English** | [简体中文](README.md) | [한국어](README.ko.md)

> A desktop task manager built with AwAUI and [AwA.Arc](https://awaui.com/arc/llms.txt). Written in C# with a pure code-first UI and inspired by [Argus](https://github.com/Ray-lea/Argus).

![Awam process page in the default light theme, showing the app icon and commit memory column](https://github.com/mrsealhh/awam/releases/download/v0.12.1/processes-light.png)

## Overview

**Awam (Awa Task Manager)** is an independent **C# / AwAUI replica-validation project** of [Argus](https://github.com/Ray-lea/Argus). It is not Argus, and is not affiliated with or endorsed by Argus or the AwAUI team. Awam is released under the **MIT** license. It does not copy Argus source code, icons, or image assets: the app icon comes from the project's original green pulse PNG, UI icons come from `AwAUI.Icons.Lucide` and project-drawn SVG, and live process icons are extracted from local executable files through the Windows Shell / native APIs.

Current version: **v0.12.1**

- **v0.12.1 UI fix & performance**: the Performance page bottom stats now fill the card — the CPU page adds separate Disk (read/write) and Network (receive/send) sections, and Memory/Disk/Network/GPU stats span the full width without clipping; the device rail labels are simplified to Disk/Network. Includes chunk-wise History queries, much lower-allocation ProcessViewLogic application rows, and a smaller NativeAOT package (~14.9 MB to ~13.2 MB).
- **v0.12.0 process inspector**: new Handles and Fingerprint tabs in the process detail pane; handle enumeration resolves object types and safe names on demand, fingerprints compute SHA-256 and Authenticode metadata with a bounded 64-entry cache, and neither path touches periodic sampling; adds tests and an `Awam.Bench` inspector benchmark.
- **v0.11.0 multi-platform release**: Windows NativeAOT (`Awam.exe`), macOS `.app` (arm64 / x64, NativeAOT) and Linux x64 (`Awam-linux-x64.tar.gz`, NativeAOT, live `/proc` sampler) are published from one tag. Redesigned monitoring UI (metric rail with mini charts, windowed process table over 100 rows, bounded render caches and cached chart geometry), launch at login, start hidden, background low-power sampling when hidden/minimized, macOS menu-bar hover trend card with dock menu-bar-only mode, and click a CPU core to inspect its single-core chart. Keeps the v0.10.1 Atom-feed updater (no REST API 403).
- **Process page**: app grouping with parent/group aggregation, real exe process icons, 10 columns including **Commit memory**, sorting, drag-to-reorder, right-edge resizing, and a horizontal scrollbar when columns exceed the viewport.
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
| ![Process page light](https://github.com/mrsealhh/awam/releases/download/v0.12.1/processes-light.png) | ![App context menu](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/processes-context.png) |

| Tray hover mini trend card (Bento Grid preview) | Real desktop · tray hover card (NativeAOT window) |
| --- | --- |
| ![Tray hover card](https://github.com/mrsealhh/awam/releases/download/v0.12.1/tray-card.png) | ![Desktop tray hover card](https://github.com/mrsealhh/awam/releases/download/v0.12.1/desktop-tray-card.png) |

| Real desktop · narrow window horizontal scrollbar | Real desktop · demo window |
| --- | --- |
| ![Horizontal scrollbar](https://github.com/mrsealhh/awam/releases/download/v0.12.1/desktop-table-scroll.png) | ![Desktop demo](https://github.com/mrsealhh/awam/releases/download/v0.12.1/desktop-demo.png) |

| Korean settings | Software update center |
| --- | --- |
| ![Korean settings](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/settings-ko.png) | ![Update center](https://raw.githubusercontent.com/mrsealhh/awam/8ef020f5b20120675dc1eee75f5d567e7111d476/artifacts/update-center.png) |

More headless previews (23 PNGs across Simplified Chinese, English, and Korean) are generated locally by `scripts/render-screenshots.ps1` under `artifacts/`.

## Quick start

### Windows

Requires Windows 10 22H2+ / Windows 11 and the **.NET 11 SDK** (C# 15; targets `net10.0-windows`, NativeAOT-capable).

```powershell
# Live system data (default)
dotnet run --project src/Awam.App -c Release

# Demo data with 24 h of synthetic history (great for quickly exploring charts/GPU)
dotnet run --project src/Awam.App -c Release -- --demo

# Software renderer is the default for crisp ClearType text; opt into Direct3D 11 with --gpu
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

Linux live sampling reads `/proc` directly (processes, total and per-core CPU, memory, disk, network; no GPU or temperature sensors). Services, Startup, Connections and Files pages show an unsupported notice on Linux. Build with `dotnet publish src/Awam.App -c Release -r linux-x64 -p:PublishAot=true -p:SelfContained=true`.

### Build, test, and verify

```powershell
dotnet build Awam.slnx -c Release

# Release tests (115 cases)
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release

# One-shot verification: Release build → tests → perf gate → 23 headless screenshots
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1

# NativeAOT single-file publish (win-x64)
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -o artifacts/publish-aot
```

Performance gate budgets: PDH ≤ 12 ms / 512 B per sample; native sampler ≤ 60 ms / 200 B per process (allocations are the primary gate; time budgets are generous to tolerate CI noise).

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

## Verification (v0.12.1)

| Item | Result |
| --- | --- |
| Automated tests | **127 / 127 passed** in Release and Debug, including `PerformancePageTests` (rail device switching and separate Disk/Network bottom sections) and History chunk-boundary/wrap/out-of-order regression tests |
| Localization audit | static audit `missing=0`; three-language `LocalizationTests` pass |
| `scripts/verify.ps1` | Exit code 0; Release build 0 warnings 0 errors; perf gate PASSED (PDH 2.69 ms / 0 B per sample; native 11.12 ms / 112.6 B per process, 569 processes); **23** headless screenshots with `warnings=0, errors=0` |
| NativeAOT (win-x64) | `artifacts/publish-aot/Awam.exe` — **13,161,472 bytes (~12.6 MiB)**, version 0.12.1.0 (AwAUI SizeOptimized preset active: `--Ot` speed codegen, `--dehydrate`, no stack-trace metadata, VxSort enabled; −11.7% vs v0.12.0's 14,912,512 B) |
| Performance | History 60s/240 buckets ~11.5→4.2 µs (−63%), 24h/320 buckets ~1.5→0.9 ms (−42%); ProcessViewLogic Apps 10k ~15.8→4.3 ms with ~14.3→5.0 MB allocations; real desktop + 23 previews confirm full bottom stats and separate Disk/Network sections |
| Multi-platform release | `Awam-macos-arm64.zip`, `Awam-macos-x64.zip` (NativeAOT `.app`) and `Awam-linux-x64.tar.gz` (NativeAOT single binary) built by the `platforms` workflow and attached to the v0.12.1 release |
| GitHub Actions | `main` CI green; `platforms` workflow builds all three platforms |

## Roadmap

See the Chinese [README.md](README.md) for the full development history and the detailed optimization report, and [`docs/ARGUS_COMPARISON.md`](docs/ARGUS_COMPARISON.md) for the item-by-item Argus feature matrix plus C# low-memory / small-package plan. Near-term focus: reduced sampling overhead on the hot path, deeper Windows/macOS parity for hardware sensors, richer process/service actions, and packaging polish.

## License and acknowledgements

- **Awam source code**: MIT, see [LICENSE](LICENSE).
- **Argus**: [Ray-lea/Argus](https://github.com/Ray-lea/Argus), Rust + GPUI Kit, AGPL-3.0-or-later — independent replica target, not affiliated.
- **AwAUI**: <https://awaui.com/> · docs <https://awaui.com/docs/build-with-ai> · <https://awaui.com/llms.txt>.
- **AwA.Arc**: <https://awaui.com/arc/llms.txt>.
- NuGet packages and icons used by this project are provided by their respective authors (AwAUI, xUnit, Lucide, etc.); process icons are read from local executable files through Windows Shell APIs.
