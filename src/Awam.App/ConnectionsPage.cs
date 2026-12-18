using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class ConnectionsPage : Component
{
    readonly State<ConnectionInfo[]> _items = new([]);
    readonly State<bool> _loading = new(true);
    readonly State<string?> _error = new((string?)null);
    readonly State<string> _query = new(string.Empty);
    readonly State<int> _filter = new(0);
    AwamStore? _store;
    Timer? _timer;
    int _refreshing;

    protected override void OnMount()
    {
        base.OnMount();
        _ = ReloadAsync();
        _timer = new Timer(_ => Refresh(), null, 2200, 2200);
    }

    protected override void OnUnmount()
    {
        _timer?.Dispose();
        _timer = null;
        base.OnUnmount();
    }

    void Refresh() { _ = ReloadAsync(); }

    async Task ReloadAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        try
        {
            // In demo mode, endpoints still come from the real machine; pass null so process names are resolved
            // from live PIDs instead of the synthetic demo PID table.
            var snap = _store is { } store && !store.IsDemo.Peek() ? store.Snapshot.Peek() : null;
            var result = await Task.Run(() =>
            {
                var list = ConnectionCatalog.Load(snap, out string? err);
                return (List: list, Error: err);
            }).ConfigureAwait(false);
            _items.Value = result.List;
            _error.Value = result.Error;
            _loading.Value = false;
        }
        catch (Exception ex)
        {
            _error.Value = ex.Message;
            _loading.Value = false;
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        var items = _items.Value;
        bool loading = _loading.Value;
        string? error = _error.Value;
        string query = _query.Value;
        int filter = _filter.Value;

        var filtered = new List<ConnectionInfo>(items.Length);
        int tcp = 0, udp = 0, listen = 0, established = 0;
        for (int i = 0; i < items.Length; i++)
        {
            var c = items[i];
            if (c.IsUdp) udp++; else tcp++;
            if (c.StateCode == 2) listen++;
            if (c.StateCode == 5) established++;
            if (filter == 1 && c.StateCode != 2) continue;
            if (filter == 2 && c.StateCode != 5) continue;
            if (filter == 3 && !c.IsUdp) continue;
            if (!string.IsNullOrWhiteSpace(query) && !Matches(c, query)) continue;
            filtered.Add(c);
        }

        var toolbar = new Div
        {
            Class = (ClassValue)"toolbar-row",
            Children =
            [
                new Text(Loc.T("连接与端口")) { Class = (ClassValue)"card-title" },
                new Text(Loc.F("{0} / {1} 个端点 · TCP {2} · UDP {3}", filtered.Count, items.Length, tcp, udp)) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                new Input
                {
                    Id = "connections-search",
                    Class = (ClassValue)"input-box",
                    Value = query,
                    Placeholder = Loc.T("搜索端口、地址、进程或 PID…"),
                    OnInput = e => _query.Value = e.Value,
                },
                new AwA.Arc.SegmentedControl
                {
                    Value = filter.ToString(CultureInfo.InvariantCulture),
                    ValueChanged = key => _filter.Value = int.Parse(key, CultureInfo.InvariantCulture),
                    Size = AwA.Arc.ControlSize.Small,
                    Options =
                    [
                        new AwA.Arc.SegmentedOption("0", Loc.T("全部")),
                        new AwA.Arc.SegmentedOption("1", Loc.T("侦听")),
                        new AwA.Arc.SegmentedOption("2", Loc.T("已建立")),
                        new AwA.Arc.SegmentedOption("3", "UDP"),
                    ],
                },
                Ui.Button("connections-refresh", Loc.T("刷新"), _ => Refresh(), "btn sm", loading: loading),
            ],
        };

        Node body;
        if (loading && items.Length == 0)
        {
            body = Empty(Loc.T("正在读取 TCP / UDP 端点表…"), OperatingSystem.IsMacOS() ? Loc.T("每 3 秒刷新当前账户可见的 TCP 和 UDP 端点。此处无法断开连接。") : Loc.T("通过 GetExtendedTcpTable 与 GetExtendedUdpTable 枚举 IPv4 与 IPv6 端点及所属进程。"));
        }
        else if (!string.IsNullOrEmpty(error) && items.Length == 0)
        {
            body = Empty(Loc.T("无法读取连接表"), error!);
        }
        else if (filtered.Count == 0)
        {
            body = Empty(Loc.T("没有匹配的连接"), Loc.T("尝试切换筛选条件或清空搜索关键字。"));
        }
        else
        {
            var columns = new DataTableColumn[]
            {
                new("protocol", Loc.T("协议"), 66, 54, 140),
                new("local", Loc.T("本地地址"), 196, 130, 620),
                new("remote", Loc.T("远程地址"), 196, 130, 620),
                new("state", Loc.T("状态"), 92, 72, 200),
                new("process", Loc.T("进程"), 190, 140, 620, Flexible: true),
                new("pid", "PID", 64, 48, 160, AlignRight: true),
                new("actions", Loc.T("操作"), 96, 88, 220, AlignRight: true),
            };
            var tableState = store.GetDataTable("connections", () => DataTableLayout.Create(columns));
            var rows = new List<DataTableRow>(filtered.Count);
            int index = 0;
            foreach (var conn in filtered)
            {
                int rowIndex = index++;
                Node? action = conn.CanDisconnect
                    ? Ui.Button("conn-disconnect-" + rowIndex, Loc.T("断开"), _ => store.RequestDisconnect(conn), "btn sm danger")
                    : null;
                var processChildren = new NodeList
                {
                    new Text(conn.FriendlyName) { Class = (ClassValue)"pfriendly" },
                    string.IsNullOrEmpty(conn.ProcessName) ? null : new Text(Formatting.ExeLabel(conn.ProcessName)) { Class = (ClassValue)"pexename" },
                };
                var cells = new Dictionary<string, Node?>
                {
                    ["protocol"] = new Div
                    {
                        Class = (ClassValue)"tcell vcenter",
                        Children = [new Text(conn.Protocol) { Class = (ClassValue)("state-pill " + (conn.IsUdp ? "off" : "ok")) }],
                    },
                    ["local"] = new Div { Class = (ClassValue)"tcell mono strong", Children = [new Text(conn.LocalEndpoint)] },
                    ["remote"] = new Div { Class = (ClassValue)"tcell mono", Children = [new Text(conn.RemoteEndpoint)] },
                    ["state"] = new Div
                    {
                        Class = (ClassValue)"tcell vcenter",
                        Children = [new Text(conn.State) { Class = (ClassValue)("state-pill " + StateClass(conn)) }],
                    },
                    ["process"] = new Div
                    {
                        Class = (ClassValue)"tcell",
                        Children = [new Div { Class = (ClassValue)"conn-process", Children = processChildren }],
                    },
                    ["pid"] = new Div { Class = (ClassValue)"tcell num mono", Children = [new Text(conn.Pid.ToString(CultureInfo.InvariantCulture))] },
                    ["actions"] = new Div { Class = (ClassValue)"tcell actions", Children = [action ?? new Div()] },
                };
                var rowConn = conn;
                rows.Add(new DataTableRow(
                    conn.Key + ":" + rowIndex.ToString(CultureInfo.InvariantCulture),
                    cells,
                    OnPointerDown: e =>
                    {
                        if (e.Button == PointerButtons.Right)
                        {
                            e.PreventDefault();
                            store.OpenConnectionContextMenu(rowConn, e.Position.X, e.Position.Y);
                        }
                    },
                    DomId: "connection-row-" + rowIndex.ToString(CultureInfo.InvariantCulture)));
            }
            body = DataTableWidget.Build(store, tableState, columns, rows);
        }

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0;",
                    Children =
                    [
                        toolbar,
                        body,
                        new Text(OperatingSystem.IsMacOS() ? Loc.T("每 3 秒刷新当前账户可见的 TCP 和 UDP 端点。此处无法断开连接。") : Loc.T("每 3 秒刷新一次。断开连接调用 SetTcpEntry(DELETE_TCB)，仅支持 IPv4 TCP 且通常需要管理员权限；UDP、IPv6 与系统服务侦听端点不提供断开操作。")) { Class = (ClassValue)"history-hint" },
                    ],
                },
            ],
        };
    }

    static bool Matches(ConnectionInfo c, string query)
    {
        var q = query.AsSpan().Trim();
        if (c.LocalEndpoint.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (c.RemoteEndpoint.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (c.FriendlyName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (c.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (c.State.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (q.Length <= 10 && int.TryParse(q, out int number)) return c.Pid == number || c.LocalPort == number || c.RemotePort == number;
        return q.Length <= 6 && c.LocalPort.ToString(CultureInfo.InvariantCulture).Contains(q, StringComparison.Ordinal);
    }

    static string StateClass(ConnectionInfo c)
    {
        if (c.IsUdp) return "off";
        return c.StateCode switch
        {
            2 => "warn",
            5 => "ok",
            _ => "off",
        };
    }

    static Div Empty(string title, string text) => new()
    {
        Class = (ClassValue)"empty-state",
        Children =
        [
            new Text(title) { Class = (ClassValue)"empty-title" },
            new Text(text) { Class = (ClassValue)"empty-text" },
        ],
    };
}
