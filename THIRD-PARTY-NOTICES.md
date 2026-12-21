# 第三方组件与素材声明 / Third-Party Notices

Awam 本身以 [MITNC-1.0（MIT + NO CLAUDE）](LICENSE) 许可证发布（Copyright (c) 2026 Awam contributors）。该许可证采用 MIT 风格授权，但排除 Anthropic、其关联方及 Claude 等系统，属于 source-available（非 OSI 开源），详见 [`LICENSE`](LICENSE) 与 <https://github.com/the-shop/mitnc>。本文件汇总仓库内使用的第三方组件、素材及其许可信息，仅依据本仓库中实际存在的文件、子模块与包元数据核实；未列出的内容不表示没有版权，具体许可以各上游项目为准。第三方组件与素材仍遵循各自上游许可，MITNC-1.0 不改变其原许可，相关上游 LICENSE/NOTICE 均已保留。

## 运行时与界面框架

| 组件 | 版本 / 来源 | 许可证 | 仓库内许可文件 |
| --- | --- | --- | --- |
| AwAUI | `0.2.22`，源码 git 子模块 <https://github.com/AwAUI/AwAUI.git>（`external/AwAUI`，固定提交） | MIT，Copyright (c) 2026 AwAUI | [`external/AwAUI/LICENSE`](external/AwAUI/LICENSE) |
| AwAUI.Icons.Lucide | 随 AwAUI 源码子模块提供；图标来自 Lucide `1.56.0`（commit `440a1e1dfb1e712505308da46bead3c28b1f1398`） | Lucide 部分 ISC（Copyright (c) 2026 Lucide Icons and Contributors）；源自 Feather 的图标为 MIT（Copyright (c) 2013-present Cole Bemis） | [`external/AwAUI/src/AwAUI.Icons.Lucide/LICENSE`](external/AwAUI/src/AwAUI.Icons.Lucide/LICENSE) 及 `README.md` |
| AwA.Arc（`AwAUI.Arc.Primitives`、`AwAUI.Arc.Core`） | `0.1.9`，NuGet 包，项目 <https://github.com/AwAUI/AwA.Arc> | MIT（依据 NuGet 包元数据） | 见上游仓库 / NuGet 包 |
| 图标 | Lucide（经 AwAUI）与项目自绘 SVG（`src/Awam.App/UiIcons.cs` 等） | 如上；项目自绘图标随 Awam MITNC-1.0 许可 | — |

> 关于页与 README 中 `AwAUI 0.2.22`、`AwA.Arc 0.1.9` 的口径与 `external/AwAUI/Directory.Build.props`、`Directory.Packages.props` 保持一致。`Directory.Packages.props` 的 `<AwAUIVersion>` 属性当前未被工程引用，仅作版本口径同步。

## 桌宠动画素材

| 素材 | 来源 | 许可证 | 仓库内文件 |
| --- | --- | --- | --- |
| 透明帧动画 WebP（`idle` / `walk` / `float` / `wave` / `happy` / `drag` / `think`） | 改编自 <https://github.com/Bai-Cute/big-blue-fish-desktop-pet> 的 `code/BigBlueFish.Windows/assets/fish/`；上游动画来自 <https://github.com/PC2005-cloud/dsh-pet>；处理脚本见 `tools/build-pet-anims.py` | MIT，Copyright (c) 2026 PC2005-cloud | [`src/Awam.App/Assets/Pet/Anims/LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt)、[`src/Awam.App/Assets/Pet/Anims/NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt) |

以上动画素材以嵌入资源形式打包进应用，由 AwAUI 图像管线播放；应用不包含 WebView、GStreamer 或 ffmpeg 运行时。

## 构建与测试工具（不随应用分发）

| 包 | 版本（`Directory.Packages.props`） | 许可证（依据 NuGet 包元数据） |
| --- | --- | --- |
| `xunit` | `2.9.3` | Apache-2.0（Copyright (C) .NET Foundation） |
| `xunit.runner.visualstudio` | `3.1.5` | Apache-2.0（Copyright (C) .NET Foundation） |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | MIT（Copyright (c) Microsoft Corporation） |
| .NET SDK / 运行时 / NativeAOT | .NET 10 目标、.NET 11 SDK 构建 | MIT（Microsoft，<https://github.com/dotnet/runtime>） |

发布产物由 NativeAOT 编译，运行时不依赖这些测试包。GitHub Actions 工作流使用 `actions/checkout@v4`、`actions/setup-dotnet@v4`、`actions/upload-artifact@v4`（CI 基础设施，不随产品分发）。

## 独立参考项目声明（非依赖、未包含代码）

- **Argus**（<https://github.com/Ray-lea/Argus>）遵循 AGPL-3.0-or-later。Awam 是独立的 C# / AwAUI 项目，仅参考其公开产品形态与交互进行实现，与 Argus 及 AwAUI 团队无隶属关系；本仓库**不包含** Argus 的 Rust 源码、图标或图片资源，也未链接其代码。`docs/ARGUS_COMPARISON.md` 与 `tools/Awam.PerfProbe` 仅通过公开接口/独立进程做对照说明或测量。

## 许可文本位置

- Awam 主许可：[`LICENSE`](LICENSE)（MITNC-1.0 / `LicenseRef-MITNC-1.0`，MIT + NO CLAUDE，source-available 非 OSI 开源）
- AwAUI 与 Lucide/Feather：[`external/AwAUI/LICENSE`](external/AwAUI/LICENSE)、[`external/AwAUI/src/AwAUI.Icons.Lucide/LICENSE`](external/AwAUI/src/AwAUI.Icons.Lucide/LICENSE)
- 桌宠动画：[`src/Awam.App/Assets/Pet/Anims/LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt)

如发现遗漏或归属/版本不准确，请通过 Issue（非安全问题）或 PR 指出并附上可核实的上游信息。
