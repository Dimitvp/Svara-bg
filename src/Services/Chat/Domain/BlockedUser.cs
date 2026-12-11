namespace Svara.Chat.Domain;

public sealed class BlockedUser
{
    private BlockedUser()
    {
        BlockerId = null!;
        BlockedId = null!;
    }

    public BlockedUser(string blockerId, string blockedId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blockerId, nameof(blockerId));
        ArgumentException.ThrowIfNullOrWhiteSpace(blockedId, nameof(blockedId));

        BlockerId = blockerId;
        BlockedId = blockedId;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string         BlockerId { get; private set; }
    public string         BlockedId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
