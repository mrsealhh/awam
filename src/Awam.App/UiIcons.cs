using AwAUI.Icons.Lucide;
using AwAUI.Svg;

namespace Awam.App;

/// <summary>Application icon set: the curated Lucide subset shipped with AwAUI plus a few Lucide-style SVG glyphs.</summary>
public static class UiIcons
{
    static SvgDocument Stroke(string body) =>
        SvgDocument.Parse("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" + body + "</svg>");

    static SvgDocument Fill(string body) =>
        SvgDocument.Parse("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"currentColor\">" + body + "</svg>");

    public static SvgDocument Search => LucideIcons.Search;
    public static SvgDocument Refresh => LucideIcons.RefreshCw;
    public static SvgDocument Sun => LucideIcons.Sun;
    public static SvgDocument Moon => LucideIcons.Moon;
    public static SvgDocument Settings => LucideIcons.Settings;
    public static SvgDocument Minus => LucideIcons.Minus;
    public static SvgDocument Close => LucideIcons.X;
    public static SvgDocument ChevronDown => LucideIcons.ChevronDown;
    public static SvgDocument ChevronRight => LucideIcons.ChevronRight;
    public static SvgDocument ChevronUp => LucideIcons.ChevronUp;
    public static SvgDocument ArrowLeft { get; } = Stroke("<path d=\"M19 12H5M11 18l-6-6 6-6\"/>");
    public static SvgDocument Copy => LucideIcons.Copy;
    public static SvgDocument Folder => LucideIcons.Folder;
    public static SvgDocument Alert => LucideIcons.TriangleAlert;
    public static SvgDocument Info => LucideIcons.Info;
    public static SvgDocument Layout => LucideIcons.LayoutDashboard;
    public static SvgDocument Window => LucideIcons.PanelLeft;
    public static SvgDocument Check => LucideIcons.Check;
    public static SvgDocument Ellipsis => LucideIcons.Ellipsis;

    public static SvgDocument Star { get; } = Stroke("<path d=\"M12 3l2.72 5.51 6.08.88-4.4 4.29 1.04 6.06L12 17.08 6.56 19.94 7.6 13.88 3.2 9.59l6.08-.88L12 3z\"/>");
    public static SvgDocument StarFilled { get; } = Fill("<path d=\"M12 3l2.72 5.51 6.08.88-4.4 4.29 1.04 6.06L12 17.08 6.56 19.94 7.6 13.88 3.2 9.59l6.08-.88L12 3z\"/>");

    public static SvgDocument ArrowUpDown { get; } = Stroke("<path d=\"M8 4v16M4 8l4-4 4 4M16 20V4M12 16l4 4 4-4\"/>");
    public static SvgDocument Image { get; } = Stroke("<rect x=\"3\" y=\"4\" width=\"18\" height=\"16\" rx=\"2\"/><circle cx=\"8.5\" cy=\"9.5\" r=\"1.5\"/><path d=\"M21 15l-5-5L5 20\"/>");
    public static SvgDocument Layers { get; } = Stroke("<path d=\"M12 3l9 5-9 5-9-5 9-5zM3 13l9 5 9-5M3 18l9 5 9-5\"/>");
    public static SvgDocument Droplets { get; } = Stroke("<path d=\"M7 18a4 4 0 0 1-4-4c0-3 4-8 4-8s4 5 4 8a4 4 0 0 1-4 4zM17 22a4 4 0 0 1-4-4c0-3 4-8 4-8s4 5 4 8a4 4 0 0 1-4 4z\"/>");
    public static SvgDocument Cpu { get; } = Stroke("<rect x=\"6\" y=\"6\" width=\"12\" height=\"12\" rx=\"2\"/><rect x=\"9.5\" y=\"9.5\" width=\"5\" height=\"5\" rx=\"0.5\"/><path d=\"M9 2v3M15 2v3M9 19v3M15 19v3M2 9h3M2 15h3M19 9h3M19 15h3\"/>");
    public static SvgDocument Memory { get; } = Stroke("<rect x=\"3\" y=\"6\" width=\"18\" height=\"11\" rx=\"2\"/><path d=\"M7 17v3M12 17v3M17 17v3M7 10v3M11 10v3M15 10v3\"/>");
    public static SvgDocument HardDrive { get; } = Stroke("<rect x=\"3\" y=\"5\" width=\"18\" height=\"14\" rx=\"2\"/><path d=\"M7 15h.01M3 12h18\"/>");
    public static SvgDocument Wifi { get; } = Stroke("<path d=\"M2 8.5a16 16 0 0 1 20 0M5 12a11 11 0 0 1 14 0M8.5 15.5a6 6 0 0 1 7 0M12 19h.01\"/>");
    public static SvgDocument Sparkles { get; } = Stroke("<path d=\"M12 3l1.9 5.1L19 10l-5.1 1.9L12 17l-1.9-5.1L5 10l5.1-1.9L12 3zM19 16l.9 2.1L22 19l-2.1.9L19 22l-.9-2.1L16 19l2.1-.9L19 16z\"/>");

    public static SvgDocument Pause { get; } = Stroke("<path d=\"M9 5v14M15 5v14\"/>");
    public static SvgDocument Play { get; } = Fill("<path d=\"M7 4l13 8-13 8z\"/>");
    public static SvgDocument Leaf { get; } = Stroke("<path d=\"M20 4c-8 0-16 4-16 12 0 2 2 4 4 4 8 0 12-8 12-16zM4 20l8-8\"/>");
    public static SvgDocument Plugin { get; } = Stroke("<path d=\"M9 4h6v3.2a1.8 1.8 0 1 0 3.6 0H20v5.2a1.8 1.8 0 1 0 0 3.6V20h-5.4a1.8 1.8 0 1 0-3.6 0H4v-5.2a1.8 1.8 0 1 0 0-3.6V8.2h3.2V4z\"/>");
    public static SvgDocument Maximize { get; } = Stroke("<rect x=\"5\" y=\"5\" width=\"14\" height=\"14\" rx=\"1\"/>");
    public static SvgDocument Restore { get; } = Stroke("<rect x=\"5\" y=\"9\" width=\"10\" height=\"10\" rx=\"1\"/><path d=\"M9 5h10v10\"/>");
    public static SvgDocument Download { get; } = Stroke("<path d=\"M12 3v13M7 11l5 5 5-5M5 20h14\"/>");
    public static SvgDocument Pin { get; } = Stroke("<path d=\"M12 17v5M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V7a1 1 0 0 1 1-1 2 2 0 0 0 0-4H8a2 2 0 0 0 0 4 1 1 0 0 1 1 1z\"/>");
    public static SvgDocument Activity { get; } = Stroke("<path d=\"M3 12h4l3-8 4 16 3-8h4\"/>");
    public static SvgDocument Server { get; } = Stroke("<rect x=\"4\" y=\"4\" width=\"16\" height=\"6\" rx=\"1\"/><rect x=\"4\" y=\"14\" width=\"16\" height=\"6\" rx=\"1\"/><path d=\"M8 7h.01M8 17h.01\"/>");
    public static SvgDocument Power { get; } = Stroke("<path d=\"M12 3v9M6.3 6.8a8 8 0 1 0 11.4 0\"/>");
    public static SvgDocument Network { get; } = Stroke("<path d=\"M12 3v6M5 21v-6h14v6M12 9l-7 6M12 9l7 6\"/>");
    public static SvgDocument Clock { get; } = Stroke("<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3 2\"/>");
    public static SvgDocument AppWindow { get; } = Stroke("<rect x=\"4\" y=\"5\" width=\"16\" height=\"14\" rx=\"2\"/><path d=\"M4 9h16\"/>");
    public static SvgDocument Tree { get; } = Stroke("<path d=\"M6 4v16M18 8v4c0 2-2 3-4 3H6M18 8a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM6 20a2 2 0 1 0 0-4 2 2 0 0 0 0 4z\"/>");
    public static SvgDocument List { get; } = Stroke("<path d=\"M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01\"/>");
    public static SvgDocument Terminal { get; } = Stroke("<path d=\"M4 6l5 6-5 6M12 18h8\"/>");
    public static SvgDocument Globe { get; } = Stroke("<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18\"/>");
    public static SvgDocument Chat { get; } = Stroke("<path d=\"M4 5h16v11H9l-5 4z\"/>");
    public static SvgDocument Code { get; } = Stroke("<path d=\"M8 6l-5 6 5 6M16 6l5 6-5 6M14 4l-4 16\"/>");
    public static SvgDocument Palette { get; } = Stroke("<path d=\"M12 3a9 9 0 1 0 0 18c1.5 0 2-1 2-2 0-1.5 1-2 2.5-2H18a3 3 0 0 0 3-3c0-6-4-11-9-11z\"/><circle cx=\"7.5\" cy=\"11\" r=\"1\"/><circle cx=\"10.5\" cy=\"7.5\" r=\"1\"/><circle cx=\"15\" cy=\"8.5\" r=\"1\"/>");
    public static SvgDocument Note { get; } = Stroke("<path d=\"M5 4h14v16H5zM8 8h8M8 12h8M8 16h5\"/>");
    public static SvgDocument Monitor { get; } = Stroke("<rect x=\"3\" y=\"4\" width=\"18\" height=\"12\" rx=\"2\"/><path d=\"M8 20h8M12 16v4\"/>");
    public static SvgDocument Github { get; } = Stroke("<path d=\"M15 22v-4a4.8 4.8 0 0 0-1-3.5c3-.3 6-1.5 6-6.5a4.8 4.8 0 0 0-1.3-3.3 4.5 4.5 0 0 0-.1-3.3s-1.1-.3-3.5 1.3a12.3 12.3 0 0 0-6.2 0C6.4 2.7 5.3 3 5.3 3a4.5 4.5 0 0 0-.1 3.3A4.8 4.8 0 0 0 4 9.6c0 5 3 6.2 6 6.5a4.8 4.8 0 0 0-1 3.5V22\"/><path d=\"M9 21c-4.5 1.5-5-2-7-2\"/>");
}
