using System;
using System.Collections.Generic;

namespace DiceChess.Core.Movement;

/// <summary>Knight and king: a fixed set of single jumps, blocked only by own chips on the target.</summary>
public sealed class LeapingMovement : IMovementRule
{
    private readonly Step[] _offsets;

    public LeapingMovement(params ReadOnlySpan<Step> offsets) =>
        _offsets = [.. offsets];

    public void Generate(Board board, Square from, Side side, List<Move> into)
    {
        foreach (var step in _offsets)
        {
            var to = from.Offset(step.File, step.Rank);

            if (!to.IsOnBoard)
            {
                continue;
            }

            if (board[to] is not { } occupant)
            {
                into.Add(new Move(from, to, IsCapture: false));
            }
            else if (occupant.Side != side)
            {
                into.Add(new Move(from, to, IsCapture: true));
            }
        }
    }
}
