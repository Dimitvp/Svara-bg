import type { SoundCue } from './sound-cues';

/** A keyframe as `KeyframeEffect.getKeyframes()` returns it. */
type Keyframe = ComputedKeyframe;

/** Where in an animation's cycle (0…1) a sound belongs. */
type OffsetRule = (keyframes: Keyframe[]) => number[];

interface SceneCueRule {
  cue: SoundCue;
  offsets: OffsetRule;
  /** Chance that a given occurrence sounds, so the pets don't repeat themselves like clockwork. */
  chance?: number;
}

/**
 * Keyframe offsets whose `transform` has `scale(x, y)`. Compared as numbers, since browsers
 * write the same value differently (".84", "0.84").
 */
export function whenScaled(x: number, y: number): OffsetRule {
  return keyframes => keyframes
    .filter(k => {
      const match = /scale\(\s*([-\d.]+)\s*,\s*([-\d.]+)\s*\)/.exec(String(k['transform'] ?? ''));
      return !!match && Math.abs(Number(match[1]) - x) < 0.001 && Math.abs(Number(match[2]) - y) < 0.001;
    })
    .map(k => k.computedOffset);
}

/** Keyframe offsets where opacity jumps from below `threshold` to at or above it. */
export function whenOpacityRises(threshold = 0.5): OffsetRule {
  return keyframes => opacitySteps(keyframes)
    .filter(([before, after]) => before < threshold && after >= threshold)
    .map(([, , offset]) => offset);
}

/** Keyframe offsets where opacity falls by at least `by`. */
export function whenOpacityDrops(by = 0.4): OffsetRule {
  return keyframes => opacitySteps(keyframes)
    .filter(([before, after]) => before - after >= by)
    .map(([, , offset]) => offset);
}

export function at(...offsets: number[]): OffsetRule {
  return () => offsets;
}

/** The offsets of all the given rules together. */
export function either(...rules: OffsetRule[]): OffsetRule {
  return keyframes => rules.flatMap(rule => rule(keyframes));
}

function opacitySteps(keyframes: Keyframe[]): [before: number, after: number, offset: number][] {
  const steps: [number, number, number][] = [];
  for (let i = 1; i < keyframes.length; i++) {
    const before = Number(keyframes[i - 1]['opacity']);
    const after  = Number(keyframes[i]['opacity']);
    if (!Number.isNaN(before) && !Number.isNaN(after)) steps.push([before, after, keyframes[i].computedOffset]);
  }
  return steps;
}

/**
 * Both scenes share these animations (as `lob-*` and `tbl-*`). Offsets come from the keyframes
 * where they can, so a regenerated scene stays in sync without touching this table.
 */
const SCENE_CUES: Record<string, SceneCueRule> = {
  'chk-hop':        { cue: 'hop',           offsets: whenScaled(1.16, 0.84) },
  'chk-dust':       { cue: 'land',          offsets: whenOpacityRises(0.3) },
  'walk-bike':      { cue: 'bike-bell',     offsets: at(0.17), chance: 0.8 },
  // The cats meow as they sit down and as they get up to go.
  'cat-a-sit':      { cue: 'meow',          offsets: either(whenOpacityRises(), whenOpacityDrops()), chance: 0.9 },
  'cat-b-sit':      { cue: 'meow',          offsets: either(whenOpacityRises(), whenOpacityDrops()), chance: 0.9 },
  'cat-street-sit': { cue: 'meow',          offsets: either(whenOpacityRises(), whenOpacityDrops()), chance: 0.9 },
  'flick':          { cue: 'lamp-buzz',     offsets: whenOpacityDrops() },
  'dying':          { cue: 'lamp-zap',      offsets: whenOpacityDrops() },
  'shoot':          { cue: 'shooting-star', offsets: whenOpacityRises() },
};

const SCENE_PREFIX = /^(lob|tbl)-/;
const POLL_MS = 200;
/** How far ahead (seconds) sounds are scheduled; a bit over one poll so none fall in a gap. */
const LOOKAHEAD_S = 0.3;

export type ScenePlay = (cue: SoundCue, delaySeconds: number, pan: number) => void;

interface Tracked {
  rule: SceneCueRule;
  offsets: number[];
  /** Cycle position (iterations + progress) up to which sounds are already scheduled. */
  scheduledUntil: number | null;
}

/**
 * Voices a scene's moving elements: reads its running CSS animations and schedules each sound
 * at the point of the cycle it belongs to, panned to where the element is on screen. A paused or
 * reduced-motion scene stops its animations, and so its sounds.
 */
export class SceneSoundDirector {
  private readonly tracked = new WeakMap<Animation, Tracked | null>();
  private readonly timer: ReturnType<typeof setInterval>;

  constructor(private readonly svg: SVGSVGElement, private readonly play: ScenePlay) {
    this.timer = setInterval(() => this.schedule(), POLL_MS);
  }

  dispose(): void {
    clearInterval(this.timer);
  }

  private schedule(): void {
    if (!this.svg.isConnected) return;
    for (const animation of this.svg.getAnimations({ subtree: true })) {
      const tracked = this.track(animation);
      if (!tracked) continue;

      const timing = animation.effect?.getComputedTiming();
      const duration = Number(timing?.duration);
      if (animation.playState !== 'running' || !timing || timing.progress == null || !(duration > 0)) {
        tracked.scheduledUntil = null;
        continue;
      }

      const now = (timing.currentIteration ?? 0) + timing.progress;
      const rate = animation.playbackRate || 1;
      const horizon = now + (LOOKAHEAD_S * rate * 1000) / duration;
      // A first look, or a resume after a pause or a hidden tab: start from here, no catch-up burst.
      const from = tracked.scheduledUntil !== null && tracked.scheduledUntil >= now ? tracked.scheduledUntil : now;

      for (const point of crossings(tracked.offsets, from, horizon)) {
        if (tracked.rule.chance !== undefined && Math.random() >= tracked.rule.chance) continue;
        const delay = ((point - now) * duration) / rate / 1000;
        this.play(tracked.rule.cue, Math.max(0, delay), panOf(animation));
      }
      tracked.scheduledUntil = horizon;
    }
  }

  private track(animation: Animation): Tracked | null {
    let tracked = this.tracked.get(animation);
    if (tracked !== undefined) return tracked;

    const name = (animation as CSSAnimation).animationName?.replace(SCENE_PREFIX, '');
    const rule = name ? SCENE_CUES[name] : undefined;
    const effect = animation.effect as KeyframeEffect | null;

    // 0% and 100% are the same moment of a loop, so offsets are kept once each, within [0, 1).
    const offsets = rule && effect ? [...new Set(rule.offsets(effect.getKeyframes()).map(o => o % 1))] : [];
    tracked = rule && offsets.length ? { rule, offsets, scheduledUntil: null } : null;
    this.tracked.set(animation, tracked);
    return tracked;
  }
}

/** Cycle positions in (from, to] that land on one of the offsets, across iteration boundaries. */
export function crossings(offsets: number[], from: number, to: number): number[] {
  const points: number[] = [];
  for (let cycle = Math.floor(from); cycle <= Math.floor(to); cycle++) {
    for (const offset of offsets) {
      const point = cycle + offset;
      if (point > from && point <= to) points.push(point);
    }
  }
  return points.sort((a, b) => a - b);
}

function panOf(animation: Animation): number {
  const target = (animation.effect as KeyframeEffect | null)?.target;
  if (!target || !window.innerWidth) return 0;
  const rect = target.getBoundingClientRect();
  const pan = ((rect.left + rect.width / 2) / window.innerWidth) * 2 - 1;
  return Math.max(-1, Math.min(1, pan)) * 0.8;
}
