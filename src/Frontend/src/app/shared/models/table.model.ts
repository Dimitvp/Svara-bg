export type ThreeSevensVariant = 'SevensBeat' | 'AcesBeat' | 'Standard';

export interface TableSummary {
  tableId:             string;
  name:                string;
  creatorId:           string;
  creatorName:         string;
  adminId:             string;
  adminName:           string;
  seatsOccupied:       number;
  seatsTotal:          number;
  /** House bots among the seated; the rest are people. */
  botsSeated:          number;
  anteAmount:          number;
  maxBuyIn:            number | null;
  hasPassword:         boolean;
  isHouseTable:        boolean;
  threeSevensVariant:  ThreeSevensVariant;
  twoSevensEnabled:    boolean;
  phase:               string;
  allowKibik:          boolean;
}

export type CardRevealPolicy = 'AutoReveal' | 'TimedChoiceReveal';

export interface CreateTableRequest {
  threeSevensVariant: ThreeSevensVariant;
  twoSevensEnabled:   boolean;
  maxBlindCircles:    number;
  anteAmount:         number;
  maxPlayers:         number;
  maxBuyIn:           number | null;
  password?:          string | null;
  cardRevealPolicy?:  CardRevealPolicy;
  name?:              string | null;
  allowKibik?:        boolean;
}

export type UpdateTableSettingsRequest = CreateTableRequest;

export interface DiscoverTablePlayer {
  playerId:    string;
  displayName: string;
  isBot:       boolean;
}

export interface DiscoverTableEntry {
  tableId:         string;
  name:            string;
  adminName:       string;
  isHouseTable:    boolean;
  anteAmount:      number;
  freeSeats:       number;
  totalSeats:      number;
  lastPotWon:      number | null;
  biggestPotToday: number | null;
  players:         DiscoverTablePlayer[];
}
