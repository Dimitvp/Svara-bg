namespace Svara.Chat.Application.Dtos;

public sealed class AdminReportsResponse
{
    public required IReadOnlyList<ReportDto> Reports { get; init; }
}
