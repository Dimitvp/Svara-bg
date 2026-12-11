using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Domain;
using Svara.Chat.Infrastructure.Data;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Svara.Chat.Tests.Hubs;

public sealed class ModerationHubTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private readonly TestWebApplicationFactory _factory;
    private HubConnection _connection = null!;
    private readonly string _userId = Guid.NewGuid().ToString();

    public ModerationHubTests(TestWebApplicationFactory factory)
        => _factory = factory;

    public async Task InitializeAsync()
    {
        _connection = BuildConnection(_userId);
        await _connection.StartAsync();
    }

    public async Task DisposeAsync()
        => await _connection.DisposeAsync();

    // ── helpers ───────────────────────────────────────────────────────────────

    private HubConnection BuildConnection(string userId, string displayName = "Test User")
        => new HubConnectionBuilder()
            .WithUrl($"http://localhost/chathub?userId={userId}&displayName={Uri.EscapeDataString(displayName)}",
                options => options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .AddJsonProtocol(options =>
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

    private static async Task<T> WaitAsync<T>(Channel<T> channel, int timeoutSeconds = 5)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try   { return await channel.Reader.ReadAsync(cts.Token); }
        catch (OperationCanceledException) { throw new TimeoutException($"Timed out waiting for {typeof(T).Name}."); }
    }

    private async Task SeedBlockAsync(string blockerId, string blockedId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        if (!db.BlockedUsers.Any(b => b.BlockerId == blockerId && b.BlockedId == blockedId))
        {
            db.BlockedUsers.Add(new BlockedUser(blockerId, blockedId));
            await db.SaveChangesAsync();
        }
    }

    // ── SendGlobal newline guard ───────────────────────────────────────────────

    [Fact]
    public async Task SendGlobal_WithNewline_ThrowsHubException()
    {
        await _connection.InvokeAsync("JoinGlobal");

        var act = async () => await _connection.InvokeAsync("SendGlobal", "line1\nline2");

        await act.Should().ThrowAsync<HubException>("newline in global message must be rejected");
    }

    // ── SendDirect block regression ───────────────────────────────────────────

    [Fact]
    public async Task SendDirect_AfterBlockViaRepository_SilentlyDropped()
    {
        var recipientId = Guid.NewGuid().ToString();

        // Seed the block using the repository-backed DB — regression against the refactored BlockService.
        await SeedBlockAsync(recipientId, _userId);

        var recipientCh   = Channel.CreateUnbounded<DirectMessageDto>();
        var recipientConn = BuildConnection(recipientId, "Recipient");
        recipientConn.On<DirectMessageDto>("DirectMessage", m => recipientCh.Writer.TryWrite(m));

        await recipientConn.StartAsync();
        try
        {
            await _connection.InvokeAsync("SendDirect", recipientId, "blocked after repo refactor");

            await Task.Delay(500);
            recipientCh.Reader.TryRead(out _).Should().BeFalse(
                "message must be silently dropped when recipient has blocked the sender via IBlockRepository");
        }
        finally
        {
            await recipientConn.DisposeAsync();
        }
    }
}
