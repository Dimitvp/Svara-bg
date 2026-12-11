export type ChatChannel = 'Global' | 'Table';

export interface GlobalChatMessage {
  messageId: string;
  senderId: string;
  senderName: string;
  content: string;
  sentAt: string;
  channel: ChatChannel;
}

export interface DirectMessageDto {
  messageId: string;
  fromUserId: string;
  fromUserName: string;
  toUserId: string;
  content: string;
  sentAt: string;
  isRead: boolean;
}

export interface ConversationSummary {
  otherUserId: string;
  otherUserName: string;
  lastMessage: string;
  lastMessageAt: string;
  unreadCount: number;
}

export interface DirectMessagePageDto {
  messages: DirectMessageDto[];
  nextCursor: string | null;
}

export interface BlockedUserDto {
  blockedUserId: string;
  createdAt: string;
}

export interface BlockedUsersResponse {
  blockedUsers: BlockedUserDto[];
}

export interface ReportMessageRequest {
  reason: string;
}

export interface MarkReadResponse {
  remainingUnreadCount: number;
}

export interface UserSearchResult {
  userId: string;
  username: string;
}
