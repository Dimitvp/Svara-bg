import * as PIXI from 'pixi.js';
import gsap from 'gsap';

export type CoinDenom = '10st' | '20st' | '50st' | '1lv';

interface DenomSpec {
  radius: number;
  base:   number;
  mid:    number;
  hi:     number;
  rim:    number;
}

const SPECS: Record<CoinDenom, DenomSpec> = {
  '10st': { radius: 16, base: 0x9e9e9e, mid: 0xd0d0d0, hi: 0xf2f2f2, rim: 0x6a6a6a },
  '20st': { radius: 18, base: 0xa8a8a0, mid: 0xd4d4cc, hi: 0xeeeeea, rim: 0x686864 },
  '50st': { radius: 20, base: 0xb8860b, mid: 0xd4a828, hi: 0xf5d060, rim: 0x8b6914 },
  '1lv':  { radius: 22, base: 0xc8920d, mid: 0xe0b828, hi: 0xfee080, rim: 0x9a7010 },
};

export const COIN_MIN_RADIUS = 16;
export const COIN_MAX_RADIUS = 22;

const STACK_OFFSET = 3.5;

export function denomForAmount(amount: number): CoinDenom {
  if (amount >= 100) return '1lv';
  if (amount >= 50)  return '50st';
  if (amount >= 20)  return '20st';
  return '10st';
}

export function stackDepth(amount: number): number {
  if (amount <= 0)  return 0;
  if (amount < 10)  return 1;
  if (amount < 30)  return 2;
  if (amount < 60)  return 3;
  if (amount < 100) return 4;
  return 5;
}

export function stackTopY(amount: number, scale = 1): number {
  const depth = stackDepth(amount);
  return depth <= 1 ? 0 : -(depth - 1) * STACK_OFFSET * scale;
}

function mul(color: number, f: number): number {
  const r = Math.min(255, Math.round(((color >> 16) & 0xff) * f));
  const g = Math.min(255, Math.round(((color >>  8) & 0xff) * f));
  const b = Math.min(255, Math.round(( color        & 0xff) * f));
  return (r << 16) | (g << 8) | b;
}

function drawCoin(
  g:         PIXI.Graphics,
  spec:      DenomSpec,
  R:         number,
  darken:    number,
  sideStrip: boolean,
): void {
  const base = mul(spec.base, darken);
  const mid  = mul(spec.mid,  darken);
  const hi   = mul(spec.hi,   darken);
  const rim  = mul(spec.rim,  darken);

  // Body: base + metallic mid highlight + small top-left spot
  g.circle(0, 0, R).fill({ color: base });
  g.circle(-R * 0.10, -R * 0.10, R * 0.85).fill({ color: mid, alpha: 0.55 });
  g.circle(-R * 0.32, -R * 0.32, R * 0.40).fill({ color: hi, alpha: 0.62 });

  // Rim stroke
  g.circle(0, 0, R).stroke({ width: Math.max(1, R * 0.10), color: rim });

  // 8 star dots near rim
  const starDotR = Math.max(0.7, R * 0.052);
  const starDist = R * 0.74;
  const starCol  = mul(rim, 0.80);
  for (let i = 0; i < 8; i++) {
    const a = (i * Math.PI * 2) / 8;
    g.circle(Math.cos(a) * starDist, Math.sin(a) * starDist, starDotR)
     .fill({ color: starCol, alpha: 0.55 });
  }

  // Center diamond detail: 4 dots
  const dotR = Math.max(0.9, R * 0.058);
  const dotD = R * 0.27;
  const dotC = mul(base, 0.72);
  g.circle(0,    -dotD, dotR).fill({ color: dotC, alpha: 0.50 });
  g.circle(dotD,  0,    dotR).fill({ color: dotC, alpha: 0.50 });
  g.circle(0,     dotD, dotR).fill({ color: dotC, alpha: 0.50 });
  g.circle(-dotD, 0,    dotR).fill({ color: dotC, alpha: 0.50 });

  // Top-edge arc highlight — 60° arc centred on 12 o'clock
  const arcR   = R - 1;
  const startA = -Math.PI * 2 / 3;
  const endA   = -Math.PI / 3;
  g.moveTo(Math.cos(startA) * arcR, Math.sin(startA) * arcR);
  g.arc(0, 0, arcR, startA, endA);
  g.stroke({ width: 1.5, color: 0xffffff, alpha: darken * 0.52 });

  // Bottom-edge arc shadow — 60° arc centred on 6 o'clock
  const botStartA = Math.PI / 3;
  const botEndA   = Math.PI * 2 / 3;
  g.moveTo(Math.cos(botStartA) * arcR, Math.sin(botStartA) * arcR);
  g.arc(0, 0, arcR, botStartA, botEndA);
  g.stroke({ width: 2, color: 0x000000, alpha: darken * 0.32 });

  // Side strip: shows coin-edge thickness between layers
  if (sideStrip) {
    const sw = Math.max(2.5, R * 0.18);
    g.rect(R - sw * 0.5, 0, sw, STACK_OFFSET + 1).fill({ color: mul(base, 0.52), alpha: 0.88 });
  }
}

function buildShadow(R: number, scale: number): PIXI.Graphics {
  const g  = new PIXI.Graphics();
  const sx = R * 0.06 * scale;
  const sy = STACK_OFFSET * 0.3 * scale;
  // Very squished ellipses: width ≈ coin diameter, height ≈ 0.22–0.15 of radius
  for (const l of [
    { sw: 1.15, sh: 0.22, a: 0.06 },
    { sw: 1.00, sh: 0.17, a: 0.10 },
    { sw: 0.87, sh: 0.14, a: 0.13 },
    { sw: 0.74, sh: 0.11, a: 0.15 },
  ]) {
    g.ellipse(sx, sy, R * l.sw, R * l.sh).fill({ color: 0x000000, alpha: l.a });
  }
  return g;
}

export function buildCoinStack(
  amount:      number,
  scaleFactor  = 1.0,
  minDepth     = 0,
): PIXI.Container {
  const c     = new PIXI.Container();
  const depth = Math.max(minDepth, stackDepth(amount));
  if (depth === 0) return c;

  const denom = denomForAmount(amount);
  const spec  = SPECS[denom];
  const R     = spec.radius * scaleFactor;
  const yOff  = STACK_OFFSET * scaleFactor;

  c.addChild(buildShadow(R, scaleFactor));

  for (let layer = 0; layer < depth; layer++) {
    const darken = depth === 1 ? 1.0 : 0.55 + (layer / (depth - 1)) * 0.45;
    const isTop  = layer === depth - 1;

    if (isTop) {
      // Top coin gets a text label overlay
      const wrapper = new PIXI.Container();
      wrapper.y = -(layer * yOff);

      const g = new PIXI.Graphics();
      drawCoin(g, spec, R, darken, false);
      wrapper.addChild(g);

      const isGold    = denom === '50st' || denom === '1lv';
      const valueStr  = denom === '1lv' ? '1' : denom.replace('st', '');
      const textColor = isGold ? 0x3a1a00 : 0x2a2a2a;
      const monoFont  = 'JetBrains Mono, Courier New, monospace';
      const valSize   = Math.round(R * 0.62);
      const valY      = -R * 0.15;

      // Emboss: white highlight at +1,+1
      const emboss = new PIXI.Text({
        text: valueStr,
        style: { fontFamily: monoFont, fontSize: valSize, fontWeight: 'bold',
                 fill: 0xffffff, align: 'center' },
      });
      emboss.anchor.set(0.5);
      emboss.x = 1; emboss.y = valY + 1; emboss.alpha = 0.30;
      wrapper.addChild(emboss);

      // Main value text
      const valueTxt = new PIXI.Text({
        text: valueStr,
        style: { fontFamily: monoFont, fontSize: valSize, fontWeight: 'bold',
                 fill: textColor, align: 'center' },
      });
      valueTxt.anchor.set(0.5);
      valueTxt.y = valY; valueTxt.alpha = 0.90;
      wrapper.addChild(valueTxt);

      // "СТОТИНКИ" / "ЛВ" label below value
      const unitStr = denom === '1lv' ? 'ЛВ' : 'СТОТИНКИ';
      const unitTxt = new PIXI.Text({
        text: unitStr,
        style: { fontFamily: monoFont, fontSize: Math.round(R * 0.22),
                 fontWeight: 'normal', fill: textColor, align: 'center' },
      });
      unitTxt.anchor.set(0.5);
      unitTxt.y = R * 0.50; unitTxt.alpha = 0.72;
      wrapper.addChild(unitTxt);

      c.addChild(wrapper);
    } else {
      const g = new PIXI.Graphics();
      drawCoin(g, spec, R, darken, true);
      g.y = -(layer * yOff);
      c.addChild(g);
    }
  }

  return c;
}

const COIN_RISE_SECONDS = 0.30;
const COIN_FALL_SECONDS = 0.28;
/** From launch to landing, so a coin's sound can land with it. */
export const COIN_FLIGHT_SECONDS = COIN_RISE_SECONDS + COIN_FALL_SECONDS;

export function animateCoinToPot(
  animLayer: PIXI.Container,
  fromX:     number,
  fromY:     number,
  toX:       number,
  toY:       number,
  amount:    number,
  delay    = 0,
): void {
  const denom = denomForAmount(amount);
  const spec  = SPECS[denom];
  const g     = new PIXI.Graphics();
  drawCoin(g, spec, spec.radius, 1.0, false);
  g.x = fromX; g.y = fromY;
  animLayer.addChild(g);

  const midX  = (fromX + toX) / 2;
  const dist  = Math.sqrt((toX - fromX) ** 2 + (toY - fromY) ** 2) || 1;
  const peakY = (fromY + toY) / 2 - Math.min(dist * 0.45, 110);

  const tl = gsap.timeline({ delay });
  tl.to(g, { x: midX, y: peakY, rotation: Math.PI,   duration: COIN_RISE_SECONDS, ease: 'power2.out' });
  tl.to(g, {
    x: toX + (Math.random() - 0.5) * 14,
    y: toY + (Math.random() - 0.5) * 14,
    rotation: Math.PI * 2.2,
    duration: COIN_FALL_SECONDS, ease: 'power2.in',
  });
  tl.to(g.scale, { x: 1.15, y: 1.15, duration: 0.07, ease: 'none' });
  tl.to(g.scale, {
    x: 1.0, y: 1.0, duration: 0.10, ease: 'power2.out',
    onComplete: () => {
      gsap.to(g, {
        alpha: 0, duration: 0.2, delay: 0.08,
        onComplete: () => { animLayer.removeChild(g); g.destroy(); },
      });
    },
  });
}
