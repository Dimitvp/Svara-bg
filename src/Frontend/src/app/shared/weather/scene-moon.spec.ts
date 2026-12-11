import { moonArcY } from './scene-moon';

describe('moonArcY', () => {
  it('peaks over the middle of the scene', () => {
    expect(moonArcY(800)).toBe(104);
    expect(moonArcY(500)).toBeGreaterThan(104);
    expect(moonArcY(1100)).toBeCloseTo(moonArcY(500));
  });

  it('is low at both edges, down by the rooftops', () => {
    expect(moonArcY(0)).toBe(410);
    expect(moonArcY(1600)).toBe(410);
  });

  it('is behind the blocks before it rises and after it sets', () => {
    expect(moonArcY(-160)).toBeGreaterThan(500);
    expect(moonArcY(1760)).toBeGreaterThan(500);
  });
});
