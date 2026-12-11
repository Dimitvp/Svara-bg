namespace Svara.Game.Application.Dtos;

/// <summary>
/// GET /api/internal/tables/{tableId}/participants — who may read and write the table's chat
/// (see <see cref="Domain.Aggregates.Table.ParticipantIds"/>). Deliberately ids only.
/// </summary>
public sealed record TableParticipantsDto(IReadOnlyList<string> PlayerIds);
