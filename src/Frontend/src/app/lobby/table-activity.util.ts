import { TableSummary } from '../shared/models/table.model';

/** How alive a lobby table is: nobody seated, players seated between hands, or a hand in play. */
export type TableActivity = 'empty' | 'occupied' | 'playing';

/** Phases (Game's `RoundPhase`, or "Waiting" when no round exists) in which no hand is in play. */
const IDLE_PHASES: ReadonlySet<string> = new Set(['Waiting', 'Complete']);

export function tableActivity(table: Pick<TableSummary, 'seatsOccupied' | 'phase'>): TableActivity {
  if (table.seatsOccupied === 0) return 'empty';
  return IDLE_PHASES.has(table.phase) ? 'occupied' : 'playing';
}

/** The same tables with the empty ones last: a new player should meet a live table first. */
export function emptyTablesLast<T extends Pick<TableSummary, 'seatsOccupied'>>(tables: readonly T[]): T[] {
  return [...tables].sort((a, b) => Number(a.seatsOccupied === 0) - Number(b.seatsOccupied === 0));
}

const PHASE_LABELS: Readonly<Record<string, string>> = {
  Waiting:   'Чака играчи',
  Ante:      'Вход',
  Dealing:   'Раздаване',
  BlindBet:  'Сляпо залагане',
  NormalBet: 'Залагане',
  LightBet:  'Светло',
  Showdown:  'Показване',
  Svarka:    'Сварка',
  Complete:  'Между ръцете',
};

export function phaseLabel(phase: string): string {
  return PHASE_LABELS[phase] ?? phase;
}
