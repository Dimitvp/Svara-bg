using FluentAssertions;
using Svara.Chat.Domain;

namespace Svara.Chat.Tests.Domain;

public sealed class FriendshipTests
{
    [Fact]
    public void Constructor_ValidArgs_CreatesPendingFriendship()
    {
        var before = DateTimeOffset.UtcNow;

        var f = new Friendship("requester-1", "Alice", "addressee-2");

        f.Id.Should().NotBe(Guid.Empty);
        f.RequesterId.Should().Be("requester-1");
        f.RequesterName.Should().Be("Alice");
        f.AddresseeId.Should().Be("addressee-2");
        f.Status.Should().Be(FriendshipStatus.Pending);
        f.CreatedAt.Should().BeOnOrAfter(before);
        f.RespondedAt.Should().BeNull();
        f.AddresseeName.Should().BeNull();
    }

    [Fact]
    public void Constructor_SameUser_ThrowsArgumentException()
    {
        var act = () => new Friendship("user-1", "Alice", "user-1");

        act.Should().Throw<ArgumentException>()
           .WithParameterName("addresseeId");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceRequesterId_ThrowsArgumentException(string? id)
    {
        var act = () => new Friendship(id!, "Alice", "addressee-2");

        act.Should().Throw<ArgumentException>()
           .WithParameterName("requesterId");
    }

    [Fact]
    public void Accept_PendingFriendship_SetsAcceptedStatusAndAddresseeName()
    {
        var f = new Friendship("requester-1", "Alice", "addressee-2");
        var before = DateTimeOffset.UtcNow;

        f.Accept("Bob");

        f.Status.Should().Be(FriendshipStatus.Accepted);
        f.AddresseeName.Should().Be("Bob");
        f.RespondedAt.Should().NotBeNull().And.BeOnOrAfter(before);
    }

    [Fact]
    public void Accept_AlreadyAccepted_ThrowsInvalidOperationException()
    {
        var f = new Friendship("requester-1", "Alice", "addressee-2");
        f.Accept("Bob");

        var act = () => f.Accept("Bob");

        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*pending*");
    }

    [Fact]
    public void Decline_PendingFriendship_SetsDeclinedStatus()
    {
        var f = new Friendship("requester-1", "Alice", "addressee-2");
        var before = DateTimeOffset.UtcNow;

        f.Decline();

        f.Status.Should().Be(FriendshipStatus.Declined);
        f.RespondedAt.Should().NotBeNull().And.BeOnOrAfter(before);
    }

    [Fact]
    public void Decline_AlreadyDeclined_ThrowsInvalidOperationException()
    {
        var f = new Friendship("requester-1", "Alice", "addressee-2");
        f.Decline();

        var act = () => f.Decline();

        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*pending*");
    }

    [Fact]
    public void Accept_AfterDecline_ThrowsInvalidOperationException()
    {
        var f = new Friendship("requester-1", "Alice", "addressee-2");
        f.Decline();

        var act = () => f.Accept("Bob");

        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*pending*");
    }
}
