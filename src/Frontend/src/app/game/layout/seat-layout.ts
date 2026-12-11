export interface Point {
  readonly x: number;
  readonly y: number;
}

/** The table as the renderer draws it: felt centre and radii, in canvas pixels. */
export interface TableGeometry {
  readonly cx: number;
  readonly cy: number;
  readonly rx: number;
  readonly ry: number;
  readonly width: number;
  readonly height: number;
}

/** The felt for a canvas of this size: centred, 72% as wide and 64% as tall. */
export function tableGeometry(width: number, height: number): TableGeometry {
  return { cx: width / 2, cy: height / 2, rx: width * 0.36, ry: height * 0.32, width, height };
}

/** Sizes of the things drawn at a seat, in canvas pixels at scale 1. */
export const SEAT_AVATAR_RADIUS = 28;
export const CARD_W = 40;
export const CARD_H = 56;

/**
 * Where a seat's cards and bet sit when not on the line toward the table's centre: offsets from
 * the seat, the card fan running horizontally.
 */
export interface SeatDecorations {
  readonly cards: Point;
  readonly coins: Point;
  /** A shown hand's score. The bet is hidden while it shows, so the two may share a place. */
  readonly score: Point;
  /** The cards and the coin stack are drawn at this size. */
  readonly scale: number;
}

/**
 * Where the nine seats sit on the canvas. The renderer draws everything else (felt, cards, coins,
 * pot) around whatever points a layout gives it.
 */
export interface SeatLayout {
  /** Offset 0 is the local player; a growing offset goes clockwise on screen. */
  seatPoint(offset: number, geometry: TableGeometry): Point;

  /**
   * A lower bound on every seat's distance to (cx, cy). The pot is kept within 30% of it, which
   * clears each seat's own cards, coins and bet label (see TableRenderer.update). A layout must
   * never place a seat closer than this.
   */
  minSeatDistance(geometry: TableGeometry): number;

  /**
   * Where this seat's cards and bet go, or null for the renderer's default: full size, along
   * the line from the seat toward the table's centre.
   */
  decorationsFor(seat: Point, geometry: TableGeometry): SeatDecorations | null;
}
