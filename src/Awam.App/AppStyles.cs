namespace Awam.App;

/// <summary>Global CSS for Awam (AwAUI task manager; an independent Argus replica validation project).</summary>
public static class AppStyles
{
    public const string Css = """
        @keyframes awam-enter {
            from { opacity: 0; transform: translateY(4px); }
            to { opacity: 1; transform: translateY(0px); }
        }
        .page-enter { animation: awam-enter 155ms ease-out; }
        .motion .nav-item, .motion .chip, .motion .icon-btn, .motion .stat-card {
            transition: background-color 125ms ease-out, color 125ms ease-out, border-color 125ms ease-out;
        }
        .nav-item:focus-visible, .chip:focus-visible, .icon-btn:focus-visible { border-color: var(--accent); background-color: var(--accent-soft); }
        .motion .icon-btn:active { transform: scale(0.95); }
        .app, .app-scope {
            --bg: #202020;
            --bg-elev: #252525;
            --card: #282828;
            --card-2: #2d2d2d;
            --card-3: #333333;
            --border: rgba(255, 255, 255, 0.07);
            --border-soft: rgba(255, 255, 255, 0.045);
            --border-strong: rgba(255, 255, 255, 0.12);
            --text: #f1f2f6;
            --text-2: #a9adbb;
            --muted: #6f7384;
            --accent: #4cc2ff;
            --accent-hover: #6dccff;
            --accent-ink: #00213b;
            --accent-soft: rgba(76, 194, 255, 0.12);
            --accent-border: rgba(76, 194, 255, 0.34);
            --danger: #ff6a5c;
            --success: #4fd18b;
            --warn: #f4b446;
            --row-hover: rgba(255, 255, 255, 0.045);
            --row-selected: rgba(76, 194, 255, 0.15);
            --group-bg: rgba(255, 255, 255, 0.022);
            --shadow: 0 18px 54px rgba(0, 0, 0, 0.50);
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

        .app.theme-light, .app-scope.theme-light {
            --bg: #eef4f9;
            --bg-elev: #f9f9f9;
            --card: #f9f9f9;
            --card-2: #f0f0f0;
            --card-3: #e8e8e8;
            --border: rgba(0, 0, 0, 0.075);
            --border-soft: rgba(0, 0, 0, 0.045);
            --border-strong: rgba(0, 0, 0, 0.14);
            --text: #1b1c22;
            --text-2: #5b5f6d;
            --muted: #8e92a0;
            --accent: #0067c0;
            --accent-hover: #005ba8;
            --accent-ink: #ffffff;
            --accent-soft: rgba(0, 103, 192, 0.10);
            --accent-border: rgba(0, 103, 192, 0.34);
            --danger: #c42b1c;
            --success: #1f9d55;
            --warn: #c27a00;
            --row-hover: rgba(0, 0, 0, 0.04);
            --row-selected: rgba(0, 103, 192, 0.13);
            --group-bg: rgba(0, 0, 0, 0.02);
            --shadow: 0 18px 54px rgba(0, 0, 0, 0.16);
        }

        .app.window-inactive { --bg: #1c1c1c; }
        .app.theme-light.window-inactive { --bg: #f3f3f3; }

        .titlebar {
            height: 52px; flex-shrink: 0; display: flex; align-items: center; gap: 14px;
            padding: 0 10px 0 14px; background-color: var(--bg);
        }
        .title-drag { flex: 1; min-width: 0; height: 100%; display: flex; align-items: center; gap: 9px; }
        .title-logo {
            width: 26px; height: 26px; border-radius: 7px; flex-shrink: 0; overflow: hidden;
            display: flex; align-items: center; justify-content: center;
            background-color: transparent; color: var(--accent-ink);
        }
        .title-name { color: var(--text); font-size: 14px; font-weight: 600; white-space: nowrap; }
        .title-tagline { color: var(--muted); font-size: 10px; white-space: nowrap; }
        .title-right { flex: 1; min-width: 0; height: 100%; display: flex; align-items: center; justify-content: flex-end; gap: 2px; }
        .title-drag-fill { flex: 1; min-width: 12px; height: 100%; }
        .title-controls { display: flex; align-items: center; gap: 2px; flex-shrink: 0; }
        .title-btn {
            width: 34px; height: 34px; padding: 0; display: flex; align-items: center; justify-content: center;
            border: none; border-radius: 8px; background-color: transparent; color: var(--text-2); cursor: pointer;
        }
        .title-btn:hover { background-color: var(--card); color: var(--text); }
        .title-btn.is-active { background-color: var(--accent-soft); color: var(--accent); }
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

        .search-wrap {
            width: 480px; max-width: 42%; height: 36px; flex-shrink: 1; margin: 0;
            display: flex; align-items: center; gap: 8px; padding: 0 10px 0 12px;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card);
        }
        .search-wrap:focus-within { border-color: var(--accent); background-color: var(--accent-soft); }
        .search-icon { color: var(--accent); flex-shrink: 0; }
        .search-glyph { width: 14px; height: 14px; border-radius: 999px; border: 1.5px solid var(--muted); flex-shrink: 0; }
        .search-input {
            flex: 1; min-width: 0; height: 32px; padding: 0; border: none; outline: none;
            background-color: transparent; color: var(--text); font-size: 13px;
        }
        .search-clear {
            width: 24px; height: 24px; padding: 0; flex-shrink: 0; display: flex; align-items: center; justify-content: center;
            border: none; border-radius: 6px; background-color: transparent; color: var(--muted); cursor: pointer;
        }
        .search-clear:hover { background-color: var(--card-2); color: var(--text); }
        .search-kbd {
            height: 19px; padding: 0 5px; border: 1px solid var(--border); border-radius: 4px;
            display: flex; align-items: center; background-color: var(--card); color: var(--muted); font-size: 9.5px;
        }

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
        .btn.ghost.icon-btn:hover { background-color: var(--card-2); }
        .btn.icon-btn.update-available { color: var(--accent); border-color: var(--accent-border); background-color: var(--accent-soft); }
        .btn.icon-btn .aw-icon { flex-shrink: 0; }
        .btn.danger-solid { background-color: #d93838; border-color: #d93838; color: #ffffff; font-weight: 600; }
        .btn.danger-solid:hover { background-color: #e54848; border-color: #e54848; color: #ffffff; }
        .btn.ghost { border-color: transparent; background-color: transparent; }
        .btn.ghost:hover { border-color: transparent; background-color: var(--card-2); }
        .btn.active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); font-weight: 600; }
        .btn.sm { height: 25px; padding: 0 8px; font-size: 10.5px; border-radius: 6px; }
        .btn.disabled { color: var(--muted); cursor: default; }
        .btn.disabled:hover { background-color: var(--card); border-color: var(--border); color: var(--muted); }

        .nav {
            height: 44px; flex-shrink: 0; display: flex; align-items: center; gap: 2px; padding: 0 12px;
            background-color: var(--bg);
        }
        .nav-item {
            position: relative; height: 44px; padding: 0 13px; flex-shrink: 0;
            display: flex; align-items: center;
            border: none; border-radius: 0;
            background-color: transparent; color: var(--text-2); font-size: 13px; cursor: pointer;
        }
        .nav-item:hover { background-color: transparent; color: var(--text); }
        .nav-item.is-active { color: var(--accent); font-weight: 600; }
        .nav-underline {
            position: absolute; left: 50%; bottom: 5px; width: 24px; height: 3px; margin-left: -12px;
            border-radius: 999px; background-color: var(--accent);
        }
        .nav-spacer { flex: 1; }
        .nav-tools { display: flex; align-items: center; gap: 7px; flex-shrink: 0; }
        .tool-group {
            height: 34px; padding: 2px; display: flex; align-items: center; gap: 2px;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card);
        }
        .tool-btn {
            width: 30px; height: 28px; padding: 0; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center;
            border: 1px solid transparent; border-radius: 7px;
            background-color: transparent; color: var(--text-2); cursor: pointer;
        }
        .tool-btn:hover { background-color: var(--card-2); color: var(--text); }
        .tool-btn.is-active { background-color: var(--accent-soft); border-color: var(--accent-border); color: var(--accent); }
        .tool-btn.update-available { color: var(--accent); background-color: var(--accent-soft); border-color: var(--accent-border); }

        .main { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 9px; padding: 4px 12px 0 12px; overflow: hidden; }
        .overview {
            flex-shrink: 0; display: grid; grid-template-columns: 1fr 1fr 1fr 1fr 1fr;
            border: 1px solid var(--border); border-radius: 12px; background-color: var(--card); overflow: hidden;
        }
        .stat-card {
            position: relative; height: 136px; min-width: 0; display: flex; flex-direction: column;
            padding: 11px 14px 10px 15px; overflow: hidden;
            border: none; border-radius: 0; background-color: var(--card);
        }
        .stat-card.sep { border-left: 1px solid var(--border-soft); }
        .stat-top { width: 100%; display: flex; align-items: center; justify-content: space-between; gap: 8px; }
        .stat-body { flex: 1; min-height: 0; display: flex; align-items: stretch; gap: 6px; padding-top: 7px; }
        .stat-left { flex: 1; min-width: 0; display: flex; flex-direction: column; }
        .stat-head { display: flex; align-items: center; gap: 7px; color: var(--text-2); font-size: 12px; white-space: nowrap; }
        .dot { width: 8px; height: 8px; border-radius: 999px; flex-shrink: 0; }
        .dot.cpu { background-color: #0a8bbd; }
        .dot.memory { background-color: #6a52ec; }
        .dot.disk { background-color: #c27a00; }
        .dot.net { background-color: #1f9d55; }
        .dot.gpu { background-color: #d6336c; }
        .stat-value-row { display: flex; align-items: baseline; gap: 4px; height: 36px; }
        .stat-value { font-size: 30px; font-weight: 500; line-height: 36px; color: var(--text); white-space: nowrap; }
        .stat-unit { font-size: 12.5px; color: var(--text-2); white-space: nowrap; }
        .stat-sub { margin-top: 4px; font-size: 11px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .stat-card.clickable { cursor: pointer; }
        .stat-card.clickable:hover { background-color: var(--card-2); }
        .stat-chart { width: 54%; min-width: 0; height: 58px; flex-shrink: 0; align-self: flex-end; }
        .stat-scale { color: var(--muted); font-size: 10.5px; white-space: nowrap; flex-shrink: 0; }
        .sparkline { width: 100%; height: 58px; }
        .chart-main { width: 100%; height: 100%; }

        .page { flex: 1; min-height: 0; display: flex; gap: 9px; padding-bottom: 9px; }
        .card {
            min-width: 0; min-height: 0; display: flex; flex-direction: column;
            border: 1px solid var(--border); border-radius: 10px; background-color: var(--card);
        }
        .table-card { flex: 1; }
        .side-card { width: 324px; flex-shrink: 0; }
        .card-toolbar {
            height: 46px; flex-shrink: 0; display: flex; align-items: center; gap: 9px; padding: 0 12px 0 14px;
            border-bottom: 1px solid var(--border-soft);
        }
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
            position: absolute; right: -3px; top: 0; width: 6px; height: 34px;
            cursor: col-resize; z-index: 6; border-radius: 3px;
        }
        .th-resizer:hover { background-color: var(--accent); opacity: 0.55; }
        .th {
            height: 34px; padding: 0 5px; display: flex; align-items: center; justify-content: flex-end;
            border: none; background-color: transparent; color: var(--muted); font-size: 10.5px; font-weight: 600; cursor: pointer; white-space: nowrap;
        }
        .th.name { justify-content: flex-start; }
        .th:hover { background-color: transparent; color: var(--text); }
        .th.is-active { color: var(--accent); }
        .th-arrow { margin-left: 3px; flex-shrink: 0; }
        .tbody { flex: 1; min-height: 0; overflow-y: auto; overflow-x: hidden; display: flex; flex-direction: column; }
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
        .heat-1 { background-color: rgba(245, 165, 36, 0.08); }
        .heat-2 { background-color: rgba(245, 165, 36, 0.15); }
        .heat-3 { background-color: rgba(245, 165, 36, 0.28); }
        .heat-4 { background-color: rgba(245, 165, 36, 0.34); }
        .heat-m1 { background-color: rgba(155, 140, 255, 0.09); }
        .heat-m2 { background-color: rgba(155, 140, 255, 0.16); }
        .heat-m3 { background-color: rgba(155, 140, 255, 0.24); }
        .heat-m4 { background-color: rgba(155, 140, 255, 0.33); }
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

        .ctx-backdrop { position: fixed; left: 0; top: 0; right: 0; bottom: 0; z-index: 200; background-color: transparent; }
        .ctx-menu {
            position: fixed; display: flex; flex-direction: column; gap: 1px; padding: 6px;
            border: 1px solid var(--border-strong); border-radius: 10px; background-color: var(--card); box-shadow: var(--shadow);
        }
        .ctx-head { display: flex; flex-direction: column; gap: 2px; padding: 7px 9px 6px 9px; margin-bottom: 4px; border-bottom: 1px solid var(--border-soft); }
        .ctx-title { color: var(--text); font-size: 12px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-sub { color: var(--muted); font-size: 10px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-meta { color: var(--text-2); font-size: 10px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-section { padding: 4px 9px 2px 9px; color: var(--muted); font-size: 9.5px; font-weight: 600; }
        .ctx-item {
            min-height: 28px; padding: 0 8px; display: flex; align-items: center; gap: 8px;
            border-radius: 6px; cursor: pointer; color: var(--text-2); font-size: 11.5px;
        }
        .ctx-item:hover { background-color: var(--card-2); color: var(--text); }
        .ctx-item.danger { color: var(--danger); }
        .ctx-item.danger:hover { background-color: rgba(248, 113, 113, 0.10); color: var(--danger); }
        .ctx-item.disabled { color: var(--muted); cursor: default; }
        .ctx-item.disabled:hover { background-color: transparent; color: var(--muted); }
        .ctx-icon { width: 14px; height: 14px; flex-shrink: 0; display: flex; align-items: center; justify-content: center; color: inherit; }
        .ctx-label { flex: 1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .ctx-hint { color: var(--muted); font-size: 9.5px; }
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
        .rail-icon {
            width: 27px; height: 27px; border-radius: 7px; flex-shrink: 0;
            display: flex; align-items: center; justify-content: center; color: #ffffff; font-size: 10px; font-weight: 700;
        }
        .rail-text { flex: 1; min-width: 0; display: flex; flex-direction: column; }
        .rail-title { color: var(--text); font-size: 11.5px; font-weight: 600; line-height: 16px; white-space: nowrap; }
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
        """;
}
