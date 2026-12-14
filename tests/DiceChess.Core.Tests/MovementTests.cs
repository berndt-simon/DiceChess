using System.Collections.Generic;
using System.Linq;
using Xunit;
using static DiceChess.Core.Tests.Layouts;

namespace DiceChess.Core.Tests;

public sealed class MovementTests
{
    private static string[] Targets(Board board, string from, PieceKind kind)
    {
        var moves = new List<Move>();
        RuleSet.Classic.LegalMoves(board, At(from), kind, moves);
        return [.. moves.Select(move => move.To.ToString()).Order(System.StringComparer.Ordinal)];
    }

    [Fact]
    public void Pawn_steps_one_or_two_from_the_home_rows()
    {
        var board = Only(["e2"], ["a8"])();
        Assert.Equal(["e3", "e4"], Targets(board, "e2", PieceKind.Pawn));
    }

    [Fact]
    public void Pawn_double_steps_from_the_back_rank_too_when_the_way_is_clear()
    {
        var board = Only(["e1"], ["a8"])();
        Assert.Equal(["e2", "e3"], Targets(board, "e1", PieceKind.Pawn));
    }

    [Fact]
    public void Pawn_single_steps_outside_the_home_rows()
    {
        var board = Only(["e3"], ["a8"])();
        Assert.Equal(["e4"], Targets(board, "e3", PieceKind.Pawn));
    }

    [Fact]
    public void Black_pawns_move_down_the_board()
    {
        var board = Only(["a1"], ["d7"])();
        Assert.Equal(["d5", "d6"], Targets(board, "d7", PieceKind.Pawn));
    }

    [Fact]
    public void Pawn_captures_diagonally_but_not_straight_ahead()
    {
        var board = Only(["e4"], ["e5", "d5", "f5"])();
        Assert.Equal(["d5", "f5"], Targets(board, "e4", PieceKind.Pawn));
    }

    [Fact]
    public void Pawn_on_the_far_rank_has_no_move()
    {
        // The deliberate endgame bias: a chip that has reached the enemy wall dies on a pawn roll.
        var board = Only(["e8"], ["a1"])();
        Assert.Empty(Targets(board, "e8", PieceKind.Pawn));
    }

    [Fact]
    public void Knight_jumps_over_chips_and_not_onto_its_own()
    {
        var board = Board.StandardLayout();
        Assert.Equal(["a3", "c3"], Targets(board, "b1", PieceKind.Knight));
    }

    [Fact]
    public void Sliders_stop_at_the_first_chip_and_capture_only_enemies()
    {
        var board = Only(["a1", "a4"], ["d1"])();
        Assert.Equal(["a2", "a3", "b1", "c1", "d1"], Targets(board, "a1", PieceKind.Rook));
    }

    [Fact]
    public void Every_starting_back_rank_chip_is_stuck_for_bishop_rook_queen_and_king()
    {
        var board = Board.StandardLayout();

        foreach (var kind in (PieceKind[])[PieceKind.Bishop, PieceKind.Rook, PieceKind.Queen, PieceKind.King])
        {
            Assert.Empty(Targets(board, "d1", kind));
        }
    }
}
