namespace Svara.Chat.Application.Services;

public interface IBlockService
{
    Task<bool> IsBlockedAsync(string senderId, string recipientId, CancellationToken ct = default);
}
