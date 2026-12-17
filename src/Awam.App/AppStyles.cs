namespace Awam.App;

/// <summary>Global CSS for Awam (AwAUI task manager; an independent Argus replica validation project).</summary>
public static class AppStyles
{
    public const string Css = """
        @keyframes awam-enter {
            from { opacity: 0; }
            to { opacity: 1; }
        }
        .page-enter { animation: awam-enter 140ms ease-out; }
        .motion .nav-item, .motion .chip, .motion .icon-btn, .motion .stat-card {
            transition: background-color 125ms ease-out, color 125ms ease-out, border-color 125ms ease-out;
        }
        .nav-item:focus-visible, .chip:focus-visible, .icon-btn:focus-visible { border-color: var(--accent); background-color: var(--accent-soft); }
        .motion .icon-btn:active { transform: scale(0.95); }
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
            height: 40px; flex-shrink: 0; display: flex; align-items: stretch; gap: 1px; padding: 0 12px;
            background-color: var(--bg-elev); border-bottom: 1px solid var(--border);
        }
        .nav-item {
            height: 40px; padding: 0 12px; flex-shrink: 0;
            display: flex; align-items: center; gap: 6px;
            border: none; border-bottom: 2px solid transparent; border-radius: 0;
            background-color: transparent; color: var(--text-2); font-size: 12px; cursor: pointer;
        }
        .nav-item:hover { background-color: transparent; color: var(--text); }
        .nav-item.is-active { color: var(--accent); border-bottom-color: var(--accent); font-weight: 600; }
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

        .ctx-backdrop { position: fixed; left: 0; top: 0; right: 0; bottom: 0; z-index: 200; background-color: transparent; }
        .ctx-menu {
            position: fixed; display: flex; flex-direction: column; gap: 1px; padding: 6px;
            border: 1px solid var(--border-strong); border-radius: 14px; background-color: var(--card); box-shadow: var(--shadow);
        }
        .ctx-matrix { padding: 9px; gap: 8px; background-color: var(--card); }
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

        .nav { height: 46px; gap: 2px; padding: 0 12px 0 8px; align-items: center; background-color: var(--bg); border-bottom: none; }
        .nav-item { height: 46px; padding: 0 12px; font-size: 14px; color: var(--text-2); border-bottom: 3px solid transparent; }
        .nav-item:hover { color: var(--text); }
        .nav-item.is-active { color: var(--text); font-weight: 600; border-bottom-color: transparent; }
        .nav-tabs { position: relative; display: flex; flex-direction: row; align-items: center; gap: 2px; height: 46px; }
        .nav-indicator {
            position: absolute; left: 0; bottom: 0; width: 0; height: 3px; border-radius: 2px;
            background-color: var(--accent); pointer-events: none;
        }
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

        .perf-page { gap: 10px; padding-bottom: 10px; }
        .perf-rail { width: 262px; gap: 4px; padding: 0; border: none; background-color: transparent; }
        .rail-item { gap: 10px; padding: 9px 10px 9px 14px; border-radius: 9px; }
        .rail-item:hover { background-color: var(--row-hover); }
        .rail-item.is-active { background-color: var(--card); border-color: var(--border-soft); }
        .rail-title { font-size: 13.5px; font-weight: 500; line-height: 19px; }
        .rail-sub { font-size: 11.5px; line-height: 16px; }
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
        .perf-device-title { color: var(--text); font-size: 24px; font-weight: 500; white-space: nowrap; }
        .perf-model { color: var(--text-2); font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .perf-chart-wrap { height: 250px; padding: 0; }
        .perf-legend { padding: 0 0 8px 0; }
        .core-tile:hover .core-box { border-color: var(--accent); background-color: var(--accent-soft); }
        .cores-grid { gap: 8px; padding: 0 0 4px 0; }
        .core-tile { cursor: pointer; min-width: 0; height: auto; gap: 4px; padding: 0; border: none; background-color: transparent; }
        .core-head { font-size: 11.5px; }
        .core-box { height: 76px; border: 1px solid var(--border); border-radius: 3px; overflow: hidden; }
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
        .app-bg-fill { position: absolute; left: 0; top: 0; right: 0; bottom: 0; background-image: linear-gradient(140deg, var(--glass-bg-a), var(--glass-bg-b) 52%, var(--glass-bg-c)); }
        .app-bg-image { position: absolute; left: 0; top: 0; width: 100%; height: 100%; object-fit: cover; transform: scale(1.1); filter: blur(var(--glass-blur, 0px)); }
        .app-bg-dim { position: absolute; left: 0; top: 0; right: 0; bottom: 0; }
        .app-bg-blob { position: absolute; opacity: 0.42; filter: blur(var(--glass-blur, 0px)); }
        .app-bg-blob.blob-a { width: 620px; height: 620px; left: -140px; top: -180px; background-image: radial-gradient(circle, var(--glass-glow-a), transparent 68%); }
        .app-bg-blob.blob-b { width: 560px; height: 560px; right: -120px; top: -80px; background-image: radial-gradient(circle, var(--glass-glow-b), transparent 68%); }
        .app-bg-blob.blob-c { width: 720px; height: 720px; right: 8%; bottom: -340px; background-image: radial-gradient(circle, var(--glass-glow-c), transparent 68%); }
        .bg-style-mesh .app-bg-blob { opacity: 0.72; }
        .bg-style-solid .app-bg-fill { background-image: none; background-color: var(--glass-bg-a); }
        .bg-style-grid .app-bg-grid {
            position: absolute; left: 0; top: 0; right: 0; bottom: 0;
            background-image: linear-gradient(var(--glass-grid-line) 1px, transparent 1px), linear-gradient(90deg, var(--glass-grid-line) 1px, transparent 1px);
            background-size: 34px 34px;
        }
        .app.glass { background-color: transparent; }
        /* No backdrop-filter on animated page surfaces: it repaints the content behind cards every
           chart tick and causes constant flicker under software rendering (and wastes CPU/GPU). Frosted
           surfaces are static translucent layers over the softly blurred background instead. */
        .glass .card { border-color: var(--border); box-shadow: 0 10px 28px rgba(20, 28, 42, 0.10); }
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
        .glass .settings-card, .glass .side-section { background-color: transparent; }

        .app.glass-aurora, .app-scope.glass-aurora {
            --bg: rgba(13, 20, 34, 0.58); --bg-elev: rgba(16, 24, 40, 0.54);
            --card: var(--glass-card, rgba(22, 30, 46, 0.62)); --card-2: var(--glass-card-2, rgba(32, 42, 62, 0.68)); --card-3: var(--glass-card-3, rgba(48, 62, 86, 0.74));
            --border: rgba(150, 175, 215, 0.20); --border-soft: rgba(150, 175, 215, 0.11); --border-strong: rgba(160, 185, 225, 0.34);
            --text: #e8eef7; --text-2: #b4c1d4; --muted: #8796ad;
            --accent: #7db8f2; --accent-hover: #9bc9f7; --accent-ink: #0b1828;
            --accent-soft: rgba(125, 184, 242, 0.14); --accent-border: rgba(125, 184, 242, 0.36);
            --danger: #f28b8b; --success: #69d3aa; --warn: #e8b96a;
            --row-hover: rgba(150, 175, 215, 0.065); --row-selected: rgba(125, 184, 242, 0.14); --group-bg: rgba(150, 175, 215, 0.035);
            --shadow: 0 20px 56px rgba(2, 5, 14, 0.52); --scrollbar-thumb: rgba(180, 195, 220, 0.24); --scrollbar-track: rgba(255, 255, 255, 0.035);
            --glass-bg-a: #0d1422; --glass-bg-b: #131c30; --glass-bg-c: #161b30;
            --glass-glow-a: rgba(90, 140, 225, 0.34); --glass-glow-b: rgba(135, 110, 220, 0.28); --glass-glow-c: rgba(65, 175, 190, 0.22);
            --glass-grid-line: rgba(160, 180, 220, 0.07);
        }
        .app.glass-obsidian, .app-scope.glass-obsidian {
            --bg: rgba(18, 18, 17, 0.64); --bg-elev: rgba(24, 23, 21, 0.60);
            --card: var(--glass-card, rgba(28, 27, 25, 0.64)); --card-2: var(--glass-card-2, rgba(38, 36, 32, 0.70)); --card-3: var(--glass-card-3, rgba(50, 47, 41, 0.76));
            --border: rgba(230, 200, 160, 0.17); --border-soft: rgba(230, 200, 160, 0.09); --border-strong: rgba(230, 200, 160, 0.30);
            --text: #ece7df; --text-2: #c0b7a9; --muted: #938a7d;
            --accent: #d7a45b; --accent-hover: #e6b672; --accent-ink: #241a0b;
            --accent-soft: rgba(215, 164, 91, 0.14); --accent-border: rgba(215, 164, 91, 0.36);
            --danger: #f08a7e; --success: #74d1a4; --warn: #e6bd68;
            --row-hover: rgba(230, 200, 160, 0.055); --row-selected: rgba(215, 164, 91, 0.14); --group-bg: rgba(230, 200, 160, 0.03);
            --shadow: 0 20px 56px rgba(0, 0, 0, 0.58); --scrollbar-thumb: rgba(225, 205, 175, 0.22); --scrollbar-track: rgba(255, 255, 255, 0.03);
            --glass-bg-a: #111110; --glass-bg-b: #181614; --glass-bg-c: #1b1611;
            --glass-glow-a: rgba(215, 164, 91, 0.22); --glass-glow-b: rgba(180, 110, 65, 0.18); --glass-glow-c: rgba(115, 115, 165, 0.16);
            --glass-grid-line: rgba(230, 200, 160, 0.06);
        }
        .app.glass-ocean, .app-scope.glass-ocean {
            --bg: rgba(10, 27, 32, 0.58); --bg-elev: rgba(13, 35, 41, 0.54);
            --card: var(--glass-card, rgba(13, 38, 43, 0.62)); --card-2: var(--glass-card-2, rgba(19, 50, 56, 0.68)); --card-3: var(--glass-card-3, rgba(28, 66, 72, 0.74));
            --border: rgba(130, 205, 200, 0.18); --border-soft: rgba(130, 205, 200, 0.10); --border-strong: rgba(130, 205, 200, 0.32);
            --text: #e1f1f0; --text-2: #a8c9c8; --muted: #7b9f9f;
            --accent: #5ec7bb; --accent-hover: #82d9cf; --accent-ink: #061c1b;
            --accent-soft: rgba(94, 199, 187, 0.14); --accent-border: rgba(94, 199, 187, 0.36);
            --danger: #f28b8b; --success: #62d1a3; --warn: #e2b566;
            --row-hover: rgba(130, 205, 200, 0.055); --row-selected: rgba(94, 199, 187, 0.14); --group-bg: rgba(130, 205, 200, 0.03);
            --shadow: 0 20px 56px rgba(0, 12, 16, 0.55); --scrollbar-thumb: rgba(160, 215, 210, 0.22); --scrollbar-track: rgba(255, 255, 255, 0.03);
            --glass-bg-a: #0b1f24; --glass-bg-b: #0e292f; --glass-bg-c: #0c262f;
            --glass-glow-a: rgba(65, 185, 175, 0.28); --glass-glow-b: rgba(80, 155, 220, 0.22); --glass-glow-c: rgba(100, 195, 150, 0.16);
            --glass-grid-line: rgba(140, 215, 210, 0.07);
        }
        .app.glass-frost, .app-scope.glass-frost {
            --bg: rgba(240, 245, 251, 0.64); --bg-elev: rgba(246, 250, 254, 0.60);
            --card: var(--glass-card, rgba(255, 255, 255, 0.66)); --card-2: var(--glass-card-2, rgba(240, 245, 251, 0.72)); --card-3: var(--glass-card-3, rgba(229, 237, 247, 0.78));
            --border: rgba(60, 85, 120, 0.18); --border-soft: rgba(60, 85, 120, 0.10); --border-strong: rgba(50, 75, 110, 0.32);
            --text: #1a2638; --text-2: #41536b; --muted: #64758c;
            --accent: #2f72c4; --accent-hover: #245fa9; --accent-ink: #ffffff;
            --accent-soft: rgba(47, 114, 196, 0.10); --accent-border: rgba(47, 114, 196, 0.32);
            --danger: #c03946; --success: #227a5d; --warn: #9a6505;
            --row-hover: rgba(40, 60, 90, 0.045); --row-selected: rgba(47, 114, 196, 0.10); --group-bg: rgba(40, 60, 90, 0.03);
            --shadow: 0 18px 44px rgba(40, 60, 90, 0.12); --scrollbar-thumb: rgba(60, 90, 130, 0.22); --scrollbar-track: rgba(40, 75, 120, 0.05);
            --glass-bg-a: #e9eff7; --glass-bg-b: #f0f4fa; --glass-bg-c: #e7edf6;
            --glass-glow-a: rgba(255, 255, 255, 0.55); --glass-glow-b: rgba(150, 190, 235, 0.26); --glass-glow-c: rgba(170, 190, 235, 0.20);
            --glass-grid-line: rgba(40, 85, 140, 0.06);
        }
        .app.glass-rose, .app-scope.glass-rose {
            --bg: rgba(247, 239, 242, 0.64); --bg-elev: rgba(251, 245, 247, 0.60);
            --card: var(--glass-card, rgba(255, 252, 253, 0.66)); --card-2: var(--glass-card-2, rgba(247, 238, 242, 0.72)); --card-3: var(--glass-card-3, rgba(238, 227, 233, 0.78));
            --border: rgba(120, 75, 95, 0.16); --border-soft: rgba(120, 75, 95, 0.09); --border-strong: rgba(115, 70, 90, 0.30);
            --text: #2c2028; --text-2: #5b4652; --muted: #7d6875;
            --accent: #b04a78; --accent-hover: #963c66; --accent-ink: #ffffff;
            --accent-soft: rgba(176, 74, 120, 0.09); --accent-border: rgba(176, 74, 120, 0.30);
            --danger: #b83a4a; --success: #237a5a; --warn: #986205;
            --row-hover: rgba(100, 60, 75, 0.045); --row-selected: rgba(176, 74, 120, 0.09); --group-bg: rgba(100, 60, 75, 0.03);
            --shadow: 0 18px 44px rgba(90, 50, 70, 0.12); --scrollbar-thumb: rgba(120, 80, 100, 0.20); --scrollbar-track: rgba(100, 60, 75, 0.05);
            --glass-bg-a: #f2ebef; --glass-bg-b: #f4eef2; --glass-bg-c: #edf0f6;
            --glass-glow-a: rgba(255, 255, 255, 0.55); --glass-glow-b: rgba(225, 155, 180, 0.24); --glass-glow-c: rgba(160, 145, 215, 0.18);
            --glass-grid-line: rgba(140, 70, 100, 0.06);
        }
        .app.glass-mint, .app-scope.glass-mint {
            --bg: rgba(240, 247, 244, 0.64); --bg-elev: rgba(247, 252, 250, 0.60);
            --card: var(--glass-card, rgba(253, 255, 254, 0.66)); --card-2: var(--glass-card-2, rgba(238, 247, 244, 0.72)); --card-3: var(--glass-card-3, rgba(226, 240, 236, 0.78));
            --border: rgba(50, 100, 90, 0.16); --border-soft: rgba(50, 100, 90, 0.09); --border-strong: rgba(45, 95, 85, 0.30);
            --text: #1a2f2b; --text-2: #405c56; --muted: #647e78;
            --accent: #2c8776; --accent-hover: #237463; --accent-ink: #ffffff;
            --accent-soft: rgba(44, 135, 118, 0.10); --accent-border: rgba(44, 135, 118, 0.30);
            --danger: #c03946; --success: #227a5d; --warn: #9a6505;
            --row-hover: rgba(35, 85, 75, 0.045); --row-selected: rgba(44, 135, 118, 0.10); --group-bg: rgba(35, 85, 75, 0.03);
            --shadow: 0 18px 44px rgba(35, 80, 70, 0.12); --scrollbar-thumb: rgba(50, 105, 90, 0.20); --scrollbar-track: rgba(35, 85, 75, 0.05);
            --glass-bg-a: #e8f3ef; --glass-bg-b: #eff6f3; --glass-bg-c: #e7f0f4;
            --glass-glow-a: rgba(255, 255, 255, 0.55); --glass-glow-b: rgba(140, 215, 195, 0.24); --glass-glow-c: rgba(130, 185, 225, 0.18);
            --glass-grid-line: rgba(40, 110, 95, 0.06);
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
        .theme-swatch.glass-aurora { background-image: linear-gradient(135deg, #1d2a44, #7db8f2 58%, #42b6c4); }
        .theme-swatch.glass-frost { background-image: linear-gradient(135deg, #e9eff7, #ffffff 55%, #c4d5ea); }
        .theme-swatch.glass-obsidian { background-image: linear-gradient(135deg, #1c1b19, #d7a45b 70%, #6d5a3e); }
        .theme-swatch.glass-rose { background-image: linear-gradient(135deg, #f2ebef, #b04a78 60%, #c9a6b6); }
        .theme-swatch.glass-ocean { background-image: linear-gradient(135deg, #0b1f24, #5ec7bb 60%, #3d7d8a); }
        .theme-swatch.glass-mint { background-image: linear-gradient(135deg, #e8f3ef, #2c8776 60%, #a8d8c7); }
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
        """;
}
