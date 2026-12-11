export interface LeaderboardEntry {
  rank:        number;
  playerId:    string;
  displayName: string;
  netChips:    number;
  totalRounds: number;
  totalWins:   number;
}

export interface PlayerStats {
  playerId:        string;
  displayName:     string;
  totalRounds:     number;
  totalWins:       number;
  totalFolds:      number;
  totalLightBets:  number;
  totalSvarkas:    number;
  totalChipsIn:    number;
  totalChipsOut:   number;
  netChips:        number;
  bestCombination: string | null;
  lastPlayedAt:    string | null;
}

export interface VariantStatsEntry {
  threeSevensVariant: string;
  twoSevensEnabled:   boolean;
  roundsPlayed:       number;
  roundsWon:          number;
  roundsFolded:       number;
  roundsSvarka:       number;
  chipsIn:            number;
  chipsOut:           number;
  netChips:           number;
}

export interface RoundHistoryEntry {
  roundId:     string;
  tableId:     string;
  occurredAt:  string;
  potSize:     number;
  wasSvarka:   boolean;
  chipsIn:     number;
  chipsOut:    number;
  netChips:    number;
  folded:      boolean;
  wentLight:   boolean;
  combination: string | null;
}

export interface RoundHistoryPage {
  items:      RoundHistoryEntry[];
  nextCursor: string | null;
}

export type LeaderboardPeriod = 'alltime' | 'weekly' | 'daily';
