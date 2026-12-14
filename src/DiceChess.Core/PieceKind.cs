using System.Collections.Generic;

namespace DiceChess.Core;

/// <summary>
/// The movement classes a die roll can grant. Chips have no kind of their own: a chip moves as
/// whatever the die says for exactly one move.
/// </summary>
public enum PieceKind
{
    Pawn = 0,
    Knight = 1,
    Bishop = 2,
    Rook = 3,
    Queen = 4,
    King = 5
}

public static class PieceKinds
{
    public const int Count = 6;

    public static IReadOnlyList<PieceKind> All { get; } =
        [PieceKind.Pawn, PieceKind.Knight, PieceKind.Bishop, PieceKind.Rook, PieceKind.Queen, PieceKind.King];
}
