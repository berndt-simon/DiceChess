namespace DiceChess.Core;

public readonly record struct Move(Square From, Square To, bool IsCapture);
