export interface PlayerCardDto {
  userId:           string;
  displayName:      string;
  isOnline:         boolean;
  friendshipStatus: 'none' | 'pending_sent' | 'pending_received' | 'friends';
  friendRequestId:  string | null;
  netChips:         number;
  totalWins:        number;
  totalRounds:      number;
}

export interface PlayerCardState {
  card:    PlayerCardDto;
  anchorX: number;
  anchorY: number;
}
