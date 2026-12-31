# Awam · Awa Task Manager

**简体中文** | [English](README.en.md) | [한국어](README.ko.md)

> 一个用 C# 与 AwAUI 打造的原生桌面任务管理器 —— 轻量、顺滑、好看，支持 Windows / macOS / Linux。

[![Release](https://img.shields.io/github/v/release/mrsealhh/awam?display_name=tag&color=2ea44f)](https://github.com/mrsealhh/awam/releases)
[![CI](https://github.com/mrsealhh/awam/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrsealhh/awam/actions/workflows/ci.yml)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D4)

![Awam 进程页（默认浅色主题）](docs/images/processes-light.png)

Awam 是用 C# 15 与 AwAUI 构建的跨平台原生任务管理器。它把专业进程管理、实时性能监控与历史、硬件与系统诊断、桌面配件和可选的只读 MCP 服务装进一个轻量、离线可用的桌面应用。

## 为什么选择 Awam

- **原生轻量**：纯 code-first AwAUI 界面，NativeAOT 发布为单文件 / 应用包，离线开箱即用；支持 Windows、macOS 与 Linux。
- **专业进程管理**：13 个可选列、应用分组、真实 exe 图标、拖拽换位与列宽记忆、多选批量操作、启动规则与资源管理器重启。
- **实时性能与历史**：CPU / 内存 / GPU / 磁盘 / 网络监控，动态频率、CPU 与 GPU 温度、显卡功率、NVMe/ATA 健康度、30 天本地历史与 CSV 导出。
- **硬件与系统诊断**：CPU/内存/磁盘/显卡硬件面板；服务、启动项、连接与端口/文件占用；递归文件扫描与 Restart Manager + 句柄扫描、泄漏提示、任务管理器替换、签名更新校验与一键导出诊断。
- **桌面体验与 7 种语言**：6 款玻璃主题、深浅主题、胶囊标签、Bento 托盘卡片、桌面挂件、全局快捷键、85%–130% 字体缩放和 Windows 11 Mica；界面支持简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español。
- **配件模式**：高清透明帧动画桌宠，多显示器漫游与防出屏拖拽，支持导入自定义形象与 AI 提示词、AI 阈值后台分析。
- **可选只读 MCP**：仅显式传入 `--mcp` 时启动 stdio JSON-RPC 服务，提供 13 个只读工具（含历史指标查询），默认脱敏，不监听端口、不改动系统。

## 下载

最新版本 **v0.26.2**，前往 **[GitHub Releases](https://github.com/mrsealhh/awam/releases/latest)** 获取：

| 平台 | 文件 | 说明 |
| --- | --- | --- |
| Windows 10 22H2+ / 11 (x64) | [`Awam-Setup.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-Setup.exe) | Inno Setup 安装器：当前用户安装、开始菜单/可选桌面快捷方式、卸载项；应用内更新同样使用它 |
| Windows（桥接） | [`Awam.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam.exe) | 为兼容 v0.25.2 自动更新临时附带的同版本过渡资产，旧版用户升级后移除，也可直接运行 |

> Linux / macOS / Windows ARM64 构建由 CI 的 `platforms` 工作流产出。Windows 功能最完整；Linux 直接读取 `/proc`（不含 GPU 与温度，服务 / 启动项 / 连接 / 文件页仅显示只读提示）；macOS 公开分发仍需 Developer ID 签名与公证。

## 快速开始

运行发布包：Windows 运行 `Awam-Setup.exe` 安装，或直接双击 `Awam.exe`；Linux 解压后运行 `./Awam`；macOS 解压后打开 `Awam.app`。

从源码运行需要 **.NET 11 SDK**（C# 15，目标框架 `net10.0`），macOS 还需 `xcode-select --install`：

```sh
git clone https://github.com/mrsealhh/awam.git
cd awam
dotnet run --project src/Awam.App -c Release -- --demo
```

常用参数：`--lang zh|en|ko` 切换语言 · `--gpu` / `--software` 渲染模式 · `--no-history` 不写入历史 · `--export-diagnostics` 导出诊断到 `%LOCALAPPDATA%\Awam\logs\`。

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

## 文档

- [平台支持矩阵](docs/PLATFORM_MATRIX.md) · [项目主页](docs/index.html) · [贡献指南](CONTRIBUTING.md) · [安全策略](SECURITY.md)
- [Releases](https://github.com/mrsealhh/awam/releases) · 反馈请提交 [Issues](https://github.com/mrsealhh/awam/issues)

## 许可与致谢

Awam 是独立的 C# / AwAUI 项目，参考 [Argus](https://github.com/Ray-lea/Argus) 的公开产品形态与交互进行实现，与 Argus 及 AwAUI 团队无隶属关系，不包含 Argus 的 Rust 源码、图标或图片资源。Argus 遵循 AGPL-3.0-or-later；Awam 采用 [MITNC-1.0（MIT + NO CLAUDE）](LICENSE) 许可证：MIT 风格授权但排除 Anthropic 及其关联方与 Claude 等系统（source-available，非 OSI 开源）。

- 界面框架：[AwAUI](https://awaui.com/) · [AwA.Arc](https://awaui.com/arc/llms.txt) · 图标：Lucide 与项目自绘
- 桌宠动画素材：MIT 许可，详见 [`LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt) 与 [`NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt)
