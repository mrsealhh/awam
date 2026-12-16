using System;
using Awam.App;
using Awam.Core;

namespace Awam.Tests;

public class MacAndArcTests
{
    [Fact]
    public void SocketFields_KeepAddressFamiliesAndOwnersSeparate()
    {
        var items = MacCatalogs.ParseConnections([
            "p321", "cworker", "f8", "tIPv6", "PTCP", "n[::1]:5050->[::1]:9001", "TST=ESTABLISHED",
            "f10", "tIPv4", "PUDP", "n*:53", "p322", "cother", "f6", "tIPv4", "PTCP", "n127.0.0.1:8888", "TST=LISTEN",
        ], null);
        Assert.Equal(3, items.Length);
        Assert.Equal("[::1]:9001", items[0].RemoteEndpoint);
        Assert.Equal(5, items[0].StateCode);
        Assert.False(items[1].IsIpv6);
        Assert.Equal("UDP", items[1].State);
        Assert.Equal(321, items[1].Pid);
        Assert.Equal(322, items[2].Pid);
        Assert.Equal(2, items[2].StateCode);
        Assert.All(items, item => Assert.False(item.CanDisconnect));
    }

    [Fact]
    public void ReduceMotion_SurvivesNavigationAndThemeChanges()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6);
        session.Click(session.FindById("settings-reduce-motion")!);
        Assert.True(store.ReduceMotion.Peek());
        session.Click(session.FindById("toggle-theme")!);
        session.Click(session.FindById("nav-history")!);
        Assert.Equal(AwamPage.History, store.Page.Peek());
        Assert.Equal(AwA.Arc.ArcMotionLevel.Off, AwA.Arc.ArcThemeManager.MotionLevel);
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("class")?.Contains("page-enter", StringComparison.Ordinal) == true);
        Assert.Equal(0, session.ErrorCount);
    }
}
