import { valueAt } from './sound-engine';

describe('valueAt', () => {
  const rain: [number, number][] = [[0, 0], [2, 0], [6, 1], [20, 1], [25, 0]];

  it('joins a storm already under way at the level it has there', () => {
    expect(valueAt(rain, 4)).toBeCloseTo(0.5);
    expect(valueAt(rain, 10)).toBe(1);
    expect(valueAt(rain, 22.5)).toBeCloseTo(0.5);
  });

  it('holds the end values outside the line', () => {
    expect(valueAt(rain, -1)).toBe(0);
    expect(valueAt(rain, 40)).toBe(0);
  });
});
