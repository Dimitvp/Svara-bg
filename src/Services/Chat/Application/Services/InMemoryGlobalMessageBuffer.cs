using System.Collections.Concurrent;
using Svara.Chat.Application.Dtos;

namespace Svara.Chat.Application.Services;

public sealed class InMemoryGlobalMessageBuffer : IGlobalMessageBuffer
{
    private readonly ConcurrentQueue<GlobalChatMessage> _queue    = new();
    private const    int                                Capacity  = 100;

    public Task AddAsync(GlobalChatMessage message)
    {
        _queue.Enqueue(message);
        while (_queue.Count > Capacity)
            _queue.TryDequeue(out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GlobalChatMessage>> GetRecentAsync(int count = 100)
    {
        var result = _queue.TakeLast(count).ToList();
        return Task.FromResult<IReadOnlyList<GlobalChatMessage>>(result);
    }
}
