import { describe, it, expect } from 'vitest';
import { mergeChatMessages } from './chat-messages.util';
import { GlobalChatMessage } from '../shared/models/chat.models';

const message = (id: string, second: number): GlobalChatMessage => ({
  messageId:  id,
  senderId:   'u1',
  senderName: 'Играч',
  content:    `msg ${id}`,
  sentAt:     new Date(Date.UTC(2026, 8, 25, 12, 0, second)).toISOString(),
  channel:    'Global' as GlobalChatMessage['channel'],
});

const ids = (messages: GlobalChatMessage[]) => messages.map(m => m.messageId);

describe('mergeChatMessages', () => {
  it('history arriving after a live message it does not contain keeps both, in time order', () => {
    // The live message was broadcast between the server's buffer read and its history send.
    const live    = [message('live', 30)];
    const history = [message('a', 10), message('b', 20)];

    expect(ids(mergeChatMessages(live, history))).toEqual(['a', 'b', 'live']);
  });

  it('history that already contains the live message keeps it once', () => {
    const live    = [message('b', 20)];
    const history = [message('a', 10), message('b', 20)];

    expect(ids(mergeChatMessages(live, history))).toEqual(['a', 'b']);
  });

  it('a live message the history already carried is not added twice', () => {
    const shown = [message('a', 10), message('b', 20)];

    expect(ids(mergeChatMessages(shown, [message('b', 20)]))).toEqual(['a', 'b']);
  });

  it('a new live message is appended in time order', () => {
    const shown = [message('a', 10)];

    expect(ids(mergeChatMessages(shown, [message('c', 40)]))).toEqual(['a', 'c']);
  });

  it('does not change the lists it is given', () => {
    const shown = [message('a', 10)];
    mergeChatMessages(shown, [message('b', 5)]);

    expect(ids(shown)).toEqual(['a']);
  });
});
