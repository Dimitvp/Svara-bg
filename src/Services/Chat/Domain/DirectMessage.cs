namespace Svara.Chat.Domain;

public sealed class DirectMessage
{
    private DirectMessage()
    {
        FromUserId   = null!;
        FromUserName = null!;
        ToUserId     = null!;
        Content      = null!;
    }

    public DirectMessage(string fromUserId, string fromUserName, string toUserId, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromUserId,   nameof(fromUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(fromUserName, nameof(fromUserName));
        ArgumentException.ThrowIfNullOrWhiteSpace(toUserId,     nameof(toUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(content,      nameof(content));

        if (content.Length > 1000)
            throw new ArgumentException("Content cannot exceed 1000 characters.", nameof(content));

        Id           = Guid.NewGuid();
        FromUserId   = fromUserId;
        FromUserName = fromUserName;
        ToUserId     = toUserId;
        Content      = content;
        SentAt       = DateTimeOffset.UtcNow;
        IsRead       = false;
        IsDeleted    = false;
    }

    public Guid            Id           { get; private set; }
    public string          FromUserId   { get; private set; }
    public string          FromUserName { get; private set; }
    public string          ToUserId     { get; private set; }
    public string          Content      { get; private set; }
    public DateTimeOffset  SentAt       { get; private set; }
    public bool            IsRead       { get; private set; }
    public bool            IsDeleted    { get; private set; }

    public void MarkAsRead() => IsRead = true;
}
