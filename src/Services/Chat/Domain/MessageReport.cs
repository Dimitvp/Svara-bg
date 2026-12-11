namespace Svara.Chat.Domain;

public sealed class MessageReport
{
    private MessageReport()
    {
        ReporterId = null!;
        Reason     = null!;
    }

    public MessageReport(string reporterId, Guid messageId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reporterId, nameof(reporterId));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason, nameof(reason));

        if (messageId == Guid.Empty)
            throw new ArgumentException("MessageId cannot be empty.", nameof(messageId));

        if (reason.Length > 500)
            throw new ArgumentException("Reason cannot exceed 500 characters.", nameof(reason));

        Id         = Guid.NewGuid();
        ReporterId = reporterId;
        MessageId  = messageId;
        Reason     = reason;
        CreatedAt  = DateTimeOffset.UtcNow;
        IsReviewed = false;
    }

    public Guid            Id         { get; private set; }
    public string          ReporterId { get; private set; }
    public Guid            MessageId  { get; private set; }
    public string          Reason     { get; private set; }
    public DateTimeOffset  CreatedAt  { get; private set; }
    public bool            IsReviewed { get; private set; }

    public void MarkAsReviewed() => IsReviewed = true;
}
