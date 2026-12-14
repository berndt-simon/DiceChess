using System.Collections.Generic;

namespace DiceChess.Core;

/// <summary>
/// The engine's answer to a command. A rejected command changes nothing and says why; an
/// accepted one lists what happened.
/// </summary>
public sealed class CommandResult
{
    private CommandResult(string? rejection, IReadOnlyList<GameEvent> events)
    {
        Rejection = rejection;
        Events = events;
    }

    public bool Accepted => Rejection is null;

    public string? Rejection { get; }

    public IReadOnlyList<GameEvent> Events { get; }

    public static CommandResult Reject(string reason) => new(reason, []);

    public static CommandResult Accept(IReadOnlyList<GameEvent> events) => new(null, events);
}
