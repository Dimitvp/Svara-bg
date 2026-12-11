// Post-processes the generated квартал scenes in src/assets/backgrounds (see
// .claude/history/2026-11-03-1128-living-backgrounds.md for where they come from).
// Run after re-copying freshly generated SVGs:  node scripts/patch-scenes.mjs
//
// 0. Cleanup: drops the generator's C2PA <metadata> blob and the "copy from here" comments, and
//    rewords `--scene-dim` in a comment (`--` is illegal inside XML comments, which breaks the
//    file as a standalone .svg).
// 1. Soft reduced-motion tier: `prefers-reduced-motion` only stops the jumpy motion (Чечак's
//    hopping, lamp/TV flicker, moth, shooting star); `.scene--full` opts out of it and
//    `.scene--static` still freezes everything.
// 2. Cats: roof cats that get up, walk and jump between blocks, plus one crossing the street.
// The script is idempotent: a scene that already has the cats is left alone.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const dir = fileURLToPath(new URL('../src/assets/backgrounds/', import.meta.url));
const INK = '#05060a';

// ── Motion tiers ──────────────────────────────────────────────────────────────────────────

function motionCss(p, mascotRestX) {
  const s = `.${p}-scene`;
  const jumpy = ['chk-x', 'chk-hop', 'chk-dust', 'chk-face', 'lf-steady1', 'lf-steady2', 'lf-steady3',
    'lf-dying', 'tv1', 'tv2', 'moth', 'shoot'].map(c => `${s}:not(.scene--full) .${p}-${c}`).join(',');
  return [
    `@media (prefers-reduced-motion:reduce){${jumpy}{animation:none!important}`
      + `${s}:not(.scene--full) .${p}-chk-x{transform:translateX(${mascotRestX}px)}`
      + `${s}:not(.scene--full) .${p}-chk-dust,${s}:not(.scene--full) .${p}-shoot{opacity:0}`
      + `${s}:not(.scene--full) .${p}-tv1,${s}:not(.scene--full) .${p}-tv2{opacity:.5}}`,
    `${s}.scene--static *{animation:none!important}${s}.scene--static .${p}-walker{display:none}`
      + `${s}.scene--static .${p}-chk-x{transform:translateX(${mascotRestX}px)}`,
  ].join('\n');
}

// ── Cats ──────────────────────────────────────────────────────────────────────────────────

// Walking cat facing right, feet on y=0, legs pivot at the hips (local origin of each leg group).
function walkingCat(p) {
  const leg = (x, alt) =>
    `<g transform="translate(${x} -6)"><path class="${p}-cleg${alt ? ` ${p}-cleg2` : ''}" d="M-.8 0H.8L.6 6H-.6Z" fill="${INK}"/></g>`;
  return `<path d="M-7 -8C-12 -9 -14 -14 -11 -18" stroke="${INK}" stroke-width="1.6" fill="none" stroke-linecap="round"/>`
    + leg(-5, false) + leg(-3, true) + leg(4, true) + leg(6, false)
    + `<ellipse cy="-8" rx="8" ry="3.4" fill="${INK}"/>`
    + `<circle cx="9" cy="-11" r="3" fill="${INK}"/>`
    + `<path d="M7 -13L7.5 -16.5L9.3 -13.6ZM9.6 -13.6L11.2 -16.5L11.6 -12.6Z" fill="${INK}"/>`;
}

// The generator's sitting cat (same shape as the one it already had on a roof), tail swishing.
function sittingCat(p) {
  return `<path d="M0 0C-1 -8 2 -12 6 -12L7 -16L9 -12L11 -16L12 -11C14 -8 14 -3 12 0Z" fill="${INK}"/>`
    + `<g transform="translate(1 -1)"><path class="${p}-tail" d="M0 0C-6 2 -9 -4 -8 -10" stroke="${INK}" stroke-width="1.8" fill="none" stroke-linecap="round"/></g>`;
}

// A cat on a looping route. `path` is [percent, x, y] stops; `sits` are [from%, to%] ranges where
// it sits instead of walking; `flips` are [from%, to%] ranges where it turns around.
function cat(p, name, { duration, delay, path, sits, flips = [], scale = 1, facingLeft = false, walker = false }) {
  const pct = n => `${n}%`;
  const at = path.map(([t, x, y]) => `${pct(t)}{transform:translate(${x}px,${y}px)}`).join('');
  const [, x0, y0] = path[0];
  // Opacity of the sitting pose: 1 inside a sit range, 0 outside; the walking pose is the inverse.
  const pose = (inside) => {
    const frames = ['0%{opacity:' + (sits.some(([a]) => a === 0) === inside ? 1 : 0) + '}'];
    for (const [a, b] of sits) {
      if (a > 0) frames.push(`${pct(a)}{opacity:${inside ? 0 : 1}}`, `${pct(a + 0.1)}{opacity:${inside ? 1 : 0}}`);
      if (b < 100) frames.push(`${pct(b)}{opacity:${inside ? 1 : 0}}`, `${pct(b + 0.1)}{opacity:${inside ? 0 : 1}}`);
    }
    frames.push(`100%{opacity:${sits.some(([, b]) => b === 100) === inside ? 1 : 0}}`);
    return frames.join('');
  };
  const face = ['0%{transform:scaleX(1)}', ...flips.flatMap(([a, b]) => [
    `${pct(a)}{transform:scaleX(1)}`, `${pct(a + 0.1)}{transform:scaleX(-1)}`,
    `${pct(b)}{transform:scaleX(-1)}`, `${pct(Math.min(b + 0.1, 100))}{transform:scaleX(1)}`]), '100%{transform:scaleX(1)}'].join('');
  const sitsAtStart = sits.some(([a]) => a === 0);
  const anim = k => `animation:${p}-${name}-${k} ${duration}s linear infinite;animation-delay:${delay}s`;
  const css = `.${p}-${name}{transform:translate(${x0}px,${y0}px);${anim('move')}}`
    + `@keyframes ${p}-${name}-move{${at}}`
    + `.${p}-${name}-face{${anim('face')}}@keyframes ${p}-${name}-face{${face}}`
    + `.${p}-${name}-sit{opacity:${sitsAtStart ? 1 : 0};${anim('sit')}}@keyframes ${p}-${name}-sit{${pose(true)}}`
    + `.${p}-${name}-walk{opacity:${sitsAtStart ? 0 : 1};${anim('walk')}}@keyframes ${p}-${name}-walk{${pose(false)}}`;
  const markup = `<g${walker ? ` class="${p}-walker"` : ''}><g class="${p}-${name}"><g transform="scale(${facingLeft ? -scale : scale} ${scale})"><g class="${p}-${name}-face">`
    + `<g class="${p}-${name}-walk">${walkingCat(p)}</g>`
    + `<g class="${p}-${name}-sit">${sittingCat(p)}</g>`
    + `</g></g></g></g>`;
  return { css, markup };
}

const legCss = p => `.${p}-cleg{animation:${p}-cleg .32s ease-in-out infinite alternate}.${p}-cleg2{animation-delay:-.32s}`
  + `@keyframes ${p}-cleg{from{transform:rotate(-24deg)}to{transform:rotate(24deg)}}`;

// Street cat: trots in from the right, stops to sit for a few seconds, trots off to the left.
const streetCat = (p, stopX) => cat(p, 'cat-street', {
  duration: 90, delay: -50, scale: 1.3, walker: true,
  path: [[0, 1700, 822], [70, 1700, 822], [78, stopX, 822], [82, stopX, 822], [90, -60, 822], [100, -60, 822]],
  sits: [[78, 82]],
  facingLeft: true,
});

const scenes = {
  lobby: {
    p: 'lob', mascotRestX: 970,
    // The generator's sitting cat on B2R's roof, replaced by cat-a below.
    removeCat: /<g transform="translate\(1160 363\)">.*?<\/g>\s*<\/g>/s,
    cats: [
      // B2R roof (y 363) → jumps down to B3R (y 423), sits, comes back up.
      ['afterMid', cat('lob', 'cat-a', {
        duration: 64, delay: 0,
        path: [[0, 1160, 363], [40, 1160, 363], [52, 1340, 363], [53.2, 1366, 348], [55, 1400, 423],
          [62, 1470, 423], [80, 1470, 423], [84, 1400, 423], [85.3, 1372, 348], [86.5, 1345, 363],
          [96, 1160, 363], [100, 1160, 363]],
        sits: [[0, 40], [62, 80], [96, 100]],
        flips: [[80, 99.8]],
      })],
      // B3L roof (y 392) → jumps up to B2 (y 327), walks along, sits, comes back down.
      ['afterMid', cat('lob', 'cat-b', {
        duration: 76, delay: -30,
        // Sits at x 400, against the sky: further right B4's dark wall swallows the silhouette.
        path: [[0, 150, 392], [35, 150, 392], [45, 238, 392], [45.8, 252, 312], [46.5, 272, 327],
          [53, 400, 327], [78, 400, 327], [84, 272, 327], [85, 252, 318], [86.5, 238, 392],
          [93, 150, 392], [100, 150, 392]],
        sits: [[0, 35], [53, 78], [93, 100]],
        flips: [[78, 99.8]],
      })],
      ['people', streetCat('lob', 820)],
    ],
    anchors: { afterMid: '<!-- ── B1 — FOREGROUND PANELKA', people: '<!-- ── MASCOT' },
  },
  table: {
    p: 'tbl', mascotRestX: 236,
    cats: [
      // Main block roof (y 75): sits, walks left along the parapet, sits, walks back.
      ['roof', cat('tbl', 'cat-a', {
        duration: 70, delay: -20,
        path: [[0, 1180, 75], [45, 1180, 75], [58, 900, 75], [80, 900, 75], [93, 1180, 75], [100, 1180, 75]],
        sits: [[0, 45], [58, 80], [93, 100]],
        flips: [[45, 58]],
      })],
      ['people', streetCat('tbl', 260)],
    ],
    anchors: { roof: '<!-- ── STREET', people: '<!-- ── MASCOT' },
  },
};

for (const [file, s] of Object.entries(scenes)) {
  const path = `${dir}${file}-scene.svg`;
  let svg = readFileSync(path, 'utf8');
  if (svg.includes(`${s.p}-cat-street`)) { console.log(`${file}: already patched`); continue; }

  svg = svg.replace(/<metadata>.*?<\/metadata>/s, '').replace(/ xmlns:c2pa="[^"]*"/, '')
    .replace(/^<!-- ═+ .*(copy from here|— end) ═+ -->(\r?\n)?/gm, '')
    .replace('(--scene-dim)', '(scene-dim custom property)');

  // Motion tiers: replace the generator's two "freeze everything" lines.
  svg = svg.replace(/^@media \(prefers-reduced-motion:reduce\)\{.*\}\}$\n^\..*-scene\.scene--static .*$/m, motionCss(s.p, s.mascotRestX));

  if (s.removeCat) svg = svg.replace(s.removeCat, '');
  const css = [legCss(s.p), ...s.cats.map(([, c]) => c.css)].join('\n');
  svg = svg.replace(/(\n<\/style>)/, `\n${css}$1`);
  for (const [anchor, c] of s.cats) svg = svg.replace(s.anchors[anchor], `${c.markup}\n${s.anchors[anchor]}`);

  writeFileSync(path, svg);
  console.log(`${file}: patched (${svg.length} bytes)`);
}
