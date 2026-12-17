using AwAUI.Svg;

namespace Awam.App;

/// <summary>
/// Original glossy blue "big fat fish" mascot art (chibi 3D-plush look with layered gradients, highlights and shadows)
/// rendered entirely as SVG; no external image assets. Left/right and happy variants support roaming and click reactions.
/// </summary>
public static class PluginPetArt
{
    public static SvgDocument MascotRight { get; } = Build(mirror: false, happy: false);
    public static SvgDocument MascotLeft { get; } = Build(mirror: true, happy: false);
    public static SvgDocument HappyRight { get; } = Build(mirror: false, happy: true);
    public static SvgDocument HappyLeft { get; } = Build(mirror: true, happy: true);

    static SvgDocument Build(bool mirror, bool happy)
    {
        string eyes = happy
            ? """
              <path d="M39 64 Q47 54 55 64" stroke="#0d2a5a" stroke-width="4" stroke-linecap="round" fill="none"/>
              <path d="M74 64 Q82 54 90 64" stroke="#0d2a5a" stroke-width="4" stroke-linecap="round" fill="none"/>
              """
            : """
              <ellipse cx="47" cy="62" rx="8.5" ry="9.5" fill="#ffffff"/>
              <ellipse cx="81" cy="62" rx="8.5" ry="9.5" fill="#ffffff"/>
              <ellipse cx="49" cy="63" rx="5.6" ry="6.8" fill="#0d2a5a"/>
              <ellipse cx="83" cy="63" rx="5.6" ry="6.8" fill="#0d2a5a"/>
              <circle cx="51" cy="60" r="2" fill="#ffffff"/>
              <circle cx="85" cy="60" r="2" fill="#ffffff"/>
              <circle cx="47" cy="66" r="0.9" fill="#9fd8ff"/>
              <circle cx="81" cy="66" r="0.9" fill="#9fd8ff"/>
              """;
        string mouth = happy
            ? """<path d="M58 75 Q66 84 74 75 Q67 78 66 78 Q63 78 58 75 Z" fill="#0f3a78"/>"""
            : """<path d="M60 75 Q66 80 72 75" stroke="#15457f" stroke-width="2.4" stroke-linecap="round" fill="none"/>""";
        string mirrored = mirror ? " transform=\"translate(128 0) scale(-1 1)\"" : "";
        string svg = $$"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
              <defs>
                <radialGradient id="fatfish-body" cx="34%" cy="26%" r="82%">
                  <stop offset="0%" stop-color="#b9e9ff"/>
                  <stop offset="32%" stop-color="#6fc0ff"/>
                  <stop offset="68%" stop-color="#3588f4"/>
                  <stop offset="100%" stop-color="#1c4fc8"/>
                </radialGradient>
                <linearGradient id="fatfish-belly" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stop-color="#f2fbff" stop-opacity="0.96"/>
                  <stop offset="100%" stop-color="#b9e0ff" stop-opacity="0.88"/>
                </linearGradient>
                <linearGradient id="fatfish-tail" x1="0" y1="0" x2="1" y2="1">
                  <stop offset="0%" stop-color="#63b8ff"/>
                  <stop offset="100%" stop-color="#2466df"/>
                </linearGradient>
                <linearGradient id="fatfish-fin" x1="0" y1="0" x2="1" y2="1">
                  <stop offset="0%" stop-color="#9ed9ff"/>
                  <stop offset="100%" stop-color="#2a70e8"/>
                </linearGradient>
                <linearGradient id="fatfish-dorsal" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stop-color="#8fd2ff"/>
                  <stop offset="100%" stop-color="#2d78ef"/>
                </linearGradient>
              </defs>
              <g{{mirrored}}>
                <ellipse cx="64" cy="113" rx="35" ry="6" fill="#0b1c33" opacity="0.16"/>
                <path d="M95 67 C106 49 119 40 123 42 C119 55 116 62 112 68 C116 74 119 81 123 94 C119 96 105 87 95 71 Z" fill="url(#fatfish-tail)"/>
                <path d="M50 34 C56 17 75 16 81 34 Z" fill="url(#fatfish-dorsal)" opacity="0.96"/>
                <ellipse cx="60" cy="69" rx="46" ry="36" fill="url(#fatfish-body)"/>
                <!-- soft 3D rim shadow and top gloss -->
                <path d="M20 82 C31 101 88 106 103 77 C98 104 59 111 38 104 C28 100 22 92 20 82 Z" fill="#123d9e" opacity="0.26"/>
                <ellipse cx="41" cy="45" rx="17" ry="8" transform="rotate(-18 41 45)" fill="#ffffff" opacity="0.34"/>
                <ellipse cx="31" cy="53" rx="4" ry="3" fill="#ffffff" opacity="0.32"/>
                <!-- white whale/fish belly -->
                <path d="M21 80 C34 98 84 102 100 76 C95 99 75 108 59 108 C41 108 27 99 21 80 Z" fill="url(#fatfish-belly)" opacity="0.82"/>
                <!-- side fin -->
                <ellipse cx="44" cy="88" rx="15" ry="7.5" transform="rotate(-18 44 88)" fill="url(#fatfish-fin)" opacity="0.92"/>
                <path d="M33 88 Q44 85 54 89" stroke="#d6f0ff" stroke-width="1.5" stroke-linecap="round" fill="none" opacity="0.55"/>
                <!-- cheeks -->
                <ellipse cx="35" cy="76" rx="6" ry="3.2" fill="#ff9fc0" opacity="0.62"/>
                <ellipse cx="92" cy="76" rx="6" ry="3.2" fill="#ff9fc0" opacity="0.62"/>
                {{eyes}}
                {{mouth}}
                <!-- little water spout / bubbles -->
                <circle cx="103" cy="30" r="4.2" fill="#bfe7ff" opacity="0.85"/>
                <circle cx="110" cy="21" r="2.6" fill="#d8f2ff" opacity="0.8"/>
                <circle cx="98" cy="21" r="1.8" fill="#d8f2ff" opacity="0.7"/>
                <path d="M105 22 Q106 17 110 14" stroke="#bfe7ff" stroke-width="2.2" stroke-linecap="round" fill="none" opacity="0.8"/>
                <path d="M108 38 l1.7 3.7 4 .5 -3 2.7 .8 4 -3.5-2 -3.5 2 .8-4 -3-2.7 4-.5 Z" fill="#ffe083" opacity="0.95"/>
              </g>
            </svg>
            """;
        return SvgDocument.Parse(svg);
    }
}
