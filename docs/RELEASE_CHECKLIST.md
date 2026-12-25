# Awam 发布检查清单

适用于 `v*` 标签发布（当前文档面向 v0.21 及以后）。所有 PowerShell 命令默认在仓库根目录执行；相对路径按各脚本说明解析。发布全程只使用本地文件，除非明确需要上传/下载 Release 资产。

## 1. 发布前：代码、版本与文档

- [ ] 工作区干净，目标分支（`main`）与 `external/AwAUI` 子模块指针为预期提交，远端已同步。
- [ ] 版本号在所有位置一致（发布前用 `rg "0\.20\.9|0\.21\.0"` 等检索旧版本残留）：
  - `src/Awam.App/Awam.App.csproj`：`<Version>`、`<InformationalVersion>`
  - `src/Awam.App/AwamStore.cs`：`AppVersion`
  - `installer/Awam.iss`：默认 `AwamVersion`（CI 会传入 `-DAwamVersion`，默认值仍应同步）
  - `README.md`、`README.en.md`、`README.ko.md`：版本/测试数描述；截图固定引用仓库内 `docs/images/` 相对路径，不再随版本改标签或挂到 Release
  - 需要时同步 `docs/ARGUS_COMPARISON.md`（历史版本说明保留原样）
- [ ] `Directory.Packages.props` 中 `<AwAUIVersion>` 与 `external/AwAUI/Directory.Build.props`、README、关于页口径一致（当前基准为 `0.2.22`）；`AwA.Arc` 版本保持 `0.1.9`。
- [ ] 新增/变更依赖、图标、字体、桌宠或其他第三方素材时，更新 `THIRD-PARTY-NOTICES.md` 并保留上游 `LICENSE` / `NOTICE` 文件；不得引入 Argus 的源码、图标或图片资源。
- [ ] 用户可见文案/新增界面字符串已补齐全部 7 种界面语言（zh / zh-tw / en / ko / ja / de / es），无缺失键。
- [ ] `docs/PLATFORM_MATRIX.md` 与当前平台能力、签名状态一致。

## 2. 本地质量门禁

在 Windows x64 开发机（.NET 11 SDK + .NET 10 runtime）执行：

```powershell
./scripts/verify.ps1
```

- [ ] Release 构建：`src/Awam.App`、`tests/Awam.Tests`、`tools/Awam.Preview`、`tools/Awam.Bench`、`tools/Awam.PerfProbe` 全部成功，0 警告 0 错误。
- [ ] 全量测试通过（包括 7 种界面语言静态完整性/语言码 round-trip、全部页面 + 更新对话框/托盘/托盘卡片的缺失键回归）。
- [ ] `scripts/perf-gate.ps1` PASSED（分配/时间预算未回退）。
- [ ] `scripts/render-screenshots.ps1` 退出码 0：**50 张**无头截图全部 `warnings=0, errors=0`。预览器现在在 `warningCount > 0` 时也会返回退出码 1，任何 warning 必须修复而不是忽略。
- [ ] 更新日志 / Release Notes 草稿已准备，且不含未替换的 `{{` 占位符。

### NativeAOT 自测（Windows x64）

使用与 `.github/workflows/ci.yml` 的 `native-aot` 作业一致的 NativeAOT 发布命令（`dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 ... -o artifacts/publish-aot`）。保持 `AwamNativeAot`/`PublishAot` 只作用于 `src/Awam.App`，不要把 AOT 全局属性传给 AwAUI 的 netstandard2.0 生成器工程。

- [ ] `artifacts/publish-aot/Awam.exe` 可在干净目录启动，无缺失 DLL / 资源。
- [ ] 手动验证（不写历史）：`Awam.exe --demo --no-history` 渲染正常、演示数据正常、拖拽/缩放、主题切换、7 语言切换正常。
- [ ] 手动验证 MCP：`'{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"release-check","version":"1.0"}}}' | .\Awam.exe --mcp` 返回包含 `serverInfo` 的 JSON 且退出码 0。
- [ ] 若修改了更新流程：用旧版可执行文件验证更新检查/下载/签名分类（有效签名、未签名二次确认、无效/不受信任拒绝），并确认更新重启后保留 7 种语言（`--lang` 使用 `Localizer.LanguageCode` 的值）。

## 3. 推送标签并等待 CI

- [ ] 提交并推送最终代码到 `main`，确认 `ci.yml`（`main` push）绿色：build/test/perf gate/本地 50 张视觉回归截图全通过。
- [ ] 打标签并推送（标签格式 `vX.Y.Z`，例如 `v0.21.0`）。
- [ ] 等待 `ci.yml`（tag）与 `platforms.yml`（tag）均完成：
  - `ci.yml`：`build-test` 与 `native-aot`（含本地校验和生成/验证示例）成功。
  - `platforms.yml`：`windows-x64`、`windows-arm64`（预览，`continue-on-error: true`）、`linux-x64`、`macos-arm64`、`macos-x64` 均完成；**逐个人工检查**各作业的 “MCP stdio smoke test (no display)” 日志（exit 0 且包含 `jsonrpc`/`serverInfo`/`tools`），Linux 的 “Runtime smoke test (Xvfb)” 日志显示 `smoke exit=124`。ARM64 作业即使整体为红色/黄色也必须确认是构建/runner 问题而非 smoke 输出异常，并在 Release Notes 标明预览状态。
- [ ] 在标签对应的 `platforms.yml` 运行页下载 6 个 artifact：
  - `awam-win-x64` → `Awam.exe`
  - `awam-windows-installer` → `Awam-Setup.exe`
  - `awam-win-arm64` → 将其中 `Awam.exe` 重命名为 `Awam-win-arm64.exe`
  - `awam-linux-x64` → `Awam-linux-x64.tar.gz`
  - `awam-macos-arm64` → `Awam-macos-arm64.zip`
  - `awam-macos-x64` → `Awam-macos-x64.zip`
- [ ] Release 不再附带截图；`render-screenshots.ps1` 的 50 张截图仅作为本地/CI 视觉回归门禁，无需下载或上传。

## 4. 组装 `artifacts/release/`（8 个发布文件）

在本地创建干净的 `artifacts/release/` 目录（不要包含旧版本文件），只放入发布包与许可文件：

- [ ] 6 个平台产物：`Awam.exe`、`Awam-Setup.exe`、`Awam-win-arm64.exe`、`Awam-linux-x64.tar.gz`、`Awam-macos-arm64.zip`、`Awam-macos-x64.zip`
- [ ] 2 个许可文件：`LICENSE`、`THIRD-PARTY-NOTICES.md`
- [ ] 核对数量：`(Get-ChildItem artifacts/release -File).Count` 在生成校验和之前应输出 `8`。截图不随 Release 发布。

## 5. 签名（可选，仅在有真实证书时）

> 当前仓库不包含 Authenticode 证书，未配置证书时发布包保持未签名，并在 Release Notes / README 如实说明。`scripts/sign-release.ps1` 不会创建证书；Authenticode 签名嵌入 PE 文件，不生成分离 `.sig`。**签名会改变文件哈希，必须在生成 `SHA256SUMS.txt` 之前完成。**

```powershell
$env:AWAM_SIGN_PFX = 'C:\secure\awam-codesign.pfx'
$env:AWAM_SIGN_PFX_PASSWORD = '<password>'
# 或者使用证书存储中的指纹：$env:AWAM_SIGN_CERT_THUMBPRINT = '<thumbprint>'
foreach ($name in @('Awam.exe', 'Awam-Setup.exe', 'Awam-win-arm64.exe')) {
    ./scripts/sign-release.ps1 -Path (Join-Path 'artifacts/release' $name)
}
# 复验已有签名：
./scripts/sign-release.ps1 -Path artifacts/release/Awam.exe -VerifyOnly
```

- [ ] 3 个 Windows PE 产物均签名且 `signtool verify /pa /v` 通过；若未签名，确认 Release Notes 说明“未签名、更新时需二次确认”。
- [ ] `Awam-Setup.exe` 使用 CI 安装的同一 Inno Setup 版本（当前 `6.7.4`）从同一标签 `Awam.exe` 构建；不要用旧安装器替换。
- [ ] macOS `.app` 仍为 ad-hoc 签名；Linux 产物未签名。

## 6. 生成并校验 SHA-256 清单

```powershell
./scripts/generate-release-checksums.ps1 -Directory artifacts/release
./scripts/verify-release-assets.ps1 -Directory artifacts/release `
  -RequireAssets Awam.exe,Awam-Setup.exe,Awam-win-arm64.exe,Awam-linux-x64.tar.gz,Awam-macos-arm64.zip,Awam-macos-x64.zip,LICENSE,THIRD-PARTY-NOTICES.md `
  -RejectExtraFiles
```

- [ ] 生成脚本退出码 0，写出 `artifacts/release/SHA256SUMS.txt`：UTF-8 无 BOM、LF、按文件名排序、每行 `<64位小写hex>  <文件名>`，且不包含自身/临时文件；行数应为 `8`。
- [ ] 验证脚本退出码 0，摘要显示 `8 verified, 0 missing, 0 mismatched, 0 invalid, 0 unlisted required, 0 extra`（或等价全通过）。
- [ ] `SHA256SUMS.txt` 是完整性清单而非签名；只在签名完成后生成。

## 7. 发布 GitHub Release（9 个资产，精简无截图）

- [ ] 创建/更新对应 tag 的 Release（标题如 `Awam vX.Y.Z`），Release Notes 包含变更、已知限制、平台矩阵链接、署名/许可说明，且无未替换占位符；不附截图，也不写“截图见 Release”。
- [ ] 上传 6 个平台产物 + `LICENSE` + `THIRD-PARTY-NOTICES.md` = **8 个发布资产**，并**一并上传 `SHA256SUMS.txt`**（Release 页面共 9 个文件；截图不上传）。
- [ ] 上传后检查 Release 页面资产名与大小：`Awam.exe`、`Awam-Setup.exe`、`Awam-win-arm64.exe`、`Awam-linux-x64.tar.gz`、`Awam-macos-arm64.zip`、`Awam-macos-x64.zip`、`LICENSE`、`THIRD-PARTY-NOTICES.md`、`SHA256SUMS.txt`；确认没有任何 PNG 截图资产。
- [ ] 确认最新 Release 标记正确（非预发布/预发布状态符合预期），tag 指向的提交与 CI 通过提交一致。
- [ ] 若更新了 README 中的 `releases/latest/download/...` 链接，确认新 Release 已生效后链接可访问；README 内截图使用仓库相对路径 `docs/images/`，不依赖 Release 资产。

## 8. 发布后：重新下载并验证

在干净目录从 GitHub Release 重新下载全部资产（浏览器或 `gh release download vX.Y.Z -D artifacts/release-downloaded`），**不要复用本地构建目录**：

```powershell
./scripts/verify-release-assets.ps1 -Directory artifacts/release-downloaded `
  -RequireAssets Awam.exe,Awam-Setup.exe,Awam-win-arm64.exe,Awam-linux-x64.tar.gz,Awam-macos-arm64.zip,Awam-macos-x64.zip,LICENSE,THIRD-PARTY-NOTICES.md `
  -RejectExtraFiles
```

- [ ] 校验脚本退出码 0（8 verified、0 missing/mismatched/invalid/extra）。
- [ ] 平台产物 smoke（下载后的文件，而非构建产物）：
  - [ ] Windows x64：`Awam.exe --mcp` 发送 `initialize` + `tools/list`，退出码 0 且输出含 `jsonrpc`/`serverInfo`/`tools`；`--demo --no-history` 启动正常；`Awam-Setup.exe` 静默或交互安装 → 启动 → 从“设置 > 应用”或 `unins000.exe /VERYSILENT` 卸载，确认开始菜单/可选桌面快捷方式、安装目录与卸载登记被清理；另测 `scripts/install.ps1 -Source <下载的 Awam.exe>` 安装与 `-Uninstall` 卸载。
  - [ ] Windows ARM64（如条件允许/有 ARM64 设备）：运行 `Awam-win-arm64.exe --mcp` 同样检查；否则以 tag 对应 `windows-arm64` smoke 日志为准并在 Release Notes 标注预览。
  - [ ] Linux x64：解压 `Awam-linux-x64.tar.gz`，`chmod +x Awam && ./Awam --mcp` 检查同样 JSON-RPC 输出；桌面环境 `--demo --no-history` 启动检查（CI Xvfb smoke 已覆盖无崩溃）。
  - [ ] macOS arm64 / x64：解压 `.zip`，检查 `Awam.app/Contents/MacOS/Awam --mcp` 输出；`codesign --verify --deep --strict Awam.app` 仅验证 ad-hoc 签名成功；首次打开如被 Gatekeeper 拦截，记录当前未公证状态（不要宣称已公证）。
- [ ] 在 Release 页面确认 `releases/latest/download` 链接指向的新版本正确，且 Release 资产只有安装包/压缩包 + 许可文件 + `SHA256SUMS.txt`（无截图 PNG）；README 图片通过仓库 `docs/images/` 正常显示。
- [ ] 若发现资产缺失/哈希不匹配/版本不一致：修复后重新上传对应资产、重新生成并上传 `SHA256SUMS.txt`，再次执行第 8 节验证。
