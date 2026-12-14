using Xunit;

namespace DiceChess.Core.Tests;

public sealed class DieTests
{
    [Theory]
    [InlineData(PieceKind.Pawn, 0.5)]
    [InlineData(PieceKind.Knight, 0.125)]
    [InlineData(PieceKind.Bishop, 0.125)]
    [InlineData(PieceKind.Rook, 0.125)]
    [InlineData(PieceKind.Queen, 0.0625)]
    [InlineData(PieceKind.King, 0.0625)]
    public void Standard_army_die_matches_the_piece_count_of_one_side(PieceKind kind, double expected) =>
        Assert.Equal(expected, WeightedDie.StandardArmy.Probability(kind), precision: 10);

    [Theory]
    [InlineData(0, PieceKind.Pawn)]
    [InlineData(7, PieceKind.Pawn)]
    [InlineData(8, PieceKind.Knight)]
    [InlineData(13, PieceKind.Rook)]
    [InlineData(14, PieceKind.Queen)]
    [InlineData(15, PieceKind.King)]
    public void Roll_maps_each_draw_to_exactly_one_face(int draw, PieceKind expected) =>
        Assert.Equal(expected, WeightedDie.StandardArmy.Roll(new ScriptedRandom(draw)));

    [Fact]
    public void Roll_frequencies_follow_the_weights()
    {
        var random = new SeededRandom(1234);
        var pawns = 0;
        const int rolls = 20_000;

        for (var roll = 0; roll < rolls; roll++)
        {
            if (WeightedDie.StandardArmy.Roll(random) == PieceKind.Pawn)
            {
                pawns++;
            }
        }

        Assert.InRange(pawns / (double)rolls, 0.48, 0.52);
    }
}
