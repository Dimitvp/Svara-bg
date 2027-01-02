namespace Svara.Game.Tests.Domain;

public sealed class TablePasswordTests
{
    private readonly IShowdownService _showdown = new ShowdownService(new HandScorer());

    private Table TableWith(string? password) => new(TableRules.Default, _showdown, PlayerId.New(), password: password);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("anything")]
    public void AcceptsPassword_PublicTable_AcceptsAnyCandidate(string? candidate)
        => TableWith(null).AcceptsPassword(candidate).Should().BeTrue();

    [Fact]
    public void AcceptsPassword_PrivateTable_AcceptsTheExactPassword()
        => TableWith("тайна").AcceptsPassword("тайна").Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Тайна")]   // case-sensitive
    [InlineData("тайн")]    // prefix
    [InlineData("тайна1")]  // longer
    public void AcceptsPassword_PrivateTable_RejectsAnythingElse(string? candidate)
        => TableWith("тайна").AcceptsPassword(candidate).Should().BeFalse();
}
