using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Services;

namespace Svara.Chat.Tests.Hubs;

internal static class HubConnectionTestExtensions
{
    /// <summary>
    /// Starts the connection and waits until Chat has registered it as online. The client's
    /// StartAsync returns after the handshake, before the server's OnConnectedAsync registers the
    /// user, so a message sent to them right away could find them "offline" — on a loaded CI runner
    /// that race made FriendRequestReceived / DirectMessage deliveries time out.
    /// </summary>
    public static async Task StartOnlineAsync(this HubConnection connection, TestWebApplicationFactory factory)
    {
        await connection.StartAsync();

        var tracker  = factory.Services.GetRequiredService<IChatConnectionTracker>();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (tracker.GetUserId(connection.ConnectionId!) is null)
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Connection {connection.ConnectionId} was never registered as online.");
            await Task.Delay(10);
        }
    }
}
