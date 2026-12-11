namespace Svara.Game.Tests;

public sealed class HandCombinationComparisonTests
{
    private static readonly Card AceH  = Card.Of(Suit.Hearts,   Rank.Ace);
    private static readonly Card KingH = Card.Of(Suit.Hearts,   Rank.King);
    private static readonly Card KingD = Card.Of(Suit.Diamonds, Rank.King);
    private static readonly Card KingS = Card.Of(Suit.Spades,   Rank.King);
    private static readonly Card NineH = Card.Of(Suit.Hearts,   Rank.Nine);

    [Fact]
    public void Higher_Score_Wins()
    {
        var threeKings = HandCombination.ThreeOfAKind([KingH, KingD, KingS], 30m);
        var highCard   = HandCombination.HighCard(AceH);

        (threeKings > highCard).Should().BeTrue();
        (highCard < threeKings).Should().BeTrue();
    }

    [Fact]
    public void Lower_Score_Loses()
    {
        var highCard   = HandCombination.HighCard(NineH);
        var threeKings = HandCombination.ThreeOfAKind([KingH, KingD, KingS], 30m);

        (highCard < threeKings).Should().BeTrue();
        (threeKings > highCard).Should().BeTrue();
    }

    [Fact]
    public void Equal_Score_Is_A_Tie()
    {
        var flush1 = HandCombination.Flush([KingH, KingD, NineH], 29m);
        var flush2 = HandCombination.Flush([KingH, KingD, NineH], 29m);

        flush1.CompareTo(flush2).Should().Be(0);
        (flush1 >= flush2).Should().BeTrue();
        (flush1 <= flush2).Should().BeTrue();
    }

    [Fact]
    public void CompareTo_Null_Returns_Positive()
    {
        var hand = HandCombination.HighCard(AceH);

        hand.CompareTo(null).Should().BePositive();
    }

    [Fact]
    public void Same_Score_Different_Type_Is_A_Svarka()
    {
        // Flush(22) = Chechak(11) + Ace(11), TwoAces(22) — same score, different type
        // In Svara rules: same score = tie regardless of combination type
        var flush    = HandCombination.Flush([AceH, KingH], 22m);
        var twoAces  = HandCombination.TwoAces(AceH, Card.Of(Suit.Diamonds, Rank.Ace));

        flush.CompareTo(twoAces).Should().Be(0);
    }

    [Fact]
    public void GreaterThanOrEqual_Is_True_For_Winner_And_Tie()
    {
        var stronger = HandCombination.ThreeOfAKind([KingH, KingD, KingS], 30m);
        var weaker   = HandCombination.HighCard(AceH);
        var equal    = HandCombination.ThreeOfAKind([KingH, KingD, KingS], 30m);

        (stronger >= weaker).Should().BeTrue();
        (stronger >= equal).Should().BeTrue();
        (weaker >= stronger).Should().BeFalse();
    }
}
