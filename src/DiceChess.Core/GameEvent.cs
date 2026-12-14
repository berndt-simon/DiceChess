namespace DiceChess.Core;

/// <summary>What happened as a result of a command, in order. Views animate these.</summary>
public abstract record GameEvent;

public sealed record TurnStarted(Side Side, int Ply) : GameEvent;

public sealed record ChipSelected(Side Side, Square Square) : GameEvent;

public sealed record DieRolled(Side Side, Square Square, PieceKind Face, int LegalMoveCount) : GameEvent;

public sealed record ChipMoved(Chip Chip, Square From, Square To, PieceKind As) : GameEvent;

public sealed record ChipCaptured(Chip Chip, Square Square, Chip By) : GameEvent;

/// <summary>The selected chip had no move for the rolled class and was destroyed.</summary>
public sealed record ChipDestroyed(Chip Chip, Square Square, PieceKind Face) : GameEvent;

public sealed record TurnForfeited(Side Side, Square Square, PieceKind Face) : GameEvent;

public sealed record RerollRequired(Side Side, Square Square, PieceKind Face) : GameEvent;

public sealed record MatchEnded(MatchResult Result) : GameEvent;
