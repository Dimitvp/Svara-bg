import { PortraitSeatLayout } from './portrait-seat-layout';
import { tableGeometry } from './seat-layout';

// Canvas sizes left for the table on common phones once the top bar and the bottom
// action area take their share of the screen.
const CANVASES: [number, number][] = [[390, 568], [360, 464], [375, 391], [412, 632]];

const AVATAR_RADIUS = 28;

describe('PortraitSeatLayout', () => {
  const layout = new PortraitSeatLayout();

  for (const [width, height] of CANVASES) {
    const geometry = tableGeometry(width, height);
    const points   = Array.from({ length: 9 }, (_, offset) => layout.seatPoint(offset, geometry));

    it(`puts the local player at the bottom centre at ${width}x${height}`, () => {
      expect(points[0].x).toBeCloseTo(width / 2);
      expect(points[0].y).toBeGreaterThan(height * 0.8);
    });

    it(`keeps every avatar inside the canvas at ${width}x${height}`, () => {
      for (const p of points) {
        expect(p.x - AVATAR_RADIUS).toBeGreaterThanOrEqual(0);
        expect(p.x + AVATAR_RADIUS).toBeLessThanOrEqual(width);
        expect(p.y - AVATAR_RADIUS).toBeGreaterThanOrEqual(0);
        expect(p.y + AVATAR_RADIUS).toBeLessThanOrEqual(height);
      }
    });

    it(`keeps avatars apart at ${width}x${height}`, () => {
      for (let a = 0; a < 9; a++) {
        for (let b = a + 1; b < 9; b++) {
          const gap = Math.hypot(points[a].x - points[b].x, points[a].y - points[b].y);
          expect(gap, `seats ${a} and ${b}`).toBeGreaterThanOrEqual(2 * AVATAR_RADIUS + 20);
        }
      }
    });

    it(`keeps every seat's cards, bet and score off the other seats at ${width}x${height}`, () => {
      type Box = { left: number; right: number; top: number; bottom: number };
      // Edges may touch (up to 2px), not overlap.
      const overlaps = (a: Box, b: Box) =>
        a.left < b.right - 2 && b.left < a.right - 2 && a.top < b.bottom - 2 && b.top < a.bottom - 2;
      const fans: Box[] = points.map(p => {
        const decor = layout.decorationsFor(p, geometry);
        const halfW = ((3 * 40 + 4) / 2) * decor.scale;
        const halfH = (56 / 2) * decor.scale;
        const x = p.x + decor.cards.x, y = p.y + decor.cards.y;
        return { left: x - halfW, right: x + halfW, top: y - halfH, bottom: y + halfH };
      });
      const avatars: Box[] = points.map(p => ({
        left: p.x - AVATAR_RADIUS, right: p.x + AVATAR_RADIUS, top: p.y - AVATAR_RADIUS, bottom: p.y + AVATAR_RADIUS,
      }));
      // The biggest bet stack a seat draws: COIN_MAX_RADIUS 22, x1.2 with few players, at the layout's scale.
      const coins: Box[] = points.map(p => {
        const decor = layout.decorationsFor(p, geometry);
        const r = 22 * 1.2 * decor.scale;
        const x = p.x + decor.coins.x, y = p.y + decor.coins.y;
        return { left: x - r, right: x + r, top: y - r, bottom: y + r };
      });
      // A shown hand's score ("= 32.5 т." with its pill); the bet is hidden while it shows.
      // The local player's own score is in the page, never on the canvas.
      const scores: (Box | null)[] = points.map((p, offset) => {
        if (offset === 0) return null;
        const decor = layout.decorationsFor(p, geometry);
        const x = p.x + decor.score.x, y = p.y + decor.score.y;
        return { left: x - 30, right: x + 30, top: y - 10, bottom: y + 10 };
      });
      const names: Box[] = points.map(p => {
        const y = p.y + (geometry.cy - p.y > 0 ? -42 : 42);
        return { left: p.x - 35, right: p.x + 35, top: y - 7, bottom: y + 7 };
      });
      for (let a = 0; a < 9; a++) {
        const score = scores[a];
        if (score) {
          expect(score.left, `seat ${a}'s score inside`).toBeGreaterThanOrEqual(0);
          expect(score.right, `seat ${a}'s score inside`).toBeLessThanOrEqual(width);
          expect(overlaps(score, avatars[a]) || overlaps(score, fans[a]), `seat ${a}'s score on itself`).toBe(false);
        }
        for (let b = 0; b < 9; b++) {
          if (a === b) continue;
          expect(overlaps(fans[a], avatars[b]), `seat ${a}'s cards on seat ${b}`).toBe(false);
          expect(overlaps(fans[a], names[b]), `seat ${a}'s cards on seat ${b}'s name`).toBe(false);
          expect(overlaps(coins[a], fans[b]), `seat ${a}'s bet on seat ${b}'s cards`).toBe(false);
          expect(overlaps(coins[a], avatars[b]), `seat ${a}'s bet on seat ${b}`).toBe(false);
          if (a < b) expect(overlaps(fans[a], fans[b]), `seats ${a} and ${b}'s cards`).toBe(false);
          if (!score) continue;
          const others: [string, Box | null][] = [
            ['cards', fans[b]], ['avatar', avatars[b]], ['name', names[b]], ['score', scores[b]],
            ['bet', scores[b] ? null : coins[b]],
          ];
          for (const [what, box] of others) {
            if (box) expect(overlaps(score, box), `seat ${a}'s score on seat ${b}'s ${what}`).toBe(false);
          }
        }
      }
    });

    it(`keeps every name on the canvas at ${width}x${height}`, () => {
      // The renderer puts a seat's name 42px from the avatar's centre, on the side away from the
      // table's centre; the text is about 14px tall.
      for (const p of points) {
        const nameY = p.y + (geometry.cy - p.y > 0 ? -42 : 42);
        expect(nameY - 7).toBeGreaterThanOrEqual(0);
        expect(nameY + 7).toBeLessThanOrEqual(height);
      }
    });

    it(`never places a seat closer to the centre than its own bound at ${width}x${height}`, () => {
      const bound = layout.minSeatDistance(geometry);
      for (const p of points) {
        expect(Math.hypot(p.x - geometry.cx, p.y - geometry.cy)).toBeGreaterThanOrEqual(bound - 1e-9);
      }
    });
  }

  it('puts side seats\' cards beside the avatar, toward the centre and inside the canvas', () => {
    const geometry = tableGeometry(375, 391);
    for (const offset of [1, 2, 3, 6, 7, 8]) {
      const seat  = layout.seatPoint(offset, geometry);
      const decor = layout.decorationsFor(seat, geometry);
      const inward = Math.sign(geometry.cx - seat.x);

      expect(Math.sign(decor.cards.x)).toBe(inward);
      expect(Math.abs(decor.cards.x)).toBeGreaterThan(28);          // clear of the avatar
      const fanHalf = ((3 * 40 + 4) / 2) * decor.scale;
      expect(seat.x + decor.cards.x - fanHalf).toBeGreaterThanOrEqual(0);
      expect(seat.x + decor.cards.x + fanHalf).toBeLessThanOrEqual(geometry.width);
      expect(decor.coins.y).toBeGreaterThan(0);                     // the bet below the cards
    }
  });

  it('puts the top row\'s cards toward the screen\'s edge and the local player\'s above them', () => {
    const geometry = tableGeometry(375, 391);
    for (const offset of [4, 5]) {
      const seat  = layout.seatPoint(offset, geometry);
      const decor = layout.decorationsFor(seat, geometry);
      expect(Math.sign(decor.cards.x)).toBe(Math.sign(seat.x - geometry.cx));
      expect(decor.cards.y).toBe(0);
      expect(decor.score.y).toBeGreaterThan(28);                  // under the avatar
    }
    const mine = layout.decorationsFor(layout.seatPoint(0, geometry), geometry);
    expect(mine.cards.y).toBeLessThan(-28);
  });

  it('goes clockwise from the bottom: up the left side, across the top, down the right', () => {
    const geometry = tableGeometry(390, 556);
    const [me, ...others] = Array.from({ length: 9 }, (_, offset) => layout.seatPoint(offset, geometry));
    const left  = others.slice(0, 3);
    const right = others.slice(5);
    expect(left.every(p => p.x < me.x)).toBe(true);
    expect(left[0].y).toBeGreaterThan(left[2].y);
    expect(right.every(p => p.x > me.x)).toBe(true);
    expect(right[0].y).toBeLessThan(right[2].y);
  });
});
