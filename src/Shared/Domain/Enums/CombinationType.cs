namespace Svara.Shared.Domain.Enums;

/// <summary>
/// All possible hand combinations in Svara, ordered from weakest to strongest.
/// Used for comparison and display — actual scores are computed by HandScorer.
/// </summary>
public enum CombinationType
{
    HighCard      = 0,
    Flush         = 1,
    TwoAces       = 2,
    TwoSevens     = 3,
    ThreeOfAKind  = 4,
    ThreeSevens   = 5,
    ThreeAces     = 6
}
