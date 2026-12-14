using System;
using System.Diagnostics;
using DiceChess.Core.Bots;
using Xunit;
using static DiceChess.Core.Tests.Layouts;

namespace DiceChess.Core.Tests;

public sealed class BotTests
{
    [Fact]
    public void Bot_avoids_a_chip_pinned_on_the_far_rank()
    {
        // e8 dies on any pawn roll (50%); a3 is free to move. Nothing to capture either way.
        var match = new Match(Rules(Only(["e8", "a3"], ["h1", "h2"])));
        var bot = Bot.Create(BotLevel.Medium, new SeededRandom(1));

        Assert.Equal(At("a3"), bot.ChooseChip(match));
    }

    [Fact]
    public void Bot_takes_a_free_capture()
    {
        var match = new Match(Rules(Only(["a1", "e4"], ["d5", "h8"])));
        match.Apply(new SelectChip(At("e4")));
        match.Apply(new RollDie(PieceKind.Queen));
        var bot = Bot.Create(BotLevel.Medium, new SeededRandom(1));

        var move = bot.ChooseMove(match);

        Assert.True(move.IsCapture);
    }

    [Fact]
    public void Bot_chip_choice_from_the_opening_is_fast_enough_for_a_frame_budget()
    {
        var match = new Match(RuleSet.Classic);
        var bot = Bot.Create(BotLevel.Medium, new SeededRandom(1));
        bot.ChooseChip(match); // warm up the JIT

        var watch = Stopwatch.StartNew();
        bot.ChooseChip(match);
        watch.Stop();

        Assert.True(watch.ElapsedMilliseconds < 1500, $"Took {watch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void Bot_beats_random_play_most_of_the_time()
    {
        var random = new SeededRandom(7);
        var bot = Bot.Create(BotLevel.Medium, new SeededRandom(8));
        var botWins = 0;
        const int games = 20;

        for (var game = 0; game < games; game++)
        {
            var match = new Match(RuleSet.Classic);

            while (match.Phase != MatchPhase.Finished)
            {
                var botTurn = match.ToMove == Side.White;
                var chip = botTurn ? bot.ChooseChip(match) : RandomChip(match, random);
                match.Apply(new SelectChip(chip));
                match.Apply(new RollDie(match.Rules.Die.Roll(random)));

                if (match.Phase != MatchPhase.AwaitingMove)
                {
                    continue;
                }

                var move = botTurn ? bot.ChooseMove(match) : match.LegalMoves[random.Next(match.LegalMoves.Count)];
                match.Apply(new MakeMove(move.From, move.To));
            }

            if (match.Result?.Winner == Side.White)
            {
                botWins++;
            }
        }

        Assert.True(botWins >= games * 0.7, $"Bot won {botWins} of {games}.");
    }

    [Fact]
    public void Factory_maps_levels_to_their_searches()
    {
        var random = new SeededRandom(1);

        Assert.IsType<RandomBot>(Bot.Create(BotLevel.Easy, random));
        Assert.Equal(BotLevel.Medium, Bot.Create(BotLevel.Medium, random).Level);
        Assert.Equal(BotLevel.Hard, Bot.Create(BotLevel.Hard, random).Level);
    }

    [Fact]
    public void Easy_bot_only_plays_legal_moves_and_own_chips()
    {
        var random = new SeededRandom(3);
        var easy = Bot.Create(BotLevel.Easy, new SeededRandom(4));

        for (var game = 0; game < 10; game++)
        {
            var match = new Match(RuleSet.Classic);

            while (match.Phase != MatchPhase.Finished)
            {
                Assert.True(match.Apply(new SelectChip(easy.ChooseChip(match))).Accepted);
                match.Apply(new RollDie(match.Rules.Die.Roll(random)));

                if (match.Phase != MatchPhase.AwaitingMove)
                {
                    continue;
                }

                var move = easy.ChooseMove(match);
                Assert.True(match.Apply(new MakeMove(move.From, move.To)).Accepted);
            }
        }
    }

    /// <summary>
    /// White's chip on a1 has rolled rook. b1, a6, a7 and a8 can be hit by the lone black chip
    /// on b8 on its next roll; the rest cannot. Both searching levels see the reply.
    /// </summary>
    [Theory]
    [InlineData(BotLevel.Medium)]
    [InlineData(BotLevel.Hard)]
    public void Searching_bots_avoid_squares_the_opponent_can_hit(BotLevel level)
    {
        string[] exposed = ["b1", "a6", "a7", "a8"];

        for (var seed = 0; seed < 20; seed++)
        {
            var move = Bot.Create(level, new SeededRandom(seed)).ChooseMove(RookOnA1());
            Assert.DoesNotContain(move.To.ToString(), exposed);
        }
    }

    [Fact]
    public void Hard_chip_choice_from_a_busy_midgame_fits_a_thinking_pause()
    {
        // A wall-clock budget means something on a player's machine, not on a shared CI runner.
        Assert.SkipWhen(
            string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
            "Timing budget is checked on developer machines only; CI runners are too slow and noisy.");

        // A crowded board is the expensive case for the deep search.
        var match = new Match(RuleSet.Classic);
        var dice = new SeededRandom(5);
        var easy = Bot.Create(BotLevel.Easy, new SeededRandom(6));

        for (var ply = 0; ply < 12 && match.Phase != MatchPhase.Finished; ply++)
        {
            match.Apply(new SelectChip(easy.ChooseChip(match)));
            match.Apply(new RollDie(match.Rules.Die.Roll(dice)));

            if (match.Phase != MatchPhase.AwaitingMove)
            {
                continue;
            }

            var move = easy.ChooseMove(match);
            match.Apply(new MakeMove(move.From, move.To));
        }

        var hard = Bot.Create(BotLevel.Hard, new SeededRandom(1));
        hard.ChooseChip(match); // JIT warm-up

        var watch = Stopwatch.StartNew();
        hard.ChooseChip(match);
        watch.Stop();

        Assert.True(watch.ElapsedMilliseconds < 4000, $"Took {watch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void Medium_beats_easy_most_of_the_time()
    {
        var dice = new SeededRandom(21);
        var medium = Bot.Create(BotLevel.Medium, new SeededRandom(22));
        var easy = Bot.Create(BotLevel.Easy, new SeededRandom(23));
        var mediumWins = 0;
        const int games = 20;

        for (var game = 0; game < games; game++)
        {
            var match = new Match(RuleSet.Classic);
            var white = game % 2 == 0 ? medium : easy;
            var black = game % 2 == 0 ? easy : medium;

            while (match.Phase != MatchPhase.Finished)
            {
                var bot = match.ToMove == Side.White ? white : black;
                match.Apply(new SelectChip(bot.ChooseChip(match)));
                match.Apply(new RollDie(match.Rules.Die.Roll(dice)));

                if (match.Phase != MatchPhase.AwaitingMove)
                {
                    continue;
                }

                var move = bot.ChooseMove(match);
                match.Apply(new MakeMove(move.From, move.To));
            }

            var mediumSide = game % 2 == 0 ? Side.White : Side.Black;

            if (match.Result?.Winner == mediumSide)
            {
                mediumWins++;
            }
        }

        Assert.True(mediumWins >= games * 0.7, $"Medium won {mediumWins} of {games}.");
    }

    private static Match RookOnA1()
    {
        var match = new Match(Rules(Only(["a1"], ["b8"])));
        match.Apply(new SelectChip(At("a1")));
        match.Apply(new RollDie(PieceKind.Rook));
        return match;
    }

    private static Square RandomChip(Match match, IRandomSource random)
    {
        var squares = new System.Collections.Generic.List<Square>();
        match.Board.CollectSquares(match.ToMove, squares);
        return squares[random.Next(squares.Count)];
    }
}
