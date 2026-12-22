# Awam · Awa Task Manager

[简体中文](README.md) | **English** | [한국어](README.ko.md)

> A fast, native desktop task manager built with C# and AwAUI — lightweight, polished, and made for Windows, macOS and Linux.

[![Release](https://img.shields.io/github/v/release/mrsealhh/awam?display_name=tag&color=2ea44f)](https://github.com/mrsealhh/awam/releases)
[![CI](https://github.com/mrsealhh/awam/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrsealhh/awam/actions/workflows/ci.yml)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D4)

![Awam process page in the default light theme](https://github.com/mrsealhh/awam/releases/download/v0.23.8/processes-light.png)

## Why Awam

- **Native and lightweight**: C# 15 + a pure code-first AwAUI interface, published with NativeAOT as a single executable / app bundle that works offline out of the box.
- **Serious process control**: 13 optional columns, app grouping, real exe icons, drag-to-reorder and resize with persisted layout, multi-select end/priority/efficiency-mode/copy-selected, startup rules and Explorer restart; the local hardware panel shows CPU cores/threads, memory speed/slots/spec, disk brand/model with SSD/HDD + SATA/NVMe type, and all GPUs with VRAM.
- **Performance and history**: real-time CPU / memory / GPU / disk / network monitoring, dynamic CPU frequency, automatic primary discrete GPU selection, CPU temperature, Argus-parity GPU temperature (WDDM D3DKMT) and NVIDIA / AMD / Intel power (NVML / ADL2 / IGCL with PCI matching), per-GPU views; NVMe / ATA drive health, temperature, power-on hours and cumulative writes when available; the history page live-updates with CPU and duration rankings, 30-day local history and CSV export.
- **Desktop-ready experience**: fit-to-width tables that avoid horizontal scrollbars by default, soft pill top tabs, Bento tray hover card with top-3 memory apps, desktop widget, six frosted-glass themes, light and dark themes, seven UI languages (简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español), and 85%–130% UI font scaling; customizable global show/hide and double-tap quick-open hotkeys, follow Windows personalization accent color, and optional Windows 11 Mica backdrop; Ctrl+Alt+Esc, Shift+Space and in-window shortcuts work without replacing Task Manager.
- **System diagnostics**: Run new task (standard / UAC administrator / SYSTEM / TrustedInstaller / another-user credential prompt), service descriptions with the Argus-style service context menu (start/stop/restart, start type, recovery-policy presets and advanced custom actions, go to process, open location, copy, delete) and detail panel, startup checkboxes with context menu (including non-system Scheduled Task XML enumeration, enable/disable and delete), connection context menu (go to process, end process, disconnect, copy endpoints), the process detail Ports/Files tab, recursive file/folder scanning (drop anywhere on the window, up to 512 files / 8 levels), **Restart Manager + user-mode handle scan** (shared opens and directory handles), process handles and file fingerprints, leak hints, optional Windows Task Manager replacement, update-package Authenticode verification (invalid/untrusted signatures are rejected; unsigned packages require a second confirmation), and an opt-in local read-only MCP server started only with `--mcp` (stdio JSON-RPC, 13 read-only tools, off by default, no listening port and no mutating actions).
- **Accessories mode**: a clean high-resolution transparent frame-animated desktop pet with no black edge halo, multi-monitor roaming and off-screen-safe dragging, custom appearance import with an AI prompt, and background AI threshold analysis; Settings and Accessories share the refreshed card-workbench layout.

## Download

Get the latest build from **[Releases](https://github.com/mrsealhh/awam/releases/latest)**:

| Platform | Asset | Notes |
| --- | --- | --- |
| Windows 10 22H2+ / 11 (x64) | [`Awam.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam.exe) | Single executable, no installer |
| Windows installer (x64) | [`Awam-Setup.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-Setup.exe) | Inno Setup installer: per-user install, Start Menu / optional desktop shortcut and uninstall entry |
| Windows 11 ARM64 (preview) | [`Awam-win-arm64.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-win-arm64.exe) | NativeAOT preview build with the same feature set |
| Linux x64 | [`Awam-linux-x64.tar.gz`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-linux-x64.tar.gz) | X11 / Wayland + OpenGL ES 3 |
| macOS Apple Silicon | [`Awam-macos-arm64.zip`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-macos-arm64.zip) | Verified on device |
| macOS Intel | [`Awam-macos-x64.zip`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-macos-x64.zip) | Locally ad-hoc signed |

> Windows has the full feature set. Linux samples `/proc` directly (no GPU or temperature; Services / Startup / Connections / Files show an unsupported notice). Public macOS distribution still requires Developer ID signing and notarization.

## Screenshots

| Performance monitoring | Process page (dark theme) |
| --- | --- |
| ![Performance monitoring](https://github.com/mrsealhh/awam/releases/download/v0.23.8/performance-cpu.png) | ![Dark theme](https://github.com/mrsealhh/awam/releases/download/v0.23.8/processes-dark.png) |

| Accessories center (v0.23.8) | Settings page (v0.23.8 card refresh) |
| --- | --- |
| ![Accessories center](https://github.com/mrsealhh/awam/releases/download/v0.23.8/plugins.png) | ![Settings page](https://github.com/mrsealhh/awam/releases/download/v0.23.8/settings.png) |

| Transparent animated desktop pet | Bento tray hover card |
| --- | --- |
| ![Desktop pet](https://github.com/mrsealhh/awam/releases/download/v0.23.8/plugin-pet.png) | ![Tray card](https://github.com/mrsealhh/awam/releases/download/v0.23.8/tray-card.png) |

More screenshots (50 in total) are attached to the [v0.23.8 Release](https://github.com/mrsealhh/awam/releases/tag/v0.23.8).

## Quick start

### Run a release build

- **Windows**: run `Awam-Setup.exe` to install, or double-click the portable `Awam.exe`. You can also run `powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -Source <path to Awam.exe>` to install per-user with a Start Menu shortcut and uninstall registration (`-Uninstall` removes it).
- **Linux**: `tar -xzf Awam-linux-x64.tar.gz && ./Awam`.
- **macOS**: unzip and open `Awam.app`.
- **Read-only MCP (optional)**: run `Awam.exe --mcp` to serve newline-delimited JSON-RPC read-only tools on stdio, now 13 tools including history metrics/series/events/moment queries; paths, accounts, command arguments and remote addresses are redacted by default unless `includeSensitive: true` is passed; normal UI launches never start it and it listens on no network port.

### Run from source

Requires the **.NET 11 SDK** (C# 15, targeting `net10.0`); on macOS also install Xcode Command Line Tools (`xcode-select --install`).

```sh
git clone https://github.com/mrsealhh/awam.git
cd awam
dotnet run --project src/Awam.App -c Release -- --demo
```

Common flags: `--demo` demo data · `--lang zh|en|ko` UI language · `--gpu` enable D3D11 · `--software` force software rendering · `--no-history` disable local history writes.

### Build and verify

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

- macOS package: `./scripts/package-macos.sh`
- Linux publish: `dotnet publish src/Awam.App -c Release -r linux-x64 -p:PublishAot=true`
- Current quality gate: **450 / 450 tests passed** in Release / Debug with 0 warnings and 0 errors; `scripts/verify.ps1` also runs the allocation budget gate and renders **50 headless screenshots** (all 0 warnings, 0 errors).

## Tech stack and layout

`C# 15` · `.NET 10` · `AwAUI 0.2.22` · `AwA.Arc 0.1.9` · `NativeAOT` · `xUnit`

```text
src/Awam.Core/        sampling, history journal, leak detection, catalogs, localization, updates
src/Awam.App/         pure C# AwAUI UI, themes, charts, tray card, accessories pet
src/Awam.Core/MacOS/  Objective-C bridge (Mach / libproc / network / icons)
tests/Awam.Tests/     xUnit core tests + event-level UI tests
tools/Awam.Preview/   deterministic headless screenshot renderer
tools/Awam.Bench/     performance probe and allocation benchmarks
scripts/              verify / screenshots / perf gate / macOS packaging
```

## Notice and acknowledgements

Awam is an independent C# / AwAUI project inspired by the public product shape and interaction of [Argus](https://github.com/Ray-lea/Argus); it is not affiliated with Argus or the AwAUI team and contains no Argus Rust source, icons or image assets. Argus is licensed under AGPL-3.0-or-later; Awam is released under the [MITNC-1.0 (MIT + NO CLAUDE) License](LICENSE), MIT-style terms that exclude Anthropic and its affiliates plus Claude and related systems (source-available, not OSI open source).

- UI framework: [AwAUI](https://awaui.com/) · [AwA.Arc](https://awaui.com/arc/llms.txt) · icons: Lucide and project-drawn SVG
- Pet animation assets: MIT, see [`LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt) and [`NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt)
- Further reading: [Argus comparison](docs/ARGUS_COMPARISON.md) · [PerfProbe stress review](docs/PERF_PROBE_STRESS_REVIEW.md) · [Release notes](https://github.com/mrsealhh/awam/releases)
