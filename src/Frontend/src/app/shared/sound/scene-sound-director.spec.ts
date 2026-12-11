import { crossings, either, whenOpacityDrops, whenOpacityRises, whenScaled } from './scene-sound-director';

const frame = (computedOffset: number, props: Record<string, string>) =>
  ({ computedOffset, offset: computedOffset, easing: 'linear', composite: 'auto', ...props }) as ComputedKeyframe;

describe('scene sound offsets', () => {
  it('finds the landings of a hop by their squash', () => {
    const hop = [
      frame(0,      { transform: 'translateY(0px) scale(1.16, 0.84)' }),
      frame(0.0073, { transform: 'translateY(-22px) scale(1, 1)' }),
      frame(0.0146, { transform: 'translateY(0) scale(1.16,.84)' }),
    ];
    expect(whenScaled(1.16, 0.84)(hop)).toEqual([0, 0.0146]);
  });

  it('finds where something appears and where a lamp dips', () => {
    const keyframes = [
      frame(0,    { opacity: '0' }),
      frame(0.4,  { opacity: '0' }),
      frame(0.41, { opacity: '1' }),
      frame(0.6,  { opacity: '0.3' }),
      frame(1,    { opacity: '1' }),
    ];
    expect(whenOpacityRises()(keyframes)).toEqual([0.41, 1]);
    expect(whenOpacityDrops()(keyframes)).toEqual([0.6]);
    expect(either(whenOpacityRises(), whenOpacityDrops())(keyframes)).toEqual([0.41, 1, 0.6]);
  });
});

describe('crossings', () => {
  it('returns the points inside the window, after its start', () => {
    expect(crossings([0.25, 0.75], 0.25, 0.8)).toEqual([0.75]);
  });

  it('carries across the end of a loop into the next one', () => {
    expect(crossings([0.1, 0.95], 2.9, 3.2)).toEqual([2.95, 3.1]);
  });

  it('returns nothing for an empty window', () => {
    expect(crossings([0.5], 1.5, 1.5)).toEqual([]);
  });
});
