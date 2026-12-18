using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.UI;
using Xunit;

namespace Awam.Tests;

public class V0202FeatureTests
{
    [Fact]
    public void ProcessTableLayout_SerializesAndRestoresOrderVisibilityAndWidths()
    {
        var custom = ProcessTableLayout.Default
            .WithVisible(ProcessSortColumn.Gpu, true)
            .WithVisible(ProcessSortColumn.Handles, true)
            .MoveTo(ProcessSortColumn.Cpu, 5)
            .WithWidth(ProcessSortColumn.Name, 310.5)
            .WithWidth(ProcessSortColumn.Gpu, 76);
        Assert.False(custom.NameFlexible);

        string text = custom.Serialize();
        Assert.True(ProcessTableLayout.TryParse(text, out var restored));
        Assert.False(restored.NameFlexible);
        Assert.Equal(custom.Order, restored.Order);
        Assert.Equal(310.5, restored.Width(ProcessSortColumn.Name), 3);
        Assert.Equal(76, restored.Width(ProcessSortColumn.Gpu), 3);
        Assert.True(restored.IsVisible(ProcessSortColumn.Handles));

        // Malformed or out-of-range persisted values are rejected/clamped instead of corrupting the table.
        Assert.False(ProcessTableLayout.TryParse("garbage", out _));
        Assert.False(ProcessTableLayout.TryParse("v2|1|Name|Name:240", out _));
        Assert.True(ProcessTableLayout.TryParse("v1|0|Name,cpu,NotAColumn|name:99999,cpu:-10", out var clamped));
        Assert.Equal(ProcessSortColumn.Name, clamped.Order[0]);
        Assert.Equal(ProcessTableLayout.MaxWidth(ProcessSortColumn.Name), clamped.Width(ProcessSortColumn.Name), 3);
        Assert.Equal(ProcessTableLayout.MinWidth(ProcessSortColumn.Cpu), clamped.Width(ProcessSortColumn.Cpu), 3);
    }

    [Fact]
    public void DataTableLayout_SerializesAndMergesNewColumnsOnRestore()
    {
        var columns = new[]
        {
            new DataTableColumn("a", "A", 200, 80, 600, Flexible: true),
            new DataTableColumn("b", "B", 150, 60, 500),
            new DataTableColumn("c", "C", 120, 50, 400),
        };
        var defaults = DataTableLayout.Create(columns);
        // Resizing the flexible column freezes all tracks into explicit pixel widths.
        var custom = defaults.MoveTo("b", 0).WithWidth("a", 222.5, columns.ToDictionary(c => c.Id, c => c));
        Assert.False(custom.Flexible);

        Assert.True(DataTableLayout.TryParse(custom.Serialize(), defaults, out var restored));
        Assert.False(restored.Flexible);
        Assert.Equal(new[] { "b", "a", "c" }, restored.Order.ToArray());
        Assert.Equal(222.5, restored.Width("a"), 3);
        Assert.Equal(3, restored.MinWidths.Count);

        // A layout saved before a new column existed still gets the new column appended.
        Assert.True(DataTableLayout.TryParse("v1|1|a|a,b|a:210,b:160", defaults, out var merged));
        Assert.True(merged.Flexible);
        Assert.Equal(new[] { "a", "b", "c" }, merged.Order.ToArray());
        Assert.Equal(210, merged.Width("a"), 3);
        Assert.Equal(120, merged.Width("c"), 3);

        Assert.False(DataTableLayout.TryParse("bad", defaults, out _));
        Assert.False(DataTableLayout.TryParse("v1|2|a|a|a:200", defaults, out _));
    }

    [Fact]
    public void Preferences_RoundTripColumnLayouts_IncludingUnopenedTables()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-layout-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "preferences.txt");
        Directory.CreateDirectory(dir);
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            var options = new[]
            {
                new DataTableColumn("a", "A", 200, 80, 600, Flexible: true),
                new DataTableColumn("b", "B", 150, 60, 500),
                new DataTableColumn("c", "C", 120, 50, 400),
            };
            ProcessSortColumn[] processOrder;
            double savedNameWidth;
            string[] serviceOrder;
            double savedServiceWidth;

            using (var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true))
            {
                var prefs = UserPreferences.Load(path);
                prefs.ColumnLayouts["files"] = "v1|1|a|a,b,c|a:200,b:150,c:120";
                store.AttachPreferences(prefs);

                store.SetColumnVisible(ProcessSortColumn.Gpu, true);
                store.SetColumnVisible(ProcessSortColumn.Handles, true);
                store.BeginHeaderDrag(ProcessSortColumn.Cpu, 100);
                store.UpdateHeaderDrag(520);
                store.EndHeaderDrag();
                store.BeginColumnResize(ProcessSortColumn.Name, 100, renderedNameWidth: 240);
                store.UpdateColumnResize(140);
                store.EndColumnResize();
                Assert.False(store.TableLayout.Peek().NameFlexible);
                processOrder = store.TableLayout.Peek().Order.ToArray();
                savedNameWidth = store.TableLayout.Peek().Width(ProcessSortColumn.Name);
                Assert.True(savedNameWidth > 240);

                var state = store.GetDataTable("services", () => DataTableLayout.Create(options));
                store.BeginDataTableInteraction(state);
                state.BeginHeaderDrag("b", 100, options.ToDictionary(c => c.Id, c => c));
                store.UpdateDataTableDrag(420);
                state.EndHeaderDrag();
                state.BeginColumnResize("b", 100,
                    new Dictionary<string, double> { ["a"] = 200, ["b"] = 150, ["c"] = 120 },
                    options.ToDictionary(c => c.Id, c => c));
                store.UpdateDataTableDrag(150);
                store.EndDataTableInteractions();
                Assert.Equal("b", state.Layout.Peek().Order[^1]);
                Assert.False(state.Layout.Peek().Flexible);
                serviceOrder = state.Layout.Peek().Order.ToArray();
                savedServiceWidth = state.Layout.Peek().Width("b");
                Assert.Equal(200, savedServiceWidth, 3);
            }

            var loaded = UserPreferences.Load(path);
            Assert.True(loaded.ColumnLayouts.ContainsKey("process"));
            Assert.True(loaded.ColumnLayouts.ContainsKey("services"));
            Assert.Equal("v1|1|a|a,b,c|a:200,b:150,c:120", loaded.ColumnLayouts["files"]);

            using var reloaded = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            reloaded.AttachPreferences(loaded);
            Assert.False(reloaded.TableLayout.Peek().NameFlexible);
            Assert.Equal(processOrder, reloaded.TableLayout.Peek().Order.ToArray());
            Assert.Equal(savedNameWidth, reloaded.TableLayout.Peek().Width(ProcessSortColumn.Name), 3);
            Assert.True(reloaded.TableLayout.Peek().IsVisible(ProcessSortColumn.Gpu));
            Assert.True(reloaded.TableLayout.Peek().IsVisible(ProcessSortColumn.Handles));

            var restoredState = reloaded.GetDataTable("services", () => DataTableLayout.Create(options));
            Assert.False(restoredState.Layout.Peek().Flexible);
            Assert.Equal(serviceOrder, restoredState.Layout.Peek().Order.ToArray());
            Assert.Equal(savedServiceWidth, restoredState.Layout.Peek().Width("b"), 3);
            // The service table merged the saved layout above; the unopened files entry is still intact.
            Assert.Equal("v1|1|a|a,b,c|a:200,b:150,c:120", loaded.ColumnLayouts["files"]);

            reloaded.ResetUiDefaults();
            var reset = UserPreferences.Load(path);
            Assert.Equal(ProcessTableLayout.Default.Serialize(), reset.ColumnLayouts["process"]);
            Assert.Equal(8, reloaded.TableLayout.Peek().Order.Count);
        }
        finally
        {
            Loc.Set(previousLanguage);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void SelectedProcessesClipboardText_IsSortedTabSeparatedAndLocalized()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            var snap = store.Snapshot.Peek();
            var child = snap.FindProcess(12040)!.Value;
            var parent = snap.FindProcess(11020)!.Value;
            string text = AwamStore.BuildSelectedProcessesClipboardText([child, parent]);
            string[] lines = text.Replace("\r", string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(3, lines.Length);
            Assert.Equal("名称\tPID\tCPU\t内存\t提交内存", lines[0]);
            Assert.StartsWith(parent.FriendlyName + "\t11020\t", lines[1]);
            Assert.StartsWith(child.FriendlyName + "\t12040\t", lines[2]);
            Assert.Contains(Formatting.Bytes(parent.CommitBytes), lines[1]);
            Assert.Empty(AwamStore.BuildSelectedProcessesClipboardText([]));
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }

    [Fact]
    public void ExplorerDetection_MatchesOnlyShellImageNames()
    {
        Assert.True(ProcessActions.IsExplorerImage("explorer"));
        Assert.True(ProcessActions.IsExplorerImage("explorer.exe"));
        Assert.True(ProcessActions.IsExplorerImage("EXPLORER.EXE"));
        Assert.False(ProcessActions.IsExplorerImage("explorerhelper.exe"));
        Assert.False(ProcessActions.IsExplorerImage("msedge.exe"));
        Assert.False(ProcessActions.IsExplorerImage(null));
        Assert.False(ProcessActions.IsExplorerImage(""));
    }

    [Fact]
    public void Ui_SelectionBar_CopiesSelectedProcesses_AndExplorerRowOffersRestart()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
            var rows = session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).Take(2).ToArray();
            Assert.Equal(2, rows.Length);
            int pid0 = int.Parse(rows[0].GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);
            int pid1 = int.Parse(rows[1].GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);

            session.Click(rows[0]);
            session.ClickWithModifiers(rows[1], KeyModifiers.Control);
            Assert.Equal(2, store.SelectedCount);
            Assert.NotNull(session.FindById("selection-bar"));
            var copyButton = session.FindById("batch-copy");
            Assert.NotNull(copyButton);
            session.Click(copyButton!);
            session.Settle(2);

            var clipboard = Assert.IsType<HeadlessClipboard>(session.Window.Clipboard);
            string expected = AwamStore.BuildSelectedProcessesClipboardText(store.GetSelectedProcesses());
            Assert.False(string.IsNullOrWhiteSpace(expected));
            Assert.Equal(expected, clipboard.Text);
            Assert.Contains($"\t{pid0}\t", expected);
            Assert.Contains($"\t{pid1}\t", expected);

            store.ClearSelection();
            session.Settle(2);
            var explorerRow = session.Descendants().First(e => e.GetAttribute("data-process-id") == "4920");
            session.RightClick(explorerRow);
            if (OperatingSystem.IsWindows())
            {
                var restart = session.FindById("ctx-restart-explorer");
                Assert.NotNull(restart);
                session.Click(restart!);
                var pending = store.Pending.Peek();
                Assert.NotNull(pending);
                Assert.Equal("重启资源管理器", pending!.Title);
                store.DismissPending();
            }
            else
            {
                Assert.Null(session.FindById("ctx-restart-explorer"));
                store.CloseRowContextMenu();
            }
            session.Settle(2);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }
}
