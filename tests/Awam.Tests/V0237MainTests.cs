using System.Collections.Generic;
using System.Linq;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0237MainTests
{
    static ProcessInfo P(int pid, int parent, string name, ProcessCategory cat, long createTime = 0)
    {
        var meta = ProcessCatalog.Get(name);
        return new ProcessInfo(pid, parent, 1, name, meta, cat, 1, 100L * 1048576, 80L * 1048576, 0, 0, 4, 10, 0x20, createTime, 0, 60L * 1048576);
    }

    static MonitorSnapshot Snapshot(params ProcessInfo[] procs) => new()
    {
        IsEmpty = false,
        Processes = procs,
        MemoryTotalBytes = 32L * 1024 * 1024 * 1024,
        TotalProcesses = procs.Length,
    };

    [Fact]
    public void ApplicationsView_TreatsFlutterVpnAppAsSiblingRoot_NotLauncherBackgroundChild()
    {
        // Live Windows shape: kdesk64 launches magpie, kwallpaper, adintermaster and RG-SSLVPN.
        // RG-SSLVPN is a separate Flutter desktop app whose only top-level window has an empty title and
        // an off-screen/tray position; it must be an Application root, not a Background child of kdesk64.
        var snap = Snapshot(
            P(17324, 2944, "kdesk64", ProcessCategory.Application, 100),
            P(17424, 17324, "kwallpaper", ProcessCategory.Application, 110),
            P(17864, 17324, "magpie", ProcessCategory.Application, 120),
            P(4896, 17864, "magpie-bun", ProcessCategory.Background, 130),
            P(30012, 17324, "RG-SSLVPN", ProcessCategory.Application, 140),
            P(30013, 30012, "RG-SSLVPNService", ProcessCategory.Background, 150));

        var rows = ProcessViewLogic.BuildRows(snap, ProcessViewMode.Applications, null, ProcessSortColumn.Name, false, static _ => false);
        var roots = rows.Where(r => !r.IsGroup && r.IsApplicationRoot).Select(r => r.Process.Pid).ToHashSet();
        Assert.Equal(new HashSet<int> { 17324, 17424, 17864, 30012 }, roots);

        var kdesk = rows.Single(r => !r.IsGroup && r.Process.Pid == 17324);
        Assert.Equal(1, kdesk.MemberCount);
        Assert.DoesNotContain(rows, r => !r.IsGroup && r.Process.Pid == 30012 && r.Depth != 0);

        var vpn = rows.Single(r => !r.IsGroup && r.Process.Pid == 30012);
        Assert.Equal(2, vpn.MemberCount);
        Assert.Contains(rows, r => !r.IsGroup && r.Process.Pid == 30013 && r.Depth == 1);

        Assert.True(ProcessViewLogic.TryGetApplicationCluster(snap, 30012, out var vpnMembers, out _));
        Assert.Equal(new[] { 30012, 30013 }, vpnMembers.Select(p => p.Pid).OrderBy(pid => pid).ToArray());
    }
}
