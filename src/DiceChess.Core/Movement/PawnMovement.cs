using System.Collections.Generic;

namespace DiceChess.Core.Movement;

/// <summary>
/// One step toward the enemy, two from the owner's home rows, diagonal captures. No en passant and
/// no promotion: chips have no kind to promote to.
/// </summary>
/// <remarks>
/// A chip on the far rank has no pawn move at all, so a pawn roll destroys it under the default
/// stuck rule. That is the deliberate "classic" behaviour; a variant that bounces or reverses
/// pawns replaces this rule on the <see cref="RuleSet"/>.
/// </remarks>
public sealed class PawnMovement(int homeRows = 2) : IMovementRule
{
    /// <summary>How many of its own back ranks a chip may double-step from. Zero disables it.</summary>
    public int HomeRows { get; } = homeRows;

    public void Generate(Board board, Square from, Side side, List<Move> into)
    {
        var forward = side.Forward;
        var one = from.Offset(0, forward);

        if (one.IsOnBoard && board.IsEmpty(one))
        {
            into.Add(new Move(from, one, IsCapture: false));

            var two = one.Offset(0, forward);

            if (IsHomeRow(from, side) && two.IsOnBoard && board.IsEmpty(two))
            {
                into.Add(new Move(from, two, IsCapture: false));
            }
        }

        foreach (var fileStep in (System.ReadOnlySpan<int>)[-1, 1])
        {
            var diagonal = from.Offset(fileStep, forward);

            if (diagonal.IsOnBoard && board[diagonal] is { } occupant && occupant.Side != side)
            {
                into.Add(new Move(from, diagonal, IsCapture: true));
            }
        }
    }

    private bool IsHomeRow(Square square, Side side)
    {
        var depth = side == Side.White ? square.Rank : Square.Size - 1 - square.Rank;
        return depth < HomeRows;
    }
}
