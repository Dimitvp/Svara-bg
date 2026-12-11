import { insertBeforeSection, seededRandom, svgElement } from './svg-element';
import { SNOW, snowCap } from './scene-snow';

/** Where the bin stands on the pavement (scene coordinates, 1600 × 900). */
export interface BinSpot { x: number; seed: number; }

/**
 * One overflowing street bin per scene, on the back edge of the pavement. In the lobby it stands
 * right of the coffee banner, at the table in the lower right, clear of the felt.
 */
export const BIN_SPOTS: Record<string, BinSpot> = {
  lobby: { x: 1150, seed: 5 },
  table: { x: 1210, seed: 9 },
};

const GROUND_Y = 806;
/** Where a blown bag rolls along, in front of the people. */
const STREET_Y: [number, number] = [814, 832];
const SCENE_RIGHT = 1700;
/** Quiet between two bags blown out of the heap. */
const BAG_GAP_MS: [number, number] = [40_000, 90_000];

const BAG_COLOURS = ['#14161c', '#1b2740', '#8d96a8', '#24331f', '#14161c'];

export interface BinOptions {
  /** A bag now and then blows out of the heap; false for a still scene. */
  moving: boolean;
  /** A bag takes off from the heap; `pan` is where, -1 … 1. */
  onBagBlown?: (pan: number) => void;
  /** Snow lying on the lid, the rim and the bags, 0 (none) … 1 (deep). */
  snow?: number;
}

/**
 * A big, overflowing квартал bin: a green steel container on wheels, lid thrown back, bags heaped
 * over the rim and dumped beside it. Now and then the wind tugs a plastic bag out of the heap and
 * rolls it down the street.
 */
export class SceneBin {
  private readonly bin: SVGGElement;
  private readonly flyers: SVGGElement;
  private readonly animations: Animation[] = [];
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor(svg: SVGSVGElement, private readonly spot: BinSpot, private readonly options: BinOptions) {
    this.bin = drawBin(spot, options.snow ?? 0);
    this.flyers = svgElement('g', { class: 'scene-bin-bags', 'pointer-events': 'none' });
    // The bin behind the people, like the trees; a blown bag in front of them.
    insertBeforeSection(svg, 'PEOPLE', this.bin);
    insertBeforeSection(svg, 'LAMPS', this.flyers);
    if (options.moving) this.scheduleBag();
  }

  remove(): void {
    if (this.timer !== null) clearTimeout(this.timer);
    this.animations.forEach(animation => animation.cancel());
    this.bin.remove();
    this.flyers.remove();
  }

  private scheduleBag(): void {
    const gap = BAG_GAP_MS[0] + Math.random() * (BAG_GAP_MS[1] - BAG_GAP_MS[0]);
    this.timer = setTimeout(() => {
      if (!document.hidden) this.blowBag();
      this.scheduleBag();
    }, gap);
  }

  /** A bag pops up off the heap, billows in the wind, comes down and tumbles along the street. */
  private blowBag(): void {
    const startX = this.spot.x + (Math.random() - 0.5) * 30;
    const startY = GROUND_Y - 62;
    this.options.onBagBlown?.((startX / 1600) * 2 - 1);

    const groundY = STREET_Y[0] + Math.random() * (STREET_Y[1] - STREET_Y[0]);
    const travel = SCENE_RIGHT - startX;
    const frames: Keyframe[] = [];
    const steps = 24;
    for (let i = 0; i <= steps; i++) {
      const p = i / steps;
      // Up out of the heap, a float on the wind, then down to the street and bouncing along it.
      const lift = p < 0.12 ? -Math.sin((p / 0.12) * Math.PI / 2) * 55 : 0;
      const descent = p < 0.12 ? 0 : Math.min(1, (p - 0.12) / 0.3);
      const floatY = -55 * (1 - descent) + Math.sin(p * Math.PI * 6) * 8 * (1 - descent);
      const bounce = descent >= 1 ? -Math.abs(Math.sin(p * Math.PI * 9)) * 9 : 0;
      const y = p < 0.12 ? lift : floatY + (groundY - startY) * descent + bounce;
      const x = travel * (p ** 1.15);
      const billow = 1 + Math.sin(p * Math.PI * 10) * 0.18;
      frames.push({
        offset: p,
        opacity: p > 0.9 ? (1 - p) / 0.1 : 1,
        transform: `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px) rotate(${(p * 720).toFixed(0)}deg) scale(${billow.toFixed(2)}, ${(2 - billow).toFixed(2)})`,
      });
    }

    const bag = svgElement('g', {}, plasticBag());
    const flyer = svgElement('g', { transform: `translate(${startX.toFixed(1)} ${startY})` }, bag);
    this.flyers.appendChild(flyer);
    const animation = bag.animate(frames, { duration: 9000 + Math.random() * 4000, easing: 'linear', fill: 'forwards' });
    this.animations.push(animation);
    animation.finished.catch(() => {}).finally(() => {
      flyer.remove();
      this.animations.splice(this.animations.indexOf(animation), 1);
    });
  }
}

function drawBin({ x, seed }: BinSpot, snow: number): SVGGElement {
  const random = seededRandom(seed);
  const blob = (bx: number, by: number, rx: number, ry: number, fill: string) => bagBlob(bx, by, rx, ry, fill, snow);

  // The lid, thrown back and propped against the heap.
  const lid = svgElement('g', {}, svgElement('path', { d: 'M-42 -50L42 -50L47 -70L-37 -72Z', fill: '#22352a' }));
  if (snow > 0) lid.appendChild(snowCap(-37, -71, 84, 1.5 + 2.5 * snow, random));

  // Bags heaped over the rim, bulging above it.
  const heap: SVGElement[] = [];
  for (let i = 0; i < 9; i++) {
    const bx = -36 + (i / 8) * 72 + (random() - 0.5) * 8;
    const by = -52 - random() * 12 - (Math.abs(bx) < 20 ? 6 : 0);
    heap.push(blob(bx, by, 11 + random() * 6, 8 + random() * 4, BAG_COLOURS[Math.floor(random() * BAG_COLOURS.length)]));
  }

  // The container: a tapering green steel body with ribs, a rim, and wheels.
  const ribs = [-24, -8, 8, 24].map(rx => `M${rx} -46L${rx * 0.92} -6`).join('');
  const body = svgElement('g', {},
    svgElement('ellipse', { cx: 0, cy: 0, rx: 52, ry: 4, fill: '#05060a', opacity: 0.55 }),
    svgElement('circle', { cx: -29, cy: -3, r: 3.6, fill: '#0b0d13' }),
    svgElement('circle', { cx: 29, cy: -3, r: 3.6, fill: '#0b0d13' }),
    svgElement('path', { d: 'M-36 -5L-40 -47L40 -47L36 -5Z', fill: '#2b4334' }),
    svgElement('path', { d: ribs, stroke: '#20332a', 'stroke-width': 2.2 }),
    svgElement('path', { d: 'M-39.5 -46L-36 -6', stroke: '#3c5b48', 'stroke-width': 1.4 }),
    svgElement('rect', { x: -43, y: -51, width: 86, height: 5, rx: 1.5, fill: '#34503f' }),
  );
  if (snow > 0) body.appendChild(snowCap(-43, -51, 86, 1 + 1.5 * snow, random));

  // What didn't fit: bags dumped beside the bin and a bit of rubbish.
  const spill = [
    blob(-55, -7, 12, 8, '#14161c'),
    blob(53, -6, 10, 7, '#8d96a8'),
    blob(64, -5, 8, 6, '#1b2740'),
    svgElement('rect', { x: -72, y: -4, width: 9, height: 4, fill: '#6f7584', transform: 'rotate(-14 -68 -2)' }),
    svgElement('rect', { x: 72, y: -6, width: 4, height: 7, rx: 1.5, fill: '#5a2a2a' }),
  ];

  return svgElement('g', { class: 'scene-bin', transform: `translate(${x} ${GROUND_Y})`, 'pointer-events': 'none' },
    lid, ...heap, body, ...spill);
}

/** A tied rubbish bag: a lumpy body and the knot on top, with a little snow on its shoulders. */
function bagBlob(x: number, y: number, rx: number, ry: number, fill: string, snow = 0): SVGElement {
  const bag = svgElement('g', { transform: `translate(${x.toFixed(1)} ${y.toFixed(1)})` },
    svgElement('ellipse', { cx: 0, cy: 0, rx: rx.toFixed(1), ry: ry.toFixed(1), fill }),
    svgElement('path', { d: `M-2.5 ${(-ry + 1).toFixed(1)}L0 ${(-ry - 4).toFixed(1)}L2.5 ${(-ry + 1).toFixed(1)}Z`, fill }),
  );
  if (snow > 0) {
    bag.appendChild(svgElement('ellipse', {
      cx: 0, cy: (-ry * 0.75).toFixed(1), rx: (rx * 0.6).toFixed(1), ry: (ry * (0.12 + 0.12 * snow)).toFixed(1), fill: SNOW,
    }));
  }
  return bag;
}

/** A thin white carrier bag with its two handles. */
function plasticBag(): SVGElement {
  return svgElement('g', { opacity: 0.8 },
    svgElement('path', { d: 'M-8 -3Q-10 8 0 10Q10 8 8 -3Z', fill: '#cdd4e2', stroke: '#9aa4b8', 'stroke-width': 0.8 }),
    svgElement('path', { d: 'M-6 -3Q-6 -11 -1.5 -3M1.5 -3Q6 -11 6 -3', fill: 'none', stroke: '#cdd4e2', 'stroke-width': 1.6 }),
  );
}
