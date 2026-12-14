using System;
using System.Collections.Generic;

namespace DiceChess.Core.Bots;

/// <summary>Easy: any of its chips, any legal move, uniformly at random.</summary>
public sealed class RandomBot(IRandomSource random) : IBot
{
    private readonly List<Square> _squares = [];

    public BotLevel Level => BotLevel.Easy;

    public Square ChooseChip(Match match)
    {
        match.Board.CollectSquares(match.ToMove, _squares);
        return _squares[random.Next(_squares.Count)];
    }

    public Move ChooseMove(Match match) => match.LegalMoves.Count > 0
        ? match.LegalMoves[random.Next(match.LegalMoves.Count)]
        : throw new InvalidOperationException("The match is not waiting for a move.");
}
