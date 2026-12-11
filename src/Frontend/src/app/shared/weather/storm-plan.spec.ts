import { STORM_BUILD_SECONDS, STORM_CLEAR_SECONDS, planStorm } from './storm-plan';

describe('planStorm', () => {
  it('lasts 45 to 70 seconds with lightning only while it is fully dark', () => {
    for (let i = 0; i < 200; i++) {
      const plan = planStorm();
      expect(plan.duration).toBeGreaterThanOrEqual(45);
      expect(plan.duration).toBeLessThanOrEqual(70);
      expect(plan.strikes.length).toBeGreaterThanOrEqual(4);
      for (const strike of plan.strikes) {
        expect(strike.at).toBeGreaterThanOrEqual(STORM_BUILD_SECONDS);
        expect(strike.at).toBeLessThanOrEqual(plan.duration - STORM_CLEAR_SECONDS);
        expect(strike.x).toBeGreaterThan(0);
        expect(strike.x).toBeLessThan(1);
      }
    }
  });

  it('keeps strikes apart and has at least one close one', () => {
    for (let i = 0; i < 200; i++) {
      const { strikes } = planStorm();
      for (let s = 1; s < strikes.length; s++) expect(strikes[s].at - strikes[s - 1].at).toBeGreaterThanOrEqual(3.5);
      expect(strikes.some(strike => strike.near)).toBe(true);
    }
  });
});
