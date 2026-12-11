using Svara.Shared.Domain.Enums;

namespace Svara.Game.Application.Dtos;

public sealed record CreateTableRequest(
    ThreeSevensVariant ThreeSevensVariant,
    bool TwoSevensEnabled,
    int MaxBlindCircles,
    decimal AnteAmount,
    int MaxPlayers = 9,
    decimal? MaxBuyIn = null,
    string? Password = null,
    CardRevealPolicy CardRevealPolicy = CardRevealPolicy.AutoReveal,
    string? Name = null,
    bool AllowKibik = true);
