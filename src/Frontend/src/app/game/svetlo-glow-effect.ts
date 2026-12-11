import * as PIXI from 'pixi.js';

const GOLD        = 0xf59e0b;
const RAY_COUNT   = 12;
const RING_COUNT  = 3;
const CYCLE_S     = 1.8;
const RAY_ROT_SPD = Math.PI * 2 / 4; // full rotation every 4 s

export class SvetloGlowEffect {
  private readonly raysContainer: PIXI.Container;
  private readonly pulseRings: PIXI.Graphics[] = [];
  private readonly borderRing: PIXI.Graphics;
  private readonly badge: PIXI.Text;
  private readonly ticker: PIXI.Ticker;
  private elapsed  = 0;
  private rotation = 0;

  constructor(
    private readonly container: PIXI.Container,
    avatarRadius: number,
  ) {
    const avatarGraphic = container.getChildByLabel('avatar') as PIXI.Graphics | null;
    const insertAt = avatarGraphic ? container.getChildIndex(avatarGraphic) : 1;

    // Rotating rays (behind avatar)
    this.raysContainer = new PIXI.Container();
    const inner = avatarRadius + 6;
    const outer = avatarRadius + 22;
    for (let i = 0; i < RAY_COUNT; i++) {
      const a   = (i / RAY_COUNT) * Math.PI * 2;
      const ray = new PIXI.Graphics();
      ray
        .moveTo(Math.cos(a) * inner, Math.sin(a) * inner)
        .lineTo(Math.cos(a) * outer, Math.sin(a) * outer)
        .stroke({ width: 2.5, color: GOLD, alpha: 0.45 + 0.35 * Math.abs(Math.cos(i)) });
      this.raysContainer.addChild(ray);
    }
    container.addChildAt(this.raysContainer, insertAt);

    // Expanding pulse rings (inserted just after raysContainer)
    for (let i = 0; i < RING_COUNT; i++) {
      const ring = new PIXI.Graphics();
      ring.circle(0, 0, avatarRadius).stroke({ width: 2, color: GOLD, alpha: 1 });
      ring.alpha = 0;
      container.addChildAt(ring, insertAt + 1 + i);
      this.pulseRings.push(ring);
    }

    // Static gold border ring (topmost layer)
    this.borderRing = new PIXI.Graphics();
    this.borderRing
      .circle(0, 0, avatarRadius + 2)
      .stroke({ width: 3, color: GOLD, alpha: 1 });
    this.borderRing.label = 'svetlo-border';
    container.addChild(this.borderRing);

    // "СВЕТЛО" badge above the avatar
    this.badge = new PIXI.Text({
      text: 'СВЕТЛО',
      style: {
        fontFamily:   'Oswald, Georgia, sans-serif',
        fontSize:     11,
        fontWeight:   'bold' as const,
        fill:         GOLD,
        letterSpacing: 2,
        align:        'center' as const,
        dropShadow:   { color: 0x000000, blur: 4, distance: 1, alpha: 0.9 },
      },
    });
    this.badge.anchor.set(0.5, 1);
    this.badge.position.set(0, -(avatarRadius + 14));
    this.badge.label = 'svetlo-badge';
    container.addChild(this.badge);

    this.ticker = new PIXI.Ticker();
    this.ticker.add((ticker: PIXI.Ticker) => this._tick(ticker.deltaMS / 1000));
    this.ticker.start();
  }

  private _tick(dt: number): void {
    this.elapsed  += dt;
    this.rotation += dt * RAY_ROT_SPD;
    this.raysContainer.rotation = this.rotation;

    for (let i = 0; i < RING_COUNT; i++) {
      const t = ((this.elapsed + i * 0.6) % CYCLE_S) / CYCLE_S;
      this.pulseRings[i].scale.set(1 + t * 1.8);
      this.pulseRings[i].alpha = 0.8 * (1 - t);
    }

    const sin = Math.sin(this.elapsed * (Math.PI * 2 / CYCLE_S));
    this.borderRing.alpha = 0.6 + 0.4 * (0.5 + 0.5 * sin);
    this.badge.alpha      = 0.7 + 0.3 * sin;
  }

  destroy(): void {
    this.ticker.stop();
    this.ticker.destroy();

    this.raysContainer.parent?.removeChild(this.raysContainer);
    this.raysContainer.destroy({ children: true });

    for (const ring of this.pulseRings) {
      ring.parent?.removeChild(ring);
      ring.destroy();
    }

    this.borderRing.parent?.removeChild(this.borderRing);
    this.borderRing.destroy();

    this.badge.parent?.removeChild(this.badge);
    this.badge.destroy();
  }
}
