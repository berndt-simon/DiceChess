using System.Collections.Generic;
using DiceChess.Core.Bots;
using Xunit;
using static DiceChess.Core.Tests.Layouts;

namespace DiceChess.Core.Tests;

public sealed class ReplayTests
{
    private const string Version = "1.2.3";

    [Fact]
    public void Dice_stream_is_the_same_for_the_same_seed()
    {
        var first = new DiceStream(42, WeightedDie.StandardArmy);
        var second = new DiceStream(42, WeightedDie.StandardArmy);

        for (var roll = 0; roll < 200; roll++)
        {
            Assert.Equal(first.Next(), second.Next());
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2024)]
    [InlineData(-77)]
    public void A_recorded_bot_game_replays_to_the_same_end_state(int seed)
    {
        var match = new Match(RuleSet.Classic);
        var dice = new DiceStream(seed, match.Rules.Die);
        var bot = Bot.Create(BotLevel.Easy, new SeededRandom(seed));
        var replay = new Replay(Version, match.Rules.Name, seed, "Bot", "Bot");

        while (match.Phase != MatchPhase.Finished)
        {
            Play(match, replay, new SelectChip(bot.ChooseChip(match)));
            Play(match, replay, new RollDie(dice.Next()));

            if (match.Phase != MatchPhase.AwaitingMove)
            {
                continue;
            }

            var move = bot.ChooseMove(match);
            Play(match, replay, new MakeMove(move.From, move.To));
        }

        replay.Result = match.Result;
        var parsed = Replay.Parse(replay.Write());
        var replayed = parsed.Play(RuleSet.Classic);

        Assert.Equal(match.Result, replayed.Result);
        Assert.Equal(match.Ply, replayed.Ply);
        Assert.Equal(Snapshot(match.Board), Snapshot(replayed.Board));
        parsed.Result = replayed.Result;
        Assert.Equal(replay.Write(), parsed.Write());
    }

    [Fact]
    public void Header_and_decisions_are_plain_text()
    {
        var replay = new Replay(Version, "Classic", 7, "Player", "Bot");
        replay.Record(new SelectChip(At("e2")));
        replay.Record(new RollDie(PieceKind.Pawn));
        replay.Record(new MakeMove(At("e2"), At("e4")));

        Assert.Equal(
            "dicechess-replay 2\nversion 1.2.3\nrules Classic\nseed 7\nwhite Player\nblack Bot\nselect e2\nroll\nmove e2 e4\n",
            replay.Write());
    }

    [Fact]
    public void Garbage_is_rejected()
    {
        Assert.Throws<System.FormatException>(() => Replay.Parse("hello"));
        Assert.Throws<System.FormatException>(() =>
            Replay.Parse("dicechess-replay 2\nversion 1.2.3\nrules Classic\nseed 1\nwhite a\nblack b\nselect z9\n"));
    }

    [Theory]
    [InlineData("1.2.2")]
    [InlineData("1.2.4-preview.0.3")]
    public void Another_game_version_with_an_understood_revision_is_played(string recorded)
    {
        var text = new Replay(recorded, "Classic", 7, "Player", "Bot").Write();

        var parsed = Replay.Parse(text);

        Assert.Equal(recorded, parsed.GameVersion);
    }

    [Fact]
    public void Revision_one_files_without_a_version_line_still_play()
    {
        var parsed = Replay.Parse("dicechess-replay 1\nrules Classic\nseed 7\nwhite a\nblack b\nselect e2\nroll\n");

        Assert.Null(parsed.GameVersion);
        Assert.Equal(2, parsed.Decisions.Count);
        Assert.Equal(MatchPhase.AwaitingMove, parsed.Play(RuleSet.Classic).Phase);
    }

    [Fact]
    public void A_newer_revision_is_refused_before_its_body_is_read()
    {
        var newer = Assert.Throws<UnsupportedReplayException>(() =>
            Replay.Parse($"dicechess-replay {Replay.Revision + 1}\nversion 9.0.0\nsomething this build cannot read yet\n"));

        Assert.True(newer.IsNewer);
        Assert.Equal("9.0.0", newer.RecordedVersion);
        Assert.Contains("9.0.0", newer.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void A_revision_below_the_oldest_readable_is_refused()
    {
        var older = Assert.Throws<UnsupportedReplayException>(() =>
            Replay.Parse($"dicechess-replay {Replay.OldestReadable - 1}\nrules Classic\nseed 7\nwhite a\nblack b\n"));

        Assert.False(older.IsNewer);
        Assert.Null(older.RecordedVersion);
    }

    [Fact]
    public void Match_refuses_a_roll_request_without_an_authority()
    {
        var match = new Match(RuleSet.Classic);
        match.Apply(new SelectChip(At("e2")));

        Assert.False(match.Apply(new RollRequested()).Accepted);
    }

    private static void Play(Match match, Replay replay, GameCommand command)
    {
        Assert.True(match.Apply(command).Accepted);
        replay.Record(command);
    }

    private static List<string> Snapshot(Board board)
    {
        var cells = new List<string>();

        foreach (var (square, chip) in board.Chips())
        {
            cells.Add($"{square}:{chip.Id}");
        }

        return cells;
    }
}
