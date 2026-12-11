import { LeafColour, Season, leafColour } from './season';
import { insertBeforeSection, seededRandom, svgElement } from './svg-element';
import { SNOW } from './scene-snow';

const SCENE_WIDTH = 1600;

/** Where a tree grows in a scene (scene coordinates, 1600 × 900), and the seed that shapes it. */
export interface TreeSpot { x: number; baseY: number; height: number; width: number; seed: number; }

/**
 * Two street trees per scene, between the lamps on the back edge of the pavement, so the people
 * and Чечак pass in front of them. At the table they stand outside the corner lamps, clear of the felt.
 * On a 16:9 screen or wider both show; a phone held upright sees only the middle of the scene.
 */
export const TREE_SPOTS: Record<string, TreeSpot[]> = {
  lobby: [
    { x: 352,  baseY: 806, height: 270, width: 230, seed: 11 },
    { x: 1268, baseY: 806, height: 290, width: 250, seed: 29 },
  ],
  table: [
    { x: 110,  baseY: 806, height: 240, width: 200, seed: 47 },
    { x: 1490, baseY: 806, height: 250, width: 210, seed: 83 },
  ],
};

/** Night tones: the trees stand in the dark between the lamps. */
const LEAF_FILL: Record<LeafColour, string> = {
  fresh: '#6d8c3c', green: '#3d5c2c', yellow: '#b08c2c', orange: '#ad5f28', red: '#8a3424', brown: '#5c4029',
};
/** A warm grey-brown, so the trunk reads against the dark blocks behind it. */
const BARK = '#352e28';
const MAX_DEPTH = 5;
const LEAVES_PER_TIP = 10;
/** Street level, where blown leaves skitter along in front of the people. */
const STREET_Y: [number, number] = [812, 834];
const MAX_FLYING_LEAVES = 24;

interface LeafSlot { x: number; y: number; angle: number; keep: number; colour: number; shade: number; }

export interface TreesOptions {
  /** The crowns sway and leaves fly; false for a still scene. */
  moving: boolean;
  /** A gust sends a handful of leaves down the street; `pan` is where it starts, -1 … 1. */
  onGust?: (pan: number) => void;
}

/**
 * Street trees for a квартал scene, dressed for the season: full and green in summer, turning and
 * half bare in autumn with leaves blowing down the street, bare in winter with snow on the limbs.
 */
export class SceneTrees {
  private readonly layer: SVGGElement;
  private readonly leaves: SVGGElement;
  private readonly slots: LeafSlot[] = [];
  private readonly animations: Animation[] = [];
  private readonly timers: ReturnType<typeof setTimeout>[] = [];
  /** Pauses a tree's sway while it is off screen (a phone held upright sees neither tree). */
  private readonly visibility: IntersectionObserver | null;
  private readonly sways = new Map<Element, Animation>();
  private flying = 0;

  constructor(svg: SVGSVGElement, spots: TreeSpot[], private readonly season: Season, options: TreesOptions) {
    this.layer = svgElement('g', { class: 'scene-trees', 'pointer-events': 'none' });
    this.leaves = svgElement('g', { class: 'scene-leaves', 'pointer-events': 'none' });
    this.visibility = options.moving && typeof IntersectionObserver !== 'undefined'
      ? new IntersectionObserver(entries => entries.forEach(entry => {
        const sway = this.sways.get(entry.target);
        if (entry.isIntersecting) sway?.play();
        else sway?.pause();
      }))
      : null;
    for (const spot of spots) this.layer.appendChild(this.tree(spot, options.moving));

    // Trees in front of the buildings, behind the people; flying leaves in front of the people.
    insertBeforeSection(svg, 'PEOPLE', this.layer);
    insertBeforeSection(svg, 'LAMPS', this.leaves);

    if (options.moving && season.shedding > 0) {
      if (season.foliage > 0.02 && this.slots.length) this.every(1300 / season.shedding, () => this.dropLeaf());
      if (season.shedding > 0.3) this.every(18_000, () => this.gust(options.onGust), 0.6);
    }
  }

  remove(): void {
    this.visibility?.disconnect();
    this.timers.forEach(clearTimeout);
    this.animations.forEach(animation => animation.cancel());
    this.layer.remove();
    this.leaves.remove();
  }

  // ── The trees ───────────────────────────────────────────────────────────────

  private tree(spot: TreeSpot, moving: boolean): SVGGElement {
    const random = seededRandom(spot.seed);
    // Grown from (0, 0) upwards in its own units, then fitted to the spot's height and width.
    const limbs: { depth: number; points: number[] }[] = [];
    const tips: [number, number][] = [];

    const grow = (x: number, y: number, angle: number, length: number, depth: number) => {
      const bend = (random() - 0.5) * 0.25;
      const ex = x + Math.sin(angle) * length, ey = y - Math.cos(angle) * length;
      const cx = (x + ex) / 2 + Math.cos(angle) * length * bend, cy = (y + ey) / 2 + Math.sin(angle) * length * bend;
      limbs.push({ depth, points: [x, y, cx, cy, ex, ey] });
      if (depth === MAX_DEPTH) {
        tips.push([ex, ey]);
        return;
      }
      const children = depth === 0 ? 3 : random() < 0.4 ? 3 : 2;
      for (let i = 0; i < children; i++) {
        const spread = depth === 0 ? 0.55 : 0.42;
        const side = (i / (children - 1) - 0.5) * 2;
        // Outer limbs lean out and stay longer: a broad, rounded crown like a beech or an oak.
        const childAngle = angle * 0.55 + side * spread + (random() - 0.5) * 0.35;
        grow(ex, ey, childAngle, length * (0.66 + random() * 0.14) * (1 + Math.abs(side) * 0.12), depth + 1);
      }
    };
    grow(0, 0, (random() - 0.5) * 0.06, 100, 0);

    const top = Math.min(...tips.map(([, y]) => y));
    const reach = Math.max(...tips.map(([x]) => Math.abs(x)));
    const fit = { x: spot.width / 2 / reach, y: spot.height / -top };
    const at = (x: number, y: number): [number, number] => [spot.x + x * fit.x, spot.baseY + y * fit.y];

    const branches: string[][] = Array.from({ length: MAX_DEPTH + 1 }, () => []);
    for (const { depth, points } of limbs) {
      const [x, y] = at(points[0], points[1]), [cx, cy] = at(points[2], points[3]), [ex, ey] = at(points[4], points[5]);
      branches[depth].push(`M${x.toFixed(1)} ${y.toFixed(1)}Q${cx.toFixed(1)} ${cy.toFixed(1)} ${ex.toFixed(1)} ${ey.toFixed(1)}`);
    }
    const widths = [spot.height * 0.045, spot.height * 0.026, spot.height * 0.015, 2.2, 1.4, 0.9];
    const wood = branches.map((paths, depth) => svgElement('path', {
      d: paths.join(''), stroke: BARK, 'stroke-width': widths[depth].toFixed(1), fill: 'none', 'stroke-linecap': 'round',
    }));
    if (this.season.snowCover > 0) wood.push(this.snowOnLimbs(limbs, at, widths));

    // Leaves at the twig tips, and fewer along the inner limbs, so the crown is full and round.
    const anchors = [
      ...tips.map(tip => ({ tip, leaves: LEAVES_PER_TIP, spread: 22 })),
      ...limbs.filter(limb => limb.depth === 3 || limb.depth === 4)
        .map(limb => ({ tip: [limb.points[4], limb.points[5]] as [number, number], leaves: limb.depth === 4 ? 6 : 4, spread: 30 })),
    ];
    // All the leaves of one colour and shade in one path: a full crown is over a thousand leaves,
    // and the browser repaints every one of them on each frame of the sway.
    const crown = new Map<string, string[]>();
    for (const { tip, leaves, spread } of anchors) {
      const [tx, ty] = at(tip[0], tip[1]);
      for (let i = 0; i < leaves; i++) {
        const slot: LeafSlot = {
          x: tx + (random() - 0.5) * spread, y: ty + (random() - 0.5) * spread * 0.75, angle: random() * 180,
          keep: random(), colour: random(), shade: 0.7 + random() * 0.3,
        };
        if (slot.keep >= this.season.foliage) continue;
        this.slots.push(slot);
        const key = `${LEAF_FILL[leafColour(this.season.palette, slot.colour)]} ${(Math.round(slot.shade * 10) / 10).toFixed(1)}`;
        let shapes = crown.get(key);
        if (!shapes) crown.set(key, shapes = []);
        shapes.push(leafShape(slot.x, slot.y, slot.angle));
      }
    }

    const leafPaths = [...crown].map(([key, shapes]) => {
      const [fill, opacity] = key.split(' ');
      return svgElement('path', { d: shapes.join(''), fill, opacity });
    });
    const tree = svgElement('g', {}, ...wood, ...leafPaths);
    if (moving) {
      // A slow sway from the base, each tree on its own rhythm.
      tree.style.transformBox = 'view-box';
      tree.style.transformOrigin = `${spot.x}px ${spot.baseY}px`;
      const sway = tree.animate(
        [{ transform: 'rotate(-0.7deg)' }, { transform: 'rotate(0.7deg)' }],
        { duration: 5200 + random() * 2000, iterations: Infinity, direction: 'alternate', easing: 'ease-in-out' },
      );
      this.animations.push(sway);
      this.sways.set(tree, sway);
      this.visibility?.observe(tree);
    }
    return tree;
  }

  /**
   * A line of snow along the top of each limb that leans out far enough to hold it; the upright
   * trunk and the steep inner limbs stay dark, and the twigs are too thin.
   */
  private snowOnLimbs(
    limbs: { depth: number; points: number[] }[], at: (x: number, y: number) => [number, number], widths: number[],
  ): SVGPathElement {
    const paths: string[] = [];
    for (const { depth, points } of limbs) {
      if (depth === 0 || depth > 3) continue;
      const [x, y] = at(points[0], points[1]), [cx, cy] = at(points[2], points[3]), [ex, ey] = at(points[4], points[5]);
      if (Math.abs(ey - y) > Math.abs(ex - x)) continue;
      // Resting on the limb's upper edge.
      const lift = widths[depth] * 0.4;
      paths.push(`M${x.toFixed(1)} ${(y - lift).toFixed(1)}Q${cx.toFixed(1)} ${(cy - lift).toFixed(1)} ${ex.toFixed(1)} ${(ey - lift).toFixed(1)}`);
    }
    return svgElement('path', {
      d: paths.join(''), stroke: SNOW, fill: 'none', 'stroke-linecap': 'round', opacity: 0.6,
      'stroke-width': (0.6 + 0.9 * this.season.snowCover).toFixed(1),
    });
  }

  // ── Leaves in the wind ──────────────────────────────────────────────────────

  /** A leaf lets go of a crown, flutters down with the wind and skitters a little along the pavement. */
  private dropLeaf(): void {
    const slot = this.slots[Math.floor(Math.random() * this.slots.length)];
    const groundY = STREET_Y[0] + Math.random() * (STREET_Y[1] - STREET_Y[0]);
    const drift = 120 + Math.random() * 220;
    const fall = 4500 + Math.random() * 2500;
    const frames: Keyframe[] = [];
    for (let i = 0; i <= 8; i++) {
      const p = i / 8;
      const sway = Math.sin(p * Math.PI * 3) * 14;
      frames.push({ offset: p * 0.75, transform: `translate(${(drift * p + sway).toFixed(1)}px, ${((groundY - slot.y) * p).toFixed(1)}px) rotate(${(p * 540).toFixed(0)}deg)` });
    }
    const skitter = drift + 60 + Math.random() * 120;
    frames.push({ offset: 0.92, opacity: 1, transform: `translate(${skitter.toFixed(1)}px, ${(groundY - slot.y).toFixed(1)}px) rotate(700deg)` });
    frames.push({ offset: 1, opacity: 0, transform: `translate(${(skitter + 20).toFixed(1)}px, ${(groundY - slot.y).toFixed(1)}px) rotate(720deg)` });
    this.fly(slot.x, slot.y, frames, fall / 0.75);
  }

  /** A gust from the left sweeps a few fallen leaves down the street, hopping as they go. */
  private gust(onGust?: (pan: number) => void): void {
    const startX = Math.random() * SCENE_WIDTH * 0.5;
    onGust?.((startX / SCENE_WIDTH) * 2 - 1);
    const count = 3 + Math.floor(Math.random() * 4);
    for (let n = 0; n < count; n++) {
      const x = startX + (Math.random() - 0.5) * 120;
      const y = STREET_Y[0] + Math.random() * (STREET_Y[1] - STREET_Y[0]);
      const distance = 500 + Math.random() * 600;
      const frames: Keyframe[] = [];
      for (let i = 0; i <= 10; i++) {
        const p = i / 10;
        const hop = -Math.abs(Math.sin(p * Math.PI * (2 + n % 3))) * (6 + Math.random() * 10);
        frames.push({ offset: p, opacity: p > 0.85 ? (1 - p) / 0.15 : 1,
          transform: `translate(${(distance * (1 - (1 - p) ** 1.6)).toFixed(1)}px, ${hop.toFixed(1)}px) rotate(${(p * 900).toFixed(0)}deg)` });
      }
      const timer = setTimeout(() => this.fly(x, y, frames, 5000 + Math.random() * 3000), n * 140);
      this.timers.push(timer);
    }
  }

  private fly(x: number, y: number, frames: Keyframe[], duration: number): void {
    if (document.hidden || this.flying >= MAX_FLYING_LEAVES) return;
    const fill = LEAF_FILL[leafColour(this.season.palette, Math.random())];
    const flyer = svgElement('g', { transform: `translate(${x.toFixed(1)} ${y.toFixed(1)})` }, svgElement('path', { d: leafShape(0, 0, 0), fill }));
    const inner = flyer.firstElementChild as SVGElement;
    this.leaves.appendChild(flyer);
    this.flying++;
    const animation = inner.animate(frames, { duration, easing: 'linear', fill: 'forwards' });
    this.animations.push(animation);
    animation.finished.catch(() => {}).finally(() => {
      flyer.remove();
      this.flying--;
      this.animations.splice(this.animations.indexOf(animation), 1);
    });
  }

  /** Repeats `action` about every `ms` (±`jitter` of it), with no lock-step between the two kinds. */
  private every(ms: number, action: () => void, jitter = 0.5): void {
    const next = () => {
      const timer = setTimeout(() => {
        this.timers.splice(this.timers.indexOf(timer), 1);
        action();
        next();
      }, ms * (1 + (Math.random() - 0.5) * 2 * jitter));
      this.timers.push(timer);
    };
    next();
  }
}

/** A small leaf, a pointed oval, centred on (x, y) and turned by `angle` degrees, in scene coordinates. */
function leafShape(x: number, y: number, angle: number): string {
  const radians = angle * Math.PI / 180, cos = Math.cos(radians), sin = Math.sin(radians);
  const at = (px: number, py: number) => `${(x + px * cos - py * sin).toFixed(1)} ${(y + px * sin + py * cos).toFixed(1)}`;
  return `M${at(-5, 0)}Q${at(0, -3.3)} ${at(5, 0)}Q${at(0, 3.3)} ${at(-5, 0)}Z`;
}
