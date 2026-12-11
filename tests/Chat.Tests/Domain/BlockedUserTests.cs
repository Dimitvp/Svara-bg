using FluentAssertions;
using Svara.Chat.Domain;

namespace Svara.Chat.Tests.Domain;

public sealed class BlockedUserTests
{
    [Fact]
    public void Constructor_WithValidArguments_SetsAllProperties()
    {
        var before = DateTimeOffset.UtcNow;

        var block = new BlockedUser("blocker-1", "blocked-2");

        block.BlockerId.Should().Be("blocker-1");
        block.BlockedId.Should().Be("blocked-2");
        block.CreatedAt.Should().BeOnOrAfter(before);
        block.CreatedAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceBlockerId_Throws(string? blockerId)
    {
        var act = () => new BlockedUser(blockerId!, "blocked-2");

        act.Should().Throw<ArgumentException>()
           .WithParameterName("blockerId");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceBlockedId_Throws(string? blockedId)
    {
        var act = () => new BlockedUser("blocker-1", blockedId!);

        act.Should().Throw<ArgumentException>()
           .WithParameterName("blockedId");
    }
}
