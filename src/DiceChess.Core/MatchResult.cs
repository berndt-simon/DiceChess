namespace DiceChess.Core;

public enum MatchEndReason
{
    /// <summary>One side has no chips left.</summary>
    Annihilation = 0,

    /// <summary>Too many plies without a capture or a destroyed chip.</summary>
    QuietLimit = 1
}

/// <summary>Outcome of a finished match. <see cref="Winner"/> is null for a draw.</summary>
public readonly record struct MatchResult(Side? Winner, MatchEndReason Reason);
