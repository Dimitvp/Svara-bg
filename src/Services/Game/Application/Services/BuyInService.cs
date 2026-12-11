using Svara.Game.Domain.Aggregates;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public sealed class BuyInService(
    ISessionService sessionService,
    IIdentityChipsService chipsService,
    ISeatEscrowStore escrow,
    ITableSettlementService settlement) : IBuyInService
{
    public async Task<BuyInResult> BuyInAsync(
        Table table,
        PlayerId playerId,
        decimal chips,
        string displayName,
        string? avatarUrl,
        int? avatarOffsetX,
        int? avatarOffsetY,
        int? avatarZoom,
        bool isBot,
        string reason,
        CancellationToken ct = default)
    {
        if (!await sessionService.TryJoinTableAsync(playerId, table.Id))
            return new BuyInResult(BuyInOutcome.AlreadyAtAnotherTable);

        // From here on, nothing observes the caller's token: if the SignalR connection that
        // requested this buy-in drops mid-call, we must not abandon it half-done — either
        // debited-but-unseated (chips vanish) or seated-but-never-debited (the F1 exploit this
        // whole buy-in path exists to close). Once the session lock is held, debit → seat →
        // (on failure) refund + release-lock always runs to completion.
        //
        // The seat escrow is written BEFORE the debit: a crash right after the debit must still
        // leave a record of the chips (a crash before it only makes the next start pay back chips
        // that were never taken — acceptable; losing them is not).
        await escrow.RecordAsync(playerId, table.Id, chips);
        var debit = await chipsService.TryDebitAsync(playerId, chips, reason, CancellationToken.None);
        if (debit != ChipDebitResult.Success)
        {
            await escrow.RemoveAsync(playerId, table.Id);
            await sessionService.LeaveTableAsync(playerId);
            return new BuyInResult(debit == ChipDebitResult.InsufficientBalance
                ? BuyInOutcome.InsufficientBalance
                : BuyInOutcome.ChipsServiceUnavailable);
        }

        try
        {
            table.Join(playerId, chips, displayName, avatarUrl, avatarOffsetX, avatarOffsetY, avatarZoom, isBot);
        }
        catch (InvalidOperationException ex)
        {
            await sessionService.LeaveTableAsync(playerId);
            await settlement.PayOutAsync(playerId, table.Id, chips, CancellationToken.None);
            return new BuyInResult(BuyInOutcome.DomainRejected, ex.Message);
        }

        return new BuyInResult(BuyInOutcome.Success);
    }
}
