namespace Svara.Game.Application.Services;

/// <summary>Outcome of <see cref="IIdentityChipsService.AddChipsAsync"/>.</summary>
public enum ChipCreditResult
{
    Credited,

    /// <summary>Identity has no such player (e.g. a guest account already cleaned up) — retrying cannot help.</summary>
    PlayerNotFound,

    /// <summary>Identity unreachable or erroring — worth retrying later.</summary>
    Failed,
}
