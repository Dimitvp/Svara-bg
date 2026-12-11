using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Svara.Chat.Infrastructure.Services;

namespace Svara.Chat.Tests.Application;

public sealed class GameTableParticipantsClientTests
{
    private readonly Guid _tableId = Guid.NewGuid();
    private readonly StubHandler _game = new();

    private GameTableParticipantsClient Client() =>
        new(new HttpClient(_game) { BaseAddress = new Uri("http://game:8080/") },
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<GameTableParticipantsClient>.Instance);

    [Fact]
    public async Task Reads_The_Participant_Ids_From_Game()
    {
        _game.Respond(HttpStatusCode.OK, """{"playerIds":["A1","b2"]}""");

        var participants = await Client().GetParticipantsAsync(_tableId);

        participants.Should().BeEquivalentTo(["A1", "b2"]);
        participants.Should().Contain("a1", "user ids are compared case-insensitively");
        _game.Requests.Should().Equal($"http://game:8080/api/internal/tables/{_tableId}/participants");
    }

    [Fact]
    public async Task Caches_A_Successful_Answer_Unless_A_Fresh_One_Is_Asked_For()
    {
        _game.Respond(HttpStatusCode.OK, """{"playerIds":["a"]}""");
        var client = Client();

        await client.GetParticipantsAsync(_tableId);
        await client.GetParticipantsAsync(_tableId);
        _game.Requests.Should().HaveCount(1);

        await client.GetParticipantsAsync(_tableId, fresh: true);
        _game.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task Unknown_Table_Has_No_Participants()
    {
        _game.Respond(HttpStatusCode.NotFound, "");

        (await Client().GetParticipantsAsync(_tableId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Game_Failure_Fails_Closed_And_Is_Not_Cached()
    {
        var client = Client();
        _game.Respond(HttpStatusCode.ServiceUnavailable, "");
        (await client.GetParticipantsAsync(_tableId)).Should().BeEmpty();

        _game.Respond(HttpStatusCode.OK, """{"playerIds":["a"]}""");
        (await client.GetParticipantsAsync(_tableId)).Should().Contain("a");
    }

    [Fact]
    public async Task Unreachable_Game_Fails_Closed()
    {
        _game.Throw(new HttpRequestException("connection refused"));

        (await Client().GetParticipantsAsync(_tableId)).Should().BeEmpty();
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private Func<HttpResponseMessage> _next = () => new HttpResponseMessage(HttpStatusCode.OK);
        public List<string> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string json) =>
            _next = () => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public void Throw(Exception ex) => _next = () => throw ex;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(_next());
        }
    }
}
