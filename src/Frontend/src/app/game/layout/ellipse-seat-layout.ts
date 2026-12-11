import { Point, SeatDecorations, SeatLayout, TableGeometry } from './seat-layout';

/** Offset 0 (the local player) at the top centre, then clockwise. */
const SEAT_ANGLES_DEG = [270, 310, 350, 30, 70, 110, 150, 190, 230];

/** How far outside the felt's ellipse the seats sit. */
const RIM_GAP = 22;

/** Seats around the felt's ellipse: the table for a wide screen. */
export class EllipseSeatLayout implements SeatLayout {
  seatPoint(offset: number, { cx, cy, rx, ry }: TableGeometry): Point {
    const rad = (SEAT_ANGLES_DEG[offset % 9] * Math.PI) / 180;
    return {
      x: cx + (rx + RIM_GAP) * Math.cos(rad),
      y: cy + (ry + RIM_GAP) * Math.sin(rad),
    };
  }

  // rx and ry can differ a lot on a short/wide window, so whichever is smaller.
  minSeatDistance({ rx, ry }: TableGeometry): number {
    return Math.min(rx, ry) + RIM_GAP;
  }

  // Every seat of the wide table has room toward the centre.
  decorationsFor(): SeatDecorations | null {
    return null;
  }
}
