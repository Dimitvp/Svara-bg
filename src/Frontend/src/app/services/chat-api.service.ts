import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import {
  BlockedUsersResponse,
  ConversationSummary,
  DirectMessagePageDto,
  MarkReadResponse,
  UserSearchResult,
} from '../shared/models/chat.models';

@Injectable({ providedIn: 'root' })
export class ChatApiService {
  private readonly http         = inject(HttpClient);
  private readonly base         = environment.chatApiUrl;
  private readonly identityBase = environment.identityApiUrl;

  getConversations(): Promise<ConversationSummary[]> {
    return firstValueFrom(
      this.http.get<{ conversations: ConversationSummary[] }>(`${this.base}/direct-messages/conversations`)
    ).then(r => r.conversations);
  }

  getDirectMessages(otherUserId: string, cursor?: string): Promise<DirectMessagePageDto> {
    const params: Record<string, string> = {};
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(
      this.http.get<DirectMessagePageDto>(`${this.base}/direct-messages/${otherUserId}`, { params })
    );
  }

  markRead(otherUserId: string): Promise<MarkReadResponse> {
    return firstValueFrom(
      this.http.post<MarkReadResponse>(`${this.base}/direct-messages/${otherUserId}/read`, {})
    );
  }

  blockUser(userId: string): Promise<void> {
    return firstValueFrom(
      this.http.post<void>(`${this.base}/users/${userId}/block`, {})
    );
  }

  unblockUser(userId: string): Promise<void> {
    return firstValueFrom(
      this.http.delete<void>(`${this.base}/users/${userId}/block`)
    );
  }

  getBlockedUsers(): Promise<BlockedUsersResponse> {
    return firstValueFrom(
      this.http.get<BlockedUsersResponse>(`${this.base}/users/blocked`)
    );
  }

  reportMessage(messageId: string, reason: string): Promise<void> {
    return firstValueFrom(
      this.http.post<void>(`${this.base}/messages/${messageId}/report`, { reason })
    );
  }

  searchUsers(query: string): Observable<{ users: UserSearchResult[] }> {
    return this.http.get<{ users: UserSearchResult[] }>(
      `${this.identityBase}/users/search?q=${encodeURIComponent(query)}`
    );
  }
}
