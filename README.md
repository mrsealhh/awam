# Awam · Awa Task Manager

**简体中文** | [English](README.en.md) | [한국어](README.ko.md)

> 一个用 C# 与 AwAUI 打造的原生桌面任务管理器 —— 轻量、顺滑、好看，支持 Windows / macOS / Linux。

[![Release](https://img.shields.io/github/v/release/mrsealhh/awam?display_name=tag&color=2ea44f)](https://github.com/mrsealhh/awam/releases)
[![CI](https://github.com/mrsealhh/awam/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrsealhh/awam/actions/workflows/ci.yml)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D4)

![Awam 进程页（默认浅色主题）](https://github.com/mrsealhh/awam/releases/download/v0.23.6/processes-light.png)

## 为什么选择 Awam

- **原生轻量**：C# 15 + AwAUI 纯 code-first 界面，NativeAOT 发布为单文件 / 应用包，离线开箱即用。
- **专业进程管理**：13 个可选列、应用分组、真实 exe 图标、拖拽换位与调宽（列顺序/宽度/显隐持久化）、多选批量结束/优先级/效率模式/复制所选、启动规则与重启资源管理器；本机硬件面板完整显示 CPU 核心/线程、内存频率/插槽/规格、磁盘品牌型号与 SSD/HDD + SATA/NVMe 类型、多显卡与显存。
- **性能与历史**：CPU / 内存 / GPU / 磁盘 / 网络实时监控，CPU 动态频率、主力独显自动识别、与 Argus 一致的 GPU 温度（WDDM D3DKMT）与 NVIDIA 板卡功率（NVML + PCI 匹配）、按 GPU 分项视图；NVMe / ATA 磁盘健康度、温度、通电小时与累计写入在可用时显示；历史页实时动态刷新，支持 CPU 排行 / 耗时排行、30 天本地历史与 CSV 导出。
- **桌面级体验**：默认自适应列宽不出现横向滚动条、柔和胶囊顶部标签、Bento 托盘悬停卡片（含内存占用前 3 应用）、桌面挂件、6 款玻璃主题、深浅主题、7 种界面语言（简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español）与 85%–130% 界面字体大小设置；可自定义全局显示/隐藏与双击快速呼出热键、跟随 Windows 个性化强调色、可选 Windows 11 Mica 背景材质；Ctrl+Alt+Esc、Shift+Space 与窗口内快捷键无需替换任务管理器即可使用。
- **系统诊断**：运行新任务（标准权限 / UAC 管理员 / SYSTEM / TrustedInstaller / 其他用户凭据提示）、服务描述与右键菜单（启停、重启、启动类型、恢复策略预设与高级自定义、转到进程、打开位置、复制、删除）及详情，启动项复选框与右键菜单（含非系统计划任务 XML 枚举、启停与删除），连接右键菜单（转到进程、结束进程、断开、复制端点），进程详情端口/文件占用页签，文件/文件夹递归扫描（窗口拖放、最多 512 文件/8 层）、**Restart Manager + 用户态句柄扫描**（共享打开与目录句柄）、句柄与文件指纹、疑似内存泄漏提示，Windows 任务管理器替换，更新包 Authenticode 签名校验（无效/不受信任签名拒绝，未签名包需二次确认），以及显式 `--mcp` 启动的本机只读 MCP 服务（stdio JSON-RPC，13 个只读工具，默认关闭、不监听端口、无修改操作）。
- **配件模式**：高清透明帧动画桌宠（边缘无黑边）、支持多显示器漫游与拖拽防出屏、自定义形象导入与 AI 提示词、AI 阈值后台分析；设置页与配件页统一为卡片化工作台。

## 下载

前往 **[Releases](https://github.com/mrsealhh/awam/releases/latest)** 下载最新版本：

| 平台 | 发布包 | 说明 |
| --- | --- | --- |
| Windows 10 22H2+ / 11 (x64) | [`Awam.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam.exe) | 单文件，无需安装 |
| Windows 安装包（x64） | [`Awam-Setup.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-Setup.exe) | Inno Setup 安装器：当前用户安装、开始菜单/可选桌面快捷方式与卸载项 |
| Windows 11 ARM64（预览） | [`Awam-win-arm64.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-win-arm64.exe) | NativeAOT 预览构建，功能与 x64 相同 |
| Linux x64 | [`Awam-linux-x64.tar.gz`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-linux-x64.tar.gz) | X11 / Wayland + OpenGL ES 3 |
| macOS Apple Silicon | [`Awam-macos-arm64.zip`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-macos-arm64.zip) | 实机验证平台 |
| macOS Intel | [`Awam-macos-x64.zip`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-macos-x64.zip) | 本地临时签名 |

> Windows 功能最完整；Linux 直接读取 `/proc`（不含 GPU 与温度，服务 / 启动项 / 连接 / 文件页为只读提示）；macOS 公开分发仍需 Developer ID 签名与公证。

## 界面预览

| 性能监控 | 进程页（深色主题） |
| --- | --- |
| ![性能监控](https://github.com/mrsealhh/awam/releases/download/v0.23.6/performance-cpu.png) | ![深色主题](https://github.com/mrsealhh/awam/releases/download/v0.23.6/processes-dark.png) |

| 配件中心（v0.23.6） | 设置页（v0.23.6 卡片化刷新） |
| --- | --- |
| ![配件中心](https://github.com/mrsealhh/awam/releases/download/v0.23.6/plugins.png) | ![设置页](https://github.com/mrsealhh/awam/releases/download/v0.23.6/settings.png) |

| 透明帧动画桌宠 | Bento 托盘悬停卡片 |
| --- | --- |
| ![桌宠](https://github.com/mrsealhh/awam/releases/download/v0.23.6/plugin-pet.png) | ![托盘卡片](https://github.com/mrsealhh/awam/releases/download/v0.23.6/tray-card.png) |

更多截图（50 张）见 [v0.23.6 Release](https://github.com/mrsealhh/awam/releases/tag/v0.23.6)。

## 快速开始

### 直接运行发布包

- **Windows**：运行 `Awam-Setup.exe` 安装，或直接双击便携版 `Awam.exe`。也可运行 `powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -Source <Awam.exe 路径>` 安装到当前用户目录并创建开始菜单快捷方式与卸载登记（`-Uninstall` 卸载）。
- **Linux**：`tar -xzf Awam-linux-x64.tar.gz && ./Awam`。
- **macOS**：解压 `.zip` 后打开 `Awam.app`。
- **只读 MCP（可选）**：显式运行 `Awam.exe --mcp` 时在 stdio 上提供单行 JSON-RPC 只读服务，共 13 个只读工具（含历史指标/序列/事件/时刻查询），默认对路径、账户、命令行参数与远端地址脱敏，`includeSensitive: true` 才返回原始值；默认界面启动不会开启、不监听网络端口。

### 从源码运行

需要 **.NET 11 SDK**（C# 15，目标框架 `net10.0`）；macOS 还需安装 Xcode Command Line Tools（`xcode-select --install`）。

```sh
git clone https://github.com/mrsealhh/awam.git
cd awam
dotnet run --project src/Awam.App -c Release -- --demo
```

常用参数：`--demo` 演示数据 · `--lang zh|en|ko` 界面语言 · `--gpu` 启用 D3D11 · `--software` 强制软件渲染 · `--no-history` 不写入本地历史。

### 构建与验证

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

- macOS 打包：`./scripts/package-macos.sh`
- Linux 发布：`dotnet publish src/Awam.App -c Release -r linux-x64 -p:PublishAot=true`
- 当前质量门槛：Release / Debug **446 / 446 测试通过**，0 警告 0 错误；`scripts/verify.ps1` 同时校验性能分配门禁与 **50 张无头截图**（全部 0 警告 0 错误）。

## 技术栈与项目结构

`C# 15` · `.NET 10` · `AwAUI 0.2.22` · `AwA.Arc 0.1.9` · `NativeAOT` · `xUnit`

```text
src/Awam.Core/        采样、历史日志、泄漏检测、进程目录、本地化、更新
src/Awam.App/         纯 C# AwAUI 界面、主题、图表、托盘卡片、桌宠
src/Awam.Core/MacOS/  Objective-C 原生桥（Mach / libproc / 网络 / 图标）
tests/Awam.Tests/     xUnit 核心测试 + 事件级 UI 测试
tools/Awam.Preview/   确定性无头截图渲染器
tools/Awam.Bench/     性能探针与分配基准
scripts/              verify / 截图 / 性能门禁 / macOS 打包
```

## 声明与致谢

Awam 是独立的 C# / AwAUI 项目，参考 [Argus](https://github.com/Ray-lea/Argus) 的公开产品形态与交互进行实现，与 Argus 及 AwAUI 团队无隶属关系；不包含 Argus 的 Rust 源码、图标或图片资源。Argus 遵循 AGPL-3.0-or-later，本项目采用 [MITNC-1.0（MIT + NO CLAUDE）](LICENSE) 许可证：MIT 风格授权但排除 Anthropic 及其关联方与 Claude 等系统（source-available，非 OSI 开源）。

- 界面框架：[AwAUI](https://awaui.com/) · [AwA.Arc](https://awaui.com/arc/llms.txt) · 图标：Lucide 与项目自绘
- 桌宠动画素材：MIT 许可，详见 [`LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt) 与 [`NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt)
- 延伸阅读：[Argus 对比报告](docs/ARGUS_COMPARISON.md) · [PerfProbe 压力评审](docs/PERF_PROBE_STRESS_REVIEW.md) · [全部更新日志](https://github.com/mrsealhh/awam/releases)
