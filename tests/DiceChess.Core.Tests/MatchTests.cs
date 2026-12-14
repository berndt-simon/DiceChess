using System.Linq;
using Xunit;
using static DiceChess.Core.Tests.Layouts;

namespace DiceChess.Core.Tests;

public sealed class MatchTests
{
    [Fact]
    public void Cannot_select_an_enemy_chip_or_an_empty_square()
    {
        var match = new Match(RuleSet.Classic);

        Assert.False(match.Apply(new SelectChip(At("e7"))).Accepted);
        Assert.False(match.Apply(new SelectChip(At("e4"))).Accepted);
        Assert.Equal(MatchPhase.AwaitingSelection, match.Phase);
    }

    [Fact]
    public void Selection_can_change_until_the_die_is_rolled()
    {
        var match = new Match(RuleSet.Classic);

        Assert.True(match.Apply(new SelectChip(At("e2"))).Accepted);
        Assert.True(match.Apply(new SelectChip(At("d2"))).Accepted);
        Assert.True(match.Apply(new RollDie(PieceKind.Pawn)).Accepted);

        Assert.False(match.Apply(new SelectChip(At("e2"))).Accepted);
        Assert.Equal(At("d2"), match.Selected);
        Assert.Equal(MatchPhase.AwaitingMove, match.Phase);
    }

    [Fact]
    public void A_roll_with_moves_waits_for_one_of_them()
    {
        var match = new Match(RuleSet.Classic);
        match.Apply(new SelectChip(At("g1")));
        match.Apply(new RollDie(PieceKind.Knight));

        Assert.False(match.Apply(new MakeMove(At("g1"), At("g3"))).Accepted);

        var result = match.Apply(new MakeMove(At("g1"), At("f3")));

        Assert.True(result.Accepted);
        Assert.Contains(result.Events, e => e is ChipMoved { As: PieceKind.Knight });
        Assert.Equal(Side.Black, match.ToMove);
        Assert.Null(match.Board[At("g1")]);
        Assert.NotNull(match.Board[At("f3")]);
    }

    [Fact]
    public void A_stuck_chip_is_destroyed_and_the_turn_passes()
    {
        var match = new Match(RuleSet.Classic);
        match.Apply(new SelectChip(At("d1")));

        var result = match.Apply(new RollDie(PieceKind.Queen));

        Assert.True(result.Accepted);
        Assert.Contains(result.Events, e => e is ChipDestroyed destroyed && destroyed.Square == At("d1"));
        Assert.Equal(15, match.Board.Count(Side.White));
        Assert.Equal(Side.Black, match.ToMove);
        Assert.Equal(0, match.QuietPlies);
    }

    [Fact]
    public void Capture_is_recorded_and_resets_the_quiet_counter()
    {
        var match = new Match(Rules(Only(["e4", "a1"], ["d5", "h8"])));
        match.Apply(new SelectChip(At("a1")));
        match.Apply(new RollDie(PieceKind.Pawn));
        match.Apply(new MakeMove(At("a1"), At("a2")));
        Assert.Equal(1, match.QuietPlies);

        match.Apply(new SelectChip(At("h8")));
        match.Apply(new RollDie(PieceKind.Pawn));
        match.Apply(new MakeMove(At("h8"), At("h7")));

        match.Apply(new SelectChip(At("e4")));
        match.Apply(new RollDie(PieceKind.Pawn));
        var result = match.Apply(new MakeMove(At("e4"), At("d5")));

        Assert.Contains(result.Events, e => e is ChipCaptured);
        Assert.Equal(0, match.QuietPlies);
        Assert.Equal(1, match.Board.Count(Side.Black));
    }

    [Fact]
    public void Taking_the_last_enemy_chip_wins()
    {
        var match = new Match(Rules(Only(["e4"], ["d5"])));
        match.Apply(new SelectChip(At("e4")));
        match.Apply(new RollDie(PieceKind.King));
        var result = match.Apply(new MakeMove(At("e4"), At("d5")));

        Assert.Equal(MatchPhase.Finished, match.Phase);
        Assert.Equal(new MatchResult(Side.White, MatchEndReason.Annihilation), match.Result);
        Assert.IsType<MatchEnded>(result.Events[^1]);
    }

    [Fact]
    public void Losing_your_last_chip_to_a_bad_roll_loses_the_match()
    {
        var match = new Match(Rules(Only(["e8"], ["a1"])));
        match.Apply(new SelectChip(At("e8")));
        match.Apply(new RollDie(PieceKind.Pawn));

        Assert.Equal(new MatchResult(Side.Black, MatchEndReason.Annihilation), match.Result);
    }

    [Fact]
    public void Quiet_limit_draws_the_match()
    {
        var match = new Match(Rules(Only(["a1"], ["h8"]), quietLimit: 2));
        match.Apply(new SelectChip(At("a1")));
        match.Apply(new RollDie(PieceKind.Pawn));
        match.Apply(new MakeMove(At("a1"), At("a2")));
        match.Apply(new SelectChip(At("h8")));
        match.Apply(new RollDie(PieceKind.Pawn));
        match.Apply(new MakeMove(At("h8"), At("h7")));

        Assert.Equal(new MatchResult(null, MatchEndReason.QuietLimit), match.Result);
    }

    [Fact]
    public void Forfeit_variant_keeps_the_chip_and_passes_the_turn()
    {
        var match = new Match(Rules(Board.StandardLayout, StuckChipRule.ForfeitTurn));
        match.Apply(new SelectChip(At("d1")));
        var result = match.Apply(new RollDie(PieceKind.Rook));

        Assert.Contains(result.Events, e => e is TurnForfeited);
        Assert.Equal(16, match.Board.Count(Side.White));
        Assert.Equal(Side.Black, match.ToMove);
    }

    [Fact]
    public void Reroll_variant_asks_for_another_roll_for_the_same_chip()
    {
        var match = new Match(Rules(Board.StandardLayout, StuckChipRule.Reroll));
        match.Apply(new SelectChip(At("b1")));
        var result = match.Apply(new RollDie(PieceKind.Rook));

        Assert.Contains(result.Events, e => e is RerollRequired);
        Assert.Equal(MatchPhase.AwaitingRoll, match.Phase);
        Assert.True(match.Apply(new RollDie(PieceKind.Knight)).Accepted);
        Assert.Equal(MatchPhase.AwaitingMove, match.Phase);
    }

    [Fact]
    public void Rolling_a_face_the_die_does_not_have_is_rejected()
    {
        var die = new WeightedDie(new DieFace(PieceKind.Pawn, 1));
        var match = new Match(new RuleSet(RuleSet.StandardMovementTable) { Die = die });
        match.Apply(new SelectChip(At("e2")));

        Assert.False(match.Apply(new RollDie(PieceKind.Queen)).Accepted);
    }

    [Fact]
    public void Random_games_always_terminate_with_consistent_counts()
    {
        var random = new SeededRandom(99);

        for (var game = 0; game < 50; game++)
        {
            var match = new Match(RuleSet.Classic);

            while (match.Phase != MatchPhase.Finished)
            {
                var own = match.Board.Chips().Where(c => c.Chip.Side == match.ToMove).ToList();
                Assert.True(match.Apply(new SelectChip(own[random.Next(own.Count)].Square)).Accepted);
                Assert.True(match.Apply(new RollDie(match.Rules.Die.Roll(random))).Accepted);

                if (match.Phase == MatchPhase.AwaitingMove)
                {
                    var move = match.LegalMoves[random.Next(match.LegalMoves.Count)];
                    Assert.True(match.Apply(new MakeMove(move.From, move.To)).Accepted);
                }

                Assert.Equal(match.Board.Chips().Count(c => c.Chip.Side == Side.White), match.Board.Count(Side.White));
                Assert.True(match.Ply < 2000);
            }
        }
    }
}
