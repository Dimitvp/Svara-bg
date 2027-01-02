using Microsoft.Extensions.Time.Testing;
using Svara.Stats.Application.Leaderboard;

namespace Svara.Stats.Tests.Leaderboard;

public sealed class LeaderboardCutoffsTests
{
    private readonly FakeTimeProvider   _time = new();
    private readonly LeaderboardCutoffs _sut;

    public LeaderboardCutoffsTests() => _sut = new LeaderboardCutoffs(_time);

    [Fact]
    public void StartOfToday_In_Winter_Is_Sofia_Midnight_At_Utc_Plus_Two()
    {
        _time.SetUtcNow(new DateTimeOffset(2027, 1, 6, 10, 0, 0, TimeSpan.Zero)); // 12:00 in Sofia

        _sut.StartOfToday().Should().Be(new DateTimeOffset(2027, 1, 5, 22, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void StartOfToday_In_Summer_Is_Sofia_Midnight_At_Utc_Plus_Three()
    {
        _time.SetUtcNow(new DateTimeOffset(2027, 7, 7, 10, 0, 0, TimeSpan.Zero)); // 13:00 in Sofia

        _sut.StartOfToday().Should().Be(new DateTimeOffset(2027, 7, 6, 21, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void StartOfToday_Just_After_Sofia_Midnight_Starts_The_New_Bulgarian_Day()
    {
        // 22:30 UTC on 5 January is already 00:30 on 6 January in Sofia. A UTC boundary would
        // still count the whole of 5 January (from 02:00 Sofia time) as "today".
        _time.SetUtcNow(new DateTimeOffset(2027, 1, 5, 22, 30, 0, TimeSpan.Zero));

        _sut.StartOfToday().Should().Be(new DateTimeOffset(2027, 1, 5, 22, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void StartOfToday_Just_Before_Sofia_Midnight_Is_Still_The_Same_Bulgarian_Day()
    {
        _time.SetUtcNow(new DateTimeOffset(2027, 1, 5, 21, 59, 0, TimeSpan.Zero)); // 23:59 in Sofia

        _sut.StartOfToday().Should().Be(new DateTimeOffset(2027, 1, 4, 22, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void StartOfToday_Is_Written_With_A_Zero_Offset()
    {
        _time.SetUtcNow(new DateTimeOffset(2027, 1, 6, 10, 0, 0, TimeSpan.Zero));

        _sut.StartOfToday().Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void StartOfWeek_Is_Seven_Days_Before_Now()
    {
        var now = new DateTimeOffset(2027, 1, 6, 10, 0, 0, TimeSpan.Zero);
        _time.SetUtcNow(now);

        _sut.StartOfWeek().Should().Be(now.AddDays(-7));
    }
}
