import { GlobalChatMessage } from '../shared/models/chat.models';

/**
 * Adds `incoming` to `current`: one entry per messageId (an incoming copy replaces the one
 * already held), ordered by sentAt.
 *
 * Replacing the list with the server's history would drop a live message that was broadcast
 * between the server reading its buffer and sending that history; appending live messages
 * blindly would show twice one that the history already carried. Merging by id avoids both.
 */
export function mergeChatMessages(
  current: readonly GlobalChatMessage[], incoming: readonly GlobalChatMessage[],
): GlobalChatMessage[] {
  const byId = new Map(current.map(m => [m.messageId, m]));
  for (const message of incoming) byId.set(message.messageId, message);
  return [...byId.values()].sort((a, b) => Date.parse(a.sentAt) - Date.parse(b.sentAt));
}
