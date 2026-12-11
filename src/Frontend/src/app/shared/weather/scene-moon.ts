import { svgElement } from './svg-element';

/**
 * The moon's arc across the sky, in scene coordinates (1600 × 900): it rises behind the blocks on
 * the left, peaks over the middle and sets behind the blocks on the right, then rises again on the
 * left. Night never ends.
 */
const ARC = { fromX: -160, toX: 1760, peakX: 800, peakY: 104, edgeY: 410 };
/** One crossing, rise to set. */
const CROSSING_MS = 10 * 60_000;
const ARC_SAMPLES = 48;

/** The height of the moon's arc at `x`: a parabola through the peak and both edges of the scene. */
export function moonArcY(x: number): number {
  const fromPeak = (x - ARC.peakX) / ARC.peakX;
  return ARC.peakY + (ARC.edgeY - ARC.peakY) * fromPeak * fromPeak;
}

/**
 * Moves a квартал scene's moon (its halo, disc and craters) slowly along the arc. Where it is comes
 * from the clock, so the lobby and the table show it in the same place, and it goes its own way
 * whatever the storms and the rest of the scene are doing.
 */
export class SceneMoon {
  private readonly animation: Animation | null = null;

  constructor(svg: SVGSVGElement, moving: boolean) {
    const moon = wrapMoon(svg);
    if (!moon || !moving) return;

    const centreX = Number(moon.dataset['cx']), centreY = Number(moon.dataset['cy']);
    const frames: Keyframe[] = [];
    for (let i = 0; i <= ARC_SAMPLES; i++) {
      const x = ARC.fromX + ((ARC.toX - ARC.fromX) * i) / ARC_SAMPLES;
      frames.push({ transform: `translate(${(x - centreX).toFixed(1)}px, ${(moonArcY(x) - centreY).toFixed(1)}px)` });
    }
    this.animation = moon.animate(frames, {
      duration: CROSSING_MS, iterations: Infinity, delay: -(Date.now() % CROSSING_MS),
    });
  }

  remove(): void {
    this.animation?.cancel();
  }
}

/**
 * Gathers the moon's circles (the halo and those drawn on it) into one group, once per scene.
 * Null when the scene has no moon.
 */
function wrapMoon(svg: SVGSVGElement): SVGGElement | null {
  const existing = svg.querySelector<SVGGElement>('g.scene-moon');
  if (existing) return existing;

  const halo = svg.querySelector('circle[fill*="moonhalo"]');
  if (!halo) return null;
  const cx = Number(halo.getAttribute('cx')), cy = Number(halo.getAttribute('cy'));
  const parts: Element[] = [halo];
  for (let next = halo.nextElementSibling; next?.tagName === 'circle'; next = next.nextElementSibling) {
    const dx = Number(next.getAttribute('cx')) - cx, dy = Number(next.getAttribute('cy')) - cy;
    if (Math.hypot(dx, dy) > 40) break;
    parts.push(next);
  }

  const moon = svgElement('g', { class: 'scene-moon', 'data-cx': cx, 'data-cy': cy });
  halo.before(moon);
  moon.append(...parts);
  return moon;
}
