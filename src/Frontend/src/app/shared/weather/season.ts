/** Leaf colours a tree can show, from spring green to the last brown leaves of late autumn. */
export type LeafColour = 'fresh' | 'green' | 'yellow' | 'orange' | 'red' | 'brown';

export type Precipitation = 'rain' | 'snow';

/** What the квартал looks like on a given day of a Bulgarian year. */
export interface Season {
  /** Share of a full summer crown still on the trees, 0 (bare) … 1. */
  foliage: number;
  /** How the leaves still on the trees divide between the colours (weights, not normalised). */
  palette: Record<LeafColour, number>;
  /** How hard the wind strips the trees, 0 (no falling leaves) … 1 (late autumn). */
  shedding: number;
  precipitation: Precipitation;
  /** How deep the snow lies on the roofs, ledges and pavement, 0 (none) … 1 (deep midwinter). */
  snowCover: number;
  /** December and January: Чечак wears a Christmas hat. */
  christmas: boolean;
}

interface SeasonPoint {
  /** Day of the year, 0 = 1 January. */
  day: number;
  foliage: number;
  shedding: number;
  palette: Partial<Record<LeafColour, number>>;
  /** Snow lying on the ground; 0 when left out. */
  snow?: number;
}

/**
 * The year of a beech or an oak in a Sofia квартал. Between two points everything changes
 * gradually, so November starts half bare in autumn colours and ends with the last brown leaves,
 * and the snow lies thin in early December, deepest in February and melts away in early March.
 */
const YEAR: SeasonPoint[] = [
  { day: 0,   foliage: 0,    shedding: 0,    palette: { brown: 1 }, snow: 0.85 },
  { day: 31,  foliage: 0,    shedding: 0,    palette: { brown: 1 }, snow: 1 },      // February: deepest
  { day: 52,  foliage: 0,    shedding: 0,    palette: { brown: 1 }, snow: 0.85 },
  { day: 66,  foliage: 0,    shedding: 0,    palette: { brown: 1 }, snow: 0.3 },    // early March: thawing
  { day: 74,  foliage: 0,    shedding: 0,    palette: { fresh: 1 } },   // mid March: still bare, the snow gone
  { day: 95,  foliage: 0.25, shedding: 0,    palette: { fresh: 1 } },   // early April: buds and first leaves
  { day: 125, foliage: 0.9,  shedding: 0,    palette: { fresh: 1, green: 1 } },
  { day: 160, foliage: 1,    shedding: 0,    palette: { green: 1 } },
  { day: 245, foliage: 1,    shedding: 0,    palette: { green: 1 } },   // early September
  { day: 270, foliage: 0.95, shedding: 0.15, palette: { green: 2, yellow: 1 } },
  { day: 290, foliage: 0.85, shedding: 0.45, palette: { green: 1, yellow: 3, orange: 2, red: 1 } },
  { day: 305, foliage: 0.55, shedding: 1,    palette: { yellow: 2, orange: 3, red: 2, brown: 2 } }, // 1 November
  { day: 320, foliage: 0.3,  shedding: 1,    palette: { yellow: 1, orange: 2, red: 1, brown: 3 } },
  { day: 333, foliage: 0,    shedding: 0.2,  palette: { brown: 1 } },   // 30 November: bare, no snow yet
  { day: 334, foliage: 0,    shedding: 0.2,  palette: { brown: 1 }, snow: 0.3 },   // 1 December: the first snow
  { day: 350, foliage: 0,    shedding: 0,    palette: { brown: 1 }, snow: 0.7 },
  { day: 365, foliage: 0,    shedding: 0,    palette: { brown: 1 }, snow: 0.85 },
];

const LEAF_COLOURS: LeafColour[] = ['fresh', 'green', 'yellow', 'orange', 'red', 'brown'];

/** Snow from December to the first days of March, rain the rest of the year. */
const SNOW_FROM_DAY = 334;
const SNOW_UNTIL_DAY = 68;

export function seasonAt(date: Date): Season {
  const day = dayOfYear(date);
  const next = YEAR.findIndex(point => point.day > day);
  const to = YEAR[next === -1 ? YEAR.length - 1 : next];
  const from = YEAR[Math.max(0, (next === -1 ? YEAR.length : next) - 1)];
  const t = to.day === from.day ? 0 : (day - from.day) / (to.day - from.day);
  const mix = (a: number, b: number) => a + (b - a) * t;

  const palette = {} as Record<LeafColour, number>;
  for (const colour of LEAF_COLOURS) palette[colour] = mix(from.palette[colour] ?? 0, to.palette[colour] ?? 0);

  return {
    foliage: mix(from.foliage, to.foliage),
    palette,
    shedding: mix(from.shedding, to.shedding),
    precipitation: day >= SNOW_FROM_DAY || day < SNOW_UNTIL_DAY ? 'snow' : 'rain',
    snowCover: mix(from.snow ?? 0, to.snow ?? 0),
    christmas: date.getMonth() === 11 || date.getMonth() === 0,
  };
}

/** Picks a colour from `palette` for a leaf, `u` being a stable random number in [0, 1). */
export function leafColour(palette: Record<LeafColour, number>, u: number): LeafColour {
  const total = LEAF_COLOURS.reduce((sum, colour) => sum + palette[colour], 0);
  let left = u * total;
  for (const colour of LEAF_COLOURS) {
    left -= palette[colour];
    if (left < 0) return colour;
  }
  return 'brown';
}

/** 0 = 1 January; a leap day counts as 28 February's twin, so dates line up every year. */
function dayOfYear(date: Date): number {
  // Calendar dates in UTC, so a daylight-saving hour never shifts the day.
  const day = (Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) - Date.UTC(date.getFullYear(), 0, 1)) / 86_400_000;
  const leap = new Date(date.getFullYear(), 1, 29).getMonth() === 1;
  return leap && day > 58 ? day - 1 : day;
}
