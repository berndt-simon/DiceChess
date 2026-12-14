using System;
using System.Collections.Generic;

namespace DiceChess.Core.Movement;

/// <summary>Rook, bishop and queen: ride a ray until blocked, capturing the first enemy met.</summary>
public sealed class SlidingMovement : IMovementRule
{
    private readonly Step[] _directions;

    public SlidingMovement(params ReadOnlySpan<Step> directions) =>
        _directions = [.. directions];

    public void Generate(Board board, Square from, Side side, List<Move> into)
    {
        foreach (var step in _directions)
        {
            var to = from.Offset(step.File, step.Rank);

            while (to.IsOnBoard)
            {
                if (board[to] is { } occupant)
                {
                    if (occupant.Side != side)
                    {
                        into.Add(new Move(from, to, IsCapture: true));
                    }

                    break;
                }

                into.Add(new Move(from, to, IsCapture: false));
                to = to.Offset(step.File, step.Rank);
            }
        }
    }
}
