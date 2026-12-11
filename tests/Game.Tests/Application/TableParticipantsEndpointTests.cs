using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Svara.Game.Tests.Application;

/// <summary>F2e: GET /api/internal/tables/{tableId}/participants, called by Chat.</summary>
public sealed class TableParticipantsEndpointTests : IClassFixture<TestWebApplicationFactory>
{
    private const string Key = "test-internal-key";

    private readonly WebApplicationFactory<Program> _factory;

    public TableParticipantsEndpointTests(TestWebApplicationFactory factory) =>
        _factory = factory.WithWebHostBuilder(b => b.UseSetting("Game:InternalApiKey", Key));

    private HttpClient Client(string? key)
    {
        var client = _factory.CreateClient();
        if (key is not null) client.DefaultRequestHeaders.Add("X-Internal-Key", key);
        return client;
    }

    private Table PrivateTableWithOnePlayer(PlayerId player)
    {
        var tables = _factory.Services.GetRequiredService<ITableManager>();
        var table  = tables.CreateTable(TableRules.Default, PlayerId.New(), "Админ", $"e2e-{Guid.NewGuid():N}", password: "tajna");
        table.Join(player, 100m);
        return table;
    }

    [Fact]
    public async Task Returns_Only_The_Participant_Ids()
    {
        var player = PlayerId.New();
        var table  = PrivateTableWithOnePlayer(player);

        var response = await Client(Key).GetAsync($"/api/internal/tables/{table.Id.Value}/participants");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.EnumerateObject().Select(p => p.Name).Should().Equal("playerIds");
        body.GetProperty("playerIds").EnumerateArray().Select(e => e.GetString())
            .Should().Equal(player.Value.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key")]
    public async Task Rejects_A_Caller_Without_The_Internal_Key(string? key)
    {
        var table = PrivateTableWithOnePlayer(PlayerId.New());

        var response = await Client(key).GetAsync($"/api/internal/tables/{table.Id.Value}/participants");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Unknown_Table_Is_Not_Found()
    {
        var response = await Client(Key).GetAsync($"/api/internal/tables/{Guid.NewGuid()}/participants");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
