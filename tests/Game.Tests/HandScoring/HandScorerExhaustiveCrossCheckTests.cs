namespace Svara.Game.Tests.HandScoring;

/// <summary>
/// Cross-checks <see cref="HandScorer"/> against every possible 3-card hand from the
/// 32-card deck (C(32,3) = 4960 hands), for every valid table rules configuration.
///
/// This exists because of a real production bug: HandScorer's evaluator chain returned
/// the FIRST matching combination type instead of the hand's objectively BEST score
/// (see .claude/history/2026-08-27-1155-critical-hand-scoring-priority-bug.md). Svara
/// has no such thing as one "combination type" outranking another the way poker hand
/// categories do — a hand's score is always just the highest point total achievable
/// from it, full stop, and that's what decides a showdown. "Флъш"/"Flush" is a
/// descriptive label for "same-suit cards summed", not a ranked category.
///
/// The reference implementation below is written independently of the evaluator chain
/// (as a flat list of every mechanically-possible grouping, taking the max) so it can
/// actually catch a chain-ordering bug rather than just re-deriving the same mistake.
/// </summary>
public sealed class HandScorerExhaustiveCrossCheckTests
{
    private readonly IHandScorer _sut = new HandScorer();

    private static readonly TableRules[] AllValidRuleSets =
    [
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: true),
        TableRules.Create(ThreeSevensVariant.SevensBeat, twoSevensEnabled: false),
        TableRules.Create(ThreeSevensVariant.AcesBeat,   twoSevensEnabled: true),
        TableRules.Create(ThreeSevensVariant.AcesBeat,   twoSevensEnabled: false),
        TableRules.Create(ThreeSevensVariant.Standard,   twoSevensEnabled: false),
    ];

    private static IEnumerable<Card> FullDeck()
    {
        foreach (Suit suit in Enum.GetValues<Suit>())
            foreach (Rank rank in Enum.GetValues<Rank>())
                yield return Card.Of(suit, rank);
    }

    public static IEnumerable<object[]> AllHandsWithAllRuleSets()
    {
        var deck = FullDeck().ToList();
        for (var i = 0; i < deck.Count; i++)
            for (var j = i + 1; j < deck.Count; j++)
                for (var k = j + 1; k < deck.Count; k++)
                    foreach (var rules in AllValidRuleSets)
                        yield return [deck[i], deck[j], deck[k], rules];
    }

    [Theory]
    [MemberData(nameof(AllHandsWithAllRuleSets))]
    public void Score_Always_Matches_The_Best_Mechanically_Possible_Total(Card a, Card b, Card c, TableRules rules)
    {
        IReadOnlyList<Card> hand = [a, b, c];

        var expected = ReferenceScore(hand, rules);
        var actual   = _sut.Score(hand, rules).Score;

        actual.Should().Be(expected,
            because: $"hand [{a}, {b}, {c}] under {rules} must score its best possible combination");
    }

    /// <summary>
    /// Enumerates every mechanically valid grouping for a 3-card hand and returns the
    /// highest total — independent of, and structurally different from, HandScorer's
    /// evaluator-chain implementation.
    /// </summary>
    private static decimal ReferenceScore(IReadOnlyList<Card> hand, TableRules rules)
    {
        decimal Value(Card card) => card.PointValue; // already 11 for Chechak

        var candidates = new List<decimal>();

        // Baseline: any single card counts on its own (Chechak = 11).
        foreach (var card in hand)
            candidates.Add(Value(card));

        // Any 2-card same-suit pair (Chechak matches any suit — "joins any card").
        for (var i = 0; i < hand.Count; i++)
            for (var j = i + 1; j < hand.Count; j++)
                if (hand[i].Suit == hand[j].Suit || hand[i].IsChechak || hand[j].IsChechak)
                    candidates.Add(Value(hand[i]) + Value(hand[j]));

        // Full 3-card same-suit flush (Chechak matches any suit).
        if (SuitsCompatible(hand[0], hand[1]) && SuitsCompatible(hand[1], hand[2]) && SuitsCompatible(hand[0], hand[2]))
            candidates.Add(hand.Sum(Value));

        // Two Aces — any suit, always 22, regardless of what the third card is.
        if (hand.Count(c => c.Rank == Rank.Ace) == 2)
            candidates.Add(22);

        // Two regular (non-Chechak) Sevens — any suit, 23 pts, only when the table option is on.
        if (rules.TwoSevensEnabled && hand.Count(c => c.Rank == Rank.Seven && !c.IsChechak) == 2)
            candidates.Add(23);

        // Three Aces — three real Aces, or two real Aces + Chechak completing the third.
        if (hand.All(c => c.Rank == Rank.Ace || c.IsChechak) && hand.Count(c => c.Rank == Rank.Ace) >= 2)
            candidates.Add(33);

        // Three Sevens (Chechak's rank is also Seven) — scored per table variant.
        if (hand.All(c => c.Rank == Rank.Seven))
        {
            candidates.Add(rules.ThreeSevensVariant switch
            {
                ThreeSevensVariant.SevensBeat => 34m,
                ThreeSevensVariant.AcesBeat   => 32.5m,
                ThreeSevensVariant.Standard   => hand.Sum(Value),
                _ => throw new InvalidOperationException(),
            });
        }

        // Three of a kind — all three the same rank (excluding Ace/Seven, handled above).
        if (hand.Select(c => c.Rank).Distinct().Count() == 1 && hand[0].Rank is not (Rank.Ace or Rank.Seven))
            candidates.Add(hand.Sum(Value));

        // Chechak completing a pair into trips (rank other than Ace/Seven) — Chechak
        // contributes its own 11 pts, not the pair's rank value.
        var nonChechak = hand.Where(c => !c.IsChechak).ToList();
        if (hand.Any(c => c.IsChechak) && nonChechak.Count == 2
            && nonChechak[0].Rank == nonChechak[1].Rank
            && nonChechak[0].Rank is not (Rank.Ace or Rank.Seven))
        {
            candidates.Add(Value(nonChechak[0]) + Value(nonChechak[1]) + 11);
        }

        return candidates.Max();
    }

    private static bool SuitsCompatible(Card x, Card y) => x.Suit == y.Suit || x.IsChechak || y.IsChechak;
}
