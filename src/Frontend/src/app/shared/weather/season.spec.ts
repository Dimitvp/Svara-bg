import { leafColour, seasonAt } from './season';

const on = (month: number, day: number, year = 2026) => seasonAt(new Date(year, month - 1, day));

describe('seasonAt', () => {
  it('has the trees half bare in early November, in autumn colours, with leaves falling', () => {
    const november = on(11, 5);
    expect(november.foliage).toBeGreaterThan(0.4);
    expect(november.foliage).toBeLessThan(0.6);
    expect(november.palette.green).toBe(0);
    expect(november.shedding).toBe(1);
    expect(november.precipitation).toBe('rain');
  });

  it('has bare trees and snow from December through February', () => {
    for (const [month, day] of [[12, 1], [12, 25], [1, 15], [2, 28]]) {
      const winter = on(month, day);
      expect(winter.foliage).toBe(0);
      expect(winter.precipitation).toBe('snow');
      expect(winter.snowCover).toBeGreaterThan(0.25);
    }
  });

  it('lays the snow thin in early December, deepest in February, and has it gone by mid March', () => {
    expect(on(11, 30).snowCover).toBe(0);
    expect(on(12, 2).snowCover).toBeLessThan(on(1, 10).snowCover);
    expect(on(2, 1).snowCover).toBe(1);
    expect(on(3, 3).snowCover).toBeLessThan(0.5);
    expect(on(3, 20).snowCover).toBe(0);
    expect(on(7, 10).snowCover).toBe(0);
  });

  it('puts the Christmas hat on through December and January only', () => {
    expect(on(12, 1).christmas).toBe(true);
    expect(on(1, 31).christmas).toBe(true);
    expect(on(11, 30).christmas).toBe(false);
    expect(on(2, 1).christmas).toBe(false);
  });

  it('brings rain back in spring and fresh leaves in April', () => {
    expect(on(3, 20).precipitation).toBe('rain');
    const april = on(4, 20);
    expect(april.foliage).toBeGreaterThan(0.3);
    expect(april.palette.fresh).toBeGreaterThan(0);
  });

  it('has full green crowns in summer and no falling leaves', () => {
    const july = on(7, 10);
    expect(july.foliage).toBe(1);
    expect(leafColour(july.palette, 0.5)).toBe('green');
    expect(july.shedding).toBe(0);
  });

  it('lines leap years up with the others', () => {
    expect(on(11, 5, 2028)).toEqual(on(11, 5, 2026));
  });
});
