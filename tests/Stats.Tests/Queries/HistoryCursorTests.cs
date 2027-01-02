using System.Text;
using Svara.Stats.Application.Queries;

namespace Svara.Stats.Tests.Queries;

public sealed class HistoryCursorTests
{
    [Fact]
    public void Round_Trips_The_Same_Instant_And_Round()
    {
        var cursor = new HistoryCursor(new DateTimeOffset(2027, 1, 6, 10, 0, 0, TimeSpan.Zero), Guid.NewGuid());

        HistoryCursor.TryDecode(cursor.Encode(), out var decoded).Should().BeTrue();

        decoded.Should().Be(cursor);
    }

    [Fact]
    public void Keeps_The_Instant_When_Encoded_From_A_Non_Utc_Offset()
    {
        // 12:00 in Sofia is 10:00 UTC. Encoding local ticks would have shifted the cursor two hours.
        var sofiaNoon = new DateTimeOffset(2027, 1, 6, 12, 0, 0, TimeSpan.FromHours(2));

        HistoryCursor.TryDecode(new HistoryCursor(sofiaNoon, Guid.NewGuid()).Encode(), out var decoded);

        decoded.OccurredAt.Should().Be(sofiaNoon);
        decoded.OccurredAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    public void Rejects_Missing_Or_Non_Base64_Tokens(string? token) =>
        HistoryCursor.TryDecode(token, out _).Should().BeFalse();

    [Theory]
    [InlineData("no-separator")]
    [InlineData("abc_00000000-0000-0000-0000-000000000000")]
    [InlineData("638000000000000000_not-a-guid")]
    [InlineData("99999999999999999999_00000000-0000-0000-0000-000000000000")]
    [InlineData("-1_00000000-0000-0000-0000-000000000000")]
    public void Rejects_Malformed_Payloads(string payload) =>
        HistoryCursor.TryDecode(Base64(payload), out _).Should().BeFalse();

    private static string Base64(string raw) => Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
}
