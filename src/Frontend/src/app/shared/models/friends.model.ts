export type FriendshipStatus = 'none' | 'pending_sent' | 'pending_received' | 'friends';

export interface FriendDto {
  friendId:   string;
  friendName: string;
  isOnline:   boolean;
}

export interface FriendRequestDto {
  requestId:    string;
  requesterId:  string;
  requesterName: string;
  sentAt:       string;
}

export interface FriendRequestReceivedPayload {
  requestId:    string;
  requesterId:  string;
  requesterName: string;
  sentAt:       string;
}

export interface FriendAcceptedPayload {
  friendId:   string;
  friendName: string;
}

export interface FriendOnlinePayload {
  userId:   string;
  userName: string;
}

export interface PlayerSearchResult {
  userId:           string;
  username:         string;
  friendshipStatus: FriendshipStatus;
}
