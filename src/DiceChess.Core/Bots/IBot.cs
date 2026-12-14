using System;

namespace DiceChess.Core.Bots;

/// <summary>The two decisions a bot takes; rolling is the authority's job.</summary>
public interface IBot
{
    BotLevel Level { get; }

    Square ChooseChip(Match match);

    Move ChooseMove(Match match);
}

public enum BotLevel
{
    /// <summary>Random chip, random legal move.</summary>
    Easy = 0,

    /// <summary>Its own turn plus the opponent's expected best reply, searched exactly.</summary>
    Medium = 1,

    /// <summary>Twice as far: own turn, reply, own turn, reply. Deeper turns use a beam.</summary>
    Hard = 2
}

public static class Bot
{
    public static IBot Create(BotLevel level, IRandomSource random) => level switch
    {
        BotLevel.Easy => new RandomBot(random),
        BotLevel.Medium => new ExpectimaxBot(random, rounds: 1),
        BotLevel.Hard => new ExpectimaxBot(random, rounds: 2),
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, null)
    };
}
