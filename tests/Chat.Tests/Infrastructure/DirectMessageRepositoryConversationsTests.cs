using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;
using Svara.Chat.Infrastructure.Repositories;

namespace Svara.Chat.Tests.Infrastructure;

/// <summary>
/// GetConversationsAsync is aggregated by the database. The cases are written once so the same
/// suite can run against another provider by subclassing with a different context factory.
/// </summary>
public abstract class DirectMessageRepositoryConversationsTestsBase
{
    private const string Me    = "me";
    private const string Ana   = "ana";
    private const string Boris = "boris";

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    protected abstract ChatDbContext CreateContext();

    private async Task SeedAsync(params (string From, string FromName, string To, string Content, int Minute, bool Read, bool Deleted)[] messages)
    {
        await using var db = CreateContext();
        foreach (var m in messages)
        {
            var message = new DirectMessage(m.From, m.FromName, m.To, m.Content);
            db.DirectMessages.Add(message);
            var entry = db.Entry(message);
            entry.Property(x => x.SentAt).CurrentValue    = T0.AddMinutes(m.Minute);
            entry.Property(x => x.IsRead).CurrentValue    = m.Read;
            entry.Property(x => x.IsDeleted).CurrentValue = m.Deleted;
        }
        await db.SaveChangesAsync();
    }

    private async Task<IReadOnlyList<Svara.Chat.Application.Dtos.ConversationSummary>> ConversationsOfMeAsync()
    {
        await using var db = CreateContext();
        return await new DirectMessageRepository(db).GetConversationsAsync(Me);
    }

    [Fact]
    public async Task NoMessages_ReturnsEmpty()
        => (await ConversationsOfMeAsync()).Should().BeEmpty();

    [Fact]
    public async Task OneRowPerPartner_NewestConversationFirst_WithItsLatestMessage()
    {
        await SeedAsync(
            (Ana,   "Ана",   Me,    "здрасти",      1, true,  false),
            (Me,    "Аз",    Ana,   "как си",       5, false, false),
            (Boris, "Борис", Me,    "игра ли?",     3, false, false));

        var result = await ConversationsOfMeAsync();

        result.Select(c => c.OtherUserId).Should().Equal(Ana, Boris);
        result[0].LastMessage.Should().Be("как си");
        result[0].LastMessageAt.Should().Be(T0.AddMinutes(5));
        result[1].LastMessage.Should().Be("игра ли?");
    }

    [Fact]
    public async Task PartnerName_IsTheNameOnTheirNewestMessage()
    {
        await SeedAsync(
            (Ana, "СтароИме", Me,  "1", 1, true, false),
            (Ana, "НовоИме",  Me,  "2", 2, true, false),
            (Me,  "Аз",       Ana, "3", 3, true, false));

        (await ConversationsOfMeAsync()).Single().OtherUserName.Should().Be("НовоИме");
    }

    [Fact]
    public async Task PartnerName_IsEmpty_WhenOnlyIHaveWritten()
    {
        await SeedAsync((Me, "Аз", Ana, "ехо?", 1, false, false));

        (await ConversationsOfMeAsync()).Single().OtherUserName.Should().BeEmpty();
    }

    [Fact]
    public async Task UnreadCount_CountsOnlyUnreadMessagesToMe()
    {
        await SeedAsync(
            (Ana, "Ана", Me,  "a", 1, false, false),
            (Ana, "Ана", Me,  "b", 2, false, false),
            (Ana, "Ана", Me,  "c", 3, true,  false),
            (Me,  "Аз",  Ana, "d", 4, false, false));

        (await ConversationsOfMeAsync()).Single().UnreadCount.Should().Be(2);
    }

    [Fact]
    public async Task DeletedMessages_AreIgnored()
    {
        await SeedAsync(
            (Ana,   "Ана",   Me, "видимо",  1, false, false),
            (Ana,   "Ана",   Me, "изтрито", 2, false, true),
            (Boris, "Борис", Me, "изтрито", 3, false, true));

        var single = (await ConversationsOfMeAsync()).Single();
        single.OtherUserId.Should().Be(Ana);
        single.LastMessage.Should().Be("видимо");
        single.UnreadCount.Should().Be(1);
    }

    [Fact]
    public async Task OtherPeoplesConversations_AreNotIncluded()
    {
        await SeedAsync((Ana, "Ана", Boris, "лично", 1, false, false));

        (await ConversationsOfMeAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task LastMessage_IsCutTo80Characters()
    {
        await SeedAsync((Ana, "Ана", Me, new string('я', 200), 1, false, false));

        (await ConversationsOfMeAsync()).Single().LastMessage.Should().Be(new string('я', 80));
    }
}

public sealed class DirectMessageRepositoryConversationsTests : DirectMessageRepositoryConversationsTestsBase
{
    private readonly DbContextOptions<ChatDbContext> _options = new DbContextOptionsBuilder<ChatDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options;

    protected override ChatDbContext CreateContext() => new(_options);
}
