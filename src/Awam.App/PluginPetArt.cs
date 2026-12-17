using AwAUI.Svg;

namespace Awam.App;

/// <summary>Original vector art for the optional personal task mascot desktop pet (no external image assets).</summary>
public static class PluginPetArt
{
    public static SvgDocument Mascot { get; } = SvgDocument.Parse("""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
          <circle cx="64" cy="64" r="60" fill="#eaf3ff"/>
          <circle cx="64" cy="64" r="54" fill="#f6f9ff"/>
          <circle cx="28" cy="42" r="17" fill="#356b73"/>
          <circle cx="100" cy="42" r="17" fill="#356b73"/>
          <circle cx="22" cy="36" r="5" fill="#5fa3a7"/>
          <circle cx="106" cy="36" r="5" fill="#5fa3a7"/>
          <path d="M30 54 C32 24 96 24 98 54 L100 86 C100 107 84 114 64 114 C44 114 28 107 28 86 Z" fill="#3b7c82"/>
          <path d="M35 58 C38 36 90 36 93 58 C82 49 73 46 64 46 C55 46 46 49 35 58 Z" fill="#4b9298"/>
          <ellipse cx="64" cy="70" rx="31" ry="30" fill="#ffe4d2"/>
          <ellipse cx="42" cy="77" rx="5.5" ry="3.2" fill="#ffb6b6" opacity="0.8"/>
          <ellipse cx="86" cy="77" rx="5.5" ry="3.2" fill="#ffb6b6" opacity="0.8"/>
          <ellipse cx="52" cy="67" rx="4.6" ry="6.2" fill="#26353f"/>
          <ellipse cx="76" cy="67" rx="4.6" ry="6.2" fill="#26353f"/>
          <circle cx="53.6" cy="64.7" r="1.6" fill="#ffffff"/>
          <circle cx="77.6" cy="64.7" r="1.6" fill="#ffffff"/>
          <path d="M47 57 Q52 54 57 57" stroke="#2c5f66" stroke-width="2" stroke-linecap="round" fill="none"/>
          <path d="M71 57 Q76 54 81 57" stroke="#2c5f66" stroke-width="2" stroke-linecap="round" fill="none"/>
          <path d="M60 79 Q64 84 68 79" stroke="#9a4a4a" stroke-width="2.2" stroke-linecap="round" fill="none"/>
          <path d="M38 105 C43 91 85 91 90 105 L92 120 L36 120 Z" fill="#5b9ca3"/>
          <path d="M55 97 L64 108 L73 97 Z" fill="#ffffff"/>
          <path d="M58 106 L54 116 L64 111 L74 116 L70 106 L64 110 Z" fill="#ffd166"/>
          <circle cx="64" cy="109" r="3.2" fill="#ffb703"/>
          <path d="M91 32 l2.2 4.8 5.2.6 -3.9 3.6 1.1 5.1 -4.6-2.7 -4.6 2.7 1.1-5.1 -3.9-3.6 5.2-.6 Z" fill="#ffd166"/>
        </svg>
        """);
}
