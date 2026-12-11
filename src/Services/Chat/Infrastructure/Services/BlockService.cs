using Svara.Chat.Application.Repositories;
using Svara.Chat.Application.Services;

namespace Svara.Chat.Infrastructure.Services;

public sealed class BlockService : IBlockService
{
    private readonly IBlockRepository _blockRepository;

    public BlockService(IBlockRepository blockRepository) => _blockRepository = blockRepository;

    public Task<bool> IsBlockedAsync(string senderId, string recipientId, CancellationToken ct = default)
        => _blockRepository.IsBlockedAsync(senderId, recipientId, ct);
}
