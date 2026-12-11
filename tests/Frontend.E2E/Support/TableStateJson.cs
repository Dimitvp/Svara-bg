using System.Text.Json;

namespace Svara.Frontend.E2E.Support;

/// <summary>Readers for the TableUpdated payload (TableStateDto) as it arrives on the wire.</summary>
public static class TableStateJson
{
    public static string? TableId(this JsonElement state) => state.GetProperty("tableId").GetString();

    public static string? Phase(this JsonElement state) => state.GetProperty("phase").GetString();

    public static string? CurrentActorId(this JsonElement state) =>
        state.TryGetProperty("currentActorId", out var actor) && actor.ValueKind == JsonValueKind.String
            ? actor.GetString()
            : null;

    /// <summary>The seat's status ("Active", "Disconnected", ...), or null if the player isn't seated.</summary>
    public static string? SeatStatus(this JsonElement state, string playerId)
    {
        foreach (var seat in state.GetProperty("seats").EnumerateArray())
            if (seat.GetProperty("playerId").GetString() == playerId)
                return seat.GetProperty("status").GetString();
        return null;
    }

    /// <summary>Seconds the server still holds the player's seat after a disconnect, or null.</summary>
    public static int? DisconnectGraceSecondsRemaining(this JsonElement state, string playerId)
    {
        foreach (var seat in state.GetProperty("seats").EnumerateArray())
            if (seat.GetProperty("playerId").GetString() == playerId
                && seat.GetProperty("disconnectGraceSecondsRemaining") is { ValueKind: JsonValueKind.Number } seconds)
                return seconds.GetInt32();
        return null;
    }

    public static bool IsSeated(this JsonElement state, string playerId) => state.SeatStatus(playerId) is not null;
}
