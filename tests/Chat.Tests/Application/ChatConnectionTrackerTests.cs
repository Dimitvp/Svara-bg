using FluentAssertions;
using Svara.Chat.Application.Services;

namespace Svara.Chat.Tests.Application;

public sealed class ChatConnectionTrackerTests
{
    private readonly ChatConnectionTracker _tracker = new();

    [Fact]
    public void Unregister_Of_The_Current_Connection_Takes_The_User_Offline()
    {
        _tracker.Register("user-1", "conn-a");

        _tracker.Unregister("conn-a");

        _tracker.IsOnline("user-1").Should().BeFalse();
        _tracker.GetUserId("conn-a").Should().BeNull();
    }

    [Fact]
    public void Late_Unregister_Of_A_Replaced_Connection_Keeps_The_User_Online()
    {
        // Automatic reconnect: the new connection registers before the server has noticed
        // that the old socket is dead.
        _tracker.Register("user-1", "conn-old");
        _tracker.Register("user-1", "conn-new");

        _tracker.Unregister("conn-old");

        _tracker.GetConnectionId("user-1").Should().Be("conn-new");
        _tracker.GetUserId("conn-new").Should().Be("user-1");
        _tracker.GetUserId("conn-old").Should().BeNull();
    }
}
