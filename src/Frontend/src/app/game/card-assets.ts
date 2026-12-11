// SVG asset strings for playing-card rendering in the Pixi canvas.
// Each constant is a self-contained <svg> element (data-URL safe).

export const FILIGREE_SVG = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 46 46" width="46" height="46" fill="none" stroke="#9a6a14" stroke-width="1.1" stroke-linecap="round">
  <path d="M3 43 C 4 28, 10 16, 22 8 C 30 4, 38 4, 44 3"/>
  <path d="M3 43 C 6 32, 14 22, 26 16 C 32 14, 38 12, 42 10"/>
  <path d="M5 38 Q 12 30, 22 26 Q 30 24, 38 22"/>
  <path d="M3 43 q -1 -8 5 -10 q 5 -2 7 3 q 1 4 -3 5 q -3 1 -3 -2"/>
  <path d="M16 18 q -4 1 -5 5 q 5 0 7 -3 z" fill="#9a6a14" opacity="0.85"/>
  <path d="M24 12 q -3 1 -3 5 q 4 -1 5 -4 z" fill="#9a6a14" opacity="0.85"/>
  <path d="M34 10 q -3 0 -4 4 q 4 0 5 -3 z" fill="#9a6a14" opacity="0.7"/>
  <path d="M10 28 q -3 1 -3 5 q 3 -1 4 -4 z" fill="#9a6a14" opacity="0.7"/>
  <circle cx="22" cy="22" r="1.4" fill="#9a6a14"/>
  <circle cx="22" cy="22" r="0.5" fill="#7a1418"/>
  <circle cx="38" cy="14" r="1.1" fill="#9a6a14"/>
  <circle cx="14" cy="36" r="1.1" fill="#9a6a14"/>
  <path d="M44 3 q -2 1 -2 3 q 2 0 2 -3 z" fill="#9a6a14"/>
</svg>`;

// ── Chechak 7♣ stamp (halo ring + orbiting text + crown) ──────────────────────
export const CHECHAK_STAMP_SVG = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 96 96" width="96" height="96">
  <defs>
    <radialGradient id="chh" cx="50%" cy="50%" r="50%">
      <stop offset="0%"  stop-color="#f59e0b" stop-opacity="0.55"/>
      <stop offset="38%" stop-color="#f59e0b" stop-opacity="0.18"/>
      <stop offset="62%" stop-color="#f59e0b" stop-opacity="0"/>
    </radialGradient>
    <path id="crt" d="M48,48 m-34,0 a34,34 0 1,1 68,0 a34,34 0 1,1 -68,0"/>
    <filter id="cgl" x="-30%" y="-30%" width="160%" height="160%">
      <feGaussianBlur stdDeviation="2" result="b"/>
      <feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge>
    </filter>
  </defs>
  <circle cx="48" cy="48" r="48" fill="url(#chh)"/>
  <circle cx="48" cy="48" r="34" fill="none" stroke="#f59e0b" stroke-opacity="0.85" stroke-width="1.5"/>
  <circle cx="48" cy="48" r="31" fill="none" stroke="#f59e0b" stroke-opacity="0.5" stroke-width="0.5" stroke-dasharray="3,3"/>
  <text font-family="sans-serif" font-size="6.5" font-weight="600" fill="#f59e0b" fill-opacity="0.7">
    <textPath href="#crt" startOffset="0%">&#x427;&#x415;&#x427;&#x410;&#x41A; · &#x421;&#x412;&#x410;&#x420;&#x410; · &#x427;&#x415;&#x427;&#x410;&#x41A; · &#x421;&#x412;&#x410;&#x420;&#x410; ·</textPath>
  </text>
  <g transform="translate(17,31)" fill="#f59e0b" filter="url(#cgl)">
    <path d="M3 31 L 11 8 L 19 25 L 31 3 L 43 25 L 51 8 L 59 31 Z" stroke="#fbbf24" stroke-width="1.2" stroke-linejoin="round"/>
    <rect x="3" y="29" width="56" height="3" stroke="#fbbf24" stroke-width="0.5"/>
    <circle cx="11" cy="8"  r="2"   fill="#0d1117" stroke="#fbbf24" stroke-width="0.7"/>
    <circle cx="31" cy="3"  r="2.4" fill="#0d1117" stroke="#fbbf24" stroke-width="0.7"/>
    <circle cx="51" cy="8"  r="2"   fill="#0d1117" stroke="#fbbf24" stroke-width="0.7"/>
    <circle cx="11" cy="8"  r="0.6" fill="#7dd3fc"/>
    <circle cx="31" cy="3"  r="0.7" fill="#7dd3fc"/>
    <circle cx="51" cy="8"  r="0.6" fill="#7dd3fc"/>
    <circle cx="20" cy="30.5" r="0.9" fill="#fbbf24"/>
    <circle cx="31" cy="30.5" r="1.1" fill="#fbbf24"/>
    <circle cx="42" cy="30.5" r="0.9" fill="#fbbf24"/>
  </g>
</svg>`;

// ── King figure (viewBox 0 0 100 130) ─────────────────────────────────────────
export const KING_FIG_SVG = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 130" width="100" height="130">
  <ellipse cx="50" cy="80" rx="42" ry="48" fill="#f0dfb8" opacity="0.5"/>
  <g opacity="0.28" fill="none" stroke="#9a6a14" stroke-width="0.4">
    <path d="M50 32 Q 84 52 50 128 Q 16 52 50 32 Z"/>
    <path d="M50 42 Q 76 60 50 118 Q 24 60 50 42 Z"/>
  </g>
  <path d="M6 130 L 12 84 Q 50 64 88 84 L 94 130 Z" fill="#3a1d5e" stroke="#1f0e36" stroke-width="0.6"/>
  <path d="M12 84 Q 50 64 88 84" fill="none" stroke="#f59e0b" stroke-width="1.4"/>
  <g fill="#f59e0b" opacity="0.85">
    <path d="M18 98 q 1 -2 2 0 q -1 2 -2 0 z M 19 96 q 1 0 1 2 q -1 0 -1 -2 z"/>
    <path d="M24 110 q 1 -2 2 0 q -1 2 -2 0 z M 25 108 q 1 0 1 2 q -1 0 -1 -2 z"/>
    <path d="M16 122 q 1 -2 2 0 q -1 2 -2 0 z M 17 120 q 1 0 1 2 q -1 0 -1 -2 z"/>
    <path d="M80 98 q 1 -2 2 0 q -1 2 -2 0 z M 81 96 q 1 0 1 2 q -1 0 -1 -2 z"/>
    <path d="M74 110 q 1 -2 2 0 q -1 2 -2 0 z M 75 108 q 1 0 1 2 q -1 0 -1 -2 z"/>
    <path d="M82 122 q 1 -2 2 0 q -1 2 -2 0 z M 83 120 q 1 0 1 2 q -1 0 -1 -2 z"/>
  </g>
  <path d="M12 84 Q 50 76 88 84 L 86 92 Q 50 84 14 92 Z" fill="#f5efe3" stroke="#8a7a55" stroke-width="0.4"/>
  <g fill="#1a0f08">
    <path d="M22 87 q 0 1 1 1 q 0 -1 -1 -1 z M 22 89 l -1 1 M 23 89 l 1 1"/>
    <path d="M34 86 q 0 1 1 1 q 0 -1 -1 -1 z M 34 88 l -1 1 M 35 88 l 1 1"/>
    <path d="M46 85 q 0 1 1 1 q 0 -1 -1 -1 z M 46 87 l -1 1 M 47 87 l 1 1"/>
    <path d="M58 86 q 0 1 1 1 q 0 -1 -1 -1 z M 58 88 l -1 1 M 59 88 l 1 1"/>
    <path d="M70 87 q 0 1 1 1 q 0 -1 -1 -1 z M 70 89 l -1 1 M 71 89 l 1 1"/>
  </g>
  <path d="M28 102 Q 50 92 72 102 L 76 130 L 24 130 Z" fill="#7a1418" stroke="#3d0a0c" stroke-width="0.6"/>
  <g fill="none" stroke="#f59e0b" stroke-width="0.55" opacity="0.85">
    <path d="M28 110 Q 50 104 72 110"/>
    <path d="M28 118 Q 50 113 72 118"/>
    <path d="M28 126 Q 50 121 72 126"/>
  </g>
  <line x1="50" y1="100" x2="50" y2="130" stroke="#f59e0b" stroke-width="0.5"/>
  <path d="M34 96 Q 50 106 66 96" fill="none" stroke="#f59e0b" stroke-width="0.6"/>
  <g fill="#f59e0b" stroke="#8b6300" stroke-width="0.3">
    <circle cx="36" cy="98"  r="0.95"/>
    <circle cx="42" cy="101" r="0.95"/>
    <circle cx="50" cy="104" r="1.15"/>
    <circle cx="58" cy="101" r="0.95"/>
    <circle cx="64" cy="98"  r="0.95"/>
  </g>
  <path d="M50 105 L 56 112 L 50 119 L 44 112 Z" fill="#f59e0b" stroke="#7a1418" stroke-width="0.4"/>
  <circle cx="50" cy="112" r="1.6" fill="#7a1418" stroke="#fbbf24" stroke-width="0.3"/>
  <path d="M44 77 L 44 88 Q 50 92 56 88 L 56 77 Z" fill="#dbb787" stroke="#8a6840" stroke-width="0.4"/>
  <path d="M36 56 Q 35 41 50 39 Q 65 41 64 56 Q 65 67 61 74 Q 57 79 50 80 Q 43 79 39 74 Q 35 67 36 56 Z" fill="#e8c39a" stroke="#8a6840" stroke-width="0.6"/>
  <path d="M37 56 Q 39 54 40 56 Q 39 62 37 64 Z" fill="#b88860" opacity="0.35"/>
  <path d="M63 56 Q 61 54 60 56 Q 61 62 63 64 Z" fill="#b88860" opacity="0.35"/>
  <path d="M42 76 Q 50 79 58 76 Q 55 80 50 80 Q 45 80 42 76 Z" fill="#b88860" opacity="0.32"/>
  <path d="M42 47 Q 50 46 58 47" fill="none" stroke="#8a6840" stroke-width="0.3" opacity="0.55"/>
  <path d="M39 51 Q 43 49 48 51" fill="none" stroke="#2a1810" stroke-width="1.2" stroke-linecap="round"/>
  <path d="M52 51 Q 57 49 61 51" fill="none" stroke="#2a1810" stroke-width="1.2" stroke-linecap="round"/>
  <ellipse cx="44" cy="55" rx="1.7" ry="1.1" fill="#f8f1de"/>
  <circle cx="44" cy="55" r="0.9" fill="#1f4d2e"/>
  <circle cx="44" cy="55" r="0.5" fill="#1a0f08"/>
  <circle cx="44.4" cy="54.5" r="0.25" fill="#f8f1de"/>
  <ellipse cx="56" cy="55" rx="1.7" ry="1.1" fill="#f8f1de"/>
  <circle cx="56" cy="55" r="0.9" fill="#1f4d2e"/>
  <circle cx="56" cy="55" r="0.5" fill="#1a0f08"/>
  <circle cx="56.4" cy="54.5" r="0.25" fill="#f8f1de"/>
  <path d="M49.2 54 L 49 64 Q 50 65.5 51 64 L 50.8 54 Z" fill="#dbb787" opacity="0.55"/>
  <path d="M50 54 L 49 64 Q 50 65 51 64" fill="none" stroke="#8a6840" stroke-width="0.45" stroke-linecap="round"/>
  <path d="M48 64 Q 50 65.5 52 64" fill="none" stroke="#8a6840" stroke-width="0.4"/>
  <path d="M40 68 Q 47 71 50 68 Q 53 71 60 68 Q 57 66 52 68 Q 48 66 40 68 Z" fill="#2a1810" stroke="#1a0f08" stroke-width="0.35"/>
  <path d="M46 70 Q 50 71 54 70" fill="none" stroke="#5a0a0a" stroke-width="0.4"/>
  <path d="M38 64 Q 38 78 50 83 Q 62 78 62 64 Q 60 74 50 76 Q 40 74 38 64 Z" fill="#2a1810" stroke="#1a0f08" stroke-width="0.5"/>
  <g stroke="#1a0f08" stroke-width="0.3" opacity="0.7">
    <path d="M40 70 L 42 78"/><path d="M43 71 L 44 80"/>
    <path d="M46 72 L 46 82"/><path d="M50 72 L 50 83"/>
    <path d="M54 72 L 54 82"/><path d="M57 71 L 56 80"/>
    <path d="M60 70 L 58 78"/>
  </g>
  <rect x="28" y="37" width="44" height="6" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5"/>
  <g>
    <circle cx="34" cy="40" r="1"   fill="#7a1418" stroke="#fbbf24" stroke-width="0.3"/>
    <circle cx="42" cy="40" r="1.2" fill="#1f4d2e" stroke="#fbbf24" stroke-width="0.3"/>
    <circle cx="50" cy="40" r="1.4" fill="#7a1418" stroke="#fbbf24" stroke-width="0.4"/>
    <circle cx="50" cy="39.5" r="0.3" fill="#fbbf24"/>
    <circle cx="58" cy="40" r="1.2" fill="#1f4d2e" stroke="#fbbf24" stroke-width="0.3"/>
    <circle cx="66" cy="40" r="1"   fill="#7a1418" stroke="#fbbf24" stroke-width="0.3"/>
  </g>
  <g fill="#f5efe3" stroke="#8a7a55" stroke-width="0.2">
    <circle cx="30" cy="43.5" r="0.55"/><circle cx="35" cy="43.5" r="0.55"/>
    <circle cx="40" cy="43.5" r="0.55"/><circle cx="45" cy="43.5" r="0.55"/>
    <circle cx="50" cy="43.5" r="0.6" /><circle cx="55" cy="43.5" r="0.55"/>
    <circle cx="60" cy="43.5" r="0.55"/><circle cx="65" cy="43.5" r="0.55"/>
    <circle cx="70" cy="43.5" r="0.55"/>
  </g>
  <path d="M28 37 L 32 22 L 36 37 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5" stroke-linejoin="round"/>
  <path d="M36 37 L 40 28 L 44 37 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5" stroke-linejoin="round"/>
  <path d="M44 37 L 50 14 L 56 37 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5" stroke-linejoin="round"/>
  <path d="M56 37 L 60 28 L 64 37 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5" stroke-linejoin="round"/>
  <path d="M64 37 L 68 22 L 72 37 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5" stroke-linejoin="round"/>
  <g>
    <circle cx="32" cy="22" r="1.6" fill="#7a1418" stroke="#fbbf24" stroke-width="0.4"/>
    <circle cx="32" cy="21.5" r="0.4" fill="#fbbf24"/>
    <circle cx="50" cy="14" r="2"   fill="#1f4d2e" stroke="#fbbf24" stroke-width="0.5"/>
    <circle cx="50" cy="13.4" r="0.5" fill="#7dd3fc"/>
    <circle cx="68" cy="22" r="1.6" fill="#7a1418" stroke="#fbbf24" stroke-width="0.4"/>
    <circle cx="68" cy="21.5" r="0.4" fill="#fbbf24"/>
  </g>
  <path d="M49 11 L 51 11 L 51 13 L 53 13 L 53 15 L 51 15 L 51 17 L 49 17 L 49 15 L 47 15 L 47 13 L 49 13 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.3"/>
  <line x1="86" y1="120" x2="79" y2="68" stroke="#5a3a1a" stroke-width="2"/>
  <line x1="86" y1="120" x2="79" y2="68" stroke="#8b6300" stroke-width="0.5"/>
  <circle cx="78" cy="66" r="3.6" fill="#f59e0b" stroke="#8b6300" stroke-width="0.6"/>
  <path d="M75 63 L 81 63 M 78 60 L 78 72" stroke="#7a1418" stroke-width="0.5"/>
  <circle cx="78" cy="66" r="1.3" fill="#7a1418" stroke="#fbbf24" stroke-width="0.3"/>
  <path d="M77 60 L 79 60 L 79 62 L 77 62 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.2"/>
  <ellipse cx="84" cy="119" rx="3.2" ry="2.2" fill="#e8c39a" stroke="#8a6840" stroke-width="0.4"/>
</svg>`;

// ── Queen figure (viewBox 0 0 100 130) ────────────────────────────────────────
export const QUEEN_FIG_SVG = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 130" width="100" height="130">
  <ellipse cx="50" cy="80" rx="42" ry="48" fill="#f0dfb8" opacity="0.5"/>
  <g opacity="0.28" fill="none" stroke="#9a6a14" stroke-width="0.4">
    <path d="M50 32 Q 84 52 50 128 Q 16 52 50 32 Z"/>
    <path d="M50 42 Q 76 60 50 118 Q 24 60 50 42 Z"/>
  </g>
  <path d="M14 130 L 24 100 Q 50 96 76 100 L 86 130 Z" fill="#0f4d4d" stroke="#062a2a" stroke-width="0.6"/>
  <path d="M30 92 Q 50 88 70 92 L 72 102 Q 50 100 28 102 Z" fill="#7a1418" stroke="#3d0a0c" stroke-width="0.5"/>
  <line x1="50" y1="90" x2="50" y2="102" stroke="#f59e0b" stroke-width="0.4"/>
  <g stroke="#f59e0b" stroke-width="0.4" stroke-linecap="round">
    <path d="M44 92 L 56 92"/><path d="M44 96 L 56 96"/><path d="M44 100 L 56 100"/>
  </g>
  <g fill="none" stroke="#f59e0b" stroke-width="0.45" opacity="0.85">
    <path d="M22 108 Q 28 105 34 108 Q 40 111 46 108 Q 52 111 58 108 Q 64 105 70 108 Q 76 111 80 108"/>
    <path d="M20 118 Q 26 115 32 118 Q 38 121 44 118 Q 50 121 56 118 Q 62 115 68 118 Q 74 121 82 118"/>
    <path d="M18 128 Q 24 125 30 128 Q 36 131 42 128 Q 48 131 54 128 Q 60 125 66 128 Q 72 131 84 128"/>
  </g>
  <g fill="#f59e0b" opacity="0.8">
    <circle cx="28" cy="108" r="0.7"/><circle cx="46" cy="108" r="0.7"/><circle cx="64" cy="108" r="0.7"/>
    <circle cx="32" cy="118" r="0.6"/><circle cx="50" cy="118" r="0.6"/><circle cx="68" cy="118" r="0.6"/>
  </g>
  <g fill="#f5efe3" stroke="#8a7a55" stroke-width="0.2">
    <circle cx="38" cy="88" r="0.5"/><circle cx="42" cy="90" r="0.55"/>
    <circle cx="46" cy="92" r="0.55"/><circle cx="50" cy="93" r="0.6"/>
    <circle cx="54" cy="92" r="0.55"/><circle cx="58" cy="90" r="0.55"/>
    <circle cx="62" cy="88" r="0.5"/>
  </g>
  <path d="M50 93 L 52 97 L 50 101 L 48 97 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.3"/>
  <circle cx="50" cy="97" r="0.8" fill="#7a1418" stroke="#fbbf24" stroke-width="0.2"/>
  <path d="M46 76 L 46 86 Q 50 89 54 86 L 54 76 Z" fill="#e8c39a" stroke="#8a6840" stroke-width="0.4"/>
  <path d="M30 58 Q 25 36 38 26 Q 50 21 62 26 Q 75 36 70 58 Q 75 78 66 86 Q 50 80 34 86 Q 25 78 30 58 Z" fill="#3a2010" stroke="#1a0f08" stroke-width="0.5"/>
  <g fill="none" stroke="#1a0f08" stroke-width="0.4" opacity="0.55">
    <path d="M32 36 Q 28 50 32 70"/><path d="M38 30 Q 35 52 33 80"/>
    <path d="M44 26 Q 42 50 39 84"/><path d="M56 26 Q 58 50 61 84"/>
    <path d="M62 30 Q 65 52 67 80"/><path d="M68 36 Q 72 50 68 70"/>
  </g>
  <path d="M39 53 Q 38 40 50 38 Q 62 40 61 53 Q 62 66 58 72 Q 54 77 50 78 Q 46 77 42 72 Q 38 66 39 53 Z" fill="#e8c39a" stroke="#8a6840" stroke-width="0.55"/>
  <path d="M40 56 Q 42 54 43 57 Q 42 62 40 64 Z" fill="#b88860" opacity="0.3"/>
  <path d="M60 56 Q 58 54 57 57 Q 58 62 60 64 Z" fill="#b88860" opacity="0.3"/>
  <ellipse cx="42" cy="64" rx="2" ry="1.4" fill="#d68585" opacity="0.45"/>
  <ellipse cx="58" cy="64" rx="2" ry="1.4" fill="#d68585" opacity="0.45"/>
  <path d="M40 49 Q 44 47 47 50" fill="none" stroke="#2a1810" stroke-width="0.7" stroke-linecap="round"/>
  <path d="M53 50 Q 56 47 60 49" fill="none" stroke="#2a1810" stroke-width="0.7" stroke-linecap="round"/>
  <ellipse cx="44" cy="54" rx="1.5" ry="0.95" fill="#f8f1de"/>
  <circle cx="44" cy="54" r="0.85" fill="#3a5a2e"/>
  <circle cx="44" cy="54" r="0.45" fill="#1a0f08"/>
  <circle cx="44.4" cy="53.6" r="0.2" fill="#f8f1de"/>
  <path d="M42.5 53.2 Q 44 52.4 45.5 53.2" fill="none" stroke="#1a0f08" stroke-width="0.5" stroke-linecap="round"/>
  <ellipse cx="56" cy="54" rx="1.5" ry="0.95" fill="#f8f1de"/>
  <circle cx="56" cy="54" r="0.85" fill="#3a5a2e"/>
  <circle cx="56" cy="54" r="0.45" fill="#1a0f08"/>
  <circle cx="56.4" cy="53.6" r="0.2" fill="#f8f1de"/>
  <path d="M54.5 53.2 Q 56 52.4 57.5 53.2" fill="none" stroke="#1a0f08" stroke-width="0.5" stroke-linecap="round"/>
  <path d="M50 55 L 49.2 63 Q 50 64 50.8 63 Z" fill="#dbb787" opacity="0.6"/>
  <path d="M50 56 L 49 63 Q 50 64 51 63" fill="none" stroke="#8a6840" stroke-width="0.35" stroke-linecap="round"/>
  <path d="M45 67 Q 47 65.5 50 66.5 Q 53 65.5 55 67 Q 53 67.5 50 67 Q 47 67.5 45 67 Z" fill="#a8201f" stroke="#7a1418" stroke-width="0.3"/>
  <path d="M45 67 Q 50 70 55 67 Q 50 68.5 45 67 Z" fill="#7a1418" stroke="#5a0a0a" stroke-width="0.3"/>
  <path d="M46 75 Q 50 78 54 75 Q 52 78 50 78 Q 48 78 46 75 Z" fill="#b88860" opacity="0.28"/>
  <path d="M34 30 L 38 22 L 42 28 L 46 20 L 50 28 L 54 20 L 58 28 L 62 22 L 66 30 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5" stroke-linejoin="round"/>
  <rect x="34" y="29" width="32" height="2.5" fill="#f59e0b" stroke="#8b6300" stroke-width="0.3"/>
  <g>
    <circle cx="38" cy="22" r="1"   fill="#7a1418" stroke="#fbbf24" stroke-width="0.3"/>
    <circle cx="46" cy="20" r="1.2" fill="#1f4d2e" stroke="#fbbf24" stroke-width="0.3"/>
    <circle cx="50" cy="18" r="1.5" fill="#7a1418" stroke="#fbbf24" stroke-width="0.4"/>
    <circle cx="50" cy="17.5" r="0.35" fill="#fbbf24"/>
    <circle cx="54" cy="20" r="1.2" fill="#1f4d2e" stroke="#fbbf24" stroke-width="0.3"/>
    <circle cx="62" cy="22" r="1"   fill="#7a1418" stroke="#fbbf24" stroke-width="0.3"/>
  </g>
  <g fill="#f5efe3" stroke="#8a7a55" stroke-width="0.2">
    <circle cx="36" cy="32" r="0.5"/><circle cx="50" cy="32" r="0.6"/><circle cx="64" cy="32" r="0.5"/>
  </g>
  <g transform="translate(80 102)">
    <path d="M -0.6 -4 L 0.6 -4 L 0.6 6 L -0.6 6 Z" fill="#1a4d2e"/>
    <path d="M 0.6 -1 q 3 -2 4 2 q -2 1 -4 -2 z" fill="#1a4d2e"/>
    <path d="M -0.6 -2 q -3 -2 -4 2 q 2 1 4 -2 z" fill="#1a4d2e" opacity="0.85"/>
    <g transform="translate(0 -6)">
      <circle r="3.2" fill="#a8201f" stroke="#5a0a0a" stroke-width="0.3"/>
      <path d="M -2.4 -0.8 Q 0 -3 2.4 -0.8 Q 0 1.6 -2.4 -0.8 Z" fill="#7a1418" stroke="#5a0a0a" stroke-width="0.25"/>
      <circle r="1.2" fill="#7a1418"/>
      <path d="M -1.5 -1.5 Q 0 0 1.5 -1.5" fill="none" stroke="#fbbf24" stroke-width="0.25" opacity="0.55"/>
    </g>
  </g>
</svg>`;

// ── Jack figure (viewBox 0 0 100 130) ─────────────────────────────────────────
export const JACK_FIG_SVG = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 130" width="100" height="130">
  <ellipse cx="50" cy="80" rx="42" ry="48" fill="#f0dfb8" opacity="0.5"/>
  <g opacity="0.28" fill="none" stroke="#9a6a14" stroke-width="0.4">
    <path d="M50 32 Q 84 52 50 128 Q 16 52 50 32 Z"/>
  </g>
  <path d="M14 130 L 22 84 Q 50 74 78 84 L 86 130 Z" fill="#7a1418" stroke="#3d0a0c" stroke-width="0.6"/>
  <path d="M22 84 L 30 88 L 34 130 L 14 130 L 22 84 Z" fill="#1e3a8a" stroke="#0f1f4d" stroke-width="0.5"/>
  <path d="M78 84 L 70 88 L 66 130 L 86 130 L 78 84 Z" fill="#1a4d2e" stroke="#0f2f1c" stroke-width="0.5"/>
  <g fill="none" stroke="#f59e0b" stroke-width="0.55" stroke-linecap="round">
    <path d="M38 96 Q 50 92 62 96"/>
    <path d="M38 104 Q 50 100 62 104"/>
    <path d="M38 112 Q 50 108 62 112"/>
    <path d="M38 120 Q 50 116 62 120"/>
  </g>
  <g fill="#f59e0b" stroke="#8b6300" stroke-width="0.3">
    <circle cx="50" cy="96"  r="1"/><circle cx="50" cy="104" r="1"/>
    <circle cx="50" cy="112" r="1"/><circle cx="50" cy="120" r="1"/>
  </g>
  <path d="M30 84 Q 50 94 70 84 L 74 90 Q 50 100 26 90 Z" fill="#f5efe3" stroke="#8a7a55" stroke-width="0.4"/>
  <g stroke="#8a7a55" stroke-width="0.3" fill="none">
    <path d="M32 87 L 34 92"/><path d="M38 87 L 40 92"/>
    <path d="M44 87 L 46 92"/><path d="M50 87 L 52 92"/>
    <path d="M56 87 L 54 92"/><path d="M62 87 L 60 92"/>
    <path d="M68 87 L 66 92"/>
  </g>
  <path d="M45 76 L 45 84 Q 50 87 55 84 L 55 76 Z" fill="#e8c39a" stroke="#8a6840" stroke-width="0.4"/>
  <path d="M38 56 Q 33 62 35 76 Q 35 70 38 60" fill="#3a2010" stroke="#1a0f08" stroke-width="0.4"/>
  <path d="M62 56 Q 67 62 65 76 Q 65 70 62 60" fill="#3a2010" stroke="#1a0f08" stroke-width="0.4"/>
  <path d="M38 54 Q 37 42 50 40 Q 63 42 62 54 Q 63 66 60 72 Q 56 77 50 78 Q 44 77 40 72 Q 37 66 38 54 Z" fill="#e8c39a" stroke="#8a6840" stroke-width="0.55"/>
  <path d="M39 56 Q 41 54 42 57 Q 41 62 39 64 Z" fill="#b88860" opacity="0.32"/>
  <path d="M61 56 Q 59 54 58 57 Q 59 62 61 64 Z" fill="#b88860" opacity="0.32"/>
  <path d="M37 58 Q 34 60 36 64 Q 37 66 38 64" fill="#dbb787" stroke="#8a6840" stroke-width="0.35"/>
  <path d="M63 58 Q 66 60 64 64 Q 63 66 62 64" fill="#dbb787" stroke="#8a6840" stroke-width="0.35"/>
  <path d="M40 50 Q 44 48 47 50" fill="none" stroke="#2a1810" stroke-width="0.9" stroke-linecap="round"/>
  <path d="M53 50 Q 56 48 60 50" fill="none" stroke="#2a1810" stroke-width="0.9" stroke-linecap="round"/>
  <ellipse cx="44" cy="55" rx="1.6" ry="1" fill="#f8f1de"/>
  <circle cx="44" cy="55" r="0.85" fill="#4a3a1e"/>
  <circle cx="44" cy="55" r="0.45" fill="#1a0f08"/>
  <circle cx="44.4" cy="54.5" r="0.2" fill="#f8f1de"/>
  <ellipse cx="56" cy="55" rx="1.6" ry="1" fill="#f8f1de"/>
  <circle cx="56" cy="55" r="0.85" fill="#4a3a1e"/>
  <circle cx="56" cy="55" r="0.45" fill="#1a0f08"/>
  <circle cx="56.4" cy="54.5" r="0.2" fill="#f8f1de"/>
  <path d="M50 55 L 49 64 Q 50 65 51 64 Z" fill="none" stroke="#8a6840" stroke-width="0.4" stroke-linecap="round"/>
  <path d="M48 64 Q 50 65 52 64" fill="none" stroke="#8a6840" stroke-width="0.35"/>
  <path d="M44 68 Q 50 70 56 68" fill="none" stroke="#2a1810" stroke-width="0.9" stroke-linecap="round"/>
  <path d="M46 71 Q 50 73 54 71" fill="none" stroke="#5a0a0a" stroke-width="0.5" stroke-linecap="round"/>
  <path d="M48 73 Q 50 80 52 73 Q 50 76 48 73 Z" fill="#2a1810"/>
  <path d="M44 76 Q 50 78 56 76 Q 54 78 50 78 Q 46 78 44 76 Z" fill="#b88860" opacity="0.3"/>
  <path d="M22 43 Q 50 33 78 43 L 75 47 Q 50 40 25 47 Z" fill="#1a0f08" stroke="#000" stroke-width="0.4"/>
  <path d="M34 43 Q 36 24 50 22 Q 64 24 66 43 Z" fill="#1e3a8a" stroke="#0f1f4d" stroke-width="0.5"/>
  <path d="M34 42 Q 50 38 66 42" fill="none" stroke="#f59e0b" stroke-width="1.2"/>
  <g>
    <circle cx="50" cy="40" r="1.5" fill="#7a1418" stroke="#fbbf24" stroke-width="0.4"/>
    <circle cx="50" cy="39.5" r="0.4" fill="#fbbf24"/>
  </g>
  <path d="M58 28 Q 76 8 88 16 Q 80 22 70 30 Q 64 32 58 28 Z" fill="#a8201f" stroke="#5a0a0a" stroke-width="0.5"/>
  <g stroke="#fbbf24" stroke-width="0.25" fill="none" opacity="0.85">
    <path d="M62 26 Q 70 22 80 16"/><path d="M64 28 Q 72 24 82 18"/>
    <path d="M66 30 Q 74 26 84 20"/><path d="M68 32 Q 76 28 86 22"/>
  </g>
  <path d="M42 26 Q 24 8 14 14 Q 22 22 30 28 Q 36 30 42 26 Z" fill="#f59e0b" stroke="#8b6300" stroke-width="0.5"/>
  <g stroke="#8b6300" stroke-width="0.25" fill="none" opacity="0.7">
    <path d="M38 24 Q 30 20 20 14"/><path d="M36 26 Q 28 22 18 16"/>
    <path d="M34 28 Q 26 24 16 18"/>
  </g>
  <line x1="10" y1="122" x2="18" y2="64" stroke="#3a2010" stroke-width="1.8"/>
  <line x1="10" y1="122" x2="18" y2="64" stroke="#8b6300" stroke-width="0.5"/>
  <path d="M17 60 L 23 70 L 14 72 Z" fill="#94a3b8" stroke="#475569" stroke-width="0.5"/>
  <path d="M17 60 L 23 70" stroke="#cbd5e1" stroke-width="0.3"/>
  <path d="M18 64 L 26 62 L 23 70 Z" fill="#94a3b8" stroke="#475569" stroke-width="0.4"/>
  <path d="M18 64 L 26 62" stroke="#cbd5e1" stroke-width="0.3"/>
  <circle cx="18" cy="60" r="1.3" fill="#f59e0b" stroke="#8b6300" stroke-width="0.3"/>
</svg>`;
