export interface StreakLadderEntry {
  day:    number;
  amount: number;
}

export interface StreakStatus {
  streakDay:     number;
  claimedToday:  boolean;
  canClaim:      boolean;
  nextAmount:    number;
  ladder:        StreakLadderEntry[];
}

export interface StreakClaimResult {
  claimed:       boolean;
  amountGranted: number;
  reason:        string | null;
  status:        StreakStatus;
}
