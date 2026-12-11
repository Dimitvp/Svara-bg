using Svara.Game.Domain.Aggregates;
using Svara.Game.Domain.ValueObjects;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Game.Application.Services;

public interface IRoundCompletionService
{
    Task CompleteRoundAsync(Table table, Round round, TableId tableId, CancellationToken cancellationToken = default);
}
