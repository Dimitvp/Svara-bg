import { STORM_BUILD_SECONDS, STORM_CLEAR_SECONDS, StormPlan, Strike } from './storm-plan';
import { svgElement } from './svg-element';
import { moonArcY } from './scene-moon';
import type { Precipitation } from './season';

const WIDTH = 1600;
const HEIGHT = 900;
/** Clouds roll in from the left and move on to the right, with the scene's own wind. */
const CLOUD_TRAVEL = 1300;
export interface FallLayer {
  count: number;
  /** Rain: the drop's stroke width; snow: the flake's radius. */
  size: number;
  opacity: number;
  cycleMs: number;
}

export interface Fall {
  /**
   * One cycle moves the layer by this much, and every drop or flake repeats on the same step, so
   * the loop has no seam. Rain slants a little; snow drifts with the wind, to the right.
   */
  step: { x: number; y: number };
  layers: FallLayer[];   // far, then near
  colour: string;
}

const FALL: Record<Precipitation, Fall> = {
  rain: {
    step: { x: -60, y: 300 },
    layers: [{ count: 40, size: 0.8, opacity: 0.22, cycleMs: 720 }, { count: 24, size: 1.3, opacity: 0.38, cycleMs: 460 }],
    colour: '#a9bce0',
  },
  snow: {
    step: { x: 40, y: 300 },
    layers: [{ count: 70, size: 1.4, opacity: 0.55, cycleMs: 4200 }, { count: 36, size: 2.4, opacity: 0.85, cycleMs: 2600 }],
    colour: '#eef2fc',
  },
};
const RAIN_DROP_LENGTH = [22, 34];

export interface StormOptions {
  /** Lightning flashes and bolts; off for players who asked their device for reduced motion. */
  flashes: boolean;
  /** Rain, or snow in winter (a snowstorm brings no lightning). */
  precipitation: Precipitation;
}

/**
 * Draws a passing storm into a квартал scene: dark clouds over the moon and a darker sky behind
 * the buildings, rain and lightning in front of them. Built into the scene's own <svg> on first
 * use, and animated with the Web Animations API so the scene's CSS (paused, static) leaves it alone.
 */
export class StormOverlay {
  private sky: SVGGElement | null = null;
  private front: SVGGElement | null = null;
  private skyDim!: SVGRectElement;
  private clouds!: SVGGElement;
  private frontDim!: SVGRectElement;
  /** The rain or the snow, whichever this scene's storms bring. */
  private fall!: SVGGElement;
  private fallLayers: SVGGElement[] = [];
  private fallKind: Precipitation | null = null;
  private flash!: SVGRectElement;
  private skyFlash!: SVGRectElement;
  private running: Animation[] = [];
  private bolts: SVGElement[] = [];

  constructor(private readonly svg: SVGSVGElement) {}

  /** Plays `plan` from `elapsed` seconds in (a scene opened mid-storm joins it there). */
  play(plan: StormPlan, elapsed: number, options: StormOptions): void {
    this.stop();
    if (elapsed >= plan.duration || !this.build()) return;

    const total = plan.duration * 1000;
    const timing: KeyframeAnimationOptions = { duration: total, delay: -elapsed * 1000, fill: 'forwards' };
    const build = STORM_BUILD_SECONDS / plan.duration;
    const clear = 1 - STORM_CLEAR_SECONDS / plan.duration;

    this.animate(this.skyDim, [
      { opacity: 0, offset: 0 }, { opacity: 0.55, offset: build }, { opacity: 0.55, offset: clear }, { opacity: 0, offset: 1 },
    ], timing);
    this.animate(this.frontDim, [
      { opacity: 0, offset: 0 }, { opacity: 0.22, offset: build }, { opacity: 0.22, offset: clear }, { opacity: 0, offset: 1 },
    ], timing);
    this.animate(this.clouds, [
      { transform: `translateX(${-CLOUD_TRAVEL}px)`, opacity: 0, offset: 0, easing: 'ease-out' },
      { transform: 'translateX(0px)', opacity: 1, offset: build },
      { transform: 'translateX(80px)', opacity: 1, offset: clear, easing: 'ease-in' },
      { transform: `translateX(${CLOUD_TRAVEL}px)`, opacity: 0, offset: 1 },
    ], timing);
    this.animate(this.fall, [
      { opacity: 0, offset: 0 }, { opacity: 0, offset: 1.5 / plan.duration },
      { opacity: 1, offset: (STORM_BUILD_SECONDS + 1) / plan.duration },
      { opacity: 1, offset: clear }, { opacity: 0, offset: 1 - 2 / plan.duration },
    ], timing);
    this.dress(options.precipitation);
    const fall = FALL[options.precipitation];
    fall.layers.forEach((layer, i) => {
      const flakes = this.fallLayers[i];
      this.animate(flakes.firstElementChild!, [
        { transform: 'translate(0px, 0px)' }, { transform: `translate(${fall.step.x}px, ${fall.step.y}px)` },
      ], { duration: layer.cycleMs, iterations: Math.ceil(total / layer.cycleMs) + 1 });
      // Snowflakes sway from side to side as they come down.
      if (options.precipitation === 'snow') {
        this.animate(flakes, [{ transform: 'translateX(-10px)' }, { transform: 'translateX(10px)' }],
          { duration: 1600 + i * 500, iterations: Math.ceil(total / 1600) + 1, direction: 'alternate', easing: 'ease-in-out' });
      }
    });

    if (!options.flashes || options.precipitation === 'snow') return;
    for (const strike of plan.strikes) {
      if (strike.at >= elapsed) this.strike(strike, (strike.at - elapsed) * 1000);
    }
  }

  stop(): void {
    this.running.forEach(animation => animation.cancel());
    this.running = [];
    this.bolts.forEach(bolt => bolt.remove());
    this.bolts = [];
  }

  private strike(strike: Strike, delay: number): void {
    // Two flickers well apart: never more than three flashes a second (WCAG 2.3.1). The sky lights
    // up more than the foreground, so the buildings stand out against it as silhouettes.
    const flicker = (peak: number): Keyframe[] => strike.near
      ? [{ opacity: 0 }, { opacity: peak, offset: 0.06 }, { opacity: peak * 0.12, offset: 0.2 }, { opacity: peak * 0.6, offset: 0.55 }, { opacity: 0 }]
      : [{ opacity: 0 }, { opacity: peak * 0.4, offset: 0.15 }, { opacity: 0 }];
    const timing: KeyframeAnimationOptions = { duration: strike.near ? 650 : 500, delay, fill: 'backwards' };
    this.animate(this.skyFlash, flicker(0.5), timing);
    this.animate(this.flash, flicker(0.22), timing);

    if (!strike.near) return;
    const bolt = this.bolt(strike.x * WIDTH);
    this.sky!.appendChild(bolt);
    this.bolts.push(bolt);
    const animation = this.animate(bolt, [
      { opacity: 0 }, { opacity: 1, offset: 0.02 }, { opacity: 1, offset: 0.12 }, { opacity: 0.1, offset: 0.25 },
      { opacity: 0.9, offset: 0.55 }, { opacity: 0 },
    ], { duration: 650, delay, fill: 'backwards' });
    animation.finished.then(() => bolt.remove(), () => {});
  }

  private animate(element: Element, keyframes: Keyframe[], options: KeyframeAnimationOptions): Animation {
    const animation = element.animate(keyframes, options);
    this.running.push(animation);
    return animation;
  }

  // ── Building the layers (once per scene) ───────────────────────────────────

  /** False when the scene isn't the one this was written for (no clouds layer or vignette). */
  private build(): boolean {
    if (this.sky) return true;
    const cloudLayers = this.svg.querySelectorAll('g[class*="-clouds"]');
    const vignette = this.svg.querySelector('rect[fill*="vignette"]');
    if (!cloudLayers.length || !vignette) return false;

    const blurId = `${this.svg.classList[0] ?? 'scene'}-storm-blur`;
    this.defs().appendChild(svgElement('filter', { id: blurId, x: '-20%', y: '-50%', width: '140%', height: '200%' },
      svgElement('feGaussianBlur', { stdDeviation: 10 })));

    // Behind the buildings: the darker sky, the cloud bank, and where the bolts strike.
    this.skyDim = svgElement('rect', { width: WIDTH, height: HEIGHT, fill: '#02030a', opacity: 0 });
    this.clouds = svgElement('g', { opacity: 0, filter: `url(#${blurId})` }, ...cloudBank());
    this.skyFlash = svgElement('rect', { width: WIDTH, height: HEIGHT, fill: '#c9d6ff', opacity: 0 });
    this.sky = svgElement('g', { class: 'storm-sky', 'pointer-events': 'none' }, this.skyDim, this.clouds, this.skyFlash);
    cloudLayers[cloudLayers.length - 1].after(this.sky);

    // In front of everything but the vignette: a little darkening, the rain and the flash.
    this.frontDim = svgElement('rect', { width: WIDTH, height: HEIGHT, fill: '#03040b', opacity: 0 });
    this.fall = svgElement('g', { opacity: 0 });
    this.flash = svgElement('rect', { width: WIDTH, height: HEIGHT, fill: '#dfe7ff', opacity: 0 });
    this.front = svgElement('g', { class: 'storm-front', 'pointer-events': 'none' }, this.frontDim, this.fall, this.flash);
    vignette.before(this.front);
    return true;
  }

  /** Draws the layers of rain or snow, once per kind. */
  private dress(kind: Precipitation): void {
    if (this.fallKind === kind) return;
    this.fallKind = kind;
    this.fallLayers = FALL[kind].layers.map((layer, i) => fallLayer(FALL[kind], layer, kind === 'rain' ? RAIN_DROP_LENGTH[i] : 0));
    this.fall.replaceChildren(...this.fallLayers);
  }

  private defs(): SVGDefsElement {
    let defs = this.svg.querySelector('defs');
    if (!defs) {
      defs = svgElement('defs', {});
      this.svg.prepend(defs);
    }
    return defs;
  }

  /** A jagged bolt from the top of the sky down behind the skyline, with a side branch. */
  private bolt(x: number): SVGElement {
    const points: [number, number][] = [[x, -10]];
    let px = x, py = -10;
    while (py < 360) {
      px += (Math.random() - 0.5) * 60;
      py += 25 + Math.random() * 35;
      points.push([px, py]);
    }
    const fork = points[Math.floor(points.length / 2)];
    const branch: [number, number][] = [fork];
    for (let i = 1; i <= 3; i++) branch.push([fork[0] + i * (18 + Math.random() * 14), fork[1] + i * (22 + Math.random() * 12)]);

    const path = [points, branch].map(line => 'M' + line.map(([bx, by]) => `${bx.toFixed(1)} ${by.toFixed(1)}`).join('L')).join('');
    return svgElement('g', { opacity: 0, fill: 'none', 'stroke-linejoin': 'round', 'stroke-linecap': 'round' },
      svgElement('path', { d: path, stroke: '#9fb4ff', 'stroke-width': 9, opacity: 0.35 }),
      svgElement('path', { d: path, stroke: '#f4f7ff', 'stroke-width': 2.2 }));
  }
}

/** Dark, overlapping cloud bodies along the moon's whole arc, so they hide it wherever it is. */
function cloudBank(): SVGElement[] {
  const bodies: SVGElement[] = [];
  for (let i = 0; i < 16; i++) {
    const x = -60 + (i / 15) * (WIDTH + 120) + (Math.random() - 0.5) * 60;
    bodies.push(svgElement('ellipse', {
      cx: x,
      cy: moonArcY(x) + (Math.random() - 0.5) * 50,
      rx: 140 + Math.random() * 100,
      ry: 85 + Math.random() * 35,
      fill: i % 3 === 0 ? '#1a1f2e' : '#0c0f19',
      opacity: 0.92,
    }));
  }
  return bodies;
}

/**
 * One layer of rain (slanted drops `dropLength` long) or snow (round flakes, when `dropLength` is 0),
 * repeated on the fall's step so its loop has no seam. An outer group (for the snow's sway) holds
 * the inner one that falls.
 */
export function fallLayer(fall: Fall, layer: FallLayer, dropLength: number): SVGGElement {
  const { step } = fall;
  const shapes: string[] = [];
  for (let i = 0; i < layer.count; i++) {
    const x = Math.random() * (WIDTH + 400) - 200;
    const y = Math.random() * step.y;
    for (let k = -1; k <= 3; k++) {
      // After one cycle's step each copy sits exactly where the next one started.
      const sx = x + k * step.x, sy = y + (k - 1) * step.y;
      shapes.push(dropLength
        ? `M${sx.toFixed(0)} ${sy.toFixed(0)}l${((step.x / step.y) * dropLength).toFixed(1)} ${dropLength}`
        : `M${(sx - layer.size).toFixed(1)} ${sy.toFixed(0)}a${layer.size} ${layer.size} 0 1 0 ${2 * layer.size} 0a${layer.size} ${layer.size} 0 1 0 ${-2 * layer.size} 0`);
    }
  }
  const shape = dropLength
    ? svgElement('path', { d: shapes.join(''), stroke: fall.colour, 'stroke-width': layer.size, opacity: layer.opacity, 'stroke-linecap': 'round' })
    : svgElement('path', { d: shapes.join(''), fill: fall.colour, opacity: layer.opacity });
  return svgElement('g', {}, svgElement('g', {}, shape));
}

