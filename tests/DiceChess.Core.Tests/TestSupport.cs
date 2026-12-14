using System;
using System.Collections.Generic;

namespace DiceChess.Core.Tests;

internal sealed class ScriptedRandom(params int[] values) : IRandomSource
{
    private readonly Queue<int> _values = new(values);

    public int Next(int maxExclusive)
    {
        var value = _values.Count > 0 ? _values.Dequeue() : 0;
        return value < maxExclusive ? value : throw new InvalidOperationException($"Scripted {value} >= {maxExclusive}.");
    }
}

internal static class Layouts
{
    /// <summary>Square from algebraic notation, e.g. "e4".</summary>
    public static Square At(string name) => new(name[0] - 'a', name[1] - '1');

    /// <summary>A board holding only the named chips: white first, then black.</summary>
    public static Func<Board> Only(string[] white, string[] black) => () =>
    {
        var board = new Board();
        var id = 0;

        foreach (var name in white)
        {
            board.Place(At(name), new Chip(id++, Side.White));
        }

        foreach (var name in black)
        {
            board.Place(At(name), new Chip(id++, Side.Black));
        }

        return board;
    };

    public static RuleSet Rules(Func<Board> layout, StuckChipRule stuck = StuckChipRule.Destroy, int quietLimit = 100) =>
        new(RuleSet.StandardMovementTable)
        {
            StartingLayout = layout,
            StuckRule = stuck,
            QuietPlyLimit = quietLimit
        };
}
