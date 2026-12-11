export interface PlayerInfo {
  playerId: string;
  displayName: string;
  avatarUrl?: string;
}

export interface PlayerStats {
  playerId: string;
  displayName: string;
  totalRounds: number;
  totalWins: number;
  totalFolds: number;
  totalLightBets: number;
  totalSvarkas: number;
  totalChipsIn: number;
  totalChipsOut: number;
  netChips: number;
  bestCombination: string | null;
  lastPlayedAt: string | null;
}

export interface LeaderboardEntry {
  rank: number;
  playerId: string;
  displayName: string;
  netChips: number;
  totalRounds: number;
  totalWins: number;
}
