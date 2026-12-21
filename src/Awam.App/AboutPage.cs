using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class AboutPage : Component
{
    AwamStore? _store;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        var scroll = new Div { Class = (ClassValue)"settings-scroll" };

        scroll.Children.Add(new Div
        {
            Class = (ClassValue)"card about-hero",
            Children =
            [
                new Div { Class = (ClassValue)"about-logo", Children = [new Image { Source = AppIcon.Source, Width = 56, Height = 56, Alt = "Awam" }] },
                new Div
                {
                    Class = (ClassValue)"about-hero-text",
                    Children =
                    [
                        new Text("Awam · Awa Task Manager") { Class = (ClassValue)"about-title" },
                        new Text(Loc.T("Awam 是本机任务管理器，使用 AwAUI 和 Arc 构建。")) { Class = (ClassValue)"about-sub" },
                        new Div { Class = (ClassValue)"pill success", Children = [new Text("v" + AwamStore.AppVersion + " · AwAUI 0.2.22 · Arc 0.1.9")] },
                    ],
                },
            ],
        });

        scroll.Children.Add(new Div
        {
            Class = (ClassValue)"about-grid",
            Children = OperatingSystem.IsMacOS() ?
            [
                InfoCard("macOS · Mach / libproc", [Loc.T("实时模式采集本机进程和性能。演示模式使用合成数据，切换数据源会重置历史缓冲区。"), Loc.T("内存列采用物理内存占用量，无法读取时使用常驻内存。磁盘速率为可见进程的读写合计。"), Loc.T("当前账户可能无法读取其他用户或系统进程的全部指标。")]),
                InfoCard(Loc.T("隐私与权限"), [Loc.T("历史记录仅保存在本机，可用 --no-history 关闭。CSV 和诊断报告由你选择保存位置。"), Loc.T("仅列出当前会话的 launchd 服务。未运行的服务可能会按需启动。"), Loc.T("显示用户和本机的 LaunchAgents 与 LaunchDaemons 配置文件。文件存在不代表已启用。")]),
            ] :
            [
                InfoCard(Loc.T("已实现范围"), [
                    Loc.T("• 进程：按应用聚合（父行显示所有子进程的专用工作集/提交内存合计并按真实应用大小排序，可折叠）、进程树、平铺列表；搜索、13 列可选与排序（含 GPU）、表头拖拽换位、右缘调宽且布局持久化；真实应用图标与自绘矢量图标；逐进程 GPU；多选批量结束/优先级/效率模式/复制所选；右键菜单（结束全部、优先级、效率模式、启动规则、复制、打开文件位置、重启资源管理器）；EcoQoS 效率模式。"),
                    Loc.T("• 进程表列：默认 8 列按视口等比自适应且不出现横向滚动条；可在列菜单显示提交内存/GPU/线程/句柄/优先级；列顺序、宽度与显隐保存到本机 preferences.txt。"),
                    Loc.T("• 内存口径：内存列按专用工作集（可跨进程合计，不重复计共享页）；详情同时标注提交内存（Private Commit）与完整工作集（含共享页）。"),
                    Loc.T("• 泄漏提示：提交内存/句柄每 30 秒记录，至少观察 10 分钟后按五段低值与线性趋势判定疑似泄漏并在行内标记；句柄数达到 100,000 时立即标记为“句柄数异常”；演示模式提供明确的模拟示例。"),
                    Loc.T("• 性能：CPU 总览与每逻辑处理器曲线、动态频率与温度、内存组成、逐物理磁盘、逐网络适配器收发双曲线、GPU 利用率/温度/功耗、可用时的磁盘健康度（NVMe/ATA SMART）；概览卡与 5 个设备页。"),
                    Loc.T("• 系统：Windows 服务启停/重启/启动类型/删除/详情与恢复策略（无操作/快速/慢速预设及高级自定义：失败操作、失败命令、重启消息、重置周期、非崩溃失败标志）；Run、启动文件夹、应用包启动项与非系统计划任务（XML 解析 + schtasks 启停/删除）的启用/禁用/删除；TCP/UDP 连接与 IPv4 TCP 断开；Restart Manager 文件占用分析与文件/文件夹递归扫描（窗口拖放、最多 512 个文件、8 层）；支持替换 Windows 系统任务管理器（IFEO）。"),
                    Loc.T("• 运行新任务：顶部进程页终端图标或“更多”菜单打开运行对话框，支持标准权限、UAC 管理员、SYSTEM（winlogon 令牌）、TrustedInstaller（按需启动服务并校验 SID）与其他用户（Windows 凭据提示），支持带引号的完整路径与参数。"),
                    Loc.T("• 历史：分块惰性环形缓冲、多时间范围查询与降采样、单击曲线回看时刻、最忙进程 Top 5 快照；真实样本按天分片写入本机日志（30 天）并可导出 CSV。"),
                    Loc.T("• 外观与体验：默认浅色主题、无系统边框自绘标题栏（拖动/缩放/最小化/最大化/关闭）、6 款玻璃主题、Lucide 与自绘图标、简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español 界面、85%–130% 字体缩放、实时/演示数据源、窗口内快捷键、Windows 全局显示/隐藏与双击快速呼出热键可自定义（默认 Ctrl+Alt+Esc 与 Shift+Space）、跟随 Windows 强调色、Windows 11 Mica 背景材质可选、诊断信息导出、无头预览与真实事件级 UI 测试。"),
                    Loc.T("• 更新与仓库：顶部图标入口打开 GitHub 仓库与软件更新中心；通过 GitHub Releases Atom 源查看发布说明、检查/下载/应用 Awam.exe 更新，支持默认自动更新与允许后续更新（预发布）开关，偏好保存到本机 preferences.txt；下载后校验 Authenticode：有效签名直接应用，无效或不受信任的签名拒绝应用，未签名包需二次确认并提示。"),
                    Loc.T("• 本机只读 MCP：显式传入 `--mcp` 时在 stdio 上提供单行 JSON-RPC 服务（默认不启动、不监听端口、无修改工具），共 13 个只读工具：`list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections`、`find_file_holders`，以及历史 `list_history_metrics`、`get_history_series`、`find_history_events`、`get_history_moment`、`get_history_processes`；默认对路径、账户、命令行参数与远端地址脱敏，显式传 `includeSensitive: true` 才返回原始值；文件占用合并 Restart Manager 与用户态句柄扫描（共享打开与目录句柄）。"),
                    Loc.T("• 单实例与托盘：再次启动会唤醒并前置已有窗口；任务栏通知区实时显示 CPU 负载条图标、基础性能 tooltip 与鼠标移入的 Bento 卡片式性能面板；右键菜单展示基础性能并支持显示主窗口、暂停或继续采样、打开设置与退出；关闭主窗口默认隐藏到托盘，可改为直接退出；可开启桌面趋势挂件。"),
                ]),
                InfoCard(Loc.T("性能设计"), [
                    Loc.T("• 原生优先：NtQuerySystemInformation 读取进程、每核 CPU、专用工作集偏移 8、完整工作集偏移 144、私有提交偏移 200；PDH 读取磁盘、网络与 GPU；GetExtendedTcpTable 读取连接；SCM 与 Restart Manager 直接调用系统 API。"),
                    Loc.T("• 复用缓冲区与上一采样映射，不逐进程调用 WMI、不启动 sc.exe 或 netstat.exe；稳定进程的名称字符串与元数据对象直接复用。"),
                    Loc.T("• 体积与依赖：通过 git 子模块显式引用 AwAUI 0.2.22 源码（UI/Themes/Controls/Desktop/Icons）与 AwA.Arc Primitives 0.1.9；更新中心使用 WinHTTP 与内置轻量解析器，避免引入 HttpClient/System.Text.Json；win-x64 NativeAOT 单文件约 18 MiB。"),
                    Loc.T("• PDH 将高频核心计数器与 GPU 通配查询拆分，GPU 查询降频到每 4 个采样点一次；可见窗口枚举每 2 个采样点刷新一次；实例名直接从原生 UTF-16 缓冲区解析，不分配字符串，并按 PID 聚合出逐进程 GPU。"),
                    Loc.T("• 历史样本按 22 字节紧凑格式（Int64 时间戳 + 3 个百分比 ushort + 4 个 Half 速率）存入按需分配的 4096 点分块，30 天 1 Hz 满容量约 57 MB；查询在输出数组上原地累加并使用池化计数数组，半价分配。"),
                    Loc.T("• 曲线由 DrawingSurface 直接录制 DrawingContext；悬停只触发 InvalidatePaint，不修改 State、不重建组件树。"),
                    Loc.T("• 根组件仅订阅页面、主题与弹窗等结构状态；1 Hz 采样不会重建 Shell。"),
                ]),
                InfoCard(Loc.T("AwAUI 验证结论"), [
                    Loc.T("• 纯 C# Component.Build() 在 0.2.22 上可以独立完成完整桌面应用，无需 XAML 或 .awaui 标记文件。"),
                    Loc.T("• CSS Flex + Grid 足以复刻 Argus 风格的顶部概览卡、可排序表格、右侧详情栏与底部状态栏。"),
                    Loc.T("• DrawingSurface 原生自绘折线与渐变面积接入成本低，悬停十字线无需每帧 VDOM 重建。"),
                    Loc.T("• 需要留意的点：DrawingSurface 在弹性布局中应使用确定高度；无手写 Props 胶水时优先通过 Context + 纯投影方法拆分组件。"),
                    Loc.T("• 当前未覆盖：MFT/USN 全局文件枚举，以及需要内核驱动或厂商接口的 CPU 封装功耗、风扇与 SMART 健康度；Windows ARM64 提供 CI 预览构建，安装提供 scripts/install.ps1 与 Inno Setup 安装包 Awam-Setup.exe；这些主要是后续迭代或需真实用户反馈优化的项。"),
                ]),
                InfoCard(Loc.T("独立实现与致谢"), [
                    Loc.T("• Awam（Awa Task Manager）是独立的 C# / AwAUI 桌面任务管理器，以 MITNC-1.0（MIT + NO CLAUDE，source-available，非 OSI 开源）许可证发布；仅参考 Argus 公开的产品形态与交互布局进行独立实现，不包含复制其源代码或图片资源。"),
                    Loc.T("• Argus 是 Ray-lea 使用 Rust 与 GPUI Kit 开发的现代 Windows 任务管理器（AGPL-3.0-or-later）：https://github.com/Ray-lea/Argus"),
                    Loc.T("• Awam 不是 Argus 官方项目；“Argus”名称与链接仅用于说明设计参考与致谢。"),
                ]),
                InfoCard(Loc.T("构建信息"), [
                    Loc.T("• 界面框架：AwAUI 0.2.22（源码子模块） · 纯 C# code-first · 自绘 DrawingSurface"),
                    Loc.T("• 目标框架：.NET 10 · net10.0-windows · C# 最新语言版本"),
                    Loc.T("• 渲染：Apple 芯片 Mac 默认使用 Metal，其他平台默认使用软件渲染。可用 --software 或 --gpu 手动切换。"),
                    Loc.T("• 数据源：Windows 原生采样器 + 可切换的确定性演示采样器（演示泄漏标记会明确标注为模拟）"),
                    Loc.T("• 历史持久化：真实样本按 UTC 日写入 LocalAppData\\Awam\\history（AWAMH1 二进制格式，每样本 36 字节），保留 30 天；演示数据不落盘"),
                    Loc.T("• 发布：支持 NativeAOT / win-x64 单文件发布，platforms 工作流提供 Windows ARM64 预览构建；scripts/install.ps1 提供每用户安装/卸载与开始菜单快捷方式，installer/Awam.iss 构建 Inno Setup 安装包 Awam-Setup.exe，scripts/sign-release.ps1 提供 Authenticode 签名钩子；详见仓库 README。"),
                ]),
            ],
        });

        var links = new Div
        {
            Class = (ClassValue)"card settings-card",
            Children =
            [
                new Text(Loc.T("参考链接")) { Class = (ClassValue)"settings-title" },
                new Div
                {
                    Class = (ClassValue)"option-row",
                    Children =
                    [
                        Ui.Button("about-open-argus", Loc.T("打开 Argus 仓库"), _ => Open("https://github.com/Ray-lea/Argus", store), "btn sm"),
                        Ui.Button("about-open-awaui", Loc.T("打开 AwAUI 文档"), _ => Open("https://awaui.com/docs/build-with-ai", store), "btn sm"),
                        Ui.Button("about-open-llms", "AwAUI llms.txt", _ => Open("https://awaui.com/llms.txt", store), "btn sm ghost"),
                    ],
                },
            ],
        };
        scroll.Children.Add(links);

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0; padding: 4px 6px;",
                    Children = [scroll],
                },
            ],
        };
    }

    static Div InfoCard(string title, string[] lines)
    {
        var div = new Div { Class = (ClassValue)"card about-card" };
        div.Children.Add(new Text(title) { Class = (ClassValue)"settings-title" });
        foreach (string line in lines)
            div.Children.Add(new Text(line) { Class = (ClassValue)"about-list" });
        return div;
    }

    void Open(string url, AwamStore store) { _ = OpenUriAsync(url, store); }

    async Task OpenUriAsync(string url, AwamStore store)
    {
        try
        {
            var launcher = Root?.Launcher;
            if (launcher is null)
            {
                store.Notify(Loc.T("当前平台不支持打开外部链接。"), NoticeKind.Error);
                return;
            }
            bool ok = await launcher.LaunchUriAsync(new Uri(url));
            if (!ok) store.Notify(Loc.F("无法打开链接：{0}", url), NoticeKind.Error);
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开链接失败：{0}", ex.Message), NoticeKind.Error);
        }
    }
}
