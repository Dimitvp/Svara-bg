namespace Svara.Chat.Application.Dtos;

public sealed class ReportDto
{
    public required Guid            ReportId   { get; init; }
    public required string          ReporterId { get; init; }
    public required Guid            MessageId  { get; init; }
    public required string          Reason     { get; init; }
    public required DateTimeOffset  CreatedAt  { get; init; }
    public required bool            IsReviewed { get; init; }
}
