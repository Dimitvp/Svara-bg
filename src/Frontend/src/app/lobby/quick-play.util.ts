import { TableSummary } from '../shared/models/table.model';
import { tableActivity } from './table-activity.util';

const DEFAULT_BUY_IN_ANTES = 10;
const MIN_DEFAULT_BUY_IN   = 100;

/** The chips a player sits down with when they did not choose: ten antes, within what they have and the table allows. */
export function quickPlayBuyIn(table: Pick<TableSummary, 'anteAmount' | 'maxBuyIn'>, balance: number): number {
  const preferred = Math.max(table.anteAmount * DEFAULT_BUY_IN_ANTES, MIN_DEFAULT_BUY_IN);
  return Math.min(preferred, balance, table.maxBuyIn ?? Infinity);
}

/**
 * The table where a new player gets a hand soonest: an official one with somebody already seated and
 * a free seat, preferring a hand in play, then more people. Null when there is no such table.
 */
export function pickQuickPlayTable(tables: readonly TableSummary[], balance: number): TableSummary | null {
  const people    = (t: TableSummary) => t.seatsOccupied - t.botsSeated;
  const isPlaying = (t: TableSummary) => Number(tableActivity(t) === 'playing');

  const [best] = tables
    .filter(t => t.isHouseTable && !t.hasPassword)
    .filter(t => t.seatsOccupied > 0 && t.seatsOccupied < t.seatsTotal)
    .filter(t => quickPlayBuyIn(t, balance) >= t.anteAmount)
    .sort((a, b) => isPlaying(b) - isPlaying(a) || people(b) - people(a));
  return best ?? null;
}
