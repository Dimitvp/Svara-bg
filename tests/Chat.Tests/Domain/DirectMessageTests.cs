using FluentAssertions;
using Svara.Chat.Domain;

namespace Svara.Chat.Tests.Domain;

public sealed class DirectMessageTests
{
    [Fact]
    public void Constructor_WithValidArguments_SetsAllProperties()
    {
        var before = DateTimeOffset.UtcNow;

        var message = new DirectMessage("user-1", "Alice", "user-2", "Hello!");

        message.Id.Should().NotBe(Guid.Empty);
        message.FromUserId.Should().Be("user-1");
        message.FromUserName.Should().Be("Alice");
        message.ToUserId.Should().Be("user-2");
        message.Content.Should().Be("Hello!");
        message.SentAt.Should().BeOnOrAfter(before);
        message.IsRead.Should().BeFalse();
        message.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Constructor_SentAt_IsUtc()
    {
        var message = new DirectMessage("user-1", "Alice", "user-2", "Hello!");

        message.SentAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceFromUserId_Throws(string? fromUserId)
    {
        var act = () => new DirectMessage(fromUserId!, "Alice", "user-2", "Hello!");

        act.Should().Throw<ArgumentException>()
           .WithParameterName("fromUserId");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceFromUserName_Throws(string? fromUserName)
    {
        var act = () => new DirectMessage("user-1", fromUserName!, "user-2", "Hello!");

        act.Should().Throw<ArgumentException>()
           .WithParameterName("fromUserName");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceToUserId_Throws(string? toUserId)
    {
        var act = () => new DirectMessage("user-1", "Alice", toUserId!, "Hello!");

        act.Should().Throw<ArgumentException>()
           .WithParameterName("toUserId");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NullOrWhitespaceContent_Throws(string? content)
    {
        var act = () => new DirectMessage("user-1", "Alice", "user-2", content!);

        act.Should().Throw<ArgumentException>()
           .WithParameterName("content");
    }

    [Fact]
    public void Constructor_ContentExceeds1000Chars_Throws()
    {
        var tooLong = new string('x', 1001);

        var act = () => new DirectMessage("user-1", "Alice", "user-2", tooLong);

        act.Should().Throw<ArgumentException>()
           .WithParameterName("content")
           .WithMessage("*1000*");
    }

    [Fact]
    public void Constructor_ContentExactly1000Chars_Succeeds()
    {
        var exactly1000 = new string('x', 1000);

        var act = () => new DirectMessage("user-1", "Alice", "user-2", exactly1000);

        act.Should().NotThrow();
    }

    [Fact]
    public void Constructor_EachCallProducesUniqueId()
    {
        var first  = new DirectMessage("user-1", "Alice", "user-2", "Hi");
        var second = new DirectMessage("user-1", "Alice", "user-2", "Hi");

        first.Id.Should().NotBe(second.Id);
    }
}
