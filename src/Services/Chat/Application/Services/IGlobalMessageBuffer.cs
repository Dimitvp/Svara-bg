using Svara.Chat.Application.Dtos;

namespace Svara.Chat.Application.Services;

public interface IGlobalMessageBuffer
{
    Task AddAsync(GlobalChatMessage message);
    Task<IReadOnlyList<GlobalChatMessage>> GetRecentAsync(int count = 100);
}
