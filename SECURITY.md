# 安全策略 / Security Policy

## 支持版本

安全修复只面向最新发布的稳定版本（见 [Releases](https://github.com/mrsealhh/awam/releases/latest)）；不提供长期支持分支。若问题已在最新 `main` 修复，请说明受影响的发布版本与提交。

## 报告漏洞（请走私密渠道）

**不要**在公开 Issue、Discussion、Pull Request 或日志中披露未修复漏洞的细节、利用代码或用户数据。

请使用 GitHub 私密漏洞报告：

- <https://github.com/mrsealhh/awam/security/advisories/new>

如该入口当前不可用，请先通过仓库维护者的 GitHub 主页建立私密联系，仅说明“需要私密漏洞报告渠道”，不要在公开渠道发送漏洞细节。

报告中请尽量包含：

- 受影响的版本/提交与平台（Windows x64 / Windows ARM64 预览 / Linux x64 / macOS arm64 / macOS x64）；
- 组件范围（主应用、更新校验与安装、MCP `--mcp` stdio 服务、脚本/CI、依赖或打包产物）；
- 最小复现步骤、预期行为与实际影响；
- 必要的脱敏日志、配置片段或概念验证（PoC）；请移除令牌、API Key、证书/私钥、用户名、主机名、内网地址与个人路径；
- 若涉及第三方依赖（AwAUI、AwA.Arc、Lucide 等），请注明是上游问题还是 Awam 集成问题。

## 处理方式

- 维护者会尽快确认收到报告并在 GitHub Security Advisory 中协调修复与披露时间；这是源代码公开（source-available）项目，不承诺固定的响应时限或漏洞赏金。
- 在修复版本发布前，请保持报告私密，不要公开 PoC 或细节。
- 修复发布后，经协调可在 Advisory 中致谢报告者（如你愿意）。

## 安全模型与已知边界（请先阅读）

- **默认本地运行**：应用不包含遥测、账号、云同步或自动上传逻辑；历史记录写入本机用户目录（可用 `--no-history` 关闭），演示模式不写入磁盘。诊断导出由用户手动触发，内容可能包含主机名、进程路径、硬件与采样信息，分享前请自行脱敏。
- **只读 MCP（`--mcp`）**：仅在显式传入 `--mcp` 时启动，使用 stdio JSON-RPC，不监听网络端口，不提供修改类工具；普通 UI 启动不会启用。任何能向该进程写入 stdin/读取 stdout 的本机用户/程序都可调用其只读查询工具，请按本机权限边界使用。
- **更新校验**：Windows 更新下载后校验 Authenticode；无效、不受信任或无法校验的包会被拒绝，未签名包需要用户二次确认。当前公开发布包默认**未签名**（除非 Release Notes 明确说明已签名）；请只从官方 Release 下载并核对 `SHA256SUMS.txt`。SHA-256 清单用于完整性校验，不是代码签名。
- **平台边界**：Linux / macOS 的部分系统页面为只读或不支持；macOS `.app` 仅为 ad-hoc 签名、未公证。详见 [`docs/PLATFORM_MATRIX.md`](docs/PLATFORM_MATRIX.md)。
- **第三方依赖与素材**：见 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)。Argus 为独立的 AGPL-3.0-or-later 项目，本仓库不包含其源码、图标或图片资源。
- **不在范围内**：需要本机管理员/内核权限才能触发的纯本地权限提升、已明确标注为只读/不支持功能的预期提示、缺少有效利用路径的理论性问题、仅影响过期版本且最新版本已修复的问题。
