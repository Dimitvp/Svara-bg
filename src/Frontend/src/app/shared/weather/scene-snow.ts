import { Fall, fallLayer } from './storm-overlay';
import type { Season } from './season';
import { insertBeforeSection, seededRandom, svgElement } from './svg-element';

/** Fresh snow at night: a cold grey-blue, lit only by the windows and the lamps. */
export const SNOW = '#c6d0e2';
/** Snow on the far skyline, dimmer with the distance. */
const SNOW_FAR = '#76819a';
/** The pavement under trodden snow, and the grey bank the plough left along the kerb. */
const SNOW_PAVEMENT = '#8d98ae';
const SNOW_BANK = '#5f6a82';

const WIDTH = 1600;
/** The scene's pavement, between the blocks and the kerb. */
const PAVEMENT = { top: 800, kerb: 832, road: 836 };

/** A few flakes drifting down all through a winter visit; a storm brings the heavy snow. */
const LIGHT_SNOW: Fall = {
  step: { x: 30, y: 300 },
  layers: [{ count: 14, size: 1.2, opacity: 0.5, cycleMs: 9000 }, { count: 6, size: 2, opacity: 0.75, cycleMs: 6000 }],
  colour: '#eef2fc',
};

/**
 * A lumpy cushion of snow lying on a flat top from `x` to `x + width` at `y`, about `depth` deep,
 * spilling a little over both ends.
 */
export function snowCap(x: number, y: number, width: number, depth: number, random: () => number, fill = SNOW): SVGPathElement {
  const overhang = Math.min(2, width * 0.06);
  const left = x - overhang, right = x + width + overhang;
  const lumps = Math.max(2, Math.round(width / 16));
  const points: [number, number][] = [[left, y]];
  for (let i = 0; i <= lumps; i++) {
    // Thinner towards the ends, where the snow slides off.
    const edge = i === 0 || i === lumps ? 0.55 : 1;
    points.push([x + (i / lumps) * width, y - depth * edge * (0.75 + random() * 0.5)]);
  }
  points.push([right, y]);

  let d = `M${left.toFixed(1)} ${(y + 0.6).toFixed(1)}L${points[1][0].toFixed(1)} ${points[1][1].toFixed(1)}`;
  for (let i = 1; i < points.length - 1; i++) {
    const [px, py] = points[i], [nx, ny] = points[i + 1];
    d += `Q${px.toFixed(1)} ${py.toFixed(1)} ${((px + nx) / 2).toFixed(1)} ${((py + ny) / 2).toFixed(1)}`;
  }
  d += `L${right.toFixed(1)} ${(y + 0.6).toFixed(1)}Z`;
  return svgElement('path', { d, fill, 'pointer-events': 'none' });
}

/**
 * Winter over a квартал scene: snow lying on the roofs, balconies, bushes, lamps and the pavement,
 * deeper as the winter goes on, and a few flakes drifting down. Drawn from the scene's own shapes,
 * so both scenes get it without coordinates of their own. The trees, the bin and the bench carry
 * their own snow.
 */
export class SceneSnow {
  private readonly added: Element[] = [];
  private readonly animations: Animation[] = [];
  private readonly random = seededRandom(17);

  constructor(private readonly svg: SVGSVGElement, season: Season, moving: boolean) {
    if (season.snowCover > 0) this.cover(season.snowCover);
    if (moving && season.precipitation === 'snow') this.fall();
  }

  remove(): void {
    this.animations.forEach(animation => animation.cancel());
    this.added.forEach(element => element.remove());
  }

  // ── Snow lying on things ────────────────────────────────────────────────────

  private cover(depth: number): void {
    // Each cushion goes right after the shape it lies on, so it shares that shape's group and order.
    for (const rect of this.svg.querySelectorAll<SVGRectElement>('rect')) {
      const fill = rect.getAttribute('fill');
      const [x, y, width, height] = ['x', 'y', 'width', 'height'].map(name => Number(rect.getAttribute(name) ?? 0));
      // Roof parapets: the thickest snow.
      if (fill === '#1f2638' && height === 6) this.after(rect, snowCap(x, y, width, 2 + 5 * depth, this.random));
      // Balcony railings.
      else if (fill === '#161b29' && rect.hasAttribute('stroke')) this.after(rect, snowCap(x, y, width, 1 + 2.5 * depth, this.random));
      // The far blocks' flat roofs.
      else if (fill === '#0c101a' && height > 100) this.after(rect, snowCap(x, y, width, 1 + 3 * depth, this.random, SNOW_FAR));
    }

    // Bushes at the foot of the blocks: snow along the tops of their three humps (the bush symbol's
    // own outline, in its 60 × 30 units).
    for (const bush of this.svg.querySelectorAll<SVGUseElement>('use[href$="-bush"]')) {
      const [x, y, width, height] = ['x', 'y', 'width', 'height'].map(name => Number(bush.getAttribute(name) ?? 0));
      this.after(bush, svgElement('path', {
        d: 'M5 19C7 14 13 11.5 20 14.5C24 5 38 5 42 13.5C49 10 55 14 57 19',
        transform: `translate(${x} ${y}) scale(${width / 60} ${height / 30})`,
        fill: 'none', stroke: SNOW, 'stroke-width': (1.2 + 1.8 * depth).toFixed(1), 'stroke-linecap': 'round', 'pointer-events': 'none',
      }));
    }

    // The pavement, before the trees, the bin, the bench and the people stand on it.
    insertBeforeSection(this.svg, 'PEOPLE', this.track(this.pavement(depth)));

    // A cap on each lamp head, in front of the lamp post.
    const lampCaps = svgElement('g', { class: 'scene-snow-lamps', 'pointer-events': 'none' });
    for (const head of this.svg.querySelectorAll<SVGPathElement>('path[fill="#242b3a"]')) {
      const match = /^M([\d.]+) ([\d.]+)H([\d.]+)/.exec(head.getAttribute('d') ?? '');
      if (!match) continue;
      const [left, top, right] = match.slice(1).map(Number);
      lampCaps.appendChild(snowCap(left, top, right - left, 1.5 + 2 * depth, this.random));
    }
    insertBeforeSection(this.svg, 'ATMOSPHERE', this.track(lampCaps));
  }

  /** Trodden snow over the pavement, a drift against the blocks, footprints, and the plough's bank. */
  private pavement(depth: number): SVGGElement {
    const footprints: string[] = [];
    for (let x = 20; x < WIDTH; x += 11 + this.random() * 4) {
      const y = 812 + Math.sin(x / 130) * 5 + (Math.round(x / 13) % 2 ? 2.5 : -2.5);
      footprints.push(`M${(x - 2.2).toFixed(1)} ${y.toFixed(1)}a2.2 1 0 1 0 4.4 0a2.2 1 0 1 0 -4.4 0`);
    }
    return svgElement('g', { class: 'scene-snow-ground', 'pointer-events': 'none' },
      svgElement('rect', { x: 0, y: PAVEMENT.top, width: WIDTH, height: PAVEMENT.kerb - PAVEMENT.top, fill: SNOW_PAVEMENT, opacity: (0.3 + 0.55 * depth).toFixed(2) }),
      snowCap(0, PAVEMENT.top + 1, WIDTH, 1.5 + 3 * depth, this.random),
      svgElement('path', { d: footprints.join(''), fill: '#3c4558', opacity: (0.25 + 0.25 * depth).toFixed(2) }),
      snowCap(0, PAVEMENT.road + 3, WIDTH, 2 + 3 * depth, this.random, SNOW_BANK),
    );
  }

  // ── Snow in the air ─────────────────────────────────────────────────────────

  /** A few flakes drifting down all the time, swaying with the wind, in front of the whole scene. */
  private fall(): void {
    const layers = LIGHT_SNOW.layers.map(layer => fallLayer(LIGHT_SNOW, layer, 0));
    LIGHT_SNOW.layers.forEach((layer, i) => {
      this.animations.push(layers[i].firstElementChild!.animate(
        [{ transform: 'translate(0px, 0px)' }, { transform: `translate(${LIGHT_SNOW.step.x}px, ${LIGHT_SNOW.step.y}px)` }],
        { duration: layer.cycleMs, iterations: Infinity },
      ));
      this.animations.push(layers[i].animate(
        [{ transform: 'translateX(-12px)' }, { transform: 'translateX(12px)' }],
        { duration: 2200 + i * 700, iterations: Infinity, direction: 'alternate', easing: 'ease-in-out' },
      ));
    });
    insertBeforeSection(this.svg, 'ATMOSPHERE', this.track(svgElement('g', { class: 'scene-snowfall', 'pointer-events': 'none' }, ...layers)));
  }

  private after(shape: Element, snow: Element): void {
    shape.after(this.track(snow));
  }

  private track<T extends Element>(element: T): T {
    this.added.push(element);
    return element;
  }
}
