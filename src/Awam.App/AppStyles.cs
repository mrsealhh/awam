using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using AwAUI.Css;

namespace Awam.App;

/// <summary>Global CSS for Awam (AwAUI task manager; an independent Argus replica validation project).</summary>
public static partial class AppStyles
{
    static readonly ConcurrentDictionary<double, StyleSheet> s_scaledSheets = new();

    [GeneratedRegex(@"(font-size|line-height):\s*([0-9]+(?:\.[0-9]+)?)px")]
    private static partial Regex FontDeclarationRegex();

    /// <summary>Builds a stylesheet with all font-size/line-height declarations scaled for the main window.</summary>
    public static StyleSheet StyleSheetFor(double scale)
    {
        scale = Math.Clamp(Math.Round(scale, 2), 0.85, 1.4);
        return s_scaledSheets.GetOrAdd(scale, static value =>
        {
            string scaled = FontDeclarationRegex().Replace(Css, match =>
            {
                double px = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * value;
                string text = px.ToString("0.###", CultureInfo.InvariantCulture);
                return match.Groups[1].Value + ": " + text + "px !important";
            });
            return StyleSheet.Parse(scaled, "Awam scaled typography " + value.ToString("0.##", CultureInfo.InvariantCulture));
        });
    }

    public const string Css = """
        /* Calm, low-saturation theme palettes shared by classic and glass presets. */
        .motion .chip, .motion .icon-btn, .motion .stat-card {
            transition: none;
        }
        .nav-item:focus-visible, .chip:focus-visible, .icon-btn:focus-visible { border-color: var(--accent); background-color: var(--accent-soft); }
        .app, .app-scope {
            --bg: #0d141e;
            --bg-elev: #111a26;
            --card: #151f2c;
            --card-2: #1a2635;
            --card-3: #202f41;
            --border: #263648;
            --border-soft: #1d2b3b;
            --border-strong: #34495f;
            --text: #eaf1fb;
            --text-2: #a6b6ca;
            --muted: #92a6bd;
            --accent: #57adff;
            --accent-hover: #74bcff;
            --accent-ink: #071422;
            --accent-soft: rgba(87, 173, 255, 0.13);
            --accent-border: rgba(87, 173, 255, 0.36);
            --danger: #f87171;
            --success: #34d399;
            --warn: #f5a524;
            --row-hover: rgba(255, 255, 255, 0.035);
            --row-selected: rgba(87, 173, 255, 0.14);
            --group-bg: rgba(255, 255, 255, 0.022);
            --shadow: 0 18px 54px rgba(0, 0, 0, 0.45);
            --scrollbar-thumb: rgba(255, 255, 255, 0.16);
            --scrollbar-track: rgba(255, 255, 255, 0.025);
        }

        .app {
            width: 100%;
            height: 100%;
            position: relative;
            display: flex;
            flex-direction: column;
            overflow: hidden;
            background-color: var(--bg);
            color: var(--text);
            font-family: "PingFang SC", "Microsoft YaHei UI", "Segoe UI", "Noto Sans SC", "Noto Sans", sans-serif;
            font-size: 13px;
        }
        .app.mica-mode { background-color: transparent; }
        .app.mica-mode .titlebar, .app.mica-mode .nav, .app.mica-mode .footer { background-color: transparent; }
        .app.mica-mode .app-bg-layer { display: none; }

        .app.theme-light, .app-scope.theme-light {
            --bg: #edf2f8;
            --bg-elev: #f7fafd;
            --card: #ffffff;
            --card-2: #f4f8fc;
            --card-3: #e9f0f8;
            --border: #d7e2ee;
            --border-soft: #e5edf5;
            --border-strong: #b9c9da;
            --text: #122034;
            --text-2: #4b5f77;
            --muted: #5a708b;
            --accent: #1677d2;
            --accent-hover: #0e68be;
            --accent-ink: #ffffff;
            --accent-soft: rgba(22, 119, 210, 0.10);
            --accent-border: rgba(22, 119, 210, 0.34);
            --danger: #dc2626;
            --success: #0d9f75;
            --warn: #b45309;
            --row-hover: rgba(15, 43, 72, 0.045);
            --row-selected: rgba(22, 119, 210, 0.11);
            --group-bg: rgba(15, 43, 72, 0.032);
            --shadow: 0 18px 54px rgba(24, 44, 72, 0.20);
            --scrollbar-thumb: rgba(18, 32, 52, 0.20);
            --scrollbar-track: rgba(18, 32, 52, 0.035);
        }

        /* Thin, theme-aware scrollbars (AwAUI reads scrollbar-width/scrollbar-color from each scroller). */
        .app, .app-scope, .app *, .app-scope * {
            scrollbar-width: thin;
            scrollbar-color: var(--scrollbar-thumb) var(--scrollbar-track);
        }

        .titlebar {
            height: 36px; flex-shrink: 0; display: flex; align-items: stretch;
            background-color: var(--bg-elev); border-bottom: 1px solid var(--border-soft);
        }
        .title-drag { flex: 1; min-width: 0; display: flex; align-items: center; gap: 8px; padding: 0 10px 0 12px; }
        .title-logo {
            width: 24px; height: 24px; border-radius: 7px; flex-shrink: 0; overflow: hidden;
            display: flex; align-items: center; justify-content: center;
            background-color: transparent; color: var(--accent-ink);
        }
        .title-name { color: var(--text); font-size: 12px; font-weight: 700; white-space: nowrap; }
        .title-tagline { color: var(--muted); font-size: 10px; white-space: nowrap; }
        .title-chip {
            height: 20px; padding: 0 8px; border-radius: 999px; display: flex; align-items: center;
            border: 1px solid var(--border); background-color: var(--card); color: var(--text-2); font-size: 9.5px; white-space: nowrap;
        }
        .title-chip.warn { color: var(--warn); border-color: rgba(245, 165, 36, 0.25); background-color: rgba(245, 165, 36, 0.08); }
        .title-controls { display: flex; align-items: stretch; flex-shrink: 0; }
        .title-btn {
            width: 46px; height: 36px; padding: 0; display: flex; align-items: center; justify-content: center;
            border: none; border-radius: 0; background-color: transparent; color: var(--text-2); cursor: pointer;
        }
        .title-btn:hover { background-color: var(--card-2); color: var(--text); }
        .title-btn.active { color: var(--accent); background-color: var(--accent-soft); }
        .title-btn.close:hover { background-color: #e5484d; color: #ffffff; }

        .resize-edge { position: absolute; z-index: 40; }
        .re-n { top: 0; left: 8px; right: 8px; height: 4px; cursor: n-resize; }
        .re-s { bottom: 0; left: 8px; right: 8px; height: 4px; cursor: s-resize; }
        .re-w { left: 0; top: 8px; bottom: 8px; width: 4px; cursor: w-resize; }
        .re-e { right: 0; top: 8px; bottom: 8px; width: 4px; cursor: e-resize; }
        .re-nw { left: 0; top: 0; width: 8px; height: 8px; cursor: nw-resize; }
        .re-ne { right: 0; top: 0; width: 8px; height: 8px; cursor: ne-resize; }
        .re-sw { left: 0; bottom: 0; width: 8px; height: 8px; cursor: sw-resize; }
        .re-se { right: 0; bottom: 0; width: 8px; height: 8px; cursor: se-resize; }

        .header {
            height: 48px;
            flex-shrink: 0;
            display: flex;
            align-items: center;
            gap: 12px;
            padding: 0 12px 0 14px;
            background-color: var(--bg-elev);
            border-bottom: 1px solid var(--border-soft);
        }

        .brand { width: 196px; flex-shrink: 0; display: flex; align-items: center; gap: 9px; }
        .brand-logo {
            width: 30px; height: 30px; border-radius: 8px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center;
            background-color: var(--accent); color: var(--accent-ink);
            font-size: 17px; font-weight: 700;
        }
        .brand-name { font-size: 15px; font-weight: 700; letter-spacing: -0.2px; }
        .brand-tag {
            height: 18px; padding: 0 6px; border-radius: 999px;
            display: flex; align-items: center;
            border: 1px solid var(--accent-border); background-color: var(--accent-soft);
            color: var(--accent); font-size: 9.5px; font-weight: 600;
        }

        .search-wrap {
            flex: 1; min-width: 160px; max-width: 680px; height: 32px; margin: 0;
            display: flex; align-items: center; gap: 7px; padding: 0 9px;
            border: 1px solid var(--border); border-radius: 8px; background-color: var(--bg);
        }
        .search-wrap:focus-within { border-color: var(--accent); }
        .search-icon { color: var(--muted); flex-shrink: 0; }
        .search-glyph { width: 14px; height: 14px; border-radius: 999px; border: 1.5px solid var(--muted); flex-shrink: 0; }
        .search-input {
            flex: 1; min-width: 0; height: 28px; padding: 0; border: none; outline: none;
            background-color: transparent; color: var(--text); font-size: 12px;
        }
        .search-kbd {
            height: 19px; padding: 0 5px; border: 1px solid var(--border); border-radius: 4px;
            display: flex; align-items: center; background-color: var(--card); color: var(--muted); font-size: 9.5px;
        }
        .header-actions { display: flex; align-items: center; justify-content: flex-end; gap: 6px; flex-shrink: 0; margin-left: auto; }

        .btn {
            height: 30px; padding: 0 10px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center; gap: 5px;
            border: 1px solid var(--border); border-radius: 7px;
            background-color: var(--card); color: var(--text-2); font-size: 11.5px; white-space: nowrap;
            cursor: pointer;
        }
        .btn:hover { background-color: var(--card-2); color: var(--text); border-color: var(--border-strong); }
        .btn.primary { background-color: var(--accent); border-color: var(--accent); color: var(--accent-ink); font-weight: 600; }
        .btn.primary:hover { background-color: var(--accent-hover); border-color: var(--accent-hover); color: var(--accent-ink); }
        .btn.danger { color: var(--danger); border-color: rgba(248, 113, 113, 0.30); background-color: rgba(248, 113, 113, 0.08); }
        .btn.danger:hover { background-color: rgba(248, 113, 113, 0.17); border-color: rgba(248, 113, 113, 0.52); }
        .btn.icon-btn { width: 30px; padding: 0; flex-shrink: 0; }
        .btn.lang-btn { padding: 0 9px; gap: 5px; flex-shrink: 0; font-size: 10.5px; font-weight: 600; white-space: nowrap; }
        .btn.ghost.icon-btn:hover { background-color: var(--card-2); }
        .btn.icon-btn.update-available { color: var(--accent); border-color: var(--accent-border); background-color: var(--accent-soft); }
        .btn.icon-btn .aw-icon { flex-shrink: 0; }
        .btn.danger-solid { background-color: #d93838; border-color: #d93838; color: #ffffff; font-weight: 600; }
        .btn.danger-solid:hover { background-color: #e54848; border-color: #e54848; color: #ffffff; }
        .btn.ghost { border-color: transparent; background-color: transparent; }
        .btn.ghost:hover { border-color: transparent; background-color: var(--card-2); }
        .btn.active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); font-weight: 600; }
        .btn.fav-action { gap: 4px; }
        .btn.fav-action.is-active, .btn.fav-action.is-active:hover { color: var(--accent); border-color: var(--accent-border); background-color: var(--accent-soft); }
        .btn.sm { height: 25px; padding: 0 8px; font-size: 10.5px; border-radius: 6px; }
        .btn.disabled { color: var(--muted); cursor: default; }
        .btn.disabled:hover { background-color: var(--card); border-color: var(--border); color: var(--muted); }

        .nav {
            height: 40px; flex-shrink: 0; display: flex; align-items: center; gap: 4px; padding: 0 10px;
            background-color: var(--bg-elev); border-bottom: 1px solid var(--border);
        }
        .nav-item {
            height: 30px; padding: 0 11px; flex-shrink: 0;
            display: flex; align-items: center; gap: 6px;
            border: none; border-radius: 8px;
            background-color: transparent; color: var(--text-2); font-size: 12px; cursor: pointer;
        }
        .nav-item:hover { background-color: var(--card-2); color: var(--text); }
        .nav-item.is-active { color: var(--accent); background-color: var(--accent-soft); font-weight: 600; }
        .nav-spacer { flex: 1; }
        .nav-meta { display: flex; align-items: center; gap: 8px; color: var(--muted); font-size: 10.5px; white-space: nowrap; }

        .main { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 9px; padding: 9px 11px 0 11px; overflow: hidden; }
        .overview { flex-shrink: 0; display: grid; grid-template-columns: 1fr 1fr 1fr 1fr 1fr; gap: 8px; }
        .stat-card {
            position: relative; height: 112px; min-width: 0; display: flex; align-items: center; gap: 2px;
            padding: 10px 10px 8px 12px; overflow: hidden;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card);
        }
        .stat-left { width: 50%; min-width: 128px; flex-shrink: 0; display: flex; flex-direction: column; }
        .stat-head { display: flex; align-items: center; gap: 6px; color: var(--text-2); font-size: 10.5px; white-space: nowrap; }
        .dot { width: 7px; height: 7px; border-radius: 999px; flex-shrink: 0; }
        .dot.cpu { background-color: #22c7de; }
        .dot.memory { background-color: #9b8cff; }
        .dot.disk { background-color: #f5a524; }
        .dot.net { background-color: #2dd4a7; }
        .dot.gpu { background-color: #f472b6; }
        .stat-value-row { display: flex; align-items: baseline; gap: 4px; margin-top: 6px; height: 31px; }
        .stat-value { font-size: 25px; font-weight: 700; line-height: 31px; color: var(--text); white-space: nowrap; }
        .stat-unit { font-size: 11px; color: var(--text-2); white-space: nowrap; }
        .stat-sub { margin-top: 2px; font-size: 10px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .stat-card.clickable { cursor: pointer; }
        .stat-card.clickable:hover { border-color: var(--border-strong); background-color: var(--card-2); }
        .stat-chart { flex: 1; min-width: 0; height: 88px; }
        .stat-scale { position: absolute; top: 10px; right: 11px; color: var(--muted); font-size: 9.5px; }
        .sparkline { width: 100%; height: 86px; }
        .chart-main { width: 100%; height: 100%; }
        .chart-layer { position: absolute; left: 0; top: 0; width: 100%; height: 100%; }

        .page { flex: 1; min-height: 0; display: flex; gap: 9px; padding-bottom: 9px; }
        .card {
            min-width: 0; min-height: 0; display: flex; flex-direction: column;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card);
        }
        .table-card { flex: 1; min-width: 0; }
        .table-viewport { flex: 1; min-height: 0; overflow-x: auto; overflow-y: hidden; display: flex; flex-direction: column; }
        .table-scroll { width: 100%; flex: 1; min-height: 0; display: flex; flex-direction: column; }
        .side-card { width: 324px; flex-shrink: 0; }
        .card-toolbar {
            height: 46px; flex-shrink: 0; display: flex; align-items: center; gap: 9px; padding: 0 12px 0 14px;
            border-bottom: 1px solid var(--border-soft); overflow: hidden;
        }
        .card-toolbar > .card-sub { flex: 0 1 auto; min-width: 0; overflow: hidden; text-overflow: ellipsis; }
        .selection-bar {
            height: 38px; flex-shrink: 0; display: flex; align-items: center; gap: 6px; padding: 0 12px;
            background-color: var(--accent-soft); border-bottom: 1px solid var(--border-soft); overflow-x: auto; overflow-y: hidden;
        }
        .selection-title { color: var(--text); font-size: 11px; font-weight: 600; white-space: nowrap; }
        .selection-label { color: var(--muted); font-size: 10px; white-space: nowrap; margin-left: 4px; }
        .card-title { color: var(--text); font-size: 14px; font-weight: 700; white-space: nowrap; }
        .card-sub { color: var(--muted); font-size: 10.5px; white-space: nowrap; }
        .spacer { flex: 1; }
        .seg { display: flex; align-items: center; gap: 2px; padding: 2px; border: 1px solid var(--border); border-radius: 8px; background-color: var(--bg); }
        .seg-btn {
            height: 23px; padding: 0 7px; flex-shrink: 0;
            display: flex; align-items: center; gap: 4px; border: 1px solid transparent; border-radius: 6px;
            background-color: transparent; color: var(--text-2); font-size: 10.5px; cursor: pointer;
        }
        .seg-btn:hover { background-color: transparent; color: var(--text); }
        .seg-btn.is-active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); font-weight: 600; }

        .process-table { flex: 1; min-height: 0; display: flex; flex-direction: column; }
        .thead, .trow {
            display: grid;
            align-items: center; column-gap: 3px; padding: 0 10px 0 12px; flex-shrink: 0;
        }
        .thead {
            height: 34px; background-color: var(--card-2); border-bottom: 1px solid var(--border-soft); border-top-left-radius: 9px; border-top-right-radius: 9px;
            display: grid; align-items: center; column-gap: 3px; padding: 0 10px 0 12px; flex-shrink: 0;
        }
        .th-wrap { position: relative; display: flex; align-items: stretch; min-width: 0; height: 34px; }
        .th-wrap .th { flex: 1; min-width: 0; height: 34px; }
        .th-resizer {
            position: absolute; right: -4px; top: 0; width: 8px; height: 34px;
            cursor: col-resize; z-index: 8; border-radius: 4px; touch-action: none;
        }
        .th-resizer:hover, .th-resizer:active { background-color: var(--accent); opacity: 0.55; }
        /* Keep the last column's resize hit target inside the table so its 4px overhang does not
           create a permanent 4px horizontal overflow/scrollbar on fit-to-width tables. */
        .th-resizer.last { right: 0; }
        .th {
            height: 34px; padding: 0 5px; display: flex; align-items: center; justify-content: flex-end;
            border: none; background-color: transparent; color: var(--muted); font-size: 10.5px; font-weight: 600; cursor: pointer; white-space: nowrap;
        }
        .th.name { justify-content: flex-start; }
        .th:hover { background-color: transparent; color: var(--text); }
        .th.is-active { color: var(--accent); }
        .th-arrow { margin-left: 3px; flex-shrink: 0; }
        .tbody { flex: 1; min-height: 0; overflow-y: auto; overflow-x: hidden; display: flex; flex-direction: column; min-width: 0; }
        .trow { height: 32px; border-bottom: 1px solid var(--border-soft); background-color: transparent; cursor: default; }
        .trow:hover { background-color: var(--row-hover); }
        .trow.is-selected { background-color: var(--row-selected); }
        .trow.group { height: 32px; background-color: var(--group-bg); cursor: pointer; }
        .trow.group:hover { background-color: var(--card-2); }
        .trow.app-parent { background-color: var(--group-bg); }
        .trow.app-parent:hover { background-color: var(--row-hover); }
        .trow.app-parent.is-selected { background-color: var(--row-selected); }
        .trow.app-parent .pfriendly { font-weight: 600; }
        .pname-fill { flex: 1; min-width: 0; display: flex; align-items: center; gap: 6px; }
        .app-chev { cursor: pointer; border-radius: 4px; }
        .app-chev:hover { background-color: var(--card-3); color: var(--text); }
        .leak-tag {
            height: 19px; padding: 0 6px; flex-shrink: 0; display: flex; align-items: center; gap: 3px;
            border: 1px solid rgba(245, 165, 36, 0.32); border-radius: 999px;
            background-color: rgba(245, 165, 36, 0.10); color: var(--warn); font-size: 9.5px; font-weight: 600; white-space: nowrap;
        }
        .leak-header-pill { gap: 4px; }
        .leak-section { border-color: rgba(245, 165, 36, 0.32); background-color: rgba(245, 165, 36, 0.06); }
        .leak-reason { display: flex; align-items: flex-start; gap: 6px; color: var(--warn); }
        .leak-reason .aw-icon { flex-shrink: 0; margin-top: 2px; }
        .tcell {
            min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; padding: 2px 5px;
            color: var(--text-2); font-size: 11.5px; border-radius: 4px;
        }
        .tcell.num { display: flex; align-items: center; justify-content: flex-end; }
        .tcell.name { display: flex; align-items: center; gap: 1px; color: var(--text); padding-left: 0; }
        .pname-wrap { display: flex; align-items: center; gap: 7px; min-width: 0; flex: 1; padding-left: 5px; }
        .row-fav {
            width: 22px; height: 22px; padding: 0; flex-shrink: 0; display: flex; align-items: center; justify-content: center;
            border: none; border-radius: 6px; background-color: transparent; color: var(--muted); opacity: 0.55; cursor: pointer;
        }
        .trow:hover .row-fav, .trow.is-selected .row-fav, .row-fav.is-fav { opacity: 1; }
        .row-fav:hover { background-color: var(--card-3); color: var(--text); }
        .row-fav.is-fav { color: var(--accent); }
        .row-fav.is-fav:hover { color: var(--accent-hover); }
        .fav-main { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; gap: 9px; }
        .fav-title-icon { color: var(--accent); flex-shrink: 0; }
        .fav-empty-icon { color: var(--muted); opacity: 0.72; }
        .fav-missing {
            flex-shrink: 0; min-height: 34px; display: flex; align-items: center; gap: 7px; padding: 5px 10px;
            border: 1px solid var(--border-soft); border-radius: 9px; background-color: var(--card); overflow: hidden;
        }
        .fav-missing-icon { color: var(--muted); flex-shrink: 0; }
        .fav-missing-label { color: var(--text-2); font-size: 11px; font-weight: 600; white-space: nowrap; flex-shrink: 0; }
        .fav-missing-chips { display: flex; align-items: center; gap: 5px; min-width: 0; overflow-x: auto; flex: 1; }
        .fav-missing-chip {
            height: 22px; padding: 0 3px 0 8px; flex-shrink: 0; display: flex; align-items: center; gap: 4px;
            border: 1px solid var(--border-soft); border-radius: 999px; background-color: var(--card-2); color: var(--text-2); font-size: 10.5px; white-space: nowrap;
        }
        .fav-chip-x {
            width: 17px; height: 17px; padding: 0; border: none; border-radius: 999px; display: flex; align-items: center; justify-content: center;
            background-color: transparent; color: var(--muted); cursor: pointer;
        }
        .fav-chip-x:hover { background-color: var(--card-3); color: var(--text); }
        .pindent-1 { padding-left: 23px; }
        .pindent-2 { padding-left: 40px; }
        .pindent-3 { padding-left: 57px; }
        .pbadge {
            width: 23px; height: 23px; border-radius: 6px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center; color: #ffffff; font-size: 10.5px; font-weight: 700;
        }
        .app-icon { flex-shrink: 0; display: flex; align-items: center; justify-content: center; border-radius: 6px; overflow: hidden; color: #ffffff; }
        .app-icon.image { background-color: transparent; }
        .app-icon.glyph.blue { background-color: #2563c9; }
        .app-icon.glyph.purple { background-color: #6d4bd8; }
        .app-icon.glyph.green { background-color: #0f8a6c; }
        .app-icon.glyph.orange { background-color: #c06a12; }
        .app-icon.glyph.pink { background-color: #c2417a; }
        .app-icon.glyph.teal { background-color: #147d94; }
        .app-icon.glyph.amber { background-color: #a86a18; }
        .app-icon.glyph.slate { background-color: #51657b; }
        .pbadge.b0 { background-color: #2f76d2; }
        .pbadge.b1 { background-color: #7a56d6; }
        .pbadge.b2 { background-color: #0f9078; }
        .pbadge.b3 { background-color: #c2701a; }
        .pbadge.b4 { background-color: #c24b78; }
        .pbadge.b5 { background-color: #3c7f9c; }
        .pbadge.b6 { background-color: #5f7f3a; }
        .pbadge.b7 { background-color: #a24f3d; }
        .pnames { display: flex; flex-direction: column; min-width: 0; flex: 1; }
        .pfriendly { color: var(--text); font-size: 11.5px; line-height: 15px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .pexename { color: var(--muted); font-size: 9.5px; line-height: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .chev { width: 13px; height: 18px; flex-shrink: 0; display: flex; align-items: center; justify-content: center; color: var(--muted); font-size: 9px; }
        .group-title { display: flex; align-items: center; gap: 7px; min-width: 0; padding-left: 3px; color: var(--text); font-size: 11.5px; font-weight: 600; white-space: nowrap; }
        .group-count {
            height: 17px; min-width: 20px; padding: 0 6px; border-radius: 999px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center;
            background-color: var(--accent-soft); color: var(--accent); font-size: 10px; font-weight: 600;
        }
        .heat-1 { background-color: rgba(245, 165, 36, 0.06); }
        .heat-2 { background-color: rgba(245, 165, 36, 0.11); }
        .heat-3 { background-color: rgba(245, 165, 36, 0.19); }
        .heat-4 { background-color: rgba(245, 165, 36, 0.25); }
        .heat-m1 { background-color: rgba(155, 140, 255, 0.07); }
        .heat-m2 { background-color: rgba(155, 140, 255, 0.12); }
        .heat-m3 { background-color: rgba(155, 140, 255, 0.18); }
        .heat-m4 { background-color: rgba(155, 140, 255, 0.24); }
        .empty-inline { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 7px; padding: 30px; }
        .empty-title { color: var(--text); font-size: 14px; font-weight: 600; }
        .empty-text { max-width: 520px; color: var(--muted); font-size: 11.5px; line-height: 18px; text-align: center; white-space: normal; }

        .side-head { flex-shrink: 0; display: flex; align-items: flex-start; gap: 10px; padding: 13px 14px 11px 14px; border-bottom: 1px solid var(--border-soft); }
        .side-head .pbadge { width: 34px; height: 34px; border-radius: 9px; font-size: 15px; }
        .side-title { color: var(--text); font-size: 15px; font-weight: 700; line-height: 21px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .side-sub { margin-top: 2px; color: var(--muted); font-size: 10.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .side-scroll { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 8px; padding: 10px 12px 12px 12px; }
        .side-section { flex-shrink: 0; display: flex; flex-direction: column; gap: 7px; padding: 9px 10px; border: 1px solid var(--border-soft); border-radius: 8px; background-color: var(--card-2); }
        .section-label { color: var(--muted); font-size: 10px; font-weight: 600; }
        .kv { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; min-height: 17px; }
        .kv-key { color: var(--muted); font-size: 11px; flex-shrink: 0; }
        .kv-val { color: var(--text-2); font-size: 11px; text-align: right; white-space: normal; word-break: break-all; }
        .kv-val.strong { color: var(--text); font-weight: 600; }
        .side-actions { flex-shrink: 0; display: flex; flex-wrap: wrap; gap: 6px; padding: 9px 12px; border-top: 1px solid var(--border-soft); }
        .tip-title { color: var(--text); font-size: 11px; font-weight: 600; }
        .tip-line { color: var(--muted); font-size: 10px; line-height: 16px; white-space: normal; }
        .detail-text { color: var(--text-2); font-size: 10.5px; line-height: 16px; white-space: normal; word-break: break-all; }
        .detail-tabs { flex-shrink: 0; display: flex; align-items: center; gap: 4px; padding: 7px 12px 0 12px; border-bottom: 1px solid var(--border-soft); }
        .detail-tab {
            height: 27px; padding: 0 11px; display: flex; align-items: center; justify-content: center;
            border: 1px solid transparent; border-bottom: none; border-radius: 7px 7px 0 0;
            background-color: transparent; color: var(--text-2); font-size: 11px; cursor: pointer;
        }
        .detail-tab:hover { color: var(--text); background-color: var(--card-2); }
        .detail-tab.is-active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); font-weight: 600; }
        .handle-toolbar { flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 8px; }
        .handle-list { flex-shrink: 0; display: flex; flex-direction: column; gap: 4px; }
        .handle-row { flex-shrink: 0; display: flex; flex-direction: column; gap: 2px; padding: 6px 8px; border: 1px solid var(--border-soft); border-radius: 7px; background-color: var(--card-2); }
        .handle-top { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
        .handle-type { color: var(--accent); font-size: 10px; font-weight: 600; white-space: nowrap; }
        .handle-value { color: var(--muted); font-size: 9.5px; white-space: nowrap; }
        .handle-name { color: var(--text-2); font-size: 10px; line-height: 15px; white-space: normal; word-break: break-all; }
        .fp-hash { color: var(--text); font-size: 10px; line-height: 16px; word-break: break-all; }
        .hw-row { flex-shrink: 0; display: flex; align-items: center; gap: 9px; padding: 8px 9px; border: 1px solid var(--border-soft); border-radius: 8px; background-color: var(--card-2); }
        .hw-icon {
            width: 28px; height: 28px; border-radius: 7px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center; font-size: 10px; font-weight: 700; color: #ffffff;
        }
        .hw-icon.cpu { background-color: #247b8f; }
        .hw-icon.mem { background-color: #6c5bd4; }
        .hw-icon.gpu { background-color: #b24d80; }
        .hw-icon.disk { background-color: #a86a18; }
        .hw-icon.net { background-color: #1b8f74; }
        .hw-text { flex: 1; min-width: 0; display: flex; flex-direction: column; }
        .hw-title { color: var(--muted); font-size: 10px; line-height: 13px; }
        .hw-value { color: var(--text); font-size: 11.5px; line-height: 16px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .hw-sub { color: var(--muted); font-size: 10px; line-height: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

        .footer {
            height: 32px; flex-shrink: 0; display: flex; align-items: center; gap: 11px; padding: 0 13px;
            border-top: 1px solid var(--border); background-color: var(--bg-elev); color: var(--muted); font-size: 10px; white-space: nowrap;
        }
        .footer-strong { color: var(--text-2); }
        .footer-dot { width: 6px; height: 6px; border-radius: 999px; background-color: var(--success); flex-shrink: 0; }
        .footer-dot.paused { background-color: var(--warn); }
        .pill {
            height: 21px; padding: 0 8px; flex-shrink: 0; display: flex; align-items: center; gap: 5px;
            border: 1px solid var(--border); border-radius: 999px; background-color: var(--card); color: var(--text-2); font-size: 10px;
        }
        .pill.success { color: var(--success); border-color: rgba(52, 211, 153, 0.24); background-color: rgba(52, 211, 153, 0.07); }
        .pill.warn { color: var(--warn); border-color: rgba(245, 165, 36, 0.25); background-color: rgba(245, 165, 36, 0.08); }

        .overlay-backdrop {
            position: fixed; left: 0; top: 0; right: 0; bottom: 0;
            display: flex; align-items: center; justify-content: center; padding: 24px;
            background-color: rgba(3, 7, 12, 0.64);
        }
        .modal {
            width: 430px; max-width: 100%; display: flex; flex-direction: column; gap: 13px; padding: 19px;
            border: 1px solid var(--border-strong); border-radius: 13px; background-color: var(--card); box-shadow: 0 24px 80px rgba(0, 0, 0, 0.5);
        }
        .modal-title { color: var(--text); font-size: 16px; font-weight: 700; }
        .modal-message { color: var(--text-2); font-size: 12px; line-height: 20px; white-space: normal; }
        .modal-actions { display: flex; align-items: center; justify-content: flex-end; gap: 8px; margin-top: 2px; }
        .run-task-modal { width: 520px; }
        .run-task-field { display: flex; flex-direction: column; gap: 6px; }
        .run-task-label { color: var(--muted); font-size: 10.5px; }
        .run-task-identities { display: flex; flex-wrap: wrap; gap: 6px; }
        .service-recovery-modal { width: 620px; max-width: 100%; max-height: 88vh; overflow-y: auto; }
        .rec-section { display: flex; flex-direction: column; gap: 6px; }
        .rec-chip-row { display: flex; flex-wrap: wrap; gap: 5px; }
        .rec-action-row { display: flex; align-items: center; gap: 7px; flex-wrap: wrap; }
        .rec-action-label { color: var(--text-2); font-size: 11px; min-width: 68px; }
        .rec-delay-input { width: 86px; flex-shrink: 0; }
        .rec-field { display: flex; flex-direction: column; gap: 4px; }
        .file-result { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 6px; }

        .ctx-backdrop { position: fixed; left: 0; top: 0; right: 0; bottom: 0; z-index: 200; background-color: transparent; }
        .ctx-menu {
            position: fixed; display: flex; flex-direction: column; gap: 1px; padding: 6px;
            border: 1px solid var(--border-strong); border-radius: 14px; background-color: var(--card); box-shadow: var(--shadow);
        }
        .ctx-matrix { padding: 9px; gap: 8px; background-color: var(--card); }
        .ctx-scroll { max-height: calc(100vh - 16px); overflow-y: auto; }
        .ctx-head {
            display: flex; flex-direction: column; gap: 3px; padding: 10px 12px; margin-bottom: 0;
            border: 1px solid var(--border-soft); border-radius: 11px;
            background-image: linear-gradient(135deg, var(--card-2), var(--card));
        }
        .ctx-head-top { display: flex; align-items: center; gap: 8px; }
        .ctx-title { color: var(--text); font-size: 13px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; flex: 1; min-width: 0; }
        .ctx-badge {
            flex-shrink: 0; padding: 2px 7px; border-radius: 999px; font-size: 9px; font-weight: 600;
            color: var(--accent); background-color: var(--accent-soft); border: 1px solid var(--accent-border);
        }
        .ctx-sub { color: var(--muted); font-size: 10px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-meta { color: var(--text-2); font-size: 10px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-section { padding: 4px 9px 2px 9px; color: var(--muted); font-size: 9.5px; font-weight: 600; }
        .ctx-card {
            display: flex; flex-direction: column; gap: 6px; padding: 8px;
            border: 1px solid var(--border-soft); border-radius: 11px; background-color: var(--card-2);
        }
        .ctx-card-danger { border-color: var(--border-soft); }
        .ctx-card-title { padding: 0 2px; color: var(--muted); font-size: 9.5px; font-weight: 700; letter-spacing: 0.4px; }
        .ctx-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 5px; }
        .ctx-grid.compact { grid-template-columns: repeat(3, minmax(0, 1fr)); }
        .ctx-grid.single { grid-template-columns: minmax(0, 1fr); }
        .ctx-item {
            min-height: 30px; padding: 0 9px; display: flex; align-items: center; gap: 8px; min-width: 0;
            border: 1px solid transparent; border-radius: 8px; background-color: var(--card);
            cursor: pointer; color: var(--text-2); font-size: 11.5px;
        }
        .ctx-item:hover { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--text); }
        .ctx-item.danger { color: var(--danger); }
        .ctx-item.danger:hover { background-color: rgba(248, 113, 113, 0.14); border-color: rgba(248, 113, 113, 0.32); color: var(--danger); }
        .ctx-item.disabled { color: var(--muted); cursor: default; opacity: 0.55; }
        .ctx-item.disabled:hover { background-color: var(--card); border-color: transparent; color: var(--muted); }
        .ctx-icon { width: 14px; height: 14px; flex-shrink: 0; display: flex; align-items: center; justify-content: center; color: inherit; }
        .ctx-label { flex: 1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-hint { color: var(--muted); font-size: 9.5px; flex-shrink: 0; }
        .ctx-arrow { color: var(--muted); flex-shrink: 0; }
        .ctx-sep { height: 1px; margin: 4px 5px; background-color: var(--border-soft); }
        .toast {
            position: fixed; right: 16px; bottom: 44px; max-width: 440px; display: flex; align-items: center; gap: 8px;
            padding: 10px 13px; border: 1px solid var(--border-strong); border-radius: 9px; background-color: var(--card); box-shadow: var(--shadow);
        }

        .update-modal {
            width: 560px; max-width: 100%; max-height: 82vh; display: flex; flex-direction: column; gap: 9px; padding: 17px 18px;
            border: 1px solid var(--border-strong); border-radius: 13px; background-color: var(--card); box-shadow: var(--shadow);
        }
        .update-head { display: flex; align-items: flex-start; gap: 10px; }
        .update-title { color: var(--text); font-size: 16px; font-weight: 700; }
        .update-sub { color: var(--muted); font-size: 10.5px; }
        .update-status { color: var(--text-2); font-size: 12px; white-space: normal; line-height: 18px; }
        .update-release-row { display: flex; align-items: baseline; gap: 10px; flex-wrap: wrap; }
        .update-version { color: var(--accent); font-size: 12.5px; font-weight: 700; }
        .update-warn { color: var(--warn); font-size: 10.5px; white-space: normal; }
        .update-error { color: var(--danger); font-size: 11px; white-space: normal; line-height: 17px; }
        .update-notes {
            min-height: 150px; max-height: 220px; overflow-y: auto; padding: 10px 12px;
            border: 1px solid var(--border-soft); border-radius: 8px; background-color: var(--card-2);
        }
        .update-notes-text { color: var(--text-2); font-size: 11.5px; line-height: 18px; white-space: pre-wrap; }
        .update-option {
            display: flex; align-items: center; gap: 12px; padding: 8px 10px;
            border: 1px solid var(--border-soft); border-radius: 8px; background-color: var(--card-2);
        }
        .update-option-title { color: var(--text); font-size: 11.5px; font-weight: 600; }
        .update-progress { color: var(--success); font-size: 10.5px; white-space: normal; line-height: 16px; word-break: break-all; }
        .update-actions { display: flex; align-items: center; justify-content: flex-end; flex-wrap: wrap; gap: 7px; margin-top: 2px; }
        .toast-text { color: var(--text); font-size: 11.5px; line-height: 17px; white-space: normal; }
        .toast-mark { width: 7px; height: 7px; border-radius: 999px; flex-shrink: 0; background-color: var(--accent); }
        .toast.success .toast-mark { background-color: var(--success); }
        .toast.error .toast-mark { background-color: var(--danger); }

        .content-page { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 9px; padding-bottom: 9px; }
        .perf-page { flex: 1; min-height: 0; display: flex; gap: 9px; padding-bottom: 9px; }
        .perf-rail {
            width: 168px; flex-shrink: 0; display: flex; flex-direction: column; gap: 5px; padding: 7px;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card); overflow-y: auto;
        }
        .rail-item {
            flex-shrink: 0; width: 100%; display: flex; align-items: center; gap: 8px; padding: 7px 7px; text-align: left;
            border: 1px solid transparent; border-radius: 8px; background-color: transparent; color: var(--text-2); cursor: pointer;
        }
        .rail-item:hover { background-color: var(--card-2); color: var(--text); }
        .rail-item.is-active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--text); }
        .rail-item.sub { padding-left: 22px; }
        .rail-section { flex-shrink: 0; padding: 7px 10px 2px 12px; color: var(--muted); font-size: 10.5px; font-weight: 600; letter-spacing: .4px; }
        .rail-icon {
            width: 27px; height: 27px; border-radius: 7px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center; color: #ffffff; font-size: 10px; font-weight: 700;
        }
        .rail-text { flex: 1; min-width: 0; display: flex; flex-direction: column; }
        .rail-title { color: var(--text); font-size: 11.5px; font-weight: 600; line-height: 16px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .rail-sub { color: var(--muted); font-size: 10px; line-height: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .perf-main { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; gap: 9px; overflow-y: auto; }
        .perf-card { flex-shrink: 0; }
        .perf-header { flex-shrink: 0; display: flex; align-items: flex-end; justify-content: space-between; gap: 12px; padding: 12px 16px 7px 16px; }
        .perf-big { display: flex; align-items: baseline; gap: 5px; }
        .perf-big-label { margin-right: 6px; color: var(--muted); font-size: 11px; }
        .perf-big-value { color: var(--text); font-size: 32px; font-weight: 700; line-height: 36px; }
        .perf-big-unit { color: var(--text-2); font-size: 13px; }
        .perf-head-right { display: flex; flex-direction: column; align-items: flex-end; gap: 2px; min-width: 0; }
        .perf-title { color: var(--text); font-size: 17px; font-weight: 700; white-space: nowrap; }
        .perf-desc { margin-top: 2px; color: var(--muted); font-size: 10.5px; }
        .perf-stats { flex-shrink: 0; display: grid; grid-template-columns: 1fr 1fr 1fr 1fr; padding: 0 8px 9px 8px; }
        .perf-stat { display: flex; flex-direction: column; gap: 2px; padding: 7px 9px; border-right: 1px solid var(--border-soft); }
        .perf-stat.last { border-right: none; }
        .perf-stat-label { color: var(--muted); font-size: 10px; }
        .perf-stat-value { color: var(--text); font-size: 13.5px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .perf-chart-wrap { flex-shrink: 0; height: 224px; padding: 3px 13px 11px 13px; }
        .perf-chart-wrap.tall { height: 280px; }
        .perf-legend { flex-shrink: 0; display: flex; align-items: center; gap: 14px; padding: 7px 16px 9px 16px; color: var(--text-2); font-size: 10.5px; }
        .legend-item { display: flex; align-items: center; gap: 5px; }
        .cores-card { flex-shrink: 0; padding-bottom: 10px; }
        .cores-heading { padding: 11px 14px 4px 14px; color: var(--text); font-size: 12px; font-weight: 600; }
        .cores-grid { display: grid; grid-template-columns: 1fr 1fr 1fr 1fr; gap: 7px; padding: 8px 13px 4px 13px; }
        .core-tile { height: 60px; display: flex; flex-direction: column; gap: 2px; padding: 5px 7px; border: 1px solid var(--border-soft); border-radius: 7px; background-color: var(--card-2); }
        .core-head { display: flex; align-items: center; justify-content: space-between; color: var(--text-2); font-size: 10px; }
        .core-chart { flex: 1; min-height: 0; }
        .composition-bar { height: 9px; display: flex; gap: 2px; border-radius: 999px; overflow: hidden; background-color: var(--bg); }
        .comp-seg { height: 9px; border-radius: 999px; }
        .overview-tiles { display: grid; grid-template-columns: 1fr 1fr; gap: 9px; padding: 0 0 9px 0; }
        .overview-tile { height: 214px; padding: 12px 14px 9px 14px; cursor: pointer; }
        .overview-tile:hover { border-color: var(--border-strong); }
        .tile-head { display: flex; align-items: baseline; justify-content: space-between; gap: 8px; }
        .tile-title { display: flex; align-items: center; gap: 6px; color: var(--text); font-size: 12px; font-weight: 600; }
        .tile-value-row { display: flex; align-items: baseline; justify-content: flex-end; gap: 3px; }
        .tile-value { color: var(--text); font-size: 22px; font-weight: 700; white-space: nowrap; }
        .tile-unit { color: var(--text-2); font-size: 11px; margin-left: 3px; }
        .tile-sub { color: var(--muted); font-size: 10px; margin-top: 1px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .tile-chart { flex: 1; min-height: 0; margin-top: 6px; }
        .perf-page .overview-tiles { padding-bottom: 9px; }

        .history-toolbar { flex-shrink: 0; display: flex; flex-wrap: wrap; align-items: center; gap: 7px; padding: 9px 13px; border-bottom: 1px solid var(--border-soft); }
        .chip {
            height: 26px; padding: 0 10px; flex-shrink: 0; display: flex; align-items: center;
            border: 1px solid var(--border); border-radius: 999px; background-color: var(--card-2); color: var(--text-2); font-size: 10.5px; cursor: pointer;
        }
        .chip:hover { color: var(--text); background-color: var(--card-2); border-color: var(--border-strong); }
        .chip.is-active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); font-weight: 600; }
        .history-layout { flex: 1; min-height: 0; display: flex; gap: 9px; }
        .history-main { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; }
        .history-side { width: 292px; flex-shrink: 0; min-height: 0; display: flex; flex-direction: column; }
        .history-chart-wrap { flex-shrink: 0; height: 292px; padding: 3px 13px 9px 13px; }
        .history-axis { flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; padding: 0 16px 9px 16px; color: var(--muted); font-size: 10px; }
        .history-context { flex-shrink: 0; display: flex; align-items: center; gap: 9px; padding: 8px 14px; border-top: 1px solid var(--border-soft); border-bottom: 1px solid var(--border-soft); color: var(--text-2); font-size: 11px; white-space: nowrap; overflow: hidden; }
        .history-hint { flex-shrink: 0; padding: 9px 14px; color: var(--muted); font-size: 10px; line-height: 16px; white-space: normal; }
        .history-body { flex: 1; min-height: 0; display: flex; flex-direction: column; }

        .toolbar-row { flex-shrink: 0; display: flex; flex-wrap: wrap; align-items: center; gap: 7px; padding: 9px 13px; border-bottom: 1px solid var(--border-soft); }
        .input-box {
            height: 30px; min-width: 160px; flex: 1; padding: 0 9px; outline: none;
            border: 1px solid var(--border); border-radius: 7px; background-color: var(--bg); color: var(--text); font-size: 11.5px;
        }
        .input-box:focus { border-color: var(--accent); }
        .list-head { flex-shrink: 0; height: 32px; display: flex; align-items: center; gap: 10px; padding: 0 14px; background-color: var(--card-2); border-bottom: 1px solid var(--border-soft); color: var(--muted); font-size: 10px; font-weight: 600; white-space: nowrap; }
        .list-scroll { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; }
        .list-row { flex-shrink: 0; height: 38px; display: flex; align-items: center; gap: 10px; padding: 0 14px; overflow: hidden; border-bottom: 1px solid var(--border-soft); color: var(--text-2); font-size: 11.5px; }
        .list-row:hover { background-color: var(--row-hover); }
        .col-name { flex: 2.1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .col-wide { flex: 2.6; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .col-mid { flex: 1.3; min-width: 70px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .col-narrow { width: 64px; flex-shrink: 0; white-space: nowrap; }
        .col-actions { width: 138px; flex-shrink: 0; display: flex; align-items: center; justify-content: flex-end; gap: 5px; }
        .strong-text { color: var(--text); font-weight: 600; }
        .mono { font-family: "Cascadia Mono", "Consolas", "Microsoft YaHei UI", monospace; font-size: 10.5px; }
        .state-pill { height: 19px; padding: 0 7px; flex-shrink: 0; display: inline-flex; align-items: center; border-radius: 999px; font-size: 10px; font-weight: 600; white-space: nowrap; }
        .state-pill.ok { color: var(--success); background-color: rgba(52, 211, 153, 0.10); }
        .state-pill.off { color: var(--text-2); background-color: var(--bg); }
        .state-pill.warn { color: var(--warn); background-color: rgba(245, 165, 36, 0.12); }
        .state-pill.danger { color: var(--danger); background-color: rgba(248, 113, 113, 0.10); }
        .empty-state { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 7px; padding: 28px; text-align: center; }

        .chart-h136 { width: 100%; height: 136px; }
        .chart-h200 { width: 100%; height: 200px; }
        .chart-h216 { width: 100%; height: 216px; }
        .chart-h240 { width: 100%; height: 240px; }
        .chart-h280 { width: 100%; height: 280px; }
        .core-spark { width: 100%; height: 36px; }
        .rail-icon.all { background-color: #3b5b7a; }
        .rail-icon.cpu { background-color: #247b8f; }
        .rail-icon.mem { background-color: #6c5bd4; }
        .rail-icon.disk { background-color: #a86a18; }
        .rail-icon.net { background-color: #1b8f74; }
        .rail-icon.gpu { background-color: #b24d80; }
        .big-chip { width: 38px; height: 38px; border-radius: 9px; flex-shrink: 0; display: flex; align-items: center; justify-content: center; color: #ffffff; font-size: 12px; font-weight: 700; }
        .legend-dot { width: 7px; height: 7px; border-radius: 999px; flex-shrink: 0; }
        .legend-dot.net { background-color: #2dd4a7; }
        .legend-dot.send { background-color: #f5a524; }
        .legend-dot.cpu { background-color: #22c7de; }
        .legend-dot.memory { background-color: #9b8cff; }
        .legend-dot.disk { background-color: #f5a524; }
        .legend-dot.gpu { background-color: #f472b6; }
        .disk-bar { height: 100%; border-radius: 4px; background-color: var(--accent); }
        .mem-bar { height: 100%; border-radius: 4px; background-color: #9b8cff; }
        .meter-track { height: 8px; border-radius: 999px; background-color: var(--bg); overflow: hidden; }
        .meter-used { height: 8px; border-radius: 999px; background-color: #9b8cff; }
        .meter-speed { height: 8px; border-radius: 999px; background-color: #2dd4a7; }
        .settings-scroll { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 9px; padding: 1px 2px 10px 2px; }
        .settings-card { flex-shrink: 0; display: flex; flex-direction: column; gap: 10px; padding: 14px 16px; }
        .settings-title { color: var(--text); font-size: 13.5px; font-weight: 700; }
        .settings-desc { color: var(--text-2); font-size: 11px; line-height: 17px; white-space: normal; }
        .option-row { display: flex; flex-wrap: wrap; align-items: center; gap: 7px; }
        .option-label { color: var(--muted); font-size: 10.5px; margin-right: 4px; }
        .about-hero { flex-shrink: 0; display: flex; flex-direction: row; align-items: center; gap: 15px; padding: 18px 20px; }
        .about-hero-text { flex: 1; min-width: 0; display: flex; flex-direction: column; align-items: flex-start; gap: 4px; }
        .about-hero-text .pill { align-self: flex-start; }
        .about-logo {
            width: 56px; height: 56px; border-radius: 15px; flex-shrink: 0; overflow: hidden;
            display: flex; align-items: center; justify-content: center; background-color: transparent; color: var(--accent-ink); font-size: 29px; font-weight: 700;
        }
        .about-title { color: var(--text); font-size: 21px; font-weight: 700; }
        .about-sub { margin-top: 3px; color: var(--text-2); font-size: 11.5px; line-height: 18px; white-space: normal; }
        .about-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 9px; }
        .about-card { flex-shrink: 0; display: flex; flex-direction: column; gap: 6px; padding: 13px 15px; }
        .about-list { color: var(--text-2); font-size: 11px; line-height: 18px; white-space: normal; }
        .file-hero { flex-shrink: 0; display: flex; flex-direction: column; gap: 10px; padding: 13px 14px; border-bottom: 1px solid var(--border-soft); }
        .file-row { display: flex; align-items: center; gap: 7px; }
        .file-tip { color: var(--muted); font-size: 10.5px; line-height: 16px; white-space: normal; }

        /* Secondary pages use the same grid table as the process page, with draggable headers and resizable columns. */
        .list-table-viewport { flex: 1; min-height: 0; }
        .list-thead { height: 32px; border-top-left-radius: 0; border-top-right-radius: 0; }
        .list-thead .th-wrap { height: 32px; }
        .list-thead .th-wrap .th { height: 32px; }
        .list-thead .th-resizer { height: 32px; }
        .list-thead .th.left { justify-content: flex-start; }
        .list-thead .th.num { justify-content: flex-end; }
        .list-trow { height: 38px; font-size: 11.5px; color: var(--text-2); border-bottom: 1px solid var(--border-soft); }
        .tcell.vcenter { display: flex; align-items: center; }
        .tcell.actions { display: flex; align-items: center; justify-content: flex-end; gap: 5px; overflow: visible; padding: 0 5px; }
        .tcell.strong { color: var(--text); font-weight: 600; }
        .tcell.sub { color: var(--muted); font-size: 10.5px; }
        .startup-name { display: flex; align-items: center; gap: 8px; min-width: 0; flex: 1; }
        .startup-name-text { display: flex; flex-direction: column; min-width: 0; flex: 1; gap: 1px; }
        .startup-name-main { color: var(--text); font-size: 11.5px; font-weight: 600; line-height: 15px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .startup-name-sub { display: flex; align-items: center; color: var(--muted); font-size: 10px; line-height: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .startup-missing { color: var(--warn); }
        .startup-state { gap: 6px; }
        .startup-state-note { color: var(--muted); font-size: 10px; white-space: nowrap; }
        .services-page { gap: 10px; }
        .service-detail { flex-shrink: 0; display: flex; flex-direction: column; gap: 6px; padding: 12px 16px; max-height: 190px; overflow-y: auto; }
        .service-detail-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; }
        .service-detail-titlewrap { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
        .service-detail-path { color: var(--muted); font-family: "Cascadia Mono", "Consolas", "Microsoft YaHei UI", monospace; font-size: 10.5px; line-height: 16px; white-space: normal; word-break: break-all; }
        .service-detail-actions { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
        .conn-process { min-width: 0; display: flex; align-items: baseline; gap: 6px; overflow: hidden; }
        .conn-process .pfriendly { color: var(--text); font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
        .conn-process .pexename { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }

        /* ===== Redesign A (professional, Argus-style): neutral surfaces, one metric strip, quieter table ===== */
        .app, .app-scope {
            --bg: #1b1b1d; --bg-elev: #1b1b1d; --card: #232326; --card-2: #2b2b2f; --card-3: #333338;
            --border: #37373c; --border-soft: #2d2d31; --border-strong: #46464c;
            --text: #ededf0; --text-2: #b4b5bb; --muted: #86878e;
            --accent: #4c9dff; --accent-hover: #6aaeff; --accent-ink: #ffffff;
            --accent-soft: rgba(76, 157, 255, 0.15); --accent-border: rgba(76, 157, 255, 0.38);
            --danger: #ef5350; --success: #30d158; --warn: #ffb020;
            --row-hover: rgba(255, 255, 255, 0.04); --row-selected: rgba(76, 157, 255, 0.17); --group-bg: transparent;
            --shadow: 0 18px 54px rgba(0, 0, 0, 0.5);
        }
        .app.theme-light, .app-scope.theme-light {
            --bg: #f3f4f6; --bg-elev: #f3f4f6; --card: #ffffff; --card-2: #f1f2f5; --card-3: #e7e9ee;
            --border: #d9dce2; --border-soft: #e7e9ed; --border-strong: #c3c7cf;
            --text: #1b1c1f; --text-2: #4a4d55; --muted: #747883;
            --accent: #0a6cff; --accent-hover: #075ad6; --accent-ink: #ffffff;
            --accent-soft: rgba(10, 108, 255, 0.10); --accent-border: rgba(10, 108, 255, 0.32);
            --danger: #e5383b; --success: #1a9b4b; --warn: #b26a00;
            --row-hover: rgba(0, 0, 0, 0.035); --row-selected: rgba(10, 108, 255, 0.10); --group-bg: transparent;
            --shadow: 0 18px 54px rgba(30, 40, 60, 0.18);
        }
        .app { font-size: 13px; }

        .titlebar { height: 50px; align-items: center; gap: 12px; background-color: var(--bg); border-bottom: none; }
        .title-drag { flex: 1; min-width: 150px; height: 50px; gap: 10px; padding: 0 8px 0 16px; }
        .title-drag-right { padding: 0; min-width: 24px; }
        .title-logo { width: 26px; height: 26px; }
        .title-name { font-size: 15px; font-weight: 600; }
        .title-controls { height: 50px; align-self: stretch; }
        .title-btn { height: 50px; }
        .title-btn.active { color: var(--accent); }
        .search-wrap { flex: 0 1 600px; min-width: 220px; max-width: 600px; height: 34px; padding: 0 10px; gap: 8px; background-color: var(--card); border-color: var(--border); }
        .search-input { font-size: 13px; }
        .search-kbd { height: 20px; padding: 0 6px; font-size: 10.5px; background-color: transparent; }

        .nav { height: 46px; gap: 4px; padding: 0 12px 0 8px; align-items: center; background-color: var(--bg); border-bottom: none; }
        .nav-item { height: 32px; padding: 0 12px; font-size: 14px; color: var(--text-2); border: none; border-radius: 9px; background-color: transparent; }
        .nav-item:hover { background-color: var(--card-2); color: var(--text); }
        .nav-item.is-active { color: var(--accent); font-weight: 600; background-color: var(--accent-soft); }
        .nav-tabs { position: relative; display: flex; flex-direction: row; align-items: center; gap: 4px; height: 46px; }
        .nav-seg { margin-right: 6px; background-color: var(--card); border-color: var(--border-soft); }
        .nav-seg .seg-btn { width: 32px; height: 28px; padding: 0; justify-content: center; color: var(--muted); }
        .nav-seg .seg-btn.is-active { background-color: var(--card-3); border-color: transparent; color: var(--text); }
        .nav-icon {
            width: 34px; height: 34px; margin-left: 6px; padding: 0; flex-shrink: 0; display: flex; align-items: center; justify-content: center;
            border: 1px solid var(--border-soft); border-radius: 8px; background-color: var(--card); color: var(--text-2); cursor: pointer;
        }
        .nav-icon:hover { color: var(--text); background-color: var(--card-2); }
        .nav-icon.is-active { color: var(--accent); background-color: var(--accent-soft); border-color: transparent; }
        .nav-icon.has-badge { color: var(--accent); border-color: var(--accent-border); }
        .nav-favorites { position: relative; }
        .nav-favorites.has-favs { color: var(--accent); border-color: var(--accent-border); }
        .nav-count {
            position: absolute; top: -5px; right: -6px; min-width: 15px; height: 15px; padding: 0 3px; border-radius: 999px;
            display: flex; align-items: center; justify-content: center;
            background-color: var(--accent); color: var(--accent-ink); font-size: 9px; font-weight: 700; line-height: 1;
        }
        .header-menu { gap: 1px; }
        .ctx-hint.new { color: var(--danger); }

        .main { gap: 10px; padding: 2px 12px 0 12px; }
        .content-page { gap: 10px; padding-bottom: 10px; }
        .page { gap: 10px; padding-bottom: 10px; }
        .card { border-color: var(--border-soft); }

        .overview { gap: 6px; height: 136px; }
        .stat-card { min-width: 0; height: 136px; border: 1px solid var(--border-soft); border-radius: 10px; background-color: var(--card); padding: 12px 10px 10px 16px; align-items: stretch; }
        .stat-card.clickable:hover { background-color: var(--card-2); border-color: var(--border-strong); }
        .stat-left { width: 46%; min-width: 120px; justify-content: flex-start; }
        .stat-head { font-size: 12.5px; gap: 7px; }
        .stat-value-row { margin-top: 10px; height: 42px; }
        .stat-value { font-size: 36px; font-weight: 300; line-height: 42px; }
        .stat-unit { font-size: 13px; }
        .stat-sub { margin-top: 6px; font-size: 11.5px; }
        .stat-chart { height: auto; margin-top: 28px; }
        .stat-scale { top: 12px; right: 12px; font-size: 10.5px; }
        .sparkline { height: 78px; }
        .dot.cpu { background-color: #338ced; }
        .dot.memory { background-color: #e24d8b; }
        .dot.disk { background-color: #d28e05; }
        .dot.net { background-color: #00a888; }
        .dot.gpu { background-color: #9887ef; }
        .theme-light .dot.cpu { background-color: #257de0; }
        .theme-light .dot.memory { background-color: #ee7fac; }
        .theme-light .dot.disk { background-color: #f2a600; }
        .theme-light .dot.net { background-color: #00b894; }
        .theme-light .dot.gpu { background-color: #6a4ce2; }
        .legend-dot.cpu { background-color: #338ced; }
        .legend-dot.memory { background-color: #e24d8b; }
        .legend-dot.disk, .legend-dot.send { background-color: #d28e05; }
        .legend-dot.net { background-color: #00a888; }
        .legend-dot.gpu { background-color: #9887ef; }

        .table-card .thead { height: 58px; align-items: end; background-color: var(--card); border-bottom: 1px solid var(--border-soft); padding: 0 10px 6px 14px; }
        .table-card .th-wrap { height: 52px; flex-direction: column; justify-content: flex-end; }
        .table-card .th-wrap .th { flex: 0 0 auto; height: 40px; }
        .table-card .th-wrap.name { align-items: flex-start; }
        .table-card .th-wrap.name .th { height: 20px; padding-left: 0; }
        .table-card .th { flex-direction: column; align-items: flex-end; justify-content: flex-end; gap: 1px; padding: 0 6px; font-weight: 400; font-size: 11.5px; }
        .table-card .th.name { align-items: flex-start; }
        .table-card .th-total { color: var(--text); font-size: 16px; line-height: 20px; white-space: nowrap; }
        .table-card .th-label { display: flex; align-items: center; gap: 2px; white-space: nowrap; }
        .table-card .th-resizer { height: 52px; }
        .table-title { height: 26px; display: flex; align-items: center; gap: 8px; min-width: 0; overflow: hidden; }
        .table-count { color: var(--text); font-size: 16px; font-weight: 500; white-space: nowrap; }
        .table-filter { color: var(--muted); font-size: 11.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .leak-header-pill { height: 19px; padding: 0 7px; gap: 3px; }

        .table-card .trow { height: 34px; border-bottom: 1px solid transparent; padding: 0 10px 0 14px; }
        /* Group rows share the exact RowPitch: the windowed table spacers and pixel->row math assume one uniform pitch. */
        .table-card .trow.group { height: 34px; background-color: transparent; }
        .table-card .trow.group:hover { background-color: var(--row-hover); }
        .table-card .trow.app-parent { background-color: transparent; }
        .table-card .trow.app-parent .pfriendly { font-weight: 500; }
        .table-card .trow.is-selected, .table-card .trow.app-parent.is-selected { background-color: var(--row-selected); }
        .group-title { gap: 8px; font-size: 13px; padding-left: 2px; }
        .group-mark { width: 9px; height: 9px; border-radius: 2px; flex-shrink: 0; background-color: var(--muted); }
        .group-mark.app { background-color: var(--accent); }
        .group-count { background-color: var(--card-2); color: var(--text-2); font-weight: 500; }
        .table-card .tcell { font-size: 12.5px; color: var(--text); padding: 0 6px; height: 34px; border-radius: 0; }
        .table-card .trow.group .tcell { color: var(--muted); }
        .table-card .tcell.is-zero { color: var(--muted); }
        .table-card .pname-wrap { gap: 9px; }
        .table-card .pnames { flex-direction: row; align-items: center; gap: 8px; }
        .table-card .pfriendly { flex-shrink: 0; font-size: 13px; line-height: 18px; max-width: 70%; }
        .table-card .pexename { font-size: 12px; line-height: 18px; flex: 1; min-width: 0; }
        .pcount {
            height: 18px; min-width: 20px; padding: 0 6px; border-radius: 999px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center; background-color: var(--card-2); color: var(--text-2); font-size: 10.5px;
        }
        .table-card .mono { font-family: inherit; font-size: 12.5px; }
        .heat-1 { background-color: rgba(255, 166, 48, 0.10); }
        .heat-2 { background-color: rgba(255, 166, 48, 0.17); }
        .heat-3 { background-color: rgba(255, 166, 48, 0.25); }
        .heat-4 { background-color: rgba(255, 166, 48, 0.34); }
        .leak-tag { height: 19px; font-size: 10.5px; }

        .side-card { width: 316px; }
        .side-head { align-items: center; gap: 12px; padding: 16px 10px 14px 16px; border-bottom: none; }
        .side-headtext { flex: 1; min-width: 0; display: flex; flex-direction: column; }
        .side-title { font-size: 16px; font-weight: 600; }
        .side-sub { font-size: 11.5px; }
        .side-scroll { gap: 14px; padding: 0 16px 14px 16px; }
        .side-tiles { flex-shrink: 0; display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
        .side-tile { display: flex; flex-direction: column; gap: 4px; padding: 10px 12px; border: 1px solid var(--border-soft); border-radius: 8px; background-color: var(--bg); }
        .side-tile-head { display: flex; align-items: center; gap: 6px; color: var(--muted); font-size: 11px; }
        .side-tile-value { color: var(--text); font-size: 19px; white-space: nowrap; }
        .side-leak { padding: 9px 10px; border-radius: 8px; background-color: rgba(255, 176, 32, 0.08); }
        .side-section { gap: 8px; padding: 0; border: none; background-color: transparent; }
        .section-label { font-size: 11.5px; font-weight: 400; }
        .kv-key { font-size: 12px; color: var(--text-2); }
        .kv-val { font-size: 12px; color: var(--text); }
        .side-path { color: var(--muted); font-size: 11px; }
        .side-hint { margin-top: 2px; }
        .side-actions { flex-wrap: nowrap; gap: 8px; padding: 12px 16px 14px 16px; }

        .footer { height: 34px; gap: 16px; padding: 0 12px 0 12px; background-color: var(--bg); border-top: 1px solid var(--border-soft); font-size: 11.5px; }
        .footer-stat { display: flex; align-items: center; gap: 5px; color: var(--muted); }
        .footer-strong { color: var(--text-2); }
        .footer-ver { color: var(--muted); }
        .pill { height: 22px; padding: 0 9px; font-size: 11px; background-color: transparent; }
        .pill.live { cursor: pointer; gap: 6px; color: var(--text-2); }
        .pill.live:hover { color: var(--text); border-color: var(--border-strong); }
        .footer-live { padding: 0 3px 0 0; gap: 0; cursor: default; }
        .footer-live-interval {
            height: 100%; padding: 0 4px 0 8px; gap: 5px; display: flex; align-items: center;
            border: none; border-radius: 999px; background-color: transparent; color: inherit;
            font-size: inherit; cursor: pointer; white-space: nowrap;
        }
        .footer-live-interval:hover { color: var(--text); }
        .footer-pause-btn {
            width: 20px; height: 20px; padding: 0; display: flex; align-items: center; justify-content: center;
            border: none; border-radius: 999px; background-color: transparent; color: inherit; cursor: pointer;
        }
        .footer-pause-btn:hover { color: var(--text); background-color: var(--card-2); }
        .footer-interval-menu .ctx-item.is-active { color: var(--accent); background-color: var(--accent-soft); }

        .perf-page { gap: 10px; padding-bottom: 10px; }
        .perf-rail { width: 262px; gap: 4px; padding: 0; border: none; background-color: transparent; }
        .rail-item { gap: 10px; padding: 9px 10px 9px 14px; border-radius: 9px; }
        .rail-item:hover { background-color: var(--row-hover); }
        .rail-item.is-active { background-color: var(--card); border-color: var(--border-soft); }
        .rail-title { font-size: 13.5px; font-weight: 500; line-height: 19px; }
        .rail-sub { font-size: 11.5px; line-height: 16px; }
        .rail-meta { color: var(--text-2); font-size: 11px; line-height: 15px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .rail-thumb { width: 96px; height: 46px; flex-shrink: 0; border: 1px solid var(--border); border-radius: 5px; overflow: hidden; }
        .rail-thumb.cpu { border-color: rgba(51, 140, 237, 0.45); background-color: rgba(51, 140, 237, 0.06); }
        .rail-thumb.memory { border-color: rgba(226, 77, 139, 0.45); background-color: rgba(226, 77, 139, 0.06); }
        .rail-thumb.disk { border-color: rgba(210, 142, 5, 0.45); background-color: rgba(210, 142, 5, 0.06); }
        .rail-thumb.net { border-color: rgba(0, 168, 136, 0.45); background-color: rgba(0, 168, 136, 0.06); }
        .rail-thumb.gpu { border-color: rgba(152, 135, 239, 0.45); background-color: rgba(152, 135, 239, 0.06); }
        .rail-thumb-chart { width: 100%; height: 100%; }
        .perf-main { gap: 10px; }
        .perf-device { padding: 18px 22px 22px 22px; }
        .perf-title-row { flex-shrink: 0; display: flex; align-items: center; gap: 14px; margin-bottom: 14px; }
        .perf-device-title { color: var(--text); font-size: 24px; font-weight: 700; white-space: nowrap; }
        .perf-model { color: var(--text-2); font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .perf-chart-wrap { height: 250px; padding: 0; }
        .perf-legend { padding: 0 0 8px 0; }
        .cores-viewport { max-height: 304px; overflow-y: auto; padding-right: 2px; scrollbar-width: thin; }
        .core-tile:hover .core-box { border-color: var(--accent); background-color: var(--accent-soft); }
        .cores-grid { gap: 6px; padding: 0 4px 4px 0; }
        .core-tile { cursor: pointer; min-width: 0; height: auto; gap: 2px; padding: 0; border: none; background-color: transparent; }
        .core-head { font-size: 10.5px; line-height: 13px; }
        .core-box { height: 46px; border: 1px solid var(--border); border-radius: 4px; overflow: hidden; }
        .core-spark { width: 100%; height: 100%; }
        .perf-stats-block { flex-shrink: 0; margin-top: 18px; padding-bottom: 2px; }
        .perf-statgrid { min-width: 0; display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px 20px; }
        .perf-stat { min-width: 0; gap: 2px; padding: 0; border-right: none; }
        .perf-stat-label { font-size: 11.5px; }
        .perf-stat-row { display: flex; align-items: baseline; gap: 3px; min-width: 0; }
        .perf-stat-value { font-size: 23px; font-weight: 300; overflow: visible; text-overflow: clip; }
        .perf-stat-unit { color: var(--text-2); font-size: 12px; }
        .perf-stats-block.single .perf-stat-value { font-size: 20px; }
        .perf-bottom-row { display: flex; align-items: flex-start; gap: 18px; margin-top: 14px; }
        .perf-spec { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 6px; padding-top: 20px; }
        .perf-io-row { flex: 2; min-width: 0; display: flex; align-items: flex-start; gap: 18px; }
        .perf-io { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 4px; padding-left: 16px; border-left: 1px solid var(--border-soft); }
        .perf-io-title { color: var(--text-2); font-size: 11.5px; font-weight: 600; margin-bottom: 1px; }
        /* Row windowing: spacer rows keep the exact scroll height of unrendered rows; rows never shrink. */
        .table-card .tbody-spacer { flex-shrink: 0; }
        .table-card .trow { flex-shrink: 0; }

        /* ===== App content shell + frosted glass themes ===== */
        .app-content { position: relative; z-index: 1; flex: 1; min-height: 0; display: flex; flex-direction: column; }
        .app-bg-layer { position: absolute; left: 0; top: 0; right: 0; bottom: 0; z-index: 0; overflow: hidden; pointer-events: none; }
        .app-bg-layer.hidden { display: none; }
        .app-bg-fill { position: absolute; left: 0; top: 0; right: 0; bottom: 0; background-image: linear-gradient(140deg, var(--glass-bg-a, var(--bg-elev)), var(--glass-bg-b, var(--bg)) 52%, var(--glass-bg-c, var(--card-2))); }
        .app-bg-image { position: absolute; left: 0; top: 0; width: 100%; height: 100%; object-fit: cover; transform: scale(1.04); }
        .app-bg-dim { position: absolute; left: 0; top: 0; right: 0; bottom: 0; }
        /* No CSS blur filters (large blurred layers flicker and force expensive software re-rasterization);
           blobs already use soft radial falloff controlled by --glass-softness. */
        .app-bg-blob { position: absolute; opacity: 0.26; }
        .app-bg-blob.blob-a { width: 620px; height: 620px; left: -140px; top: -180px; background-image: radial-gradient(circle, var(--glass-glow-a, var(--accent-soft)), transparent var(--glass-softness, 68%)); }
        .app-bg-blob.blob-b { width: 560px; height: 560px; right: -120px; top: -80px; background-image: radial-gradient(circle, var(--glass-glow-b, var(--accent-border)), transparent var(--glass-softness, 68%)); }
        .app-bg-blob.blob-c { width: 720px; height: 720px; right: 8%; bottom: -340px; background-image: radial-gradient(circle, var(--glass-glow-c, var(--row-selected)), transparent var(--glass-softness, 68%)); }
        .bg-style-mesh .app-bg-blob { opacity: 0.38; }
        .bg-style-solid .app-bg-fill { background-image: none; background-color: var(--glass-bg-a, var(--bg-elev)); }
        .bg-style-grid .app-bg-grid {
            position: absolute; left: 0; top: 0; right: 0; bottom: 0;
            background-image: linear-gradient(var(--glass-grid-line, var(--border-soft)) 1px, transparent 1px), linear-gradient(90deg, var(--glass-grid-line, var(--border-soft)) 1px, transparent 1px);
            background-size: 34px 34px;
        }
        .app.plugin-bg-classic { background-color: var(--bg); }
        .app.glass { background-color: var(--glass-bg-a); }
        /* Opaque fallback root + near-opaque cards: avoids translucent-root/partial-damage flicker and
           keeps every non-classic theme readable without per-frame backdrop or blur layers. */
        .glass .card { border-color: var(--border); box-shadow: 0 8px 22px rgba(18, 26, 38, 0.08); }
        .glass .table-card .thead { background-color: var(--card-2); }
        .glass .trow:hover { background-color: var(--row-hover); }
        .glass .ctx-menu { background-color: var(--card); }
        .glass .ctx-card { background-color: var(--card-2); }
        .glass .ctx-item { background-color: var(--card); }
        .glass .ctx-matrix, .glass .header-menu, .glass .modal, .glass .update-modal, .glass .toast {
            background-color: var(--glass-menu, var(--card));
        }
        .glass .ctx-card { background-color: var(--glass-menu-inner, var(--card-2)); }
        .glass .ctx-item { background-color: var(--glass-item, var(--card-3)); }
        .glass .ctx-head { background-image: linear-gradient(135deg, var(--glass-menu-inner, var(--card-2)), var(--glass-menu, var(--card))); }

        .app.glass-aurora, .app-scope.glass-aurora {
            --bg: #161c26; --bg-elev: #1a212c; --card: var(--glass-card, rgba(27, 33, 43, 0.94)); --card-2: var(--glass-card-2, rgba(34, 42, 54, 0.96)); --card-3: var(--glass-card-3, rgba(45, 56, 72, 0.98));
            --border: rgba(165, 185, 210, 0.18); --border-soft: rgba(165, 185, 210, 0.09); --border-strong: rgba(175, 195, 220, 0.32);
            --text: #dbe2ec; --text-2: #aab6c6; --muted: #7c8a9d;
            --accent: #7ea4d0; --accent-hover: #96b8e0; --accent-ink: #101820;
            --accent-soft: rgba(126, 164, 208, 0.14); --accent-border: rgba(126, 164, 208, 0.34);
            --danger: #df8585; --success: #6cc09a; --warn: #d6aa62;
            --row-hover: rgba(170, 190, 220, 0.055); --row-selected: rgba(126, 164, 208, 0.13); --group-bg: rgba(170, 190, 220, 0.03);
            --shadow: 0 14px 34px rgba(0, 0, 0, 0.42); --scrollbar-thumb: rgba(180, 195, 220, 0.22); --scrollbar-track: rgba(255, 255, 255, 0.03);
            --glass-bg-a: #161c26; --glass-bg-b: #1b222d; --glass-bg-c: #18222d;
            --glass-glow-a: rgba(80, 120, 170, 0.18); --glass-glow-b: rgba(110, 105, 160, 0.14); --glass-glow-c: rgba(70, 140, 145, 0.10);
            --glass-grid-line: rgba(160, 185, 215, 0.05);
        }
        .app.glass-obsidian, .app-scope.glass-obsidian {
            --bg: #191817; --bg-elev: #1d1b19; --card: var(--glass-card, rgba(29, 27, 24, 0.94)); --card-2: var(--glass-card-2, rgba(37, 34, 29, 0.96)); --card-3: var(--glass-card-3, rgba(48, 44, 37, 0.98));
            --border: rgba(215, 190, 155, 0.16); --border-soft: rgba(215, 190, 155, 0.08); --border-strong: rgba(215, 190, 155, 0.30);
            --text: #e5dfd5; --text-2: #b9b0a2; --muted: #8a8276;
            --accent: #c39a62; --accent-hover: #d4ad77; --accent-ink: #1e160b;
            --accent-soft: rgba(195, 154, 98, 0.13); --accent-border: rgba(195, 154, 98, 0.32);
            --danger: #dd8580; --success: #74bc95; --warn: #d6b066;
            --row-hover: rgba(215, 195, 165, 0.05); --row-selected: rgba(195, 154, 98, 0.12); --group-bg: rgba(215, 195, 165, 0.025);
            --shadow: 0 14px 34px rgba(0, 0, 0, 0.46); --scrollbar-thumb: rgba(215, 195, 165, 0.20); --scrollbar-track: rgba(255, 255, 255, 0.03);
            --glass-bg-a: #191817; --glass-bg-b: #1d1b18; --glass-bg-c: #1b1a18;
            --glass-glow-a: rgba(190, 150, 95, 0.16); --glass-glow-b: rgba(160, 105, 65, 0.11); --glass-glow-c: rgba(110, 105, 140, 0.09);
            --glass-grid-line: rgba(215, 190, 155, 0.045);
        }
        .app.glass-ocean, .app-scope.glass-ocean {
            --bg: #132024; --bg-elev: #17262a; --card: var(--glass-card, rgba(23, 39, 43, 0.94)); --card-2: var(--glass-card-2, rgba(30, 49, 53, 0.96)); --card-3: var(--glass-card-3, rgba(39, 62, 66, 0.98));
            --border: rgba(150, 195, 190, 0.17); --border-soft: rgba(150, 195, 190, 0.09); --border-strong: rgba(150, 195, 190, 0.31);
            --text: #d8e6e3; --text-2: #a9c0bc; --muted: #7a9692;
            --accent: #62b0a4; --accent-hover: #7bc0b5; --accent-ink: #0b1e1b;
            --accent-soft: rgba(98, 176, 164, 0.13); --accent-border: rgba(98, 176, 164, 0.32);
            --danger: #dd8585; --success: #6cc09a; --warn: #d6aa62;
            --row-hover: rgba(160, 200, 195, 0.05); --row-selected: rgba(98, 176, 164, 0.12); --group-bg: rgba(160, 200, 195, 0.025);
            --shadow: 0 14px 34px rgba(0, 10, 14, 0.44); --scrollbar-thumb: rgba(160, 200, 195, 0.20); --scrollbar-track: rgba(255, 255, 255, 0.03);
            --glass-bg-a: #132024; --glass-bg-b: #16262a; --glass-bg-c: #142428;
            --glass-glow-a: rgba(80, 155, 145, 0.18); --glass-glow-b: rgba(75, 135, 180, 0.13); --glass-glow-c: rgba(90, 160, 125, 0.10);
            --glass-grid-line: rgba(150, 195, 190, 0.05);
        }
        .app.glass-frost, .app-scope.glass-frost {
            --bg: #eef1f5; --bg-elev: #f4f6f9; --card: var(--glass-card, rgba(250, 251, 253, 0.94)); --card-2: var(--glass-card-2, rgba(241, 244, 248, 0.96)); --card-3: var(--glass-card-3, rgba(231, 236, 243, 0.98));
            --border: rgba(70, 85, 105, 0.16); --border-soft: rgba(70, 85, 105, 0.09); --border-strong: rgba(65, 80, 100, 0.32);
            --text: #1f2733; --text-2: #475468; --muted: #6b7788;
            --accent: #3b6ea5; --accent-hover: #2f5c8d; --accent-ink: #ffffff;
            --accent-soft: rgba(59, 110, 165, 0.10); --accent-border: rgba(59, 110, 165, 0.30);
            --danger: #b93b45; --success: #247a5b; --warn: #946200;
            --row-hover: rgba(40, 60, 85, 0.045); --row-selected: rgba(59, 110, 165, 0.10); --group-bg: rgba(40, 60, 85, 0.025);
            --shadow: 0 10px 26px rgba(30, 45, 65, 0.10); --scrollbar-thumb: rgba(60, 80, 105, 0.20); --scrollbar-track: rgba(40, 65, 95, 0.045);
            --glass-bg-a: #eef1f5; --glass-bg-b: #f3f5f8; --glass-bg-c: #e9edf3;
            --glass-glow-a: rgba(255, 255, 255, 0.45); --glass-glow-b: rgba(150, 180, 220, 0.18); --glass-glow-c: rgba(160, 170, 215, 0.12);
            --glass-grid-line: rgba(40, 70, 110, 0.055);
        }
        .app.glass-rose, .app-scope.glass-rose {
            --bg: #f2eded; --bg-elev: #f5f1f0; --card: var(--glass-card, rgba(252, 251, 251, 0.94)); --card-2: var(--glass-card-2, rgba(243, 239, 239, 0.96)); --card-3: var(--glass-card-3, rgba(234, 228, 229, 0.98));
            --border: rgba(100, 80, 85, 0.16); --border-soft: rgba(100, 80, 85, 0.09); --border-strong: rgba(95, 75, 80, 0.30);
            --text: #2a2325; --text-2: #564a4e; --muted: #7a6d72;
            --accent: #8f5566; --accent-hover: #7a4656; --accent-ink: #ffffff;
            --accent-soft: rgba(143, 85, 102, 0.09); --accent-border: rgba(143, 85, 102, 0.28);
            --danger: #b23e48; --success: #26775b; --warn: #946200;
            --row-hover: rgba(90, 65, 70, 0.045); --row-selected: rgba(143, 85, 102, 0.09); --group-bg: rgba(90, 65, 70, 0.025);
            --shadow: 0 10px 26px rgba(70, 45, 50, 0.10); --scrollbar-thumb: rgba(100, 75, 80, 0.20); --scrollbar-track: rgba(90, 65, 70, 0.045);
            --glass-bg-a: #f2eded; --glass-bg-b: #f4f0ef; --glass-bg-c: #edeff3;
            --glass-glow-a: rgba(255, 255, 255, 0.45); --glass-glow-b: rgba(205, 170, 170, 0.16); --glass-glow-c: rgba(165, 160, 190, 0.12);
            --glass-grid-line: rgba(100, 75, 80, 0.05);
        }
        .app.glass-mint, .app-scope.glass-mint {
            --bg: #edf2ef; --bg-elev: #f2f5f3; --card: var(--glass-card, rgba(251, 253, 252, 0.94)); --card-2: var(--glass-card-2, rgba(239, 245, 242, 0.96)); --card-3: var(--glass-card-3, rgba(228, 238, 233, 0.98));
            --border: rgba(65, 100, 85, 0.15); --border-soft: rgba(65, 100, 85, 0.08); --border-strong: rgba(60, 95, 80, 0.30);
            --text: #1f2b27; --text-2: #44574f; --muted: #687c73;
            --accent: #3d7d68; --accent-hover: #316a58; --accent-ink: #ffffff;
            --accent-soft: rgba(61, 125, 104, 0.09); --accent-border: rgba(61, 125, 104, 0.28);
            --danger: #b23f48; --success: #26775b; --warn: #946200;
            --row-hover: rgba(55, 85, 70, 0.045); --row-selected: rgba(61, 125, 104, 0.09); --group-bg: rgba(55, 85, 70, 0.025);
            --shadow: 0 10px 26px rgba(35, 65, 55, 0.10); --scrollbar-thumb: rgba(55, 90, 75, 0.20); --scrollbar-track: rgba(55, 85, 70, 0.045);
            --glass-bg-a: #edf2ef; --glass-bg-b: #f1f5f3; --glass-bg-c: #e9f0f1;
            --glass-glow-a: rgba(255, 255, 255, 0.45); --glass-glow-b: rgba(150, 200, 175, 0.16); --glass-glow-c: rgba(150, 180, 210, 0.12);
            --glass-grid-line: rgba(55, 95, 80, 0.05);
        }

        /* ===== Theme & background settings UI ===== */
        .theme-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; flex: 1; min-width: 0; }
        .theme-tile {
            min-height: 54px; padding: 8px 9px; display: flex; align-items: center; gap: 9px;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card-2); cursor: pointer;
        }
        .theme-tile:hover { border-color: var(--border-strong); background-color: var(--card-3); }
        .theme-tile.is-active { border-color: var(--accent); background-color: var(--accent-soft); box-shadow: inset 0 0 0 1px var(--accent-border); }
        .theme-swatch {
            width: 28px; height: 28px; border-radius: 8px; flex-shrink: 0;
            border: 1px solid rgba(255, 255, 255, 0.22); box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.18);
        }
        .theme-swatch.classic-light { background-image: linear-gradient(135deg, #f3f4f6, #d9e2ee); }
        .theme-swatch.classic-dark { background-image: linear-gradient(135deg, #232326, #121317); }
        .theme-swatch.glass-aurora { background-image: linear-gradient(135deg, #161c26, #7ea4d0 58%, #4d7386); }
        .theme-swatch.glass-frost { background-image: linear-gradient(135deg, #eef1f5, #fafbfd 55%, #cdd7e2); }
        .theme-swatch.glass-obsidian { background-image: linear-gradient(135deg, #191817, #c39a62 70%, #5d5141); }
        .theme-swatch.glass-rose { background-image: linear-gradient(135deg, #f2eded, #8f5566 60%, #c8b6ba); }
        .theme-swatch.glass-ocean { background-image: linear-gradient(135deg, #132024, #62b0a4 60%, #3e6d6e); }
        .theme-swatch.glass-mint { background-image: linear-gradient(135deg, #edf2ef, #3d7d68 60%, #b7d4c8); }
        .theme-tile-text { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
        .theme-tile-name { color: var(--text); font-size: 11.5px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .theme-tile-sub { color: var(--muted); font-size: 9.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .settings-slider-row { display: flex; align-items: center; gap: 10px; flex: 1; min-width: 0; }
        .settings-slider { width: 150px; height: 22px; flex-shrink: 0; }
        .settings-slider-value { color: var(--text-2); font-size: 11px; min-width: 42px; white-space: nowrap; }
        .settings-text-input {
            height: 28px; min-width: 130px; padding: 0 9px; border: 1px solid var(--border); border-radius: 7px;
            background-color: var(--card); color: var(--text); font-size: 11.5px;
        }
        .settings-text-input:focus { border-color: var(--accent); }
        .settings-note { color: var(--muted); font-size: 10.5px; line-height: 16px; white-space: normal; }
        /* ===== Plugin mode (route exploration) ===== */
        .plugin-warning {
            display: flex; align-items: flex-start; gap: 9px; padding: 10px 12px;
            width: 100%; max-width: 1260px; box-sizing: border-box;
            border: 1px solid rgba(245, 165, 36, 0.30); border-radius: 10px;
            background-color: rgba(245, 165, 36, 0.09); color: var(--warn);
        }
        .plugin-warning-icon { width: 17px; height: 17px; flex-shrink: 0; margin-top: 1px; }
        .plugin-warning-text { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
        .plugin-warning-title { color: var(--text); font-size: 11.5px; font-weight: 700; }
        .plugin-warning-desc { color: var(--text-2); font-size: 10.5px; line-height: 16px; white-space: normal; }
        .plugin-state-pill {
            height: 20px; padding: 0 8px; display: inline-flex; align-items: center; border-radius: 999px;
            font-size: 10px; font-weight: 600; white-space: nowrap; border: 1px solid var(--border);
            color: var(--text-2); background-color: var(--card-2);
        }
        .plugin-state-pill.on { color: var(--success); border-color: rgba(52, 211, 153, 0.28); background-color: rgba(52, 211, 153, 0.10); }
        .plugin-ai-input { flex: 1; min-width: 220px; }
        .plugin-analysis-panel {
            display: flex; flex-direction: column; gap: 7px; padding: 10px 12px;
            border: 1px solid var(--border-soft); border-radius: 10px; background-color: var(--card-2);
        }
        .plugin-analysis-meta { color: var(--muted); font-size: 10px; line-height: 15px; white-space: normal; }
        .plugin-analysis-text { color: var(--text); font-size: 11.5px; line-height: 18px; white-space: pre-wrap; }
        .plugin-analysis-scroll { max-height: 240px; overflow-y: auto; }
        .plugin-analysis-modal {
            width: 580px; max-width: 100%; max-height: 84vh; display: flex; flex-direction: column; gap: 10px; padding: 17px 18px;
            border: 1px solid var(--border-strong); border-radius: 14px; background-color: var(--card); box-shadow: var(--shadow);
        }
        .plugin-analysis-head { display: flex; align-items: flex-start; gap: 10px; }
        .plugin-analysis-title { color: var(--text); font-size: 16px; font-weight: 700; }
        .plugin-analysis-sub { color: var(--muted); font-size: 10.5px; line-height: 16px; white-space: normal; }
        .plugin-analysis-actions { display: flex; align-items: center; justify-content: flex-end; gap: 7px; flex-wrap: wrap; }
        .plugin-preview-swatch { height: 42px; flex: 1; min-width: 140px; border-radius: 8px; border: 1px solid var(--border); overflow: hidden; }
        /* Plugin 2 visible background palettes: stronger theme tint so the opacity slider clearly changes the backdrop. */
        .app.plugin-bg-on { --plugin-bg-a: #132033; --plugin-bg-b: #1a2c42; --plugin-bg-c: #2a2140; }
        .app.plugin-bg-on.theme-light { --plugin-bg-a: #d8e7fa; --plugin-bg-b: #eef4fc; --plugin-bg-c: #f3e4ef; }
        .app.plugin-bg-on.glass-aurora { --plugin-bg-a: #0e1b31; --plugin-bg-b: #1b3658; --plugin-bg-c: #302552; }
        .app.plugin-bg-on.glass-obsidian { --plugin-bg-a: #211a10; --plugin-bg-b: #3a2c1a; --plugin-bg-c: #1e1b24; }
        .app.plugin-bg-on.glass-ocean { --plugin-bg-a: #08242d; --plugin-bg-b: #124852; --plugin-bg-c: #162f45; }
        .app.plugin-bg-on.glass-frost { --plugin-bg-a: #dbe9fb; --plugin-bg-b: #f1f6fd; --plugin-bg-c: #e6e4f7; }
        .app.plugin-bg-on.glass-rose { --plugin-bg-a: #f7e0ea; --plugin-bg-b: #fdf2f5; --plugin-bg-c: #e9e4f8; }
        .app.plugin-bg-on.glass-mint { --plugin-bg-a: #d9f3e9; --plugin-bg-b: #f0fbf6; --plugin-bg-c: #e1eff6; }
        .app.plugin-bg-on .app-bg-layer.bg-style-auto .app-bg-fill,
        .app.plugin-bg-on .app-bg-layer.bg-style-mesh .app-bg-fill,
        .app.plugin-bg-on .app-bg-layer.bg-style-image .app-bg-fill {
            background-image: linear-gradient(140deg, var(--plugin-bg-a), var(--plugin-bg-b) 52%, var(--plugin-bg-c));
        }
        .app.plugin-bg-on .app-bg-layer.bg-style-solid .app-bg-fill { background-color: var(--plugin-bg-a); }
        .app.plugin-bg-on .app-bg-blob { opacity: 0.56; }
        .app.plugin-bg-on .app-bg-grid { opacity: 0.9; }
        .app.plugin-bg-on .titlebar, .app.plugin-bg-on .nav, .app.plugin-bg-on .footer {
            background-color: transparent;
        }
        .app.plugin-bg-on .nav-item.is-active { background-color: var(--card); }
        .plugin-bg-preview {
            position: relative; height: 58px; flex: 1; min-width: 180px; border-radius: 10px;
            border: 1px solid var(--border); overflow: hidden; background-color: var(--bg);
        }
        .plugin-bg-preview-layer {
            position: absolute; left: 0; top: 0; right: 0; bottom: 0;
            background-image: linear-gradient(140deg, var(--plugin-bg-a, #9ec5f0), var(--plugin-bg-b, #c9def5) 52%, var(--plugin-bg-c, #e4d8ef));
        }
        .settings-card .plugin-ai-input { max-width: none; }
        .settings-card .plugin-bg-preview { flex: 1 1 180px; min-width: 140px; }

        /* ===== Settings page refresh: calm control-room layout, one accent, clear hierarchy ===== */
        .settings-page { padding-bottom: 0; }
        .settings-scroll {
            flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column;
            align-items: center; gap: 12px; padding: 4px 6px 22px 6px;
        }
        .settings-columns {
            width: 100%; max-width: 1260px; display: grid;
            grid-template-columns: minmax(0, 1.25fr) minmax(0, 1fr); gap: 12px; align-items: start;
        }
        .settings-column { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
        .settings-hero {
            width: 100%; max-width: 1260px; display: flex; align-items: center; justify-content: space-between;
            flex-wrap: wrap; gap: 18px; padding: 18px 24px; border: 1px solid var(--border-soft); border-radius: 14px;
            background-color: var(--card);
        }
        .settings-hero-main { flex: 1; min-width: 260px; display: flex; flex-direction: column; gap: 4px; }
        .settings-eyebrow { color: var(--accent); font-size: 10px; font-weight: 700; letter-spacing: 1.4px; }
        .settings-hero-title { color: var(--text); font-size: 26px; font-weight: 600; line-height: 32px; letter-spacing: -0.5px; }
        .settings-hero-sub { color: var(--text-2); font-size: 12px; line-height: 18px; white-space: normal; }
        .settings-status-strip { display: flex; align-items: stretch; gap: 8px; flex-wrap: wrap; }
        .settings-status-tile {
            min-width: 112px; display: flex; flex-direction: column; gap: 3px; padding: 9px 12px;
            border: 1px solid var(--border-soft); border-radius: 10px; background-color: var(--bg);
        }
        .settings-status-label { color: var(--muted); font-size: 10px; }
        .settings-status-value { color: var(--text); font-size: 12px; font-weight: 600; white-space: nowrap; }
        .settings-section-label {
            display: flex; align-items: center; gap: 8px;
            padding: 4px 2px 0 2px; color: var(--text-2); font-size: 11px; font-weight: 600; letter-spacing: 0.4px;
        }
        .settings-section-mark { width: 16px; height: 2px; border-radius: 2px; background-color: var(--accent); flex-shrink: 0; }
        .settings-card { padding: 16px 18px 18px 18px; gap: 0; border-radius: 12px; background-color: var(--card); }
        .settings-card-head { display: flex; align-items: flex-start; gap: 10px; }
        .settings-card-icon {
            width: 28px; height: 28px; flex-shrink: 0; display: flex; align-items: center; justify-content: center;
            border-radius: 8px; background-color: var(--accent-soft); color: var(--accent);
        }
        .settings-card-headtext { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 3px; }
        .settings-title { color: var(--text); font-size: 13.5px; font-weight: 600; line-height: 18px; }
        .settings-desc { color: var(--muted); font-size: 11px; line-height: 17px; white-space: normal; }
        .settings-card-body { display: flex; flex-direction: column; gap: 2px; margin-top: 10px; }
        .settings-card .option-row {
            display: flex; flex-wrap: wrap; align-items: center; gap: 8px 10px;
            min-height: 34px; padding: 8px 0; border-top: 1px solid var(--border-soft);
        }
        .settings-card .option-row.plain { border-top: none; padding: 0; min-height: 0; }
        .settings-card .option-label { flex: 0 0 122px; color: var(--text-2); font-size: 11.5px; font-weight: 500; line-height: 16px; margin-right: 0; }
        .settings-card .option-row > .settings-desc { flex: 1; min-width: 160px; }
        .settings-card .chip {
            height: 28px; padding: 0 12px; border-radius: 8px; background-color: var(--card-2);
            border-color: var(--border-soft); color: var(--text-2); font-size: 11px;
        }
        .settings-card .chip:hover { background-color: var(--card-3); border-color: var(--border-strong); color: var(--text); }
        .settings-card .chip.is-active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); font-weight: 600; }
        .settings-card .btn.sm { height: 28px; border-radius: 8px; }
        .settings-split { display: grid; grid-template-columns: minmax(0, 1.35fr) minmax(0, 1fr); gap: 0 28px; align-items: start; }
        .settings-stack { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
        .settings-field-group { flex: 1; min-width: 0; display: flex; flex-wrap: wrap; align-items: center; gap: 8px 10px; }
        .settings-split .option-label { flex: 0 0 96px; }
        .settings-field-group .settings-text-input { flex: 1 1 120px; min-width: 100px; max-width: none; }
        .settings-text-input {
            height: 30px; flex: 1 1 120px; min-width: 100px; max-width: 230px; padding: 0 10px; border-radius: 8px;
            border-color: var(--border-soft); background-color: var(--card-2); font-size: 11.5px;
        }
        .settings-text-input:focus { border-color: var(--accent); background-color: var(--card); }
        .settings-slider { width: 160px; }
        .settings-slider-value { color: var(--text); font-size: 11.5px; font-weight: 600; min-width: 44px; text-align: right; white-space: nowrap; }
        .settings-note { color: var(--muted); font-size: 10.5px; line-height: 16px; white-space: normal; padding: 2px 0; }
        .settings-stats {
            display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 1px; margin-top: 4px;
            border: 1px solid var(--border-soft); border-radius: 10px; overflow: hidden; background-color: var(--border-soft);
        }
        .settings-stats .kv { min-height: 44px; align-items: center; gap: 12px; padding: 9px 12px; background-color: var(--card-2); }
        .settings-stats .kv-key { color: var(--muted); font-size: 10.5px; }
        .settings-stats .kv-val { color: var(--text); font-size: 11px; }
        .settings-card .theme-grid { grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; }
        .settings-card .theme-tile {
            min-height: 76px; padding: 8px; gap: 6px; border-radius: 10px; flex-direction: column; align-items: stretch;
            border-color: var(--border-soft); background-color: var(--card-2);
        }
        .settings-card .theme-tile:hover { border-color: var(--border-strong); background-color: var(--card-3); }
        .settings-card .theme-tile.is-active { border-color: var(--accent); background-color: var(--accent-soft); box-shadow: inset 0 0 0 1px var(--accent-border); }
        .settings-card .theme-swatch {
            width: 100%; height: 30px; border-radius: 7px; border: 1px solid var(--border-strong);
            box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.20);
        }
        .settings-card .theme-tile-text { flex: 1; min-width: 0; gap: 1px; }
        .settings-card .theme-tile-name { font-size: 11.5px; font-weight: 600; }
        .settings-card .theme-tile-sub { font-size: 9.5px; }
        .settings-card .about-list { color: var(--text-2); font-size: 11px; line-height: 19px; padding: 5px 0; border-top: 1px solid var(--border-soft); white-space: normal; }
        .rail-title { overflow: hidden; text-overflow: ellipsis; }
        .perf-style-switch { display: flex; align-items: center; gap: 4px; margin-left: 4px; flex-shrink: 0; }
        .perf-style-btn {
            height: 26px; padding: 0 10px; display: flex; align-items: center; justify-content: center;
            border: 1px solid var(--border-soft); border-radius: 999px; background-color: var(--card-2);
            color: var(--text-2); font-size: 11px; white-space: nowrap; cursor: pointer;
        }
        .perf-style-btn:hover { color: var(--text); border-color: var(--border-strong); }
        .perf-style-btn.is-active { color: var(--accent); background-color: var(--accent-soft); border-color: var(--accent-border); font-weight: 600; }
        .gpu-chart-picker { display: flex; align-items: center; gap: 6px; flex-shrink: 0; }
        .gpu-engine-toggle { min-width: 76px; justify-content: space-between; }
        .perf-device { position: relative; }
        .gpu-engine-menu {
            position: absolute; top: 58px; left: 22px; z-index: 40;
            display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 3px;
            width: 380px; max-width: calc(100% - 44px); padding: 7px;
            border: 1px solid var(--border-strong); border-radius: 9px; background-color: var(--card);
            box-shadow: 0 14px 34px rgba(0, 0, 0, 0.18);
        }
        .gpu-engine-menu-title { grid-column: 1 / -1; color: var(--muted); font-size: 10.5px; padding: 1px 5px 4px 5px; }
        .gpu-engine-option {
            display: flex; align-items: center; justify-content: space-between; gap: 8px;
            min-height: 27px; padding: 0 8px; border-radius: 6px; color: var(--text-2); font-size: 11.5px; cursor: pointer;
        }
        .gpu-engine-option:hover { background-color: var(--card-2); color: var(--text); }
        .gpu-engine-option.is-active { background-color: var(--accent-soft); color: var(--accent); font-weight: 600; }
        .gpu-engine-option-value { color: var(--muted); font-size: 10.5px; }
        .gpu-engine-option.is-active .gpu-engine-option-value { color: var(--accent); }
        .gpu-stats-grid {
            display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 13px 22px;
            margin-top: 16px; flex-shrink: 0;
        }
        .gpu-stat { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
        .gpu-stat-label { color: var(--muted); font-size: 11px; line-height: 15px; }
        .gpu-stat-value { color: var(--text); font-size: 18px; font-weight: 500; line-height: 25px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .classic-gpu-engine-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px 14px; margin-top: 8px; flex-shrink: 0; }
        .classic-engine-cell { min-width: 0; }
        .classic-engine-head { display: flex; align-items: baseline; justify-content: space-between; gap: 8px; color: var(--text); font-size: 12px; line-height: 17px; margin-bottom: 3px; }
        .classic-engine-value { color: var(--text-2); font-size: 11px; white-space: nowrap; }
        .classic-engine-chart { width: 100%; height: 118px; }
        .classic-memory-section { margin-top: 12px; flex-shrink: 0; }
        .classic-memory-chart { width: 100%; height: 104px; }
        /* ---- Windows Task Manager classic Performance page (square corners, bevels, flat minimal chrome) ---- */
        /* The original-style Performance view is a fixed light Windows Task Manager surface, even in dark app themes. */
        .app.perf-classic-app {
            --bg: #ffffff; --bg-elev: #ffffff; --card: #ffffff; --card-2: #f0f0f0; --card-3: #e5e5e5;
            --border: #b8c0c8; --border-soft: #d7dce1; --border-strong: #9aa5af;
            --text: #111111; --text-2: #333333; --muted: #555555;
            --accent: #0067c0; --accent-hover: #005a9e; --accent-ink: #ffffff;
            --accent-soft: #e5f0fb; --accent-border: #7fa8d0;
            --danger: #c42b1c; --success: #0f7b0f; --warn: #9d5d00;
            --row-hover: #f2f2f2; --row-selected: #e5e5e5; --group-bg: #f0f0f0;
            --shadow: none; --scrollbar-thumb: #c1c1c1; --scrollbar-track: #f0f0f0;
        }
        .app.perf-classic-app .titlebar { background-color: #ffffff; border-bottom: 1px solid #d0d0d0; }
        .perf-classic-app .search-wrap {
            height: 28px; border: 1px solid #b6bdc5; border-radius: 0; background-color: #ffffff;
            box-shadow: inset 0 1px 2px rgba(0, 0, 0, 0.06);
        }
        .perf-classic-app .search-kbd {
            border: 1px solid #c3c9cf; border-radius: 0; background: linear-gradient(#ffffff, #eceff2);
            box-shadow: inset 0 1px 0 #ffffff;
        }
        .perf-classic-app .main { background-color: #ffffff; }
        .perf-classic-app .nav { height: 36px; padding: 0 8px; gap: 2px; background: #ffffff; border-bottom: 1px solid #c6ccd2; }
        .perf-classic-app .nav-tabs { height: 36px; gap: 1px; }
        .perf-classic-app .nav-item {
            height: 32px; padding: 0 11px; border: 1px solid transparent; border-bottom: 2px solid transparent; border-radius: 0;
            background: transparent; color: #222222; font-size: 12.5px; font-weight: 400;
        }
        .perf-classic-app .nav-item:hover { background: #f2f2f2; border-color: transparent; border-bottom-color: #b8cfe6; color: #111111; }
        .perf-classic-app .nav-item.is-active {
            color: #111111; background: #ffffff; border-color: transparent; border-bottom: 2px solid #0067c0;
            box-shadow: none; font-weight: 600;
        }
        .perf-classic-app .nav-icon { border-radius: 0; }
        .perf-classic-app .perf-style-switch.is-classic { gap: 3px; }
        .perf-classic-app .perf-style-switch.is-classic .perf-style-btn {
            height: 26px; border-radius: 0; border: 1px solid #b5bcc4;
            background: linear-gradient(#ffffff, #eceff2); color: #333333;
            box-shadow: inset 0 1px 0 #ffffff;
        }
        .perf-classic-app .perf-style-switch.is-classic .perf-style-btn.is-active {
            background: linear-gradient(#e8f3ff, #cfe4fa); border-color: #7fa8d0; color: #12324d; font-weight: 600;
        }
        .perf-classic-app .footer { height: 30px; background: #f0f0f0; border-top: 1px solid #c8c8c8; color: #333333; font-size: 11px; }
        .perf-classic-app .footer .pill {
            border: 1px solid #b5bcc4; border-radius: 0; background: linear-gradient(#ffffff, #eceff2);
            box-shadow: inset 0 1px 0 #ffffff; color: #333333;
        }
        .perf-classic-app .footer-dot { border-radius: 0; }
        .perf-classic-app .footer-pause-btn { border-radius: 0; }
        .perf-classic {
            gap: 0; padding-bottom: 0; background-color: #ffffff;
            border: 1px solid #aeb6bf; box-shadow: inset 0 1px 0 #ffffff;
        }
        .perf-classic .perf-rail {
            width: 266px; padding: 2px 0 4px 0; gap: 0; border: none; border-right: 1px solid #c6ccd2; border-radius: 0;
            background-color: #ffffff; box-shadow: none;
        }
        .perf-classic .rail-section {
            padding: 5px 9px 4px 9px; color: #333333; font-size: 10px; font-weight: 600; letter-spacing: 0;
            background: linear-gradient(#f2f4f6, #e8ebef); border-top: 1px solid #c7cdd4; border-bottom: 1px solid #c7cdd4;
        }
        .perf-classic .rail-item {
            flex-direction: row-reverse; align-items: center; gap: 10px; min-height: 64px; padding: 7px 10px;
            border: none; border-bottom: 1px solid #e4e7ea; border-radius: 0; background-color: #ffffff;
            box-sizing: border-box;
        }
        .perf-classic .rail-item:hover { background-color: #f2f2f2; border-color: transparent; border-bottom-color: #d6dbe0; }
        .perf-classic .rail-item.is-active {
            background-color: #e5e5e5; border-color: transparent; border-bottom-color: #d0d0d0; box-shadow: none;
        }
        .perf-classic .rail-text { align-items: flex-start; gap: 0; }
        .perf-classic .rail-title { color: #111111; font-size: 12.5px; line-height: 16px; font-weight: 600; }
        .perf-classic .rail-sub { color: #444444; font-size: 10.5px; line-height: 14px; }
        .perf-classic .rail-meta { color: #333333; font-size: 10.5px; line-height: 14px; }
        .perf-classic .rail-thumb {
            width: 84px; height: 48px; border: 1px solid #6b9fd0; border-radius: 0; background-color: #fbfdff;
            box-shadow: inset 0 0 0 1px rgba(0, 0, 0, 0.03);
        }
        .perf-classic .rail-thumb.cpu, .perf-classic .rail-thumb.gpu { border-color: #6b9fd0; background-color: #fbfdff; }
        .perf-classic .rail-thumb.memory { border-color: #a170ad; background-color: #fdfbff; }
        .perf-classic .rail-thumb.disk { border-color: #6ca25f; background-color: #fbfefb; }
        .perf-classic .rail-thumb.net { border-color: #c79167; background-color: #fffdfb; }
        .perf-classic .rail-thumb-chart { background-color: transparent; }
        .perf-classic .perf-device {
            border: none; border-radius: 0; padding: 14px 22px 18px 22px;
            background: #ffffff; box-shadow: none;
        }
        .perf-classic .perf-title-row { margin-bottom: 10px; }
        .perf-classic .perf-device-title { color: #111111; font-size: 25px; font-weight: 400; }
        .perf-classic .perf-model { color: #333333; font-size: 12.5px; }
        .perf-classic .seg { padding: 1px; gap: 1px; border: 1px solid #aeb6bf; border-radius: 0; background: linear-gradient(#f4f5f6, #e9ebee); }
        .perf-classic .seg-btn { height: 22px; padding: 0 9px; border-radius: 0; color: #333333; font-size: 11px; }
        .perf-classic .seg-btn.is-active {
            color: #111111; background: #ffffff; border-color: #9aa4ae;
            box-shadow: inset 0 1px 0 #ffffff, 0 1px 1px rgba(0, 0, 0, 0.08); font-weight: 600;
        }
        .perf-classic .perf-chart-wrap {
            height: 230px; padding: 2px; border: 1px solid #6c97c4; border-radius: 0;
            background-color: #fbfdff; box-shadow: inset 0 1px 2px rgba(0, 0, 0, 0.05);
        }
        .perf-classic .perf-chart-wrap .chart-main { height: 100%; }
        .perf-classic .classic-main-chart { height: 226px; margin-bottom: 8px; }
        .perf-classic .classic-gpu-engine-grid { gap: 8px 12px; margin-top: 4px; }
        .perf-classic .classic-engine-head { margin-bottom: 2px; color: #1a1a1a; font-size: 12px; font-weight: 400; }
        .perf-classic .classic-engine-value { color: #333333; font-size: 11px; }
        .perf-classic .classic-engine-chart {
            height: 114px; border: 1px solid #6c97c4; border-radius: 0; background-color: #fbfdff;
            box-shadow: inset 0 1px 2px rgba(0, 0, 0, 0.05); box-sizing: border-box;
        }
        .perf-classic .classic-memory-section { margin-top: 10px; }
        .perf-classic .classic-memory-chart {
            height: 102px; border: 1px solid #6c97c4; border-radius: 0; background-color: #fbfdff;
            box-shadow: inset 0 1px 2px rgba(0, 0, 0, 0.05); box-sizing: border-box;
        }
        .perf-classic .gpu-stats-grid { gap: 12px 20px; margin-top: 14px; }
        .perf-classic .gpu-stat-label { color: #3c4650; font-size: 11px; }
        .perf-classic .gpu-stat-value { color: #111111; font-size: 19px; line-height: 25px; font-weight: 400; }
        .perf-classic .classic-gpu-stats {
            display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) minmax(190px, 1.05fr);
            gap: 8px 26px; margin-top: 14px; flex-shrink: 0;
        }
        .perf-classic .classic-gpu-stat-col { display: flex; flex-direction: column; gap: 8px; min-width: 0; }
        .perf-classic .classic-gpu-stat { display: flex; flex-direction: column; gap: 1px; min-width: 0; }
        .perf-classic .classic-gpu-stat .gpu-stat-label { color: #3c4650; font-size: 11px; line-height: 15px; }
        .perf-classic .classic-gpu-stat .gpu-stat-value { color: #111111; font-size: 20px; line-height: 27px; font-weight: 400; }
        .perf-classic .classic-gpu-specs { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
        .perf-classic .classic-gpu-spec-row { display: flex; align-items: baseline; gap: 6px; min-width: 0; font-size: 11px; line-height: 15px; }
        .perf-classic .classic-gpu-spec-label { color: #444444; flex-shrink: 0; }
        .perf-classic .classic-gpu-spec-value { color: #111111; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .perf-classic .core-box {
            height: 44px; border: 1px solid #7da2c6; border-radius: 0; background-color: #fbfdff;
            box-shadow: inset 0 1px 1px rgba(0, 0, 0, 0.03);
        }
        .perf-classic .core-tile { gap: 2px; }
        .perf-classic .cores-grid { gap: 5px; padding: 0 2px 2px 0; }
        .perf-classic .core-head { color: #333333; font-size: 10px; }
        .perf-classic .cores-viewport { max-height: 246px; }
        .perf-classic .perf-stat-label { color: #3c4650; }
        .perf-classic .perf-stat-value { color: #111111; font-weight: 400; }
        .perf-classic .perf-io { border-left: 1px solid #d3d8de; }
        .perf-classic .perf-io-title { color: #333333; font-weight: 600; }
        .perf-classic .list-head {
            border-radius: 0; color: #333333; border-bottom-color: #c3c9d0;
            background: linear-gradient(#f2f4f6, #e8ebef);
        }
        .perf-classic .list-row { border-bottom-color: #e2e5e9; color: #222222; }
        .perf-classic .card { border-radius: 0; }
        .perf-classic .perf-main > .card:not(.perf-device) {
            border: 1px solid #b8c4cf; border-radius: 0; background-color: #ffffff; box-shadow: none;
        }
        .perf-classic .card.settings-card { border: 1px solid #b8c4cf; padding: 12px 14px; gap: 8px; }
        .perf-classic .settings-title { color: #222222; font-size: 13px; font-weight: 600; }
        .perf-classic .settings-desc { color: #444444; font-size: 11px; line-height: 16px; }
        .perf-classic .meter-track {
            height: 10px; border: 1px solid #aeb6bf; border-radius: 0; background-color: #f0f0f0;
            box-shadow: inset 0 1px 1px rgba(0, 0, 0, 0.06);
        }
        .perf-classic .meter-used { height: 100%; border-radius: 0; background: linear-gradient(#a963a5, #8b4688); }
        .perf-classic .legend-dot { border-radius: 0; }
        .perf-classic .legend-dot.cpu, .perf-classic .legend-dot.gpu { background-color: #0067c0; }
        .perf-classic .legend-dot.memory { background-color: #9b4f96; }
        .perf-classic .legend-dot.disk { background-color: #2e9b3e; }
        .perf-classic .legend-dot.net { background-color: #c27230; }
        .perf-classic .legend-dot.send { background-color: #8f9ba6; }
        .perf-classic .gpu-engine-menu { border-radius: 0; }
        .perf-classic .gpu-engine-option { border-radius: 0; }
        .perf-classic .gpu-engine-option.is-active { background: linear-gradient(#e6f2ff, #cfe7fd); color: #12324d; }
        @media (max-width: 1150px) {
            .settings-columns { grid-template-columns: minmax(0, 1fr); }
        }
        """;
}
