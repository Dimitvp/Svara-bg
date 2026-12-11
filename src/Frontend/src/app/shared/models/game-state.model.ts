// ── Server wire types (match C# DTOs exactly) ────────────────────────────────

export interface RoundHistoryEntryDto {
  roundIndex:  number;
  winnerName:  string;
  combination: string;
  pot:         number;
  score:       number;
}

export interface ObserverDto {
  playerId:    string;
  displayName: string;
  avatarUrl:   string | null;
  isApproved:  boolean;
}

export interface TableStateDto {
  tableId:            string;
  name:               string;
  creatorId:          string;
  adminId:            string;
  phase:              string; // None | Ante | Dealing | BlindBet | NormalBet | LightBet | Showdown | Svarka | Complete
  pot:                number;
  dealerPosition:     number | null; // null when no round active
  anteAmount:         number;
  threeSevensVariant: string;  // SevensBeat | AcesBeat | Standard
  twoSevensEnabled:   boolean;
  maxBlindCircles:    number;
  maxPlayers:         number;
  maxBuyIn:           number | null;
  hasPassword:        boolean;
  isHouseTable:       boolean;
  cardRevealPolicy:   'AutoReveal' | 'TimedChoiceReveal';
  seats:              SeatDto[];
  handsPlayed:        number;
  bannedPlayerIds:    string[];
  roundHistory:       RoundHistoryEntryDto[];
  currentActorId:     string | null;
  svarkaWinnerIds:    string[] | null;
  allowKibik:         boolean;
  observers:          ObserverDto[] | null;
  /** What the current actor may do and for how much; null when nobody is to act. */
  currentActorOptions: LegalActionsDto | null;
}

/** Server-computed legal actions for the current actor (Game's Round.GetLegalActions). */
export interface LegalActionsDto {
  canBlind:        boolean;
  minBlind:        number;
  maxBlind:        number;
  canEndBlind:     boolean;
  /** With callAmount 0 a fold is a check: the player stays in. */
  canFold:         boolean;
  canCall:         boolean;
  callAmount:      number;
  canRaise:        boolean;
  minRaise:        number;
  maxRaise:        number;
  canDeclareLight: boolean;
}

export interface RoundResultDto {
  tableId?:           string;
  winnerNames:        string[];
  winnerIds:          string[];
  pot:                number;
  winnerCombination?: string;
  winnerScore?:       number;
  isSvarka?:          boolean;
}

export interface StartRoundRequestedDto {
  tableId?:       string;
  requesterId:    string;
  requesterName:  string;
  timeoutSeconds: number;
}

export interface StartRoundCancelledDto {
  tableId?:  string;
  voterName: string | null;
  reason?:   string;
}

export interface StartVoteVoterDto {
  playerId: string;
  vote:     boolean | null; // null = hasn't responded yet
}

export interface StartVoteUpdatedDto {
  tableId?:          string;
  voters:            StartVoteVoterDto[];
  remainingSeconds:  number;
}

export interface RevealedHandDto {
  playerId: string;
  cards:    CardDto[];
}

export interface SvetloEliminatedDto {
  tableId?:            string;
  svetloPlayerId:      string;
  continuingPlayerIds: string[];
  reason:              string;
  revealedHands:       RevealedHandDto[] | null;
}

export interface SvetloSvarkaDto {
  tableId?:         string;
  tiedPlayerIds:    string[];
  potAmount:        number;
  entryFee:         number;
  svetloPlayerId:   string;
  participantCount: number;
  revealedHands:    RevealedHandDto[] | null;
}

export interface SeatDto {
  playerId:      string;
  displayName:   string;
  avatarUrl?:    string | null;
  avatarOffsetX?: number | null;
  avatarOffsetY?: number | null;
  avatarZoom?:    number | null;
  position:      number;
  chips:         number;
  chipsWagered:  number;
  status:        string; // Waiting | Active | Light | Folded | Out | Disconnected
  hasHand:       boolean;
  revealedCards: CardDto[] | null; // non-null only when status === Light
  isBlind:       boolean;
  blindBetAmount: number;
  /** Seconds before a disconnected player's seat is released; null while connected. */
  disconnectGraceSecondsRemaining: number | null;
  /** A house bot — the table shows a "БОТ" badge on its seat. */
  isBot:         boolean;
}

export interface CardDto {
  suit: string; // Clubs | Diamonds | Hearts | Spades
  rank: string; // Seven | Eight | Nine | Ten | Jack | Queen | King | Ace
}

// ── Client-side enriched state (for betting HUD — Step 11-E) ─────────────────

export type SeatStatus  = 'Waiting' | 'Active' | 'Light' | 'Folded' | 'Out';
export type RoundPhase  = string;
export type BetAction   = 'Fold' | 'Call' | 'Raise' | 'Blind' | 'Light';
