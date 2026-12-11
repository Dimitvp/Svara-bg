import * as PIXI from 'pixi.js';
import { BlurFilter } from 'pixi.js';
import gsap from 'gsap';
import {
  buildCoinStack, animateCoinToPot, stackTopY,
  COIN_MAX_RADIUS, COIN_FLIGHT_SECONDS,
} from './coin-graphics';
import type { SoundCue } from '../shared/sound/sound-cues';
import { SvetloGlowEffect } from './svetlo-glow-effect';
import { FILIGREE_SVG, CHECHAK_STAMP_SVG, KING_FIG_SVG, QUEEN_FIG_SVG, JACK_FIG_SVG } from './card-assets';
import { CARD_H, CARD_W, Point, SeatDecorations, SeatLayout, TableGeometry, tableGeometry } from './layout/seat-layout';
import { EllipseSeatLayout } from './layout/ellipse-seat-layout';

const CARD_R = 5;
// The deck is riffled (see the 'shuffle' sound) before the cards fly out.
const SHUFFLE_SECONDS = 0.85;
const CARDS_PER_HAND  = 3;
// Teal of the house-bot "БОТ" badge — matches .svara-players-overlay__bot in styles.scss.
const BOT_BADGE_COLOR = 0x2dd4bf;

// ── Interfaces ────────────────────────────────────────────────────────────────
export interface RenderSeat {
  position:       number;
  displayName:    string;
  avatarUrl?:     string | null;
  avatarOffsetX?: number | null;
  avatarOffsetY?: number | null;
  avatarZoom?:    number | null;
  chips:          number;
  chipsWagered:   number;
  status:         string;
  hasHand:        boolean;
  isDealer:       boolean;
  isMe:           boolean;
  isCurrentActor: boolean;
  revealedCards:  { suit: string; rank: string }[] | null;
  /** The shown hand's score, as the player's own hand shows it; null while the cards are hidden. */
  revealedScore:  number | null;
  isBlind:        boolean;
  blindBetAmount: number;
  isBot:          boolean;
}

export interface RenderState {
  phase:          string;
  pot:            number;
  dealerPosition: number | null;
  myPosition:     number;
  currentActorId: string | null;
  seats:          RenderSeat[];
}

export interface SeatScreenPosition {
  position: number;
  x:        number;
  y:        number;
}

// ── Renderer ──────────────────────────────────────────────────────────────────
export class TableRenderer {
  private app!:              PIXI.Application;
  private floorShadow!:      PIXI.Graphics;
  private tableLegs!:        PIXI.Graphics;
  private tableBody!:        PIXI.Graphics;
  private feltLayer!:        PIXI.Graphics;
  private noiseDots!:        PIXI.Graphics;
  private feltVignette!:     PIXI.Graphics;
  private feltCenter!:       PIXI.Graphics;
  private tableRim!:         PIXI.Graphics;
  private seatsLayer!:       PIXI.Container;
  private potCoinsLayer!:    PIXI.Container;
  private potLabelBg!:       PIXI.Graphics;
  private potText!:          PIXI.Text;
  private animLayer!:        PIXI.Container;
  private celebrationLayer!: PIXI.Container;
  private _svarkaTimeouts: ReturnType<typeof setTimeout>[] = [];

  private _onResize: (() => void) | null = null;
  private _resizeObserver: ResizeObserver | null = null;
  private _initialized = false;
  private seatContainers   = new Map<number, PIXI.Container>();
  private prevHasHand      = new Map<number, boolean>();
  private prevChipsWagered = new Map<number, number>();
  private prevSeatStatus   = new Map<number, string>();
  private prevShown        = new Map<number, boolean>();
  private svetloEffects    = new Map<number, SvetloGlowEffect>();
  private _myPosition      = -1;
  private _avatarTextures  = new Map<string, PIXI.Texture | 'loading' | 'failed'>();
  private _lastState: RenderState | null = null;
  private _layout: SeatLayout = new EllipseSeatLayout();

  private _filTex:  PIXI.Texture | null = null;
  private _stampTex: PIXI.Texture | null = null;
  private _kingTex:  PIXI.Texture | null = null;
  private _queenTex: PIXI.Texture | null = null;
  private _jackTex:  PIXI.Texture | null = null;

  onSeatEnter?:     (position: number, clientX: number, clientY: number) => void;
  onSeatLeave?:     () => void;
  onSeatClick?:     (position: number, clientX: number, clientY: number) => void;
  onSeatPositions?: (positions: SeatScreenPosition[]) => void;
  /** A sound that belongs to an animation: `delay` in seconds, `pan` from -1 (left) to 1 (right). */
  onSound?:         (cue: SoundCue, delay: number, pan: number) => void;

  async init(canvas: HTMLCanvasElement): Promise<void> {
    const app = new PIXI.Application();
    await app.init({
      canvas,
      // Transparent so the animated scene behind the canvas (game-table.html) shows through.
      backgroundAlpha: 0,
      antialias:   true,
      autoDensity: true,
      resolution:  window.devicePixelRatio ?? 1,
      resizeTo:    canvas.parentElement ?? window,
    });
    // Only a fully initialised Application is kept: PixiJS's destroy() throws on one whose
    // init() failed (e.g. the lazy WebGL chunk never arrived), so destroy() below can't be
    // made safe any other way.
    this.app = app;

    // Layer 1: floor shadow (blurred ellipse under the whole table)
    this.floorShadow = new PIXI.Graphics();
    this.floorShadow.filters = [new BlurFilter({ strength: 22 })];
    this.app.stage.addChild(this.floorShadow);

    // Layer 2: table legs (below the felt)
    this.tableLegs = new PIXI.Graphics();
    this.app.stage.addChild(this.tableLegs);

    // Layer 3: table body side (3D depth strip at bottom)
    this.tableBody = new PIXI.Graphics();
    this.app.stage.addChild(this.tableBody);

    // Layer 4: felt oval
    this.feltLayer = new PIXI.Graphics();
    this.app.stage.addChild(this.feltLayer);

    // Layer 5: felt grain texture
    this.noiseDots = new PIXI.Graphics();
    this.app.stage.addChild(this.noiseDots);

    // Layer 6: dark vignette at felt edges (BlurFilter turns the stroke into a smooth gradient)
    this.feltVignette = new PIXI.Graphics();
    this.feltVignette.filters = [new BlurFilter({ strength: 22 })];
    this.app.stage.addChild(this.feltVignette);

    // Layer 7: single soft center highlight (blurred)
    this.feltCenter = new PIXI.Graphics();
    this.feltCenter.filters = [new BlurFilter({ strength: 30 })];
    this.feltCenter.blendMode = 'add';
    this.app.stage.addChild(this.feltCenter);

    // Layer 8: wood rim
    this.tableRim = new PIXI.Graphics();
    this.app.stage.addChild(this.tableRim);

    // Layer 9: pot coin stack — drawn BEFORE seats so a seat's own info (bet label,
    // avatar, cards) always renders on top if the two ever overlap. The pot is
    // clamped to stay clear of seats in the common case (see update()), but a seat's
    // own data should win any residual overlap, not get silently painted over.
    this.potCoinsLayer = new PIXI.Container();
    this.app.stage.addChild(this.potCoinsLayer);

    // Layer 10: pot label — a solid pill behind the text guarantees contrast against
    // the coin stack's own printed denomination (e.g. "20 СТОТИНКИ" on the top chip),
    // which otherwise sits right underneath and reads as visual noise/duplication.
    this.potLabelBg = new PIXI.Graphics();
    this.app.stage.addChild(this.potLabelBg);

    this.potText = new PIXI.Text({
      text: '',
      style: {
        fontFamily: '"JetBrains Mono", "Courier New", monospace',
        fontSize:   16,
        fill:       0xffd54a,
        fontWeight: 'bold',
        align:      'center',
        dropShadow: { color: 0x000000, blur: 3, distance: 1, alpha: 0.85 },
      },
    });
    this.potText.anchor.set(0.5);
    this.app.stage.addChild(this.potText);

    // Layer 11: seats — on top of the pot (see above)
    this.seatsLayer = new PIXI.Container();
    this.app.stage.addChild(this.seatsLayer);

    // Layer 13: flying coin animations (top-most)
    this.animLayer = new PIXI.Container();
    this.app.stage.addChild(this.animLayer);

    this.celebrationLayer = new PIXI.Container();
    this.celebrationLayer.zIndex = 999;
    this.app.stage.addChild(this.celebrationLayer);

    this._loadCardTextures().catch(() => { /* non-fatal; cards fall back to basic draw */ });

    for (let i = 0; i < 9; i++) this.buildSeatContainer(i);

    this.drawScene();
    this._onResize = () => {
      if (!this.app?.renderer) return;
      this.relayout();
    };
    this.app.renderer.on('resize', this._onResize);

    this._initialized = true;
    const observeParent = canvas.parentElement;
    if (observeParent && typeof ResizeObserver !== 'undefined') {
      this._resizeObserver = new ResizeObserver(() => { this._handleParentResize(); });
      this._resizeObserver.observe(observeParent);
    }
  }

  // ── Card SVG texture loading ──────────────────────────────────────────────
  private async _loadCardTextures(): Promise<void> {
    const load = (id: string, svg: string) => {
      const url = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
      return PIXI.Assets.load({ alias: id, src: url }) as Promise<PIXI.Texture>;
    };
    [this._filTex, this._stampTex, this._kingTex, this._queenTex, this._jackTex] =
      await Promise.all([
        load('card-fil',   FILIGREE_SVG),
        load('card-stamp', CHECHAK_STAMP_SVG),
        load('card-king',  KING_FIG_SVG),
        load('card-queen', QUEEN_FIG_SVG),
        load('card-jack',  JACK_FIG_SVG),
      ]);
  }

  // ── Filigree baroque corners ──────────────────────────────────────────────
  private _addFiligreeCorners(wrap: PIXI.Container, x0: number, y0: number): void {
    if (!this._filTex) return;
    const S = 11, O = 1;
    const corners = [
      { x: x0 + O,           y: y0 + O,            fx: 1,  fy: 1  },
      { x: x0 + CARD_W - O,  y: y0 + O,            fx: -1, fy: 1  },
      { x: x0 + O,           y: y0 + CARD_H - O,   fx: 1,  fy: -1 },
      { x: x0 + CARD_W - O,  y: y0 + CARD_H - O,   fx: -1, fy: -1 },
    ];
    for (const { x, y, fx, fy } of corners) {
      const spr = new PIXI.Sprite(this._filTex);
      spr.width = S; spr.height = S;
      if (fx < 0) spr.scale.x = -spr.scale.x;
      if (fy < 0) spr.scale.y = -spr.scale.y;
      spr.anchor.set(0, 0);
      spr.x = x; spr.y = y;
      wrap.addChild(spr);
    }
  }

  // ── Court card split-figure (top half + mirrored bottom half) ─────────────
  private _drawCourtFigure(wrap: PIXI.Container, rank: string, x0: number, y0: number): void {
    const tex = rank === 'King' ? this._kingTex : rank === 'Queen' ? this._queenTex : this._jackTex;
    if (!tex) return;

    const FIG_X  = x0 + 3;
    const FIG_Y  = y0 + 9;
    const FIG_W  = CARD_W - 6;
    const FIG_H  = CARD_H - 20;
    const HALF_H = Math.floor((FIG_H - 1) / 2);
    const sW     = FIG_W;
    const sH     = 130 * (FIG_W / 100);

    // Top half
    const topClip = new PIXI.Container();
    topClip.x = FIG_X; topClip.y = FIG_Y;
    const topMask = new PIXI.Graphics().rect(0, 0, FIG_W, HALF_H).fill(0xffffff);
    topClip.mask = topMask;
    topClip.addChild(topMask);
    const topSpr = new PIXI.Sprite(tex);
    topSpr.width = sW; topSpr.height = sH;
    topSpr.anchor.set(0.5, 0.5);
    topSpr.x = FIG_W / 2; topSpr.y = sH / 2;
    topClip.addChild(topSpr);
    wrap.addChild(topClip);

    // Divider with diamond end-caps
    const divY = FIG_Y + HALF_H;
    const dg = new PIXI.Graphics();
    dg.rect(FIG_X + 3, divY, FIG_W - 6, 1).fill({ color: 0x9a6a14, alpha: 0.6 });
    const D = 2;
    dg.poly([FIG_X + 2, divY, FIG_X + 2 + D, divY - D, FIG_X + 2 + D * 2, divY, FIG_X + 2 + D, divY + D])
      .fill({ color: 0x9a6a14, alpha: 0.8 });
    dg.poly([FIG_X + FIG_W - 2 - D * 2, divY, FIG_X + FIG_W - 2 - D, divY - D, FIG_X + FIG_W - 2, divY, FIG_X + FIG_W - 2 - D, divY + D])
      .fill({ color: 0x9a6a14, alpha: 0.8 });
    wrap.addChild(dg);

    // Bottom half (rotated 180° — shows lower body inverted, traditional card style)
    const botClip = new PIXI.Container();
    botClip.x = FIG_X; botClip.y = FIG_Y + HALF_H + 1;
    const botMask = new PIXI.Graphics().rect(0, 0, FIG_W, HALF_H).fill(0xffffff);
    botClip.mask = botMask;
    botClip.addChild(botMask);
    const botSpr = new PIXI.Sprite(tex);
    botSpr.width = sW; botSpr.height = sH;
    botSpr.anchor.set(0.5, 0.5);
    botSpr.rotation = Math.PI;
    botSpr.x = FIG_W / 2; botSpr.y = sH / 2;
    botClip.addChild(botSpr);
    wrap.addChild(botClip);
  }

  // ── Chechak halo stamp ────────────────────────────────────────────────────
  private _drawChechakStamp(wrap: PIXI.Container, x0: number, y0: number): void {
    const STAMP = 26;
    if (this._stampTex) {
      const spr = new PIXI.Sprite(this._stampTex);
      spr.width = STAMP; spr.height = STAMP;
      spr.anchor.set(0.5, 0.5);
      spr.x = 0; spr.y = y0 + 5 + STAMP / 2;
      wrap.addChild(spr);
    } else {
      // Fallback: plain ring
      const g = new PIXI.Graphics();
      g.circle(0, y0 + 5 + STAMP / 2, STAMP / 2)
       .stroke({ width: 1.5, color: 0xf59e0b, alpha: 0.85 });
      wrap.addChild(g);
    }
  }

  // ── Geometry ──────────────────────────────────────────────────────────────
  private get geometry(): TableGeometry {
    return tableGeometry(this.app?.screen?.width ?? 800, this.app?.screen?.height ?? 600);
  }
  private get cx() { return this.geometry.cx; }
  private get cy() { return this.geometry.cy; }
  private get rx() { return this.geometry.rx; }
  private get ry() { return this.geometry.ry; }

  /** Moves the seats to another layout and redraws, as a resize does. */
  setLayout(layout: SeatLayout): void {
    if (layout === this._layout) return;
    this._layout = layout;
    this.relayout();
  }

  // ── Resize for parent-size changes (e.g. Kibik grid class switch) ────────
  private _handleParentResize(): void {
    if (!this._initialized) return;
    if (!this.app?.renderer) return;
    const parent = this.app.canvas.parentElement;
    if (!parent) return;
    const w = parent.clientWidth;
    const h = parent.clientHeight;
    if (w <= 0 || h <= 0) return;
    // Skip when resizeTo already handled this (both mechanisms fired for same event)
    const res = this.app.renderer.resolution;
    if (this.app.renderer.width === w * res && this.app.renderer.height === h * res) return;
    this.app.renderer.resize(w, h);
    this.relayout();
  }

  /**
   * Redraws for a new size or seat layout. A deal still flying would keep steering each seat's
   * cards to where they belonged before (GSAP holds its own target), so it lands first.
   */
  private relayout(): void {
    for (const c of this.seatContainers.values()) {
      const cardsC = c.getChildByLabel('cards');
      if (cardsC) gsap.getTweensOf(cardsC).forEach(tween => tween.progress(1).kill());
    }
    this.drawScene();
    if (this._lastState) this.update(this._lastState);
  }

  // ── Main redraw ───────────────────────────────────────────────────────────
  private drawScene(): void {
    if (!this.app?.renderer) return;
    this.drawFloorShadow();
    this.drawTableLegs();
    this.drawTableBody();
    this.drawFelt();
    this.drawNoiseDots();
    this.drawFeltVignette();
    this.drawFeltCenter();
    this.drawTableRim();
    this.potText.x       = this.cx;
    this.potCoinsLayer.x = this.cx;
    this.potCoinsLayer.y = this.cy;
    for (let pos = 0; pos < 9; pos++) {
      const c = this.seatContainers.get(pos);
      if (c) { const { x, y } = this.seatCoords(pos, -1); c.x = x; c.y = y; }
    }
  }

  // ── Floor shadow (large blurred ellipse below the table) ──────────────────
  private drawFloorShadow(): void {
    const { cx, cy, rx, ry } = this;
    this.floorShadow.clear();
    this.floorShadow.ellipse(cx + 6, cy + 18, rx * 1.12, ry * 1.10)
      .fill({ color: 0x000000, alpha: 0.55 });
    this.floorShadow.ellipse(cx + 3, cy + 12, rx * 1.06, ry * 1.04)
      .fill({ color: 0x000000, alpha: 0.30 });
  }

  // ── Table legs ────────────────────────────────────────────────────────────
  private drawTableLegs(): void {
    const { cx, cy, rx, ry } = this;
    const g = this.tableLegs;
    g.clear();

    // Rim ellipse dimensions (matches drawTableRim inner)
    const rimRx = rx + 6;
    const rimRy = ry + 6;

    // 4 leg X positions (proportional so they scale with table size)
    const legXs = [cx - rx * 0.58, cx - rx * 0.19, cx + rx * 0.19, cx + rx * 0.58];

    const topW  = 22;  // leg width at table rim
    const botW  = 14;  // leg width at floor
    const legH  = 55;  // visible leg height

    // Bottom edge of rim ellipse at a given x  (+ 11 for rim stroke half-width)
    const rimBottomY = (lx: number) => {
      const t = Math.min(1, Math.abs((lx - cx) / rimRx));
      return cy + rimRy * Math.sqrt(1 - t * t) + 11;
    };

    for (const lx of legXs) {
      const topY = rimBottomY(lx);
      const botY = topY + legH;

      // Main trapezoid body — dark concrete
      g.poly([lx - topW / 2, topY, lx + topW / 2, topY,
              lx + botW / 2, botY, lx - botW / 2, botY])
       .fill({ color: 0x1a1f2e });

      // Left highlight edge
      g.moveTo(lx - topW / 2, topY); g.lineTo(lx - botW / 2, botY);
      g.stroke({ width: 1.5, color: 0x2a3142, alpha: 0.70 });

      // Right shadow edge
      g.moveTo(lx + topW / 2, topY); g.lineTo(lx + botW / 2, botY);
      g.stroke({ width: 1.5, color: 0x07080f, alpha: 0.80 });

      // Foot pad at floor
      g.roundRect(lx - botW / 2 - 3, botY - 4, botW + 6, 8, 2)
       .fill({ color: 0x0a0c14 });
    }

    // Horizontal crossbar connecting all 4 legs at 65% down their height
    const topYLeft = rimBottomY(legXs[0]);
    const crossY   = topYLeft + legH * 0.65;
    const barX0    = legXs[0] + botW / 2;
    const barX1    = legXs[3] - botW / 2;
    g.rect(barX0, crossY - 3, barX1 - barX0, 6).fill({ color: 0x11141e });
    g.moveTo(barX0, crossY - 3); g.lineTo(barX1, crossY - 3);
    g.stroke({ width: 1, color: 0x2a3142, alpha: 0.60 });
  }

  // ── Table body (3D side depth visible at the bottom) ──────────────────────
  private drawTableBody(): void {
    const { cx, cy, rx, ry } = this;
    this.tableBody.clear();
    // Dark ellipses offset downward — visible at the bottom edge below the felt
    this.tableBody.ellipse(cx, cy + 18, rx + 5, ry + 12).fill({ color: 0x050709 });
    this.tableBody.ellipse(cx, cy + 12, rx + 7, ry +  9).fill({ color: 0x0a0c14, alpha: 0.80 });
    this.tableBody.ellipse(cx, cy +  6, rx + 8, ry +  5).fill({ color: 0x11141e, alpha: 0.55 });
  }

  // ── Felt oval — midnight navy ellipse, simulates the design radial gradient ──
  private drawFelt(): void {
    const { cx, cy, rx, ry } = this;
    this.feltLayer.clear();
    // Outer (darkest) → inner (slightly brighter midnight blue)
    this.feltLayer.ellipse(cx, cy, rx, ry).fill({ color: 0x02040a });
    this.feltLayer.ellipse(cx, cy, rx * 0.80, ry * 0.80).fill({ color: 0x060812, alpha: 0.85 });
    this.feltLayer.ellipse(cx, cy, rx * 0.55, ry * 0.55).fill({ color: 0x0a1426, alpha: 0.75 });
  }

  // ── Felt grain texture ─────────────────────────────────────────────────────
  private drawNoiseDots(): void {
    const { cx, cy, rx, ry } = this;
    this.noiseDots.clear();
    let s = 42;
    const rand = () => { s = (s * 1664525 + 1013904223) & 0x7fffffff; return s / 0x7fffffff; };
    for (let i = 0; i < 180; i++) {
      const angle = rand() * Math.PI * 2;
      const r     = Math.sqrt(rand()) * 0.92;
      const x     = cx + rx * r * Math.cos(angle);
      const y     = cy + ry * r * Math.sin(angle);
      const dr    = rand() * 0.9 + 0.2;
      this.noiseDots.circle(x, y, dr).fill({ color: 0x000000, alpha: 0.04 });
    }
  }

  // ── Felt vignette (dark at edges, smooth gradient via blur) ──────────────
  private drawFeltVignette(): void {
    const { cx, cy, rx, ry } = this;
    this.feltVignette.clear();
    // One wide stroke at the rim radius — BlurFilter blurs it into a smooth
    // radial darkening rather than a sharp ring.
    this.feltVignette.ellipse(cx, cy, rx * 0.88, ry * 0.88)
      .stroke({ width: rx * 0.42, color: 0x000000, alpha: 0.38 });
  }

  // ── Felt center highlight (subtle blue glow, BlurFilter) ─────────────────
  private drawFeltCenter(): void {
    const { cx, cy, rx, ry } = this;
    this.feltCenter.clear();
    this.feltCenter.ellipse(cx, cy, rx * 0.32, ry * 0.32)
      .fill({ color: 0x1e3a6e, alpha: 0.30 });
  }

  // ── Wood rim (22px two-tone) ──────────────────────────────────────────────
  private drawTableRim(): void {
    const { cx, cy, rx, ry } = this;
    this.tableRim.clear();

    // Outer drop shadow
    this.tableRim.ellipse(cx + 3, cy + 7, rx + 16, ry + 16)
      .stroke({ width: 5, color: 0x000000, alpha: 0.28 });

    // Dark concrete base — full rim thickness
    this.tableRim.ellipse(cx, cy, rx + 6, ry + 6)
      .stroke({ width: 22, color: 0x1a1f2e });

    // Lighter concrete face (light from upper-left)
    this.tableRim.ellipse(cx - 2, cy - 3, rx + 6, ry + 6)
      .stroke({ width: 13, color: 0x2a3142, alpha: 0.68 });

    // Top-left catch-light
    this.tableRim.ellipse(cx - 4, cy - 5, rx + 5, ry + 5)
      .stroke({ width: 4, color: 0x4a5168, alpha: 0.40 });

    // Inner edge highlight (table surface side of rim)
    this.tableRim.ellipse(cx - 1, cy - 1, rx - 1, ry - 1)
      .stroke({ width: 1.5, color: 0x3a4256, alpha: 0.52 });

    // Outer grounding line (floor side of rim)
    this.tableRim.ellipse(cx + 1, cy + 2, rx + 17, ry + 17)
      .stroke({ width: 1.5, color: 0x000000, alpha: 0.20 });
  }

  // ── State updates ─────────────────────────────────────────────────────────
  update(state: RenderState): void {
    if (!this.app?.renderer) return;

    // The first state is the table as found (on opening or reloading it), not something
    // happening now, so it is drawn silently and dealt at once.
    const live       = this._lastState !== null;
    const dealtTo: { position: number; x: number; y: number }[] = [];
    this._lastState  = state;
    this._myPosition = state.myPosition;
    const scale   = this.coinScale(state.seats.length);
    const playerSF = 1.0 * scale;
    const potSF    = 1.35 * scale;

    const seatPositions: SeatScreenPosition[] = [];

    const showPot = state.pot > 0 && !['None', 'Waiting', 'Complete'].includes(state.phase);
    this.potText.text    = showPot ? `Поста: ${Math.round(state.pot)} ст.` : '';
    this.potText.visible = showPot;
    this.potLabelBg.visible = showPot;
    this.potCoinsLayer.visible = showPot;
    this.potText.x = this.cx;
    // Clear the coin stack itself (denom radius + a bit of its own printed label).
    const desiredPotOffset = COIN_MAX_RADIUS * potSF + 24 - stackTopY(state.pot, potSF);
    // No seat's own bet label reaches past 58% of that seat's distance to centre
    // (see the matching cap in updateOccupiedSeat) — the pot must stay well inside
    // that reserved 42%, on every seat's line, not just the seat directly north.
    const seatMinDistance  = this._layout.minSeatDistance(this.geometry);
    const maxSafePotOffset = seatMinDistance * 0.30;
    const potOffset = Math.min(desiredPotOffset, maxSafePotOffset);
    this.potText.y = this.cy - potOffset;
    this.potCoinsLayer.y = this.cy;
    this.updatePotCoins(state.pot, potSF);
    this.paintLabelPill(this.potLabelBg, this.potText, 10, 5);

    for (let pos = 0; pos < 9; pos++) {
      const { x, y } = this.seatCoords(pos, state.myPosition);
      const c = this.seatContainers.get(pos)!;
      c.x = x; c.y = y;

      const seat        = state.seats.find(s => s.position === pos);
      const prevWagered = this.prevChipsWagered.get(pos) ?? 0;
      const newWagered  = seat?.chipsWagered ?? 0;

      // Only animate bets during active betting phases. In Complete/None the final call
      // may appear as a CW jump (it was never broadcast separately before CompleteRound),
      // which would trigger a spurious animation. Resetting prevChipsWagered to 0 on
      // Complete/None ensures the next round's ante animation fires correctly.
      const isBettingPhase = ['BlindBet', 'NormalBet', 'LightBet'].includes(state.phase);
      if (isBettingPhase && newWagered > prevWagered && newWagered > 0) {
        const betDiff   = newWagered - prevWagered;
        const coinCount = Math.min(3, Math.max(1, Math.ceil(betDiff / 20)));
        for (let i = 0; i < coinCount; i++) {
          animateCoinToPot(
            this.animLayer,
            x + (Math.random() - 0.5) * 14,
            y + (Math.random() - 0.5) * 14,
            this.cx, this.cy, betDiff, i * 0.08,
          );
          if (live) this.sound('coin', i * 0.08 + COIN_FLIGHT_SECONDS, this.cx);
        }
      }
      const isRoundOver = state.phase === 'Complete' || state.phase === 'None';
      this.prevChipsWagered.set(pos, isRoundOver ? 0 : newWagered);

      if (seat) {
        seatPositions.push({ position: pos, x, y });
        this.updateOccupiedSeat(seat, x, y, state.dealerPosition, playerSF);
        const hadHand = this.prevHasHand.get(pos) ?? false;
        if (seat.hasHand && !hadHand) dealtTo.push({ position: pos, x, y });
        this.prevHasHand.set(pos, seat.hasHand);
        // My own cards are always face-up to me; the sound is for someone else's being shown.
        const shown = !seat.isMe && !!seat.revealedCards?.length;
        if (live && shown && !this.prevShown.get(pos)) this.sound('reveal', 0, x);
        this.prevShown.set(pos, shown);
      } else {
        this.updateEmptySlot(pos);
        this.prevHasHand.set(pos, false);
        this.prevShown.set(pos, false);
      }

      // Svetlo glow effect lifecycle
      const prevStatus = this.prevSeatStatus.get(pos) ?? '';
      const currStatus = seat?.status ?? '';
      if (currStatus === 'Light' && prevStatus !== 'Light') {
        this._startSvetloEffect(pos, c);
        if (live) this.sound('svetlo', 0, x);
      } else if (prevStatus === 'Light' && currStatus !== 'Light') {
        this._removeSvetloEffect(pos);
      }
      if (live && currStatus === 'Folded' && prevStatus !== 'Folded') this.sound('fold', 0, x);
      if (live && currStatus && !prevStatus) this.sound('seat', 0, x);
      this.prevSeatStatus.set(pos, currStatus);
    }

    this.dealTo(dealtTo, live);
    this.onSeatPositions?.(seatPositions);
  }

  /** Cards fly to every newly dealt seat; in a live deal, after the deck has been riffled. */
  private dealTo(seats: { position: number; x: number; y: number }[], live: boolean): void {
    if (!seats.length) return;
    const start = live ? SHUFFLE_SECONDS : 0;
    if (live) this.sound('shuffle', 0, this.cx);
    for (const { position, x, y } of seats) {
      const delay = start + position * 0.06;
      this.animateDeal(position, x, y, delay);
      if (!live) continue;
      for (let card = 0; card < CARDS_PER_HAND; card++) this.sound('deal', delay + card * 0.07, x);
    }
  }

  private sound(cue: SoundCue, delay: number, x: number): void {
    const width = this.app?.screen.width;
    this.onSound?.(cue, delay, width ? ((x / width) * 2 - 1) * 0.7 : 0);
  }

  // Draws a solid rounded pill behind a PIXI.Text so it stays legible over any
  // background (felt, cards, coin art) instead of relying on drop-shadow alone.
  private paintLabelPill(bg: PIXI.Graphics, text: PIXI.Text, padX = 6, padY = 3): void {
    bg.clear();
    if (!text.text) return;
    const w = text.width + padX * 2;
    const h = text.height + padY * 2;
    bg.roundRect(-w / 2, -h / 2, w, h, h / 2)
      .fill({ color: 0x0a0e1a, alpha: 0.74 })
      .stroke({ width: 1, color: 0x3a4256, alpha: 0.55 });
    bg.x = text.x;
    bg.y = text.y;
  }

  private coinScale(playerCount: number): number {
    if (playerCount <= 3) return 1.2;
    if (playerCount <= 6) return 1.0;
    return 0.9;
  }

  // ── Pot coins ─────────────────────────────────────────────────────────────
  private updatePotCoins(pot: number, scaleFactor: number): void {
    this.potCoinsLayer.removeChildren();
    if (pot <= 0) return;
    const stack = buildCoinStack(pot, scaleFactor, 3);
    stack.y = -((COIN_MAX_RADIUS * scaleFactor) * 2 + 10);
    this.potCoinsLayer.addChild(stack);
  }

  // ── Win animation (pot coins fly to winner) ───────────────────────────────
  public animateWin(winnerPositions: number[], myPosition: number, pot: number): void {
    if (!this.app?.renderer || winnerPositions.length === 0) return;
    const potX = this.cx;
    const potY = this.cy;

    for (const winnerPos of winnerPositions) {
      const { x: toX, y: toY } = this.seatCoords(winnerPos, myPosition);
      const coinCount = Math.min(8, Math.max(5, Math.ceil(pot / 25)));

      for (let i = 0; i < coinCount; i++) {
        animateCoinToPot(
          this.animLayer,
          potX + (Math.random() - 0.5) * 22,
          potY + (Math.random() - 0.5) * 22,
          toX  + (Math.random() - 0.5) * 18,
          toY  + (Math.random() - 0.5) * 18,
          pot,
          i * 0.08,
        );
        this.sound('coin', i * 0.08 + COIN_FLIGHT_SECONDS, toX);
      }

      // Winner seat burst: scale + glow
      const c = this.seatContainers.get(winnerPos);
      if (c) {
        gsap.to(c.scale, {
          x: 1.14, y: 1.14, duration: 0.22,
          ease: 'back.out(2)', yoyo: true, repeat: 1,
        });

        const glow = c.getChildByLabel('glow') as PIXI.Graphics;
        if (glow) {
          glow.clear();
          glow.circle(0, 0, 38).stroke({ width: 4,   color: 0xffd700, alpha: 0.95 });
          glow.circle(0, 0, 46).stroke({ width: 2.5, color: 0xffd700, alpha: 0.45 });
          glow.circle(0, 0, 56).stroke({ width: 2,   color: 0xffd700, alpha: 0.18 });
          glow.visible = true;
          gsap.to(glow, {
            alpha: 0, duration: 1.8, delay: 0.5,
            onComplete: () => { glow.alpha = 1; glow.visible = false; },
          });
        }

        // "+X ст." floating chip gain text
        const gainTxt = new PIXI.Text({
          text: `+${Math.round(pot)} ст.`,
          style: {
            fontFamily: 'Georgia, serif',
            fontSize:   16,
            fill:       0xffd700,
            fontWeight: 'bold',
            align:      'center',
            dropShadow: { color: 0x000000, blur: 4, distance: 2, alpha: 0.85 },
          },
        });
        gainTxt.anchor.set(0.5);
        gainTxt.x     = 0;
        gainTxt.y     = -55;
        gainTxt.alpha = 0;
        c.addChild(gainTxt);

        gsap.timeline()
          .to(gainTxt, { y: -82, alpha: 1, duration: 0.32, ease: 'power2.out' })
          .to(gainTxt, {
            y: -104, alpha: 0, duration: 0.65, ease: 'power2.in', delay: 0.45,
            onComplete: () => { c.removeChild(gainTxt); gainTxt.destroy(); },
          });
      }
    }

    // Fade out pot coins during the animation and keep them hidden until next state update
    gsap.to(this.potCoinsLayer, {
      alpha: 0, duration: 0.9, delay: 0.25,
      onComplete: () => {
        this.potCoinsLayer.alpha   = 1;
        this.potCoinsLayer.visible = false;
        this.potText.visible       = false;
      },
    });
  }

  // ── Seat geometry ─────────────────────────────────────────────────────────
  private seatCoords(position: number, myPosition: number): Point {
    const offset = myPosition >= 0 ? (position - myPosition + 9) % 9 : position;
    return this._layout.seatPoint(offset % 9, this.geometry);
  }

  // ── Seat building ─────────────────────────────────────────────────────────
  private buildSeatContainer(position: number): void {
    const c = new PIXI.Container();

    const glow = new PIXI.Graphics();
    glow.label = 'glow'; glow.visible = false;
    c.addChild(glow);

    const avatar = new PIXI.Graphics();
    avatar.label = 'avatar';
    c.addChild(avatar);

    const avatarMask = new PIXI.Graphics();
    avatarMask.label = 'avatarMask';
    avatarMask.circle(0, 0, 28).fill(0xffffff);
    c.addChild(avatarMask);

    const avatarSprite = new PIXI.Sprite();
    avatarSprite.label  = 'avatarSprite';
    avatarSprite.anchor.set(0.5);
    avatarSprite.visible = false;
    avatarSprite.mask    = avatarMask;
    c.addChild(avatarSprite);

    const initials = new PIXI.Text({ text: '', style: {
      fontFamily: 'sans-serif', fontSize: 14, fontWeight: 'bold', fill: 0xeae0c8, align: 'center',
    }});
    initials.label = 'initials'; initials.anchor.set(0.5);
    c.addChild(initials);

    // "Сляпо" ribbon — diagonal red sash over the avatar, shown while a seat has an
    // active blind bet. Masked to the same circle as the avatar so it never bleeds
    // past the avatar's edge regardless of its rotation.
    const blindRibbon = new PIXI.Container();
    blindRibbon.label = 'blindRibbon'; blindRibbon.visible = false;
    blindRibbon.rotation = -0.38;
    blindRibbon.mask = avatarMask;
    const ribbonBg = new PIXI.Graphics();
    ribbonBg.label = 'ribbonBg';
    blindRibbon.addChild(ribbonBg);
    const ribbonText = new PIXI.Text({ text: '', style: {
      fontFamily: 'sans-serif', fontSize: 9, fontWeight: 'bold', fill: 0xffffff, align: 'center',
    }});
    ribbonText.label = 'ribbonText'; ribbonText.anchor.set(0.5);
    blindRibbon.addChild(ribbonText);
    c.addChild(blindRibbon);

    // "БОТ" pill on the avatar's top-right (the dealer chip sits top-left) for house bots.
    const botBadge = new PIXI.Container();
    botBadge.label = 'botBadge'; botBadge.x = 26; botBadge.y = -26; botBadge.visible = false;
    const botText = new PIXI.Text({ text: 'БОТ', style: {
      fontFamily: 'sans-serif', fontSize: 8, fontWeight: 'bold', fill: 0x042f2e, letterSpacing: 0.6,
    }});
    botText.anchor.set(0.5);
    const botBg = new PIXI.Graphics();
    botBg.roundRect(-botText.width / 2 - 4, -6, botText.width + 8, 12, 3)
      .fill({ color: BOT_BADGE_COLOR }).stroke({ width: 1, color: 0x042f2e, alpha: 0.6 });
    botBadge.addChild(botBg, botText);
    c.addChild(botBadge);

    const name = new PIXI.Text({ text: '', style: {
      fontFamily: 'sans-serif', fontSize: 11, fill: 0xeae0c8, align: 'center',
      dropShadow: { color: 0x000000, blur: 3, distance: 1, alpha: 0.8 },
    }});
    name.label = 'name'; name.anchor.set(0.5);
    c.addChild(name);

    const dealer = new PIXI.Container();
    dealer.label = 'dealer'; dealer.x = -30; dealer.y = -28; dealer.visible = false;
    const dCircle = new PIXI.Graphics();
    dCircle.circle(0, 0, 12).fill({ color: 0xffd700 }).stroke({ width: 1.5, color: 0x9a7a00 });
    const dLabel = new PIXI.Text({ text: 'D', style: {
      fontFamily: 'sans-serif', fontSize: 10, fontWeight: 'bold', fill: 0x1a1100, align: 'center',
    }});
    dLabel.anchor.set(0.5);
    dealer.addChild(dCircle, dLabel);
    c.addChild(dealer);

    const coinStack = new PIXI.Container(); coinStack.label = 'coinStack';
    c.addChild(coinStack);

    // Cards on top of chips/labels so zoomed cards are never obscured
    const cardsC = new PIXI.Container(); cardsC.label = 'cards';
    import('pixi-filters').then(({ DropShadowFilter }) => {
      cardsC.filters = [new DropShadowFilter({ offset: { x: 3, y: 4 }, blur: 6, alpha: 0.50 })];
    });
    c.addChild(cardsC);

    // A shown hand's score after its last card (see showHandScore), above the cards.
    const score = new PIXI.Container(); score.label = 'score'; score.visible = false;
    const scoreBg = new PIXI.Graphics(); scoreBg.label = 'scoreBg';
    const scoreText = new PIXI.Text({ text: '', style: {
      fontFamily: '"JetBrains Mono", "Courier New", monospace', fontSize: 13, fontWeight: 'bold', fill: 0xf59e0b,
    }});
    scoreText.label = 'scoreText'; scoreText.anchor.set(0.5);
    score.addChild(scoreBg, scoreText);
    c.addChild(score);

    c.eventMode = 'static';
    c.on('pointerenter', (e: PIXI.FederatedPointerEvent) => {
      this.onSeatEnter?.(position, e.clientX, e.clientY);
    });
    c.on('pointerleave', () => { this.onSeatLeave?.(); });
    c.on('pointertap',   (e: PIXI.FederatedPointerEvent) => {
      this.onSeatClick?.(position, e.clientX, e.clientY);
    });

    this.seatsLayer.addChild(c);
    this.seatContainers.set(position, c);
  }

  private updateEmptySlot(position: number): void {
    const c             = this.seatContainers.get(position)!;
    const avatar        = c.getChildByLabel('avatar')        as PIXI.Graphics;
    const avatarSprite  = c.getChildByLabel('avatarSprite')  as PIXI.Sprite;
    const initials      = c.getChildByLabel('initials')      as PIXI.Text;
    const name          = c.getChildByLabel('name')          as PIXI.Text;
    const dealer        = c.getChildByLabel('dealer')        as PIXI.Container;
    const glow          = c.getChildByLabel('glow')          as PIXI.Graphics;
    const cardsC        = c.getChildByLabel('cards')         as PIXI.Container;
    const coinStack     = c.getChildByLabel('coinStack')     as PIXI.Container;
    const blindRibbon   = c.getChildByLabel('blindRibbon')   as PIXI.Container;

    avatarSprite.visible = false;
    avatar.clear();
    avatar.circle(0, 0, 28).fill({ color: 0x080b14 }).stroke({ width: 1.5, color: 0x1a2038, alpha: 0.5 });
    initials.text = ''; initials.visible = true;
    name.text = '';
    (c.getChildByLabel('botBadge') as PIXI.Container).visible = false;
    dealer.visible = false; glow.visible = false;
    blindRibbon.visible = false;
    cardsC.removeChildren();
    this.showHandScore(c, null, 0, 0, 0, null);
    coinStack.removeChildren();
  }

  private updateOccupiedSeat(
    seat: RenderSeat, x: number, y: number, dealerPosition: number | null, playerSF: number,
  ): void {
    const c          = this.seatContainers.get(seat.position)!;
    const glow       = c.getChildByLabel('glow')       as PIXI.Graphics;
    const avatar        = c.getChildByLabel('avatar')        as PIXI.Graphics;
    const avatarSprite  = c.getChildByLabel('avatarSprite')  as PIXI.Sprite;
    const initials      = c.getChildByLabel('initials')      as PIXI.Text;
    const name          = c.getChildByLabel('name')          as PIXI.Text;
    const dealer        = c.getChildByLabel('dealer')        as PIXI.Container;
    const cardsC        = c.getChildByLabel('cards')         as PIXI.Container;
    const coinStack     = c.getChildByLabel('coinStack')     as PIXI.Container;
    const blindRibbon   = c.getChildByLabel('blindRibbon')   as PIXI.Container;
    const ribbonBg      = blindRibbon.getChildByLabel('ribbonBg')   as PIXI.Graphics;
    const ribbonText    = blindRibbon.getChildByLabel('ribbonText') as PIXI.Text;

    // "Сляпо" ribbon — visible for as long as the seat carries a blind bet (backend
    // clears it on fold or when the next round starts).
    blindRibbon.visible = seat.isBlind;
    if (seat.isBlind) {
      ribbonText.text = 'Сляпо';
      ribbonBg.clear();
      const ribbonW = Math.max(74, ribbonText.width + 14);
      const ribbonH = 15;
      ribbonBg.roundRect(-ribbonW / 2, -ribbonH / 2, ribbonW, ribbonH, 2)
        .fill({ color: 0xcc1e1e })
        .stroke({ width: 1, color: 0x7a0f0f, alpha: 0.9 });
    }

    // Actor glow ring
    glow.clear();
    glow.visible = seat.isCurrentActor;
    if (seat.isCurrentActor) {
      glow.circle(0, 0, 36).stroke({ width: 3, color: 0xffd700, alpha: 0.85 });
      glow.circle(0, 0, 42).stroke({ width: 2, color: 0xffd700, alpha: 0.30 });
    }

    const fillCol  = seat.status === 'Folded' ? 0x1a1a1a : seat.status === 'Light' ? 0x1a2a5a
                   : seat.status === 'Out'    ? 0x0d0d0d : 0x0d1a3a;
    const rimWidth = seat.isMe ? 3.5 : 2.5;
    const rimCol   = seat.isMe ? 0x60a5fa : seat.status === 'Light' ? 0x4a6aee
                   : seat.status === 'Folded' ? 0x333333 : 0x1d4ed8;

    // Avatar: Sprite + circular stencil mask (avoids PixiJS texture-fill UV issues).
    // The mask Graphics is NOT in the display list — StencilMaskPipe renders it to the
    // stencil buffer directly via collectRenderables, so it never appears as a visible shape.
    avatar.clear();
    const avatarTex = seat.avatarUrl ? this._avatarTextures.get(seat.avatarUrl) : undefined;
    avatar.circle(0, 0, 28).fill({ color: fillCol }).stroke({ width: rimWidth, color: rimCol });
    if (avatarTex instanceof PIXI.Texture) {
      avatarSprite.texture = avatarTex;
      if (seat.avatarZoom != null) {
        // Mirror avatarPositionStyle()'s math in PixiJS local space.
        // Editor: 220px container (radius 110), image base width 400px, height=auto.
        // scale = tableRadius/editorRadius = 28/110.
        // offsetX/Y are editor px from container TOP-LEFT to image TOP-LEFT (anchor=top-left).
        // sprite.x/y are image CENTRE relative to circle centre (anchor=0.5).
        // Anchor correction: sprite.x = offsetX*scale + dispW/2 - 28
        //   (+dispW/2 converts top-left→centre; -28 converts circle-TL-origin→circle-centre-origin)
        // dispH uses the native aspect ratio, matching <img height:auto>.
        const scale  = 28 / 110;
        const dispW  = (seat.avatarZoom / 100) * 400 * scale;
        const dispH  = dispW * (avatarTex.height / avatarTex.width);
        avatarSprite.width  = dispW;
        avatarSprite.height = dispH;
        avatarSprite.x = (seat.avatarOffsetX ?? 0) * scale + dispW / 2 - 28;
        avatarSprite.y = (seat.avatarOffsetY ?? 0) * scale + dispH / 2 - 28;
      } else {
        // No saved crop — emulate CSS object-fit:cover / object-position:center.
        // Scale so the shorter dimension fills the 56px diameter; mask crops the overflow.
        const cover = 56 / Math.min(avatarTex.width, avatarTex.height);
        avatarSprite.width  = avatarTex.width  * cover;
        avatarSprite.height = avatarTex.height * cover;
        avatarSprite.x = 0;
        avatarSprite.y = 0;
      }
      avatarSprite.visible = true;
      initials.visible = false;
    } else {
      avatarSprite.visible = false;
      initials.visible = true;
      if (seat.avatarUrl && !avatarTex) this._loadAvatarAsync(seat.avatarUrl);
    }

    initials.text       = seat.displayName.trim().slice(0, 2).toUpperCase();
    initials.style.fill = seat.status === 'Folded' ? 0x444444 : 0xeae0c8;
    name.text           = seat.displayName.slice(0, 11);
    name.style.fill     = seat.status === 'Folded' ? 0x555555 : 0xeae0c8;

    dealer.visible = seat.position === dealerPosition && dealerPosition !== null;
    (c.getChildByLabel('botBadge') as PIXI.Container).visible = seat.isBot;

    const { cx, cy } = this;
    const dx   = cx - x;
    const dy   = cy - y;
    const dist = Math.sqrt(dx * dx + dy * dy) || 1;

    // Cards toward center — scales with the felt ellipse so the gap holds at any viewport size.
    // Math.max(90, rx*0.17): ~120px on a 1920-wide screen, floor of 90 on very small screens.
    // Capped to a fraction of THIS seat's own distance to centre (not just a flat
    // rx-based value): rx and ry can differ a lot on a short/wide window, so a north
    // or south seat's actual room to the centre is governed by ry, not rx. Without this
    // cap, that seat's cards/coin/label can overshoot straight into the pot's own
    // space even though east/west seats (governed by the larger rx) have plenty of room.
    const CARD_OFFSET = Math.min(Math.max(90, this.rx * 0.17), dist * 0.30);
    const { decor, inX, inY } = this.cardPlacement({ x, y });
    if (decor) cardsC.position.set(decor.cards.x, decor.cards.y);
    else       cardsC.position.set((dx / dist) * CARD_OFFSET, (dy / dist) * CARD_OFFSET);
    cardsC.scale.set(decor?.scale ?? 1);
    cardsC.removeChildren();

    // Flip: labels on the side AWAY from center so they never overlap the felt
    const labelFlip = dy > 0 ? -1 : 1;

    // Username — above the avatar (far side from center)
    name.y = labelFlip * 42;

    // Coin stack — placed beyond the card fan (further toward the table centre) instead
    // of squeezed between the avatar and the cards. That gap was too tight: the stack,
    // its printed denomination, and the fanned cards all fought for the same few pixels
    // right next to the avatar. Giving the bet its own space past the cards, along the
    // same seat→centre line, reads clearly regardless of seat angle or table size.
    const COIN_OFFSET = Math.min(CARD_OFFSET + CARD_H / 2 + 22, dist * 0.45);
    coinStack.removeChildren();
    if (decor) coinStack.position.set(decor.coins.x, decor.coins.y);
    else       coinStack.position.set((dx / dist) * COIN_OFFSET, (dy / dist) * COIN_OFFSET);
    coinStack.scale.set(decor?.scale ?? 1);

    if (seat.chipsWagered > 0 && seat.status !== 'Out') {
      coinStack.addChild(buildCoinStack(seat.chipsWagered, playerSF));
    }

    if (seat.hasHand) {
      if (seat.revealedCards?.length) {
        if (seat.isMe) this.drawOwnFanCards(cardsC, seat.revealedCards);
        else           this.drawFaceUpCards(cardsC, seat.revealedCards, inX, inY);
      } else if (seat.status !== 'Folded') {
        // Folded seats never get revealed — no point holding face-down
        // placeholders on the table once the player is out of the round.
        this.drawFaceDownCards(cardsC, 3, inX, inY);
      }
    }

    // The player's own score is under their hand in the page; everyone else's is shown here.
    const shownCards = seat.hasHand && !seat.isMe ? (seat.revealedCards?.length ?? 0) : 0;
    this.showHandScore(c, shownCards ? seat.revealedScore : null, shownCards, inX, inY, decor);
  }

  /**
   * "= 21 т." at the end of a seat's shown cards, along their fan, so everyone can read the result
   * before the next hand starts. Hidden with null.
   */
  private showHandScore(
    c: PIXI.Container, score: number | null, cardCount: number, inX: number, inY: number,
    decor: SeatDecorations | null,
  ): void {
    const label = c.getChildByLabel('score') as PIXI.Container;
    label.visible = score !== null;
    // A layout's own score place can be where the bet is; the hand is over, the bet settled.
    (c.getChildByLabel('coinStack') as PIXI.Container).visible = !decor || score === null;
    if (score === null) return;
    const text   = label.getChildByLabel('scoreText') as PIXI.Text;
    const cardsC = c.getChildByLabel('cards') as PIXI.Container;
    text.text = `= ${score} т.`;
    this.paintLabelPill(label.getChildByLabel('scoreBg') as PIXI.Graphics, text, 6, 3);
    if (decor) {
      label.position.set(decor.score.x, decor.score.y);
      return;
    }
    // The fan runs perpendicular to the "inward" direction (see cardSpread).
    const dist = Math.hypot(inX, inY) || 1;
    const fanX = -inY / dist, fanY = inX / dist;
    const lastCardEdge = (((cardCount - 1) / 2) * (CARD_W + 2) + CARD_W / 2) * cardsC.scale.y;
    const along = lastCardEdge + 6 + text.width / 2 + 6;
    // At whichever end of the fan is farther from the avatar (the seat's origin), never on it.
    const ahead  = { x: cardsC.x + fanX * along, y: cardsC.y + fanY * along };
    const behind = { x: cardsC.x - fanX * along, y: cardsC.y - fanY * along };
    const end = Math.hypot(behind.x, behind.y) > Math.hypot(ahead.x, ahead.y) + 1 ? behind : ahead;
    label.position.set(end.x, end.y);
  }

  // ── Card geometry ─────────────────────────────────────────────────────────

  /**
   * Where the layout puts a seat's cards (null: along the line toward the centre) and the
   * "inward" direction their fan is spread across. A layout's own placement always fans
   * horizontally, left to right.
   */
  private cardPlacement(seat: Point): { decor: SeatDecorations | null; inX: number; inY: number } {
    const decor = this._layout.decorationsFor(seat, this.geometry);
    return decor
      ? { decor, inX: 0, inY: -1 }
      : { decor, inX: this.cx - seat.x, inY: this.cy - seat.y };
  }

  private cardSpread(i: number, count: number, inDX: number, inDY: number): { ox: number; oy: number } {
    const dist   = Math.sqrt(inDX * inDX + inDY * inDY) || 1;
    const offset = (i - (count - 1) / 2) * (CARD_W + 2);
    return { ox: (-inDY / dist) * offset, oy: (inDX / dist) * offset };
  }

  // ── Face-down cards ───────────────────────────────────────────────────────
  private drawFaceDownCards(container: PIXI.Container, count: number, inDX: number, inDY: number): void {
    const x0 = -CARD_W / 2;
    const y0 = -CARD_H / 2;

    for (let i = 0; i < count; i++) {
      const { ox, oy } = this.cardSpread(i, count, inDX, inDY);
      const wrap = new PIXI.Container();
      wrap.x = ox; wrap.y = oy;

      const g = new PIXI.Graphics();

      // Deep navy background
      g.roundRect(x0, y0, CARD_W, CARD_H, CARD_R).fill({ color: 0x0d1117 });

      // Outer gold border
      g.roundRect(x0, y0, CARD_W, CARD_H, CARD_R).stroke({ width: 1.5, color: 0x8a6a00 });

      // Inner gold inset frame (4px in from edge)
      g.roundRect(x0 + 4, y0 + 4, CARD_W - 8, CARD_H - 8, CARD_R - 2)
       .stroke({ width: 1, color: 0xc8970a });

      // Dense ornamental diamond grid
      const cols = 7;
      const rows = 8;
      const iX0  = x0 + 7;
      const iY0  = y0 + 9;
      const cSp  = (CARD_W - 14) / (cols - 1);
      const rSp  = (CARD_H - 18) / (rows - 1);
      const ds   = 2.0;

      for (let row = 0; row < rows; row++) {
        for (let col = 0; col < cols; col++) {
          if (col === 3 && row === 2) continue; // easter egg slot
          const px = iX0 + col * cSp;
          const py = iY0 + row * rSp;
          g.poly([px, py - ds, px + ds, py, px, py + ds, px - ds, py])
           .fill({ color: 0x7a5e00 });
        }
      }

      // Corner clusters — 3 diamonds each, brighter gold
      const cds = 2.4;
      const corners: [number, number][] = [
        [x0 + 9,           y0 + 9],  [x0 + 13,          y0 + 9],  [x0 + 11,          y0 + 13],
        [x0 + CARD_W - 9,  y0 + 9],  [x0 + CARD_W - 13, y0 + 9],  [x0 + CARD_W - 11, y0 + 13],
        [x0 + 9,           y0 + CARD_H - 9],  [x0 + 13,          y0 + CARD_H - 9],  [x0 + 11,          y0 + CARD_H - 13],
        [x0 + CARD_W - 9,  y0 + CARD_H - 9],  [x0 + CARD_W - 13, y0 + CARD_H - 9],  [x0 + CARD_W - 11, y0 + CARD_H - 13],
      ];
      for (const [px, py] of corners) {
        g.poly([px, py - cds, px + cds, py, px, py + cds, px - cds, py])
         .fill({ color: 0x9a7800 });
      }

      // Top-left shine in subtle gold tint
      g.moveTo(x0,                 y0 + CARD_R);
      g.lineTo(x0 + CARD_R,        y0);
      g.lineTo(x0 + CARD_W * 0.44, y0);
      g.lineTo(x0,                 y0 + CARD_H * 0.44);
      g.fill({ color: 0xc8970a, alpha: 0.055 });

      wrap.addChild(g);

      // Hidden 7♣ easter egg at grid position [col=3, row=2]
      const ee = new PIXI.Text({ text: '7♣', style: {
        fontFamily: 'Georgia, serif', fontSize: 7, fill: 0x9a7800, align: 'center',
      }});
      ee.anchor.set(0.5);
      ee.x = iX0 + 3 * cSp;
      ee.y = iY0 + 2 * rSp;
      wrap.addChild(ee);

      container.addChild(wrap);
    }
  }



  // ── Face-up cards ─────────────────────────────────────────────────────────
  private drawFaceUpCards(
    container: PIXI.Container,
    cards: { suit: string; rank: string }[],
    inDX: number, inDY: number,
  ): void {
    const SUIT_SYM: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };
    const RANK_LBL: Record<string, string> = {
      Ace: 'A', King: 'K', Queen: 'Q', Jack: 'J',
      Ten: '10', Nine: '9', Eight: '8', Seven: '7',
    };

    for (let i = 0; i < cards.length; i++) {
      const { suit, rank } = cards[i];
      const isChechak = rank === 'Seven' && suit === 'Clubs';
      const isRed     = suit === 'Hearts' || suit === 'Diamonds';
      const isFace    = rank === 'Jack' || rank === 'Queen' || rank === 'King';
      const symbol    = SUIT_SYM[suit] ?? suit;
      const rLabel    = RANK_LBL[rank] ?? rank;

      const bgColor   = isChechak ? 0x0d1500 : 0xfafaf8;
      const suitColor = isChechak ? 0xffd700 : isRed ? 0xdc2626 : 0x1a1a1a;
      const rimColor  = isChechak ? 0xcc8800 : 0xc0c0c0;
      const edgeColor = isChechak ? 0x060800 : 0xd0d0ce;

      const { ox, oy } = this.cardSpread(i, cards.length, inDX, inDY);
      const wrap = new PIXI.Container();
      wrap.x = ox; wrap.y = oy;

      const g  = new PIXI.Graphics();
      const x0 = -CARD_W / 2;
      const y0 = -CARD_H / 2;

      g.roundRect(x0, y0, CARD_W, CARD_H, CARD_R).fill({ color: bgColor });
      g.rect(x0 + CARD_W - 2, y0 + CARD_R, 2, CARD_H - CARD_R * 2).fill({ color: edgeColor });
      g.rect(x0 + CARD_R, y0 + CARD_H - 2, CARD_W - CARD_R * 2, 2).fill({ color: edgeColor });
      g.moveTo(x0 + 1,    y0 + CARD_R);   g.lineTo(x0 + 1,         y0 + CARD_H - CARD_R);
      g.stroke({ width: 1, color: 0xffffff, alpha: 0.45 });
      g.moveTo(x0 + CARD_R, y0 + 1);      g.lineTo(x0 + CARD_W - CARD_R, y0 + 1);
      g.stroke({ width: 1, color: 0xffffff, alpha: 0.45 });
      g.roundRect(x0, y0, CARD_W, CARD_H, CARD_R).stroke({ width: 1.5, color: rimColor });

      g.moveTo(x0,              y0 + CARD_R);
      g.lineTo(x0 + CARD_R,    y0);
      g.lineTo(x0 + CARD_W * 0.44, y0);
      g.lineTo(x0,              y0 + CARD_H * 0.44);
      g.fill({ color: 0xffffff, alpha: isChechak ? 0.03 : 0.055 });

      wrap.addChild(g);

      // Filigree baroque corners
      this._addFiligreeCorners(wrap, x0, y0);

      // Court figure or chechak stamp
      if (isFace) {
        this._drawCourtFigure(wrap, rank, x0, y0);
      } else if (isChechak) {
        this._drawChechakStamp(wrap, x0, y0);
      }

      const rankStyle = {
        fontFamily: 'Georgia, "Times New Roman", serif',
        fontSize: 14, fill: suitColor, fontWeight: 'bold' as const, align: 'center' as const,
      };
      const suitStyle = {
        fontFamily: 'Georgia, "Times New Roman", serif',
        fontSize: 12, fill: suitColor, align: 'center' as const,
      };

      const tlRank = new PIXI.Text({ text: rLabel, style: rankStyle });
      tlRank.anchor.set(0.5); tlRank.x = x0 + 8; tlRank.y = y0 + 9; tlRank.resolution = 2;
      wrap.addChild(tlRank);

      const tlSuit = new PIXI.Text({ text: symbol, style: suitStyle });
      tlSuit.anchor.set(0.5); tlSuit.x = x0 + 8; tlSuit.y = y0 + 24; tlSuit.resolution = 2;
      wrap.addChild(tlSuit);

      const brRank = new PIXI.Text({ text: rLabel, style: rankStyle });
      brRank.anchor.set(0.5); brRank.x = x0 + CARD_W - 8; brRank.y = y0 + CARD_H - 9;
      brRank.rotation = Math.PI; brRank.resolution = 2;
      wrap.addChild(brRank);

      const brSuit = new PIXI.Text({ text: symbol, style: suitStyle });
      brSuit.anchor.set(0.5); brSuit.x = x0 + CARD_W - 8; brSuit.y = y0 + CARD_H - 24;
      brSuit.rotation = Math.PI; brSuit.resolution = 2;
      wrap.addChild(brSuit);

      // Center pip — skip for court cards (figure fills the space); chechak shows 7 + ♣
      if (!isFace) {
        const centerSize = isChechak ? 20 : rank === 'Ace' ? 28 : 24;
        if (isChechak) {
          const r7 = new PIXI.Text({ text: '7', style: {
            fontFamily: 'Georgia, "Times New Roman", serif', fontSize: centerSize,
            fill: suitColor, fontWeight: 'bold' as const, align: 'center' as const,
          }});
          r7.anchor.set(0.5); r7.x = 0; r7.y = 6; r7.resolution = 2;
          wrap.addChild(r7);
          const rSuit = new PIXI.Text({ text: symbol, style: {
            fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 14,
            fill: suitColor, align: 'center' as const,
          }});
          rSuit.anchor.set(0.5); rSuit.x = 0; rSuit.y = 20; rSuit.resolution = 2;
          wrap.addChild(rSuit);
        } else {
          const center = new PIXI.Text({ text: symbol, style: {
            fontFamily: 'Georgia, "Times New Roman", serif', fontSize: centerSize,
            fill: suitColor, fontWeight: 'bold' as const, align: 'center' as const,
          }});
          center.anchor.set(0.5); center.resolution = 2;
          wrap.addChild(center);
        }
      }

      if (isChechak) {
        import('pixi-filters').then(({ GlowFilter }) => {
          g.filters = [new GlowFilter({ distance: 10, outerStrength: 2, color: 0xffd700, quality: 0.35 })];
        });
      }

      // Store originals for correct restore after z-order changes
      (wrap as any)._baseX     = ox;
      (wrap as any)._baseY     = oy;
      (wrap as any)._baseIndex = i;
      wrap.eventMode = 'static';
      wrap.cursor    = 'pointer';

      const dist2   = Math.sqrt(inDX * inDX + inDY * inDY) || 1;
      const liftX   = (-inDX / dist2) * 35;
      const liftY   = (-inDY / dist2) * 35;
      const perpX   = -inDY / dist2;
      const perpY   =  inDX / dist2;

      wrap.on('pointerenter', () => {
        container.addChild(wrap);
        gsap.killTweensOf(wrap); gsap.killTweensOf(wrap.scale);
        gsap.to(wrap, { x: ox + liftX, y: oy + liftY, duration: 0.20, ease: 'power2.out' });
        gsap.to(wrap.scale, { x: 2.0, y: 2.0, duration: 0.20, ease: 'power2.out' });
        for (const sibling of Array.from(container.children)) {
          if (sibling === wrap) continue;
          const sibBX = (sibling as any)._baseX ?? 0;
          const sibBY = (sibling as any)._baseY ?? 0;
          const dot   = (sibBX - ox) * perpX + (sibBY - oy) * perpY;
          const spread = dot < 0 ? -15 : 15;
          gsap.killTweensOf(sibling);
          gsap.to(sibling, { x: sibBX + perpX * spread, y: sibBY + perpY * spread, duration: 0.20, ease: 'power2.out' });
        }
      });
      wrap.on('pointerleave', () => {
        const origIdx = (wrap as any)._baseIndex ?? 0;
        container.addChildAt(wrap, Math.min(origIdx, container.children.length - 1));
        gsap.killTweensOf(wrap); gsap.killTweensOf(wrap.scale);
        gsap.to(wrap, { x: ox, y: oy, duration: 0.25, ease: 'power2.out' });
        gsap.to(wrap.scale, { x: 1.0, y: 1.0, duration: 0.25, ease: 'power2.out' });
        for (const sibling of Array.from(container.children)) {
          if (sibling === wrap) continue;
          gsap.killTweensOf(sibling);
          gsap.to(sibling, { x: (sibling as any)._baseX ?? 0, y: (sibling as any)._baseY ?? 0, duration: 0.25, ease: 'power2.out' });
        }
      });

      container.addChild(wrap);
    }
  }

  // ── Own-player fan cards (polished 3D, hover, rotated fan) ───────────────
  private drawOwnFanCards(
    container: PIXI.Container,
    cards: { suit: string; rank: string }[],
  ): void {
    const SUIT_SYM: Record<string, string> = { Clubs: '♣', Diamonds: '♦', Hearts: '♥', Spades: '♠' };
    const RANK_LBL: Record<string, string> = {
      Ace: 'A', King: 'K', Queen: 'Q', Jack: 'J',
      Ten: '10', Nine: '9', Eight: '8', Seven: '7',
    };
    // SPREAD = center-to-center distance so each card shows ~75% of its width
    const SPREAD = Math.round(CARD_W * 0.76);
    const FAN = [
      { dy: -6, rot: -5 * Math.PI / 180 },
      { dy:  0, rot:  0 },
      { dy: -6, rot:  5 * Math.PI / 180 },
    ];

    for (let i = 0; i < cards.length; i++) {
      const { suit, rank } = cards[i];
      const f         = FAN[i] ?? FAN[1];
      const isChechak = rank === 'Seven' && suit === 'Clubs';
      const isRed     = suit === 'Hearts' || suit === 'Diamonds';
      const isFace    = rank === 'Jack' || rank === 'Queen' || rank === 'King';
      const symbol    = SUIT_SYM[suit] ?? suit;
      const rLabel    = RANK_LBL[rank] ?? rank;
      const bgColor   = isChechak ? 0x0d1500 : 0xfdfdf8;
      const suitColor = isChechak ? 0xffd700 : isRed ? 0xdc2626 : 0x111827;

      const wrap = new PIXI.Container();
      // Pivot at bottom-center so cards fan naturally from a held position
      wrap.pivot.set(0, CARD_H / 2);
      wrap.x        = (i - 1) * SPREAD;
      wrap.y        = CARD_H / 2 + f.dy;
      wrap.rotation = f.rot;
      wrap.eventMode = 'static';
      wrap.cursor    = 'pointer';

      const g  = new PIXI.Graphics();
      const x0 = -CARD_W / 2;
      const y0 = -CARD_H / 2;

      // Card body — warm paper white, 8px corner radius
      g.roundRect(x0, y0, CARD_W, CARD_H, 8).fill({ color: bgColor });

      // 3D depth edges
      g.rect(x0 + CARD_W - 3, y0 + 8, 3, CARD_H - 16).fill({ color: 0xc8c8c0 });
      g.rect(x0 + 8, y0 + CARD_H - 3, CARD_W - 16, 3).fill({ color: 0xc8c8c0 });
      g.rect(x0, y0 + 8, 1, CARD_H - 16).fill({ color: 0xffffff });
      g.rect(x0 + 8, y0, CARD_W - 16, 1).fill({ color: 0xffffff });

      // Outer rim
      g.roundRect(x0, y0, CARD_W, CARD_H, 8)
        .stroke({ width: 1.5, color: isChechak ? 0xcc8800 : 0xbcbcb8 });

      // Diagonal sheen (top-left glossy reflection)
      g.moveTo(x0,                y0 + 8);
      g.lineTo(x0 + 8,            y0);
      g.lineTo(x0 + CARD_W * 0.5, y0);
      g.lineTo(x0,                y0 + CARD_H * 0.35);
      g.fill({ color: 0xffffff, alpha: isChechak ? 0.03 : 0.06 });

      wrap.addChild(g);

      // Filigree baroque corners
      this._addFiligreeCorners(wrap, x0, y0);

      // Court figure or chechak stamp
      if (isFace) {
        this._drawCourtFigure(wrap, rank, x0, y0);
      } else if (isChechak) {
        this._drawChechakStamp(wrap, x0, y0);
      }

      // DropShadow
      import('pixi-filters').then(({ DropShadowFilter }) => {
        wrap.filters = [
          new DropShadowFilter({ offset: { x: 2, y: 5 }, blur: 8, alpha: 0.60 }),
        ];
      });

      // Chechak glow
      if (isChechak) {
        import('pixi-filters').then(({ GlowFilter }) => {
          g.filters = [new GlowFilter({ distance: 12, outerStrength: 2.5, color: 0xffd700, quality: 0.40 })];
        });
      }

      // Corner — top-left: rank
      const tlRank = new PIXI.Text({
        text: rLabel,
        style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 14,
                 fontWeight: 'bold' as const, fill: suitColor },
      });
      tlRank.anchor.set(0.5); tlRank.x = x0 + 8; tlRank.y = y0 + 9; tlRank.resolution = 2;
      wrap.addChild(tlRank);

      // Corner — top-left: suit (below rank)
      const tlSuit = new PIXI.Text({
        text: symbol,
        style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 12,
                 fill: suitColor },
      });
      tlSuit.anchor.set(0.5); tlSuit.x = x0 + 8; tlSuit.y = y0 + 24; tlSuit.resolution = 2;
      wrap.addChild(tlSuit);

      // Corner — bottom-right (rotated 180°)
      const brRank = new PIXI.Text({
        text: rLabel,
        style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 14,
                 fontWeight: 'bold' as const, fill: suitColor },
      });
      brRank.anchor.set(0.5); brRank.x = x0 + CARD_W - 8; brRank.y = y0 + CARD_H - 9;
      brRank.rotation = Math.PI; brRank.resolution = 2;
      wrap.addChild(brRank);

      const brSuit = new PIXI.Text({
        text: symbol,
        style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 12,
                 fill: suitColor },
      });
      brSuit.anchor.set(0.5); brSuit.x = x0 + CARD_W - 8; brSuit.y = y0 + CARD_H - 24;
      brSuit.rotation = Math.PI; brSuit.resolution = 2;
      wrap.addChild(brSuit);

      // Center pip — skip for court cards (figure fills the space); chechak shows 7 + ♣
      if (!isFace) {
        const isAce = rank === 'Ace';
        if (isChechak) {
          const r7 = new PIXI.Text({
            text: '7',
            style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 22,
                     fontWeight: 'bold' as const, fill: suitColor, align: 'center' as const },
          });
          r7.anchor.set(0.5); r7.x = 0; r7.y = 6; r7.resolution = 2;
          wrap.addChild(r7);
          const rSuit = new PIXI.Text({
            text: symbol,
            style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: 16,
                     fill: suitColor, align: 'center' as const },
          });
          rSuit.anchor.set(0.5); rSuit.x = 0; rSuit.y = 20; rSuit.resolution = 2;
          wrap.addChild(rSuit);
        } else {
          const center = new PIXI.Text({
            text: symbol,
            style: { fontFamily: 'Georgia, "Times New Roman", serif', fontSize: isAce ? 36 : 30,
                     fontWeight: 'bold' as const, fill: suitColor, align: 'center' as const },
          });
          center.anchor.set(0.5); center.resolution = 2;
          wrap.addChild(center);
        }
      }

      // Store originals so restore is correct even after z-order changes
      (wrap as any)._baseX     = (i - 1) * SPREAD;
      (wrap as any)._baseIndex = i;
      const baseY = wrap.y;

      wrap.on('pointerenter', () => {
        container.addChild(wrap); // re-add → moves to top of z-order
        gsap.killTweensOf(wrap); gsap.killTweensOf(wrap.scale);
        gsap.to(wrap, { y: baseY - 60, duration: 0.20, ease: 'power2.out' });
        gsap.to(wrap.scale, { x: 2.2, y: 2.2, duration: 0.20, ease: 'power2.out' });
        for (const sibling of Array.from(container.children)) {
          if (sibling === wrap) continue;
          const sibBase = (sibling as any)._baseX ?? 0;
          gsap.killTweensOf(sibling);
          gsap.to(sibling, {
            x: sibBase + (sibBase < (wrap as any)._baseX ? -20 : 20),
            duration: 0.20, ease: 'power2.out',
          });
        }
      });
      wrap.on('pointerleave', () => {
        // Restore original z-order before animating down
        const origIdx = (wrap as any)._baseIndex ?? 0;
        container.addChildAt(wrap, Math.min(origIdx, container.children.length - 1));
        gsap.killTweensOf(wrap); gsap.killTweensOf(wrap.scale);
        gsap.to(wrap, { y: baseY, duration: 0.25, ease: 'power2.out' });
        gsap.to(wrap.scale, { x: 1.0, y: 1.0, duration: 0.25, ease: 'power2.out' });
        for (const sibling of Array.from(container.children)) {
          if (sibling === wrap) continue;
          gsap.killTweensOf(sibling);
          gsap.to(sibling, { x: (sibling as any)._baseX ?? 0, duration: 0.25, ease: 'power2.out' });
        }
      });

      container.addChild(wrap);
    }
  }

  // ── Deal animation ────────────────────────────────────────────────────────
  // ── Svetlo card reveal ────────────────────────────────────────────────────
  public revealCardsAtPosition(
    position: number,
    cards: { suit: string; rank: string }[],
    isMe: boolean,
    score: number | null,
  ): Promise<void> {
    const c = this.seatContainers.get(position);
    if (!c) return Promise.resolve();
    const cardsC = c.getChildByLabel('cards') as PIXI.Container;
    if (!cardsC) return Promise.resolve();

    const seat = this.seatCoords(position, this._myPosition);
    const { decor, inX, inY } = this.cardPlacement(seat);
    const scale = decor?.scale ?? 1;
    this.sound('reveal', 0.1, seat.x);
    // The state that follows shows these same cards; they've already made their sound.
    if (!isMe) this.prevShown.set(position, true);

    return new Promise<void>(resolve => {
      gsap.killTweensOf(cardsC.scale);
      gsap.killTweensOf(cardsC);
      gsap.to(cardsC.scale, {
        x: 0, duration: 0.15,
        onComplete: () => {
          cardsC.removeChildren();
          if (isMe) this.drawOwnFanCards(cardsC, cards);
          else      this.drawFaceUpCards(cardsC, cards, inX, inY);
          this.showHandScore(c, isMe ? null : score, cards.length, inX, inY, decor);
          gsap.to(cardsC.scale, { x: scale, duration: 0.15, onComplete: resolve });
        },
      });
    });
  }

  // ── Svetlo glow helpers ───────────────────────────────────────────────────
  private _startSvetloEffect(position: number, container: PIXI.Container): void {
    this._removeSvetloEffect(position);
    this.svetloEffects.set(position, new SvetloGlowEffect(container, 28));
  }

  private _removeSvetloEffect(position: number): void {
    const effect = this.svetloEffects.get(position);
    if (effect) {
      effect.destroy();
      this.svetloEffects.delete(position);
    }
  }

  private animateDeal(position: number, seatX: number, seatY: number, delay: number): void {
    const c = this.seatContainers.get(position);
    if (!c) return;
    const cardsC = c.getChildByLabel('cards') as PIXI.Container;
    if (!cardsC) return;
    const tx = cardsC.x, ty = cardsC.y;
    cardsC.x = this.cx - seatX; cardsC.y = this.cy - seatY; cardsC.alpha = 0;
    gsap.to(cardsC, { x: tx, y: ty, alpha: 1, duration: 0.45, ease: 'back.out(1.3)', delay });
  }

  private _loadAvatarAsync(avatarUrl: string): void {
    this._avatarTextures.set(avatarUrl, 'loading');
    const img = new Image();
    img.onload = () => {
      if (img.naturalWidth === 0 || img.naturalHeight === 0) {
        this._avatarTextures.delete(avatarUrl);
        return;
      }
      try {
        // Feed the raw full-aspect image directly — no canvas pre-crop.
        // The Sprite scale + circular mask replicates <img height:auto> + overflow:hidden,
        // matching the editor and navbar/profile exactly for any aspect ratio.
        const source = new PIXI.ImageSource({ resource: img });
        const tex    = new PIXI.Texture({ source });
        this._avatarTextures.set(avatarUrl, tex);
        if (this._lastState) this.update(this._lastState);
      } catch {
        this._avatarTextures.delete(avatarUrl);
      }
    };
    img.onerror = () => { this._avatarTextures.delete(avatarUrl); };
    img.src = avatarUrl;
  }

  // ── Svarka celebration helpers ────────────────────────────────────────────
  private _burstAt(x: number, y: number, color: number, count: number): void {
    for (let i = 0; i < count; i++) {
      const g = new PIXI.Graphics();
      g.circle(0, 0, 2 + Math.random() * 3).fill({ color });
      g.x = x;
      g.y = y;
      this.celebrationLayer.addChild(g);
      const angle    = Math.random() * Math.PI * 2;
      const speed    = 40 + Math.random() * 80;
      const duration = 0.8 + Math.random() * 0.6;
      gsap.to(g, {
        x: x + Math.cos(angle) * speed,
        y: y + Math.sin(angle) * speed,
        alpha: 0,
        duration,
        ease: 'power2.out',
        onComplete: () => g.destroy(),
      });
    }
  }

  private _spawnConfetti(count: number, ox: number, oy: number): void {
    const COLORS = [0xffd700, 0xff4444, 0x44ff88, 0x44aaff, 0xff88ff, 0xffaa00, 0xffffff];
    for (let i = 0; i < count; i++) {
      const g     = new PIXI.Graphics();
      const color = COLORS[Math.floor(Math.random() * COLORS.length)];
      if (Math.random() > 0.5) {
        const w = 4 + Math.random() * 4;
        const h = 2 + Math.random() * 2;
        g.rect(-w / 2, -h / 2, w, h).fill({ color });
      } else {
        g.circle(0, 0, 2 + Math.random()).fill({ color });
      }
      g.x = ox + (Math.random() - 0.5) * 80;
      g.y = oy + (Math.random() - 0.5) * 80;
      this.celebrationLayer.addChild(g);
      gsap.to(g, {
        x:        g.x + (Math.random() * 2 - 1) * 300,
        y:        g.y - (Math.random() * 200 + 80),
        rotation: g.rotation + Math.random() * 15,
        alpha:    0,
        duration: 2 + Math.random() * 2,
        ease:     'power1.out',
        delay:    Math.random() * 0.6,
        onComplete: () => g.destroy(),
      });
    }
  }

  private _launchRocket(cx: number, cy: number): void {
    const BURST_COLORS = [0xff4400, 0xffaa00, 0xffff00, 0xff0088, 0xffffff];
    const rx = this.rx;
    const ry = this.ry;
    const startX = cx + (Math.random() * 2 - 1) * rx * 1.2;
    const startY = cy + ry * 0.6;
    const endX   = startX + (Math.random() * 2 - 1) * 200;
    const endY   = cy - ry * 0.8 - Math.random() * 100;
    const burstColor = BURST_COLORS[Math.floor(Math.random() * BURST_COLORS.length)];
    const g = new PIXI.Graphics();
    g.circle(0, 0, 4).fill({ color: 0xffff00 });
    g.x = startX;
    g.y = startY;
    this.celebrationLayer.addChild(g);
    gsap.to(g, {
      x: endX,
      y: endY,
      duration: 0.5 + Math.random() * 0.3,
      ease: 'power2.out',
      onComplete: () => {
        g.destroy();
        this._burstAt(endX, endY, burstColor, 50);
      },
    });
  }

  private _drawLightning(): void {
    const { cx, cy, rx, ry } = this;
    const startX = cx + (Math.random() * 2 - 1) * rx;
    const startY = cy - ry - 40;
    const pointCount  = 6 + Math.floor(Math.random() * 4);
    const totalHeight = ry * 1.5;
    const pts: number[] = [startX, startY];
    for (let i = 1; i < pointCount; i++) {
      pts.push(
        startX + (Math.random() * 2 - 1) * 50,
        startY + (totalHeight / (pointCount - 1)) * i,
      );
    }
    const g = new PIXI.Graphics();
    g.moveTo(pts[0], pts[1]);
    for (let i = 2; i < pts.length; i += 2) g.lineTo(pts[i], pts[i + 1]);
    g.stroke({ width: 6, color: 0x88ccff, alpha: 0.3 });
    g.moveTo(pts[0], pts[1]);
    for (let i = 2; i < pts.length; i += 2) g.lineTo(pts[i], pts[i + 1]);
    g.stroke({ width: 2, color: 0xffffff });
    g.alpha = 0;
    this.celebrationLayer.addChild(g);
    gsap.to(g, {
      alpha: 1,
      duration: 0.12,
      yoyo: true,
      repeat: 3,
      onComplete: () => g.destroy(),
    });
  }

  // ── Svarka celebration ─────────────────────────────────────────────────────
  public animateSvarka(winnerPositions: number[]): void {
    this.celebrationLayer.removeChildren();
    this._svarkaTimeouts.forEach(clearTimeout);
    this._svarkaTimeouts = [];

    for (const pos of winnerPositions) {
      const { x, y } = this.seatCoords(pos, this._myPosition);
      this._burstAt(x, y, 0xffd700, 40);
    }

    this._spawnConfetti(300, this.cx, this.cy);

    this.sound('svarka', 0, this.cx);
    for (const delay of [0, 300, 600, 900, 1200]) {
      this._svarkaTimeouts.push(setTimeout(() => this._launchRocket(this.cx, this.cy), delay));
      this.sound('rocket', delay / 1000, this.cx);
    }

    for (const delay of [150, 550, 950]) {
      this._svarkaTimeouts.push(setTimeout(() => this._drawLightning(), delay));
      this.sound('thunder', delay / 1000, this.cx);
    }

    this._svarkaTimeouts.push(setTimeout(() => {
      gsap.to(this.celebrationLayer, {
        alpha: 0,
        duration: 0.8,
        onComplete: () => {
          this.celebrationLayer.removeChildren();
          this.celebrationLayer.alpha = 1;
        },
      });
    }, 4200));
  }

  // ── Lifecycle ─────────────────────────────────────────────────────────────
  destroy(): void {
    for (const [, entry] of this._avatarTextures) {
      if (entry instanceof PIXI.Texture) entry.destroy();
    }
    this._avatarTextures.clear();
    this._lastState = null;
    for (const effect of this.svetloEffects.values()) effect.destroy();
    this.svetloEffects.clear();
    gsap.killTweensOf(this.potCoinsLayer);
    this._svarkaTimeouts.forEach(clearTimeout);
    gsap.killTweensOf(this.celebrationLayer);
    this._initialized = false;
    if (this._resizeObserver) {
      this._resizeObserver.disconnect();
      this._resizeObserver = null;
    }
    if (this._onResize) {
      this.app?.renderer?.off('resize', this._onResize);
      this._onResize = null;
    }
    // Also throws when called twice; PixiJS nulls stage on the first call.
    if (this.app?.stage) this.app.destroy(false);
  }
}
