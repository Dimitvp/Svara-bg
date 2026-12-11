namespace Svara.Chat.Application.Dtos;

public sealed class DirectMessagePageDto
{
    public IReadOnlyList<DirectMessageDto> Messages   { get; init; } = [];
    public string?                         NextCursor { get; init; }
}
