import { CARD_H, CARD_W, Point, SEAT_AVATAR_RADIUS, SeatDecorations, SeatLayout, TableGeometry } from './seat-layout';

/** Seats draw their cards and bet at this size: a narrow table has little room. */
const SCALE = 0.5;
/** Half the width of three fanned cards (2px apart) at SCALE. */
const FAN_HALF_WIDTH = ((3 * CARD_W + 2 * 2) / 2) * SCALE;
const GAP = 6;

/**
 * Seat anchors as fractions of the canvas, clockwise from the local player at the bottom:
 * up the left side, two across the top, down the right side.
 */
const ANCHORS: readonly Point[] = [
  { x: 0.50, y: 0.86 },
  { x: 0.13, y: 0.75 },
  { x: 0.13, y: 0.53 },
  { x: 0.13, y: 0.32 },
  { x: 0.32, y: 0.09 },
  { x: 0.68, y: 0.09 },
  { x: 0.87, y: 0.32 },
  { x: 0.87, y: 0.53 },
  { x: 0.87, y: 0.75 },
];

/** The top row's names sit 42px above the avatar's centre: keep them on the canvas. */
const MIN_SEAT_Y = 49;

/** Seats for a portrait phone: a tall table with the player at the bottom, thumb side. */
export class PortraitSeatLayout implements SeatLayout {
  seatPoint(offset: number, { width, height }: TableGeometry): Point {
    const anchor = ANCHORS[offset % 9];
    return { x: anchor.x * width, y: Math.max(anchor.y * height, MIN_SEAT_Y) };
  }

  // The side columns sit closer to the centre than the ellipse's min(rx, ry) + 22 on a narrow
  // canvas, so the bound is measured from the actual points.
  minSeatDistance(geometry: TableGeometry): number {
    return Math.min(...ANCHORS.map((_, offset) => {
      const { x, y } = this.seatPoint(offset, geometry);
      return Math.hypot(x - geometry.cx, y - geometry.cy);
    }));
  }

  // The seats are too close together for full-size cards along each seat's line to the centre
  // (the side seats' fans would run into the seats above and below). Every seat draws small cards
  // right next to its avatar instead, and a shown hand's score where the bet was (see
  // SeatDecorations.score). Positions found by checking every phone canvas in the spec:
  // - side columns: cards beside the avatar toward the centre, bet and score below the cards;
  // - top row: cards beside the avatar toward the screen's edge, bet toward the middle, score
  //   under the avatar (below the cards there is no room on a short phone);
  // - the player at the bottom: cards above the avatar, bet above them (their own score is in
  //   the page, under their hand).
  decorationsFor(seat: Point, { cx, cy }: TableGeometry): SeatDecorations {
    const cardsHalfHeight = (CARD_H * SCALE) / 2;
    if (Math.abs(seat.x - cx) > cx / 2) {
      const cardsX = Math.sign(cx - seat.x) * (SEAT_AVATAR_RADIUS + GAP + FAN_HALF_WIDTH);
      const below  = { x: cardsX, y: cardsHalfHeight + 16 };
      return { cards: { x: cardsX, y: 0 }, coins: below, score: below, scale: SCALE };
    }
    if (seat.y > cy) {
      const cardsY = -(SEAT_AVATAR_RADIUS + GAP + cardsHalfHeight);
      const above  = { x: 0, y: cardsY - (cardsHalfHeight + 16) };
      return { cards: { x: 0, y: cardsY }, coins: above, score: above, scale: SCALE };
    }
    const towardMiddle = seat.x > cx ? -1 : 1;
    return {
      cards: { x: -towardMiddle * (SEAT_AVATAR_RADIUS + GAP + FAN_HALF_WIDTH), y: 0 },
      coins: { x: towardMiddle * (SEAT_AVATAR_RADIUS + GAP + 12), y: 0 },
      score: { x: 0, y: SEAT_AVATAR_RADIUS + GAP + 10 },
      scale: SCALE,
    };
  }
}
