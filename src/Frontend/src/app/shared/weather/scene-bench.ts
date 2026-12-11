import { insertBeforeSection, seededRandom, svgElement } from './svg-element';
import { snowCap } from './scene-snow';

/** Where the bench stands on the pavement (scene coordinates, 1600 × 900). */
export interface BenchSpot { x: number; }

/**
 * A bench of players in the lobby, under the steady lamp left of the first tree: the coffee banner
 * is centred and wide, so anywhere nearer the middle it would cover them on a laptop screen. The
 * table scene already has a game in front of it.
 */
export const BENCH_SPOTS: Record<string, BenchSpot> = {
  lobby: { x: 255 },
};

const GROUND_Y = 806;
/** A touch larger than the walkers: nearer the viewer, and small cards need the room. */
const SCALE = 1.25;
const SEAT_Y = -11;
const SEAT_HALF = 30;
/** Quiet between two cards slapped down on the newspaper. */
const SLAP_GAP_MS: [number, number] = [7_000, 16_000];
/** Quiet between two bursts of laughter. */
const LAUGH_GAP_MS: [number, number] = [20_000, 45_000];
const CARDS_ON_PAPER = 3;

const BODY = '#0b0e17';
const LEG = '#06080e';
const PLANK = '#3b3329';
const PLANK_DARK = '#2a241d';
const CARD = '#e8ecf3';
const GLOW_ID = 'scene-bench-glow';

export interface BenchOptions {
  /** Cards slapped down, laughter and the kibik leaning in; false for a still scene. */
  moving: boolean;
  /** A card slapped onto the newspaper; `pan` is where, -1 … 1. */
  onCardSlap?: (pan: number) => void;
  /** Someone at the bench bursts out laughing. */
  onLaugh?: (pan: number) => void;
  /** Snow lying on the bench where nobody sits, 0 (none) … 1 (deep). */
  snow?: number;
}

/**
 * The квартал bench the whole site talks about: one player perched on the backrest with his feet
 * on the seat, one sitting properly, a kibik standing behind them, a newspaper on the seat for the
 * cards, and a bottle by the leg. Now and then a card is slapped down and somebody laughs.
 */
export class SceneBench {
  private readonly bench: SVGGElement;
  private readonly paper: SVGGElement;
  private readonly laugher: SVGGElement;
  private readonly slapper: SVGGElement;
  private readonly animations: Animation[] = [];
  private readonly timers: ReturnType<typeof setTimeout>[] = [];
  /** Where the bench is heard from, -1 … 1. */
  readonly pan: number;

  constructor(svg: SVGSVGElement, spot: BenchSpot, private readonly options: BenchOptions) {
    this.pan = (spot.x / 1600) * 2 - 1;
    const kibik = standingKibik();
    this.slapper = perchedPlayer();
    this.laugher = seatedPlayer();
    this.paper = svgElement('g', {});

    this.bench = svgElement('g', { class: 'scene-bench', transform: `translate(${spot.x} ${GROUND_Y}) scale(${SCALE})`, 'pointer-events': 'none' },
      glowFilter(),
      svgElement('ellipse', { cx: 0, cy: 0, rx: 40, ry: 3.5, fill: '#05060a', opacity: 0.5 }),
      kibik,
      backrest(),
      seat(),
      benchSnow(options.snow ?? 0),
      newspaper(),
      this.paper,
      this.laugher,
      this.slapper,
      bottle(),
    );
    // Behind the walkers, like the trees and the bin, and under the lamp's cone of light.
    insertBeforeSection(svg, 'PEOPLE', this.bench);

    if (options.moving) {
      this.loop(kibik.firstElementChild as SVGGElement);
      this.schedule(SLAP_GAP_MS, () => this.slapCard());
      this.schedule(LAUGH_GAP_MS, () => this.laugh());
    }
  }

  remove(): void {
    this.timers.forEach(timer => clearTimeout(timer));
    this.animations.forEach(animation => animation.cancel());
    this.bench.remove();
  }

  /** The kibik leans in to look at the cards, straightens up, and leans in again. */
  private loop(kibik: SVGGElement): void {
    this.animations.push(kibik.animate([
      { transform: 'rotate(0deg)', offset: 0 },
      { transform: 'rotate(-9deg)', offset: 0.2 },
      { transform: 'rotate(-9deg)', offset: 0.55 },
      { transform: 'rotate(-2deg)', offset: 0.7 },
      { transform: 'rotate(0deg)', offset: 1 },
    ], { duration: 9000, iterations: Infinity, easing: 'ease-in-out' }));
  }

  private schedule(gap: [number, number], action: () => void): void {
    const timer = setTimeout(() => {
      this.timers.splice(this.timers.indexOf(timer), 1);
      if (!document.hidden) action();
      this.schedule(gap, action);
    }, gap[0] + Math.random() * (gap[1] - gap[0]));
    this.timers.push(timer);
  }

  /** The perched player's arm comes down hard and a card lands on the newspaper. */
  private slapCard(): void {
    const arm = this.slapper.querySelector<SVGGElement>('.scene-bench-arm');
    if (arm) {
      this.track(arm.animate([
        { transform: 'rotate(0deg)' },
        { transform: 'rotate(-55deg)', offset: 0.45 },
        { transform: 'rotate(25deg)', offset: 0.6 },
        { transform: 'rotate(0deg)' },
      ], { duration: 650, easing: 'ease-in' }));
    }

    // A new hand clears the paper.
    if (this.paper.childElementCount >= CARDS_ON_PAPER) this.paper.replaceChildren();
    const x = -6 + Math.random() * 14;
    const card = svgElement('g', {}, svgElement('rect', {
      x: (x - 1.6).toFixed(1), y: SEAT_Y - 3.6, width: 3.2, height: 1.6, rx: 0.3, fill: CARD,
      transform: `rotate(${(Math.random() * 30 - 15).toFixed(0)} ${x.toFixed(1)} ${SEAT_Y - 2.8})`,
    }));
    this.paper.appendChild(card);
    this.track(card.animate([
      { transform: 'translate(-10px, -14px)', opacity: 0 },
      { transform: 'translate(-10px, -14px)', opacity: 0, offset: 0.45 },
      { transform: 'translate(0, 0)', opacity: 1, offset: 0.6 },
      { transform: 'translate(0, 0)', opacity: 1 },
    ], { duration: 650, easing: 'ease-in' }));
    setTimeout(() => this.options.onCardSlap?.(this.pan), 390);
  }

  /** The seated player rocks back with laughter. */
  private laugh(): void {
    const frames: Keyframe[] = [];
    for (let i = 0; i <= 8; i++) {
      frames.push({ transform: `translate(0, ${i % 2 ? -1.6 : 0}px) rotate(${i === 0 || i === 8 ? 0 : -6}deg)` });
    }
    this.track(this.laugher.animate(frames, { duration: 1300, easing: 'ease-in-out' }));
    this.options.onLaugh?.(this.pan);
  }

  private track(animation: Animation): void {
    this.animations.push(animation);
    animation.finished.catch(() => {}).finally(() => {
      const index = this.animations.indexOf(animation);
      if (index >= 0) this.animations.splice(index, 1);
    });
  }
}

function backrest(): SVGGElement {
  return svgElement('g', {},
    svgElement('rect', { x: -24, y: -24, width: 2.4, height: 13, fill: PLANK_DARK }),
    svgElement('rect', { x: 21.6, y: -24, width: 2.4, height: 13, fill: PLANK_DARK }),
    svgElement('rect', { x: -SEAT_HALF, y: -24, width: SEAT_HALF * 2, height: 2.6, rx: 0.6, fill: PLANK }),
    svgElement('rect', { x: -SEAT_HALF, y: -19.5, width: SEAT_HALF * 2, height: 2.6, rx: 0.6, fill: PLANK }),
  );
}

function seat(): SVGGElement {
  return svgElement('g', {},
    svgElement('path', { d: `M${-SEAT_HALF} ${SEAT_Y}L${-SEAT_HALF + 2} ${SEAT_Y - 2.2}L${SEAT_HALF - 2} ${SEAT_Y - 2.2}L${SEAT_HALF} ${SEAT_Y}Z`, fill: PLANK }),
    svgElement('rect', { x: -SEAT_HALF, y: SEAT_Y, width: SEAT_HALF * 2, height: 2.2, fill: PLANK_DARK }),
    svgElement('rect', { x: -25, y: SEAT_Y + 2, width: 2.4, height: 9, fill: LEG }),
    svgElement('rect', { x: 22.6, y: SEAT_Y + 2, width: 2.4, height: 9, fill: LEG }),
  );
}

/**
 * Snow on the bench where nobody has sat or perched: the ends of the backrest and of the seat.
 * The seated player leans back against the middle of the backrest, in front of it.
 */
function benchSnow(snow: number): SVGGElement {
  const group = svgElement('g', {});
  if (snow <= 0) return group;
  const random = seededRandom(3);
  const depth = 0.6 + 1.2 * snow;
  group.append(
    snowCap(-SEAT_HALF, -24, 9, depth, random),
    snowCap(-5, -24, SEAT_HALF + 5, depth, random),
    snowCap(-SEAT_HALF + 2, SEAT_Y - 2.2, 7, depth * 0.8, random),
    snowCap(SEAT_HALF - 7, SEAT_Y - 2.2, 5, depth * 0.8, random),
  );
  return group;
}

function newspaper(): SVGElement {
  return svgElement('path', { d: `M-9 ${SEAT_Y - 0.4}L-7.5 ${SEAT_Y - 2}L7.5 ${SEAT_Y - 2}L9 ${SEAT_Y - 0.4}Z`, fill: '#a9b0bf', opacity: 0.85 });
}

/**
 * A soft pale halo around the players, so their dark figures read against the dark blocks: the
 * silhouette grown a little, blurred and tinted, under the figure itself.
 */
function glowFilter(): SVGDefsElement {
  return svgElement('defs', {},
    svgElement('filter', { id: GLOW_ID, x: '-40%', y: '-20%', width: '180%', height: '140%' },
      svgElement('feMorphology', { in: 'SourceAlpha', operator: 'dilate', radius: 0.5, result: 'grown' }),
      svgElement('feGaussianBlur', { in: 'grown', stdDeviation: 1.4, result: 'soft' }),
      svgElement('feFlood', { 'flood-color': '#dbe4ff', 'flood-opacity': 0.55 }),
      svgElement('feComposite', { in2: 'soft', operator: 'in', result: 'halo' }),
      svgElement('feMerge', {},
        svgElement('feMergeNode', { in: 'halo' }),
        svgElement('feMergeNode', { in: 'SourceGraphic' }),
      ),
    ),
  );
}

/** Perched on the backrest, feet on the seat, leaning forward over his cards. */
function perchedPlayer(): SVGGElement {
  return svgElement('g', { transform: 'translate(-15 0)', filter: `url(#${GLOW_ID})` },
    svgElement('path', { d: `M-3 -23L-7 -18L-5 ${SEAT_Y - 2}M2 -23L6 -18L4 ${SEAT_Y - 2}`, stroke: LEG, 'stroke-width': 3, 'stroke-linecap': 'round' }),
    svgElement('path', { d: 'M-5 -23L-3.5 -36Q1 -39 5 -36L5 -23Z', fill: BODY }),
    svgElement('circle', { cx: 2, cy: -41, r: 3.8, fill: BODY }),
    // The card hand, close to the chest.
    svgElement('path', { d: 'M5 -31L8 -27', stroke: BODY, 'stroke-width': 2.2, 'stroke-linecap': 'round' }),
    svgElement('rect', { x: 7, y: -30, width: 3.4, height: 2.4, rx: 0.4, fill: CARD, transform: 'rotate(-12 8.7 -28.8)' }),
    // The slapping arm, swinging from the shoulder.
    svgElement('g', { class: 'scene-bench-arm', style: 'transform-box: fill-box; transform-origin: 0% 0%' },
      svgElement('path', { d: 'M4 -33L10 -25', stroke: BODY, 'stroke-width': 2.2, 'stroke-linecap': 'round' }),
    ),
  );
}

/**
 * Sitting on the seat with his cards in both hands: drawn in front of the seat, his lap over its
 * front edge and his shins hanging down to the pavement.
 */
function seatedPlayer(): SVGGElement {
  return svgElement('g', { filter: `url(#${GLOW_ID})`, style: 'transform-box: fill-box; transform-origin: 50% 100%' },
    svgElement('g', { transform: 'translate(15 0)' },
      svgElement('path', { d: `M-4.5 ${SEAT_Y + 1}L-4 0M4.5 ${SEAT_Y + 1}L4 0`, stroke: LEG, 'stroke-width': 3, 'stroke-linecap': 'round' }),
      svgElement('rect', { x: -7, y: SEAT_Y - 3, width: 14, height: 4.5, rx: 2, fill: LEG }),
      svgElement('path', { d: `M-5 ${SEAT_Y - 2}L-4.5 -25Q0 -28 4.5 -25L5 ${SEAT_Y - 2}Z`, fill: BODY }),
      svgElement('circle', { cx: 0, cy: -30, r: 3.8, fill: BODY }),
      svgElement('path', { d: 'M-4 -22L-1 -19M4 -22L1 -19', stroke: BODY, 'stroke-width': 2.2, 'stroke-linecap': 'round' }),
      svgElement('rect', { x: -2.2, y: -21.5, width: 4.4, height: 2.6, rx: 0.4, fill: CARD }),
    ),
  );
}

/** Standing behind the bench, hands in his pockets, looking over the seated player's shoulder. */
function standingKibik(): SVGGElement {
  return svgElement('g', { transform: 'translate(30 0)', filter: `url(#${GLOW_ID})` },
    svgElement('g', { style: 'transform-box: fill-box; transform-origin: 50% 100%' },
      svgElement('path', { d: 'M-1.6 -17H1.6L1.2 0H-1.2Z', fill: LEG, transform: 'translate(-1.2 0)' }),
      svgElement('path', { d: 'M-1.6 -17H1.6L1.2 0H-1.2Z', fill: '#090b12', transform: 'translate(1.2 0)' }),
      svgElement('path', { d: 'M-5 -17L-4.5 -31Q0 -34 4.5 -31L5 -17Z', fill: '#0d111c' }),
      svgElement('circle', { cx: -0.5, cy: -36, r: 3.8, fill: BODY }),
    ),
  );
}

function bottle(): SVGElement {
  return svgElement('g', { transform: 'translate(-35 0)' },
    svgElement('rect', { x: -1.4, y: -7, width: 2.8, height: 7, rx: 0.8, fill: '#1f5130' }),
    svgElement('rect', { x: -0.6, y: -9.5, width: 1.2, height: 3, fill: '#1f5130' }),
  );
}
