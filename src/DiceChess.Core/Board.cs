using System;
using System.Collections.Generic;

namespace DiceChess.Core;

/// <summary>A chip and the square it stands on.</summary>
public readonly record struct PlacedChip(Square Square, Chip Chip);

/// <summary>
/// Mutable 8x8 board. Mutation is cheap and reversible (<see cref="Shift"/> / <see cref="Unshift"/>)
/// because the bot searches by making and unmaking moves rather than cloning per node.
/// </summary>
public sealed class Board
{
    private readonly Chip?[] _cells = new Chip?[Square.Count];
    private readonly int[] _counts = new int[2];

    public Chip? this[Square square] => _cells[square.Index];

    public int Count(Side side) => _counts[(int)side];

    public bool IsEmpty(Square square) => _cells[square.Index] is null;

    public void Place(Square square, Chip chip)
    {
        if (!square.IsOnBoard)
        {
            throw new ArgumentOutOfRangeException(nameof(square), square, "Square is off the board.");
        }

        if (_cells[square.Index] is not null)
        {
            throw new InvalidOperationException($"{square} is already occupied.");
        }

        _cells[square.Index] = chip;
        _counts[(int)chip.Side]++;
    }

    public Chip Remove(Square square)
    {
        var chip = _cells[square.Index] ?? throw new InvalidOperationException($"{square} is empty.");
        _cells[square.Index] = null;
        _counts[(int)chip.Side]--;
        return chip;
    }

    /// <summary>Moves the chip on <paramref name="from"/> to <paramref name="to"/>; returns what it took.</summary>
    public Chip? Shift(Square from, Square to)
    {
        var captured = _cells[to.Index];

        if (captured is { } victim)
        {
            _counts[(int)victim.Side]--;
        }

        _cells[to.Index] = _cells[from.Index];
        _cells[from.Index] = null;
        return captured;
    }

    /// <summary>Exactly reverses a <see cref="Shift"/>.</summary>
    public void Unshift(Square from, Square to, Chip? captured)
    {
        _cells[from.Index] = _cells[to.Index];
        _cells[to.Index] = captured;

        if (captured is { } victim)
        {
            _counts[(int)victim.Side]++;
        }
    }

    public void CollectSquares(Side side, List<Square> into)
    {
        into.Clear();

        for (var index = 0; index < Square.Count; index++)
        {
            if (_cells[index] is { } chip && chip.Side == side)
            {
                into.Add(Square.FromIndex(index));
            }
        }
    }

    public IEnumerable<PlacedChip> Chips()
    {
        for (var index = 0; index < Square.Count; index++)
        {
            if (_cells[index] is { } chip)
            {
                yield return new PlacedChip(Square.FromIndex(index), chip);
            }
        }
    }

    public Board Clone()
    {
        var copy = new Board();
        Array.Copy(_cells, copy._cells, _cells.Length);
        Array.Copy(_counts, copy._counts, _counts.Length);
        return copy;
    }

    /// <summary>The standard chess starting squares, every piece replaced by a generic chip.</summary>
    public static Board StandardLayout()
    {
        var board = new Board();
        var id = 0;

        foreach (var rank in (ReadOnlySpan<int>)[0, 1])
        {
            for (var file = 0; file < Square.Size; file++)
            {
                board.Place(new Square(file, rank), new Chip(id++, Side.White));
            }
        }

        foreach (var rank in (ReadOnlySpan<int>)[6, 7])
        {
            for (var file = 0; file < Square.Size; file++)
            {
                board.Place(new Square(file, rank), new Chip(id++, Side.Black));
            }
        }

        return board;
    }
}
