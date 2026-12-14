namespace DiceChess.Core;

/// <summary>
/// The sequence of rolls of one match. Seeded per match, so a replay needs only the seed and
/// the players' decisions: the n-th roll of the match is always the same face.
/// </summary>
public sealed class DiceStream(int seed, WeightedDie die)
{
    private readonly SeededRandom _random = new(seed);

    public int Seed { get; } = seed;

    public int Rolls { get; private set; }

    public PieceKind Next()
    {
        Rolls++;
        return die.Roll(_random);
    }
}
