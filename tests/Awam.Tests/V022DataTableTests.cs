using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.UI;

namespace Awam.Tests;

public class V022DataTableTests
{
    static readonly DataTableColumn[] Columns =
    [
        new("a", "A", 200, 80, 600, Flexible: true),
        new("b", "B", 140, 60, 500),
        new("c", "C", 140, 60, 500),
        new("d", "D", 140, 60, 500),
    ];

    static DataTableRow MakeRow(int index)
    {
        var cells = new Dictionary<string, Node?>(Columns.Length)
        {
            ["a"] = new Div { Children = [new Text("row-" + index.ToString(CultureInfo.InvariantCulture))] },
            ["b"] = new Div { Children = [new Text("b-" + index.ToString(CultureInfo.InvariantCulture))] },
            ["c"] = new Div { Children = [new Text("c-" + index.ToString(CultureInfo.InvariantCulture))] },
            ["d"] = new Div { Children = [new Text("d-" + index.ToString(CultureInfo.InvariantCulture))] },
        };
        return new DataTableRow("row:" + index.ToString(CultureInfo.InvariantCulture), cells, DomId: "row-" + index.ToString(CultureInfo.InvariantCulture));
    }

    static Div FindBody(Node root)
    {
        var viewport = Assert.IsType<Div>(root);
        var scroll = Assert.IsType<Div>(Assert.Single(viewport.Children));
        Assert.Equal(2, scroll.Children.Count);
        return Assert.IsType<Div>(scroll.Children[1]);
    }

    static string SpacerHeightText(Node node)
    {
        var spacer = Assert.IsType<Div>(node);
        string style = spacer.Style.Text ?? string.Empty;
        Assert.Contains("flex-shrink:0", style, StringComparison.Ordinal);
        const string prefix = "height:";
        int start = style.IndexOf(prefix, StringComparison.Ordinal);
        Assert.True(start >= 0, style);
        int end = style.IndexOf("px", start, StringComparison.Ordinal);
        Assert.True(end > start, style);
        return style.Substring(start + prefix.Length, end - start - prefix.Length);
    }

    static int CountNodes(Node node)
    {
        int count = 0;
        var stack = new Stack<Node>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            Node current = stack.Pop();
            switch (current)
            {
                case ElementNode element:
                    count++;
                    foreach (Node child in element.Children) stack.Push(child);
                    break;
                case Fragment fragment:
                    foreach (Node child in fragment.Children) stack.Push(child);
                    break;
                case TextNode:
                    count++;
                    break;
            }
        }
        return count;
    }

    [Fact]
    public void WindowCalculation_CoversEmptyThresholdFirstMiddleBottomAndSpacerHeights()
    {
        Assert.Equal((0, 0), DataTableLayoutState.ComputeRowWindow(0, 0, 18));
        Assert.Equal((0, 100), DataTableLayoutState.ComputeRowWindow(100, 3800, 18));
        Assert.Equal((0, 50), DataTableLayoutState.ComputeRowWindow(50, 99999, 18));

        const int count = 1000;
        const float pitch = DataTableLayoutState.RowPitch;
        Assert.Equal(38f, pitch);

        var first = DataTableLayoutState.ComputeRowWindow(count, 0, 18);
        Assert.Equal(0, first.From);
        Assert.Equal(32, first.To);

        var middle = DataTableLayoutState.ComputeRowWindow(count, 150 * pitch, 18);
        Assert.Equal(144, middle.From);
        Assert.Equal(176, middle.To);
        Assert.InRange(150, middle.From, middle.To - 1);

        var bottom = DataTableLayoutState.ComputeRowWindow(count, 1000 * pitch, 18);
        Assert.Equal(count - 32, bottom.From);
        Assert.Equal(count, bottom.To);

        var wide = DataTableLayoutState.ComputeRowWindow(count, 150 * pitch, 30);
        Assert.Equal(30 + 14, wide.To - wide.From);
        Assert.InRange(150, wide.From, wide.To - 1);

        double total = DataTableLayoutState.SpacerHeight(middle.From)
            + (middle.To - middle.From) * (double)pitch
            + DataTableLayoutState.SpacerHeight(count - middle.To);
        Assert.Equal(count * (double)pitch, total, 3);
        Assert.Equal(middle.From * 38.0, DataTableLayoutState.SpacerHeight(middle.From), 3);
        Assert.Equal((count - middle.To) * 38.0, DataTableLayoutState.SpacerHeight(count - middle.To), 3);
    }

    [Fact]
    public void StateWindow_TracksScrollViewportAndReset()
    {
        var state = new DataTableLayoutState("v022-state", DataTableLayout.Create(Columns));

        state.UpdateWindow(0, 700);
        var window = state.RowWindow(1000);
        Assert.Equal(0, window.From);
        Assert.Equal(19 + 14, window.To - window.From);

        state.UpdateWindow(500 * DataTableLayoutState.RowPitch, 700);
        window = state.RowWindow(1000);
        Assert.Equal(492, window.From);
        Assert.Equal(525, window.To);

        state.UpdateWindow(500 * DataTableLayoutState.RowPitch, 704);
        Assert.Equal(525, state.RowWindow(1000).To);

        state.UpdateWindow(500 * DataTableLayoutState.RowPitch, 100);
        window = state.RowWindow(1000);
        Assert.Equal(3 + 14, window.To - window.From);

        state.ResetScroll();
        window = state.RowWindow(1000);
        Assert.Equal(0, window.From);

        Assert.Equal(50, state.RowWindow(50).To);
        Assert.Equal((0, 0), state.RowWindow(0));
    }

    [Fact]
    public void Widget_LazyFactory_BuildsOnlyVisibleRowsWithExactSpacers()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var state = store.GetDataTable("v022-lazy", () => DataTableLayout.Create(Columns));
        int calls = 0;

        Node Build()
        {
            calls = 0;
            return DataTableWidget.Build(store, state, Columns, 1000, i =>
            {
                calls++;
                return MakeRow(i);
            });
        }

        var root = Build();
        var body = FindBody(root);
        Assert.Equal("1000", body.Attributes["data-row-count"]);
        Assert.Equal("0-32", body.Attributes["data-window"]);
        Assert.Equal(32, calls);
        Assert.NotNull(body.OnScroll);
        Assert.Equal(33, body.Children.Count);
        Assert.Equal("tbody-spacer-bottom", body.Children[^1].Key);
        Assert.Equal((38 * 968).ToString(CultureInfo.InvariantCulture), SpacerHeightText(body.Children[^1]));
        Assert.Equal("row:31", body.Children[^2].Key);
        Assert.True(CountNodes(root) < 600, "windowed table materialized too many nodes: " + CountNodes(root));

        state.UpdateWindow(500 * DataTableLayoutState.RowPitch, 700);
        var root2 = Build();
        var body2 = FindBody(root2);
        Assert.Equal("1000", body2.Attributes["data-row-count"]);
        Assert.Equal("492-525", body2.Attributes["data-window"]);
        Assert.Equal(33, calls);
        Assert.Equal(35, body2.Children.Count);
        Assert.Equal("tbody-spacer-top", body2.Children[0].Key);
        Assert.Equal("tbody-spacer-bottom", body2.Children[^1].Key);
        Assert.Equal((38 * 492).ToString(CultureInfo.InvariantCulture), SpacerHeightText(body2.Children[0]));
        Assert.Equal((38 * 475).ToString(CultureInfo.InvariantCulture), SpacerHeightText(body2.Children[^1]));
        Assert.Equal("row:492", body2.Children[1].Key);
        Assert.Equal("row:524", body2.Children[^2].Key);
        Assert.True(CountNodes(root2) < 600, "scrolled window materialized too many nodes: " + CountNodes(root2));

        state.ResetScroll();
        state.UpdateWindow(0, 700);
        var body3 = FindBody(Build());
        Assert.Equal("0-33", body3.Attributes["data-window"]);
        Assert.Equal("row:0", body3.Children[0].Key);
    }

    [Fact]
    public void Widget_AtOrBelowThresholdAndEmpty_KeepFullLegacyDom()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var state = store.GetDataTable("v022-full", () => DataTableLayout.Create(Columns));
        int calls = 0;

        var root = DataTableWidget.Build(store, state, Columns, 100, i =>
        {
            calls++;
            return MakeRow(i);
        });
        var body = FindBody(root);
        Assert.Equal("100", body.Attributes["data-row-count"]);
        Assert.Null(body.Attributes["data-window"]);
        Assert.Equal(100, calls);
        Assert.Equal(100, body.Children.Count);
        Assert.Null(body.OnScroll);
        Assert.True(body.Children.All(child => child.Key is not string key || !key.StartsWith("tbody-spacer", StringComparison.Ordinal)));

        var empty = FindBody(DataTableWidget.Build(store, state, Columns, 0, _ => throw new InvalidOperationException("empty table should not build rows")));
        Assert.Equal("0", empty.Attributes["data-row-count"]);
        Assert.Empty(empty.Children);
        Assert.Null(empty.Attributes["data-window"]);
        Assert.Null(empty.OnScroll);
    }

    [Fact]
    public void Widget_RowsListOverload_StillWindowsLargeLists()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var state = store.GetDataTable("v022-list", () => DataTableLayout.Create(Columns));
        var rows = Enumerable.Range(0, 1000).Select(MakeRow).ToList();
        var body = FindBody(DataTableWidget.Build(store, state, Columns, rows));
        Assert.Equal("1000", body.Attributes["data-row-count"]);
        Assert.Equal("0-32", body.Attributes["data-window"]);
        Assert.Equal(33, body.Children.Count);
        Assert.Equal(32, body.Children.Count(child => child.Key is string key && key.StartsWith("row:", StringComparison.Ordinal)));
        Assert.Equal("row:0", body.Children[0].Key);
    }

    [Fact]
    public void SecondaryPages_RenderHeadless_WithWindowedTablesAndNoErrors()
    {
        var previousLanguage = Loc.Current;
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            foreach (var page in new[] { AwamPage.Files, AwamPage.Services, AwamPage.Startup, AwamPage.Connections })
            {
                using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
                int frames = page is AwamPage.Services or AwamPage.Startup or AwamPage.Connections ? 10 : 5;
                using var session = HeadlessSession.Start(store, page, light: true, frames: frames);
                Assert.Equal(0, session.ErrorCount);
                Assert.NotNull(session.Window.Framebuffer);
            }
        }
        finally
        {
            Loc.Set(previousLanguage);
        }
    }
}