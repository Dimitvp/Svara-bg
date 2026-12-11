/** One lightning strike in a storm. */
export interface Strike {
  /** Seconds from the start of the storm. */
  at: number;
  /** Close strikes get a bolt, a brighter flash and a sharp crack; far ones only rumble. */
  near: boolean;
  /** Where in the sky (0 = left edge, 1 = right edge of the 1600-wide scene). */
  x: number;
}

/**
 * A passing storm, from the first cloud to clear sky: dark clouds cover the moon, rain builds,
 * lightning strikes a few times, and it all clears again. The scene and the sound both play
 * the same plan, so each thunder clap follows its own flash.
 */
export interface StormPlan {
  /** Seconds, start to clear sky. */
  duration: number;
  strikes: Strike[];
}

/** Seconds the storm takes to build up, and to clear at the end. */
export const STORM_BUILD_SECONDS = 5;
export const STORM_CLEAR_SECONDS = 7;

const MIN_STRIKE_GAP_SECONDS = 3.5;

export function planStorm(random: () => number = Math.random): StormPlan {
  const duration = 45 + random() * 25;
  const first = STORM_BUILD_SECONDS;
  const last = duration - STORM_CLEAR_SECONDS - 1;

  // Strikes all through the dark part of the storm, a few seconds apart.
  const strikes: Strike[] = [];
  let at = first + random() * 1.5;
  for (let i = 0; at <= last; i++) {
    strikes.push({ at, near: i === 1 || random() < 0.35, x: 0.08 + random() * 0.84 });
    at += MIN_STRIKE_GAP_SECONDS + random() * 4.5;
  }
  return { duration, strikes };
}
