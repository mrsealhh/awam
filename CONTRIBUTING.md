# 参与贡献 / Contributing

感谢改进 Awam！提交 Issue 或 Pull Request 前请先阅读本文件与 [`SECURITY.md`](SECURITY.md)。安全问题请走私密漏洞报告，不要公开提交 Issue。

## 环境准备

- **.NET 11 SDK**（C# 15，目标框架 `net10.0` / `net10.0-windows`；CI 同时安装 .NET 10 runtime）。具体 SDK 版本以满足 `global.json`（如存在）与项目构建为准。
- **Windows**：Windows 10 22H2+ / 11 x64 为主要开发与完整功能验证平台。
- **macOS**：打包 `.app` 还需 Xcode Command Line Tools（`xcode-select --install`）；`scripts/package-macos.sh` 需要 `sips`、`iconutil`、`codesign`。
- **Linux**：NativeAOT 发布需要 `clang`、`zlib1g-dev`（见 `platforms.yml`）；桌面运行需要 X11/Wayland 与 GLES 运行库。

```sh
git clone --recursive https://github.com/mrsealhh/awam.git
cd awam
# 已克隆但未拉取子模块时：
git submodule update --init --recursive
```

`external/AwAUI` 是固定提交的 git 子模块（当前 0.2.22 源码基线）；不要在本仓库内随意升级或修改子模块内容，除非 PR 专门说明并同步文档/CI。

## 构建与测试

请在仓库根目录执行；CI 与 `scripts/verify.ps1` 直接构建各根项目（`.slnx` 图构建器在部分场景会把 AwAUI 子模块工程按 Debug 配置构建，直接 `dotnet build <项目>` 会正确传递 Release）：

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
./scripts/verify.ps1
```

- 完整门禁 `scripts/verify.ps1`：Release 构建 → 全量测试 → `scripts/perf-gate.ps1` 分配/时间预算 → `scripts/render-screenshots.ps1` **50 张**无头截图。截图器在 `warnings > 0` 或 `errors > 0` 时都会返回非零退出码，必须修到 `warnings=0, errors=0`。
- `scripts/perf-gate.ps1` 是分配预算门禁：改动采样、历史存储或 UI 派生缓存时，请先运行并在 PR 中贴出结果；不要通过放宽预算掩盖回退（除非有测量依据并在 PR 说明）。
- 本地预览可单独运行：`./scripts/render-screenshots.ps1`（默认先构建 `tools/Awam.Preview`）。
- Mac 上打包：`./scripts/package-macos.sh`；Linux 发布：`dotnet publish src/Awam.App -c Release -r linux-x64 ...`（具体参数以 `.github/workflows/platforms.yml` 为准）。
- 测试必须离线、可重复，不依赖网络、真实用户偏好目录或特定机器进程；演示模式/无头会话优先。

## 代码与架构约定

- **C# 15 / .NET 10 多目标**：`Directory.Build.props` 按系统选择 `net10.0-windows` 或 `net10.0`；平台专属 API 用 `OperatingSystem.IsWindows()` / `IsMacOS()` / `IsLinux()` 保护，并确保其他平台走不支持提示或降级路径。
- **NativeAOT / 裁剪友好**：`src/Awam.App` 使用 NativeAOT（`SizeOptimized`、`IlcDehydrate`）；避免引入反射、动态代码生成或不受裁剪支持的依赖。不要全局传 `PublishAot=true`（会传播到 AwAUI 的 netstandard2.0 生成器工程并触发 `NETSDK1207`），使用项目级 `AwamNativeAot` 开关或与 CI 一致的参数。
- **零警告**：保持 Release/Debug 构建 0 警告 0 错误；不要新增 `#pragma warning disable` 除非有明确原因。
- **界面**：纯 C# AwAUI code-first（`Component.Build()`，不使用 XAML/`.awaui` 标记）；新增交互/页面请配事件级无头测试（`HeadlessSession`）。遵循现有 `AwamStore` 状态、样式类与 `ArcDesign` 模式。
- **本地化**：界面源文案为中文键；所有新增/修改的用户可见字符串必须在全部 7 种语言（`zh`、`zh-tw`、`en`、`ko`、`ja`、`de`、`es`）中有非空译文。测试会校验静态完整性、语言码 round-trip 以及全部页面/更新对话框/托盘/托盘卡片无 `MissingKeys`。保持 `Localizer.LanguageCode` 与 `TryParseLanguage` 对 7 种语言无损（更新重启 `--lang` 依赖它）。
- **性能**：采样热路径避免稳态分配；遵守现有池化/缓存/复用模式，并跑 `perf-gate.ps1` 与相关测试。
- **编码**：修改代码文件时保持该文件原有编码、BOM 与换行风格（仓库 C# 文件为 UTF-8 无 BOM + CRLF；`scripts/sign-release.ps1` 等部分脚本为 LF；新脚本使用 UTF-8 无 BOM 并遵循相邻文件风格）。不要批量转换编码。中文文档使用 UTF-8。
- **脚本**：PowerShell 脚本需兼容 Windows PowerShell 5.1 与 PowerShell 7（避免 PS7 专属语法，如三元/空合并、`-AsHashtable` 等）；设置 `$ErrorActionPreference = 'Stop'`，失败时返回非零退出码并给出明确错误。发布校验脚本不得联网。
- **依赖与素材**：尽量不新增 NuGet 包；确需新增时同步 `Directory.Packages.props`（中央版本管理）并核对许可证与 AOT 兼容性，更新 `THIRD-PARTY-NOTICES.md`。不复制 Argus（AGPL-3.0-or-later）的源码、图标或图片；桌宠/图标等素材须保留上游 LICENSE 与 NOTICE。
- **安全**：不要提交证书、PFX、令牌、API Key 或真实签名凭据；更新/安装路径必须校验签名与哈希；`--mcp` 保持只读、stdio、显式启用。

## 提交 PR

1. 从最新 `main` 创建主题分支；改动尽量聚焦，避免混入无关格式化或构建产物（`bin/`、`obj/`、`artifacts/` 已在 `.gitignore` 中）。
2. 提交前运行与改动相关的测试；涉及版本/UI/脚本/CI 时运行 `scripts/verify.ps1`（至少 `-SkipPreview` 或完整运行，按改动范围）。
3. 用户可见变更请更新对应 README（`README.md` / `README.en.md` / `README.ko.md` 保持同步）、相关文档与 Release Notes 草稿；平台能力/限制变化请更新 `docs/PLATFORM_MATRIX.md`。
4. PR 描述中说明：问题与方案、影响的平台、测试/门禁结果（含 perf gate 与截图 warning/error 计数）、是否影响本地化/更新/签名/MCP；UI 变更附前后截图或渲染命令。
5. 涉及 CI/发布流程变更时，确保不扩大 `permissions`（保持 `contents: read`）、不依赖未固定的外部动作或联网校验脚本。
6. 不要求上传敏感信息；日志/诊断导出请脱敏。贡献即表示同意按仓库 [MITNC-1.0（MIT + NO CLAUDE）](LICENSE) 许可证发布你的贡献。
