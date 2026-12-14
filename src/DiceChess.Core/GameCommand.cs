namespace DiceChess.Core;

/// <summary>
/// Everything a player (or the die) can do. Commands are plain values so they can be replayed,
/// sent over the network and validated by whichever side is authoritative.
/// </summary>
public abstract record GameCommand;

/// <summary>Choose (or re-choose, before rolling) the chip to gamble on.</summary>
public sealed record SelectChip(Square Square) : GameCommand;

/// <summary>
/// The die result. Carries the face rather than asking the engine to roll, so whoever is
/// authoritative (local game or network host) rolls once and everybody applies the same value.
/// </summary>
public sealed record RollDie(PieceKind Face) : GameCommand;

public sealed record MakeMove(Square From, Square To) : GameCommand;

/// <summary>
/// "Roll for me." A player's decision to roll, without the face. Only an authority (the local
/// game, or the network host) turns it into a <see cref="RollDie"/> by drawing from its
/// <see cref="DiceStream"/>; <see cref="Match"/> rejects it directly. Replays store this, not the
/// face, because the faces follow from the seed.
/// </summary>
public sealed record RollRequested : GameCommand;
