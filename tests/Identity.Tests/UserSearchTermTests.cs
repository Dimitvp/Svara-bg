namespace Svara.Identity.Tests;

public sealed class UserSearchTermTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a")]
    public void Validate_TooShort_ReturnsMinimumError(string? term)
        => UserSearchTerm.Validate(term).Should().Be("Минимум 2 символа.");

    [Fact]
    public void Validate_LongerThanAnyUsername_ReturnsMaximumError()
        => UserSearchTerm.Validate(new string('a', 33)).Should().Be("Максимум 32 символа.");

    [Theory]
    [InlineData("ив")]
    [InlineData("abcdefghijabcdefghijabcdefghijab")] // exactly 32
    public void Validate_WithinLimits_ReturnsNull(string term)
        => UserSearchTerm.Validate(term).Should().BeNull();
}
