namespace Svara.Chat.Application.Services;

public interface IChatConnectionTracker
{
    void    Register(string userId, string connectionId);
    void    Unregister(string connectionId);
    string? GetConnectionId(string userId);
    string? GetUserId(string connectionId);
    bool    IsOnline(string userId);
    IReadOnlyList<string> GetOnlineUserIds();
}
