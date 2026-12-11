namespace Svara.Chat.Domain;

public sealed class Friendship
{
    public Guid             Id            { get; private set; }
    public string           RequesterId   { get; private set; }
    public string           RequesterName { get; private set; }
    public string           AddresseeId   { get; private set; }
    public string?          AddresseeName { get; private set; }
    public FriendshipStatus Status        { get; private set; }
    public DateTimeOffset   CreatedAt     { get; private set; }
    public DateTimeOffset?  RespondedAt   { get; private set; }

    private Friendship()
    {
        RequesterId   = null!;
        RequesterName = null!;
        AddresseeId   = null!;
    }

    public Friendship(string requesterId, string requesterName, string addresseeId)
    {
        if (string.IsNullOrWhiteSpace(requesterId))   throw new ArgumentException("RequesterId required.",   nameof(requesterId));
        if (string.IsNullOrWhiteSpace(requesterName)) throw new ArgumentException("RequesterName required.", nameof(requesterName));
        if (string.IsNullOrWhiteSpace(addresseeId))   throw new ArgumentException("AddresseeId required.",   nameof(addresseeId));
        if (requesterId == addresseeId)               throw new ArgumentException("Cannot befriend yourself.", nameof(addresseeId));

        Id            = Guid.NewGuid();
        RequesterId   = requesterId;
        RequesterName = requesterName;
        AddresseeId   = addresseeId;
        Status        = FriendshipStatus.Pending;
        CreatedAt     = DateTimeOffset.UtcNow;
    }

    public void Accept(string addresseeName)
    {
        if (string.IsNullOrWhiteSpace(addresseeName))
            throw new ArgumentException("AddresseeName required.", nameof(addresseeName));
        if (Status != FriendshipStatus.Pending)
            throw new InvalidOperationException("Only pending requests can be accepted.");

        AddresseeName = addresseeName;
        Status        = FriendshipStatus.Accepted;
        RespondedAt   = DateTimeOffset.UtcNow;
    }

    public void Decline()
    {
        if (Status != FriendshipStatus.Pending)
            throw new InvalidOperationException("Only pending requests can be declined.");

        Status      = FriendshipStatus.Declined;
        RespondedAt = DateTimeOffset.UtcNow;
    }

    public string FriendIdFor(string userId)
        => userId == RequesterId ? AddresseeId : RequesterId;

    public string FriendNameFor(string userId)
        => userId == RequesterId
            ? (AddresseeName ?? string.Empty)
            : RequesterName;
}

public enum FriendshipStatus { Pending, Accepted, Declined }
