# Awam · Awa Task Manager

[简体中文](README.md) | **English** | [한국어](README.ko.md)

> A fast, native desktop task manager built with C# and AwAUI — lightweight, polished, and made for Windows, macOS and Linux.

[![Release](https://img.shields.io/github/v/release/mrsealhh/awam?display_name=tag&color=2ea44f)](https://github.com/mrsealhh/awam/releases)
[![CI](https://github.com/mrsealhh/awam/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrsealhh/awam/actions/workflows/ci.yml)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D4)

![Awam process page in the default light theme](docs/images/processes-light.png)

Awam is a cross-platform native task manager built with C# 15 and AwAUI. It combines professional process control, real-time performance monitoring and history, hardware and system diagnostics, desktop accessories and an optional read-only MCP server in one lightweight, offline-ready app.

## Why Awam

- **Native and lightweight**: pure code-first AwAUI interface published with NativeAOT as a single executable / app bundle; works offline on Windows, macOS and Linux.
- **Serious process control**: 13 optional columns, app grouping, real exe icons, drag-to-reorder with persisted column layout, multi-select batch actions, startup rules and Explorer restart.
- **Real-time performance and history**: CPU / memory / GPU / disk / network monitoring, dynamic CPU frequency, CPU and GPU temperatures, GPU board power, NVMe/ATA drive health, 30-day local history and CSV export.
- **Hardware and system diagnostics**: CPU/memory/disk/GPU hardware panel; services, startup items, connections and Ports/Files tabs; recursive file scan with Restart Manager + handle scan, leak hints, optional Task Manager replacement, signed update verification and one-command diagnostics export.
- **Desktop-ready experience in 7 UI languages**: six frosted-glass themes, light and dark modes, pill tabs, Bento tray card, desktop widget, global hotkeys, 85%–130% font scaling and Windows 11 Mica; UI in 简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español.
- **Accessories mode**: high-resolution transparent frame-animated desktop pet with multi-monitor roaming and off-screen-safe dragging, custom appearance import with AI prompt, and background AI threshold analysis.
- **Optional read-only MCP**: starts only when launched with `--mcp`, serves 13 read-only stdio JSON-RPC tools (including history metrics), redacts sensitive fields by default, listens on no port and never mutates the system.

## Download

Latest version **v0.26.2** — get it from **[GitHub Releases](https://github.com/mrsealhh/awam/releases/latest)**:

| Platform | Asset | Notes |
| --- | --- | --- |
| Windows 10 22H2+ / 11 (x64) | [`Awam-Setup.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-Setup.exe) | Inno Setup installer: per-user install, Start Menu / optional desktop shortcut, uninstall entry; in-app updates use it too |
| Windows (bridge) | [`Awam.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam.exe) | Temporary same-version bridge asset for v0.25.2 auto-update compatibility, removed once legacy users migrate; can also be run directly |

> Linux / macOS / Windows ARM64 builds come from the CI `platforms` workflow. Windows has the full feature set; Linux samples `/proc` directly (no GPU or temperature; Services / Startup / Connections / Files show read-only notices); public macOS distribution still requires Developer ID signing and notarization.

## Quick start

Run a release build: on Windows run `Awam-Setup.exe` to install or launch `Awam.exe` directly; on Linux extract and run `./Awam`; on macOS unzip and open `Awam.app`.

Building from source requires the **.NET 11 SDK** (C# 15, targeting `net10.0`), plus `xcode-select --install` on macOS:

```sh
git clone https://github.com/mrsealhh/awam.git
cd awam
dotnet run --project src/Awam.App -c Release -- --demo
```

Common flags: `--lang zh|en|ko` UI language · `--gpu` / `--software` rendering mode · `--no-history` disable local history · `--export-diagnostics` write diagnostics to `%LOCALAPPDATA%\Awam\logs\`.

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

## Docs

- [Platform matrix](docs/PLATFORM_MATRIX.md) · [Project site](docs/index.html) · [Contributing](CONTRIBUTING.md) · [Security policy](SECURITY.md)
- [Releases](https://github.com/mrsealhh/awam/releases) · Feedback via [Issues](https://github.com/mrsealhh/awam/issues)

## License & credits

Awam is an independent C# / AwAUI project inspired by the public product shape and interaction of [Argus](https://github.com/Ray-lea/Argus); it is not affiliated with Argus or the AwAUI team and contains no Argus Rust source, icons or image assets. Argus is licensed under AGPL-3.0-or-later; Awam is released under the [MITNC-1.0 (MIT + NO CLAUDE) License](LICENSE), MIT-style terms that exclude Anthropic and its affiliates plus Claude and related systems (source-available, not OSI open source).

- UI framework: [AwAUI](https://awaui.com/) · [AwA.Arc](https://awaui.com/arc/llms.txt) · icons: Lucide and project-drawn SVG
- Pet animation assets: MIT, see [`LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt) and [`NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt)
