using Svara.Bots.Game;
using Svara.Shared.Domain.ValueObjects;

namespace Svara.Bots.Play;

/// <summary>
/// Everything a bot may know when it acts: its own cards (never anyone else's), what the server
/// says is legal and for how much, and what everyone at the table can see.
/// </summary>
/// <param name="Hand">The bot's own cards; null if they were not received.</param>
/// <param name="Options">Game's legal actions for the bot's turn (B1).</param>
/// <param name="Chips">The bot's stack, not counting what it already put in this hand.</param>
internal sealed record BotDecisionContext(
    string                Phase,
    IReadOnlyList<Card>?  Hand,
    TableRules            Rules,
    LegalActionsView      Options,
    decimal               Chips,
    decimal               Pot,
    decimal               Ante);
