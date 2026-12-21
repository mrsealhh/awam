using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using Xunit;

namespace Awam.Tests;

public class V0234MainTests
{
    [Fact]
    public void FooterRefreshPill_OpensIntervalMenu_AndAppliesSelectedInterval()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetInterval(1000);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        Assert.Equal(0, session.ErrorCount);

        var trigger = session.FindById("footer-interval");
        Assert.NotNull(trigger);
        session.Click(trigger!);
        Assert.NotNull(session.FindById("footer-interval-menu"));
        Assert.NotNull(session.FindById("footer-interval-option-500"));
        Assert.NotNull(session.FindById("footer-interval-option-2000"));
        Assert.NotNull(session.FindById("footer-interval-option-5000"));

        // Escape is handled by the shared store menu state, just like header dropdowns.
        session.PressKey(PhysicalKey.Escape);
        session.Settle(3);
        Assert.Null(store.OpenMenu.Peek());
        Assert.Null(session.FindById("footer-interval-menu"));

        session.Click(trigger!);
        session.Click(session.FindById("footer-interval-option-2000")!);
        Assert.Equal(2000, store.IntervalMs.Peek());
        Assert.Null(session.FindById("footer-interval-menu"));

        var pause = session.FindById("toggle-pause");
        Assert.NotNull(pause);
        session.Click(pause!);
        Assert.True(store.Paused.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void HardwareDiskBadge_FollowsDetectedMediaKind()
    {
        var ssd = new DiskHardwareInfo("WD Green", "本地磁盘", "NTFS", 240L << 30, "C:", "WD Green 2.5 240GB", "SSD", "SATA", 1);
        var hdd = new DiskHardwareInfo("WDC WD10EZEX", "文档", "NTFS", 1000L << 30, "F:", "WDC WD10EZEX-00MFCA0", "HDD", "SATA", 0);
        var unknown = new DiskHardwareInfo("Virtual", "虚拟盘", "NTFS", 64L << 30, "G:", "Virtual", "", "");
        Assert.Equal("SSD", HardwareFormat.DiskBadge(ssd));
        Assert.Equal("HDD", HardwareFormat.DiskBadge(hdd));
        Assert.NotEqual("SSD", HardwareFormat.DiskBadge(unknown));
        Assert.NotEqual("SSD", HardwareFormat.DiskBadge(hdd));
    }
}
