import { EllipseSeatLayout } from './ellipse-seat-layout';
import { tableGeometry } from './seat-layout';

// Seat points the renderer produced before the layout was extracted from it (offsets 0..8).
// Any change here moves every seat on the desktop table.
const GOLDEN: Record<string, { seats: [number, number][]; minDistance: number }> = {
  '1920x1080': {
    seats: [[960, 172.4], [1418.436, 258.402], [1662.365, 476.167], [1577.649, 723.8], [1203.929, 885.431],
            [716.071, 885.431], [342.351, 723.8], [257.635, 476.167], [501.564, 258.402]],
    minDistance: 367.6,
  },
  '1366x768': {
    seats: [[683, 116.24], [1013.239, 178.884], [1188.955, 337.504], [1127.929, 517.88], [858.716, 635.612],
            [507.284, 635.612], [238.071, 517.88], [177.045, 337.504], [352.761, 178.884]],
    minDistance: 267.76,
  },
  '800x450': {
    seats: [[400, 59], [599.264, 97.837], [705.29, 196.174], [668.468, 308], [506.026, 380.989],
            [293.974, 380.989], [131.532, 308], [94.71, 196.174], [200.736, 97.837]],
    minDistance: 166,
  },
};

describe('EllipseSeatLayout', () => {
  const layout = new EllipseSeatLayout();

  for (const [size, expected] of Object.entries(GOLDEN)) {
    const [width, height] = size.split('x').map(Number);
    const geometry = tableGeometry(width, height);

    it(`keeps every seat where it was at ${size}`, () => {
      expected.seats.forEach(([x, y], offset) => {
        const point = layout.seatPoint(offset, geometry);
        expect(point.x).toBeCloseTo(x, 3);
        expect(point.y).toBeCloseTo(y, 3);
      });
    });

    it(`keeps the pot's seat distance bound at ${size}`, () => {
      expect(layout.minSeatDistance(geometry)).toBeCloseTo(expected.minDistance, 3);
    });
  }
});
