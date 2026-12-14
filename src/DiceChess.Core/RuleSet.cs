using System;
using System.Collections.Generic;
using DiceChess.Core.Movement;

namespace DiceChess.Core;

/// <summary>What happens when the rolled class has no legal move from the selected chip.</summary>
public enum StuckChipRule
{
    /// <summary>The chip is destroyed and the turn ends. Classic rule.</summary>
    Destroy = 0,

    /// <summary>The chip survives but the turn is lost.</summary>
    ForfeitTurn = 1,

    /// <summary>Roll again for the same chip; destroyed only if no class could ever move it.</summary>
    Reroll = 2
}

/// <summary>
/// Everything that makes one play style different from another. The match engine and the bot
/// read rules only from here, so a variant is a new <see cref="RuleSet"/>, not a code fork.
/// </summary>
public sealed class RuleSet
{
    private readonly IMovementRule[] _movement;

    public RuleSet(IReadOnlyDictionary<PieceKind, IMovementRule> movement)
    {
        _movement = new IMovementRule[PieceKinds.Count];

        foreach (var kind in PieceKinds.All)
        {
            _movement[(int)kind] = movement.TryGetValue(kind, out var rule)
                ? rule
                : throw new ArgumentException($"No movement rule for {kind}.", nameof(movement));
        }
    }

    public string Name { get; init; } = "Custom";

    public WeightedDie Die { get; init; } = WeightedDie.StandardArmy;

    public StuckChipRule StuckRule { get; init; } = StuckChipRule.Destroy;

    /// <summary>
    /// Consecutive plies without a capture or a destroyed chip after which the match is drawn.
    /// 100 plies is 50 turns per side, as in chess. Zero switches the rule off.
    /// </summary>
    public int QuietPlyLimit { get; init; } = 100;

    public Func<Board> StartingLayout { get; init; } = Board.StandardLayout;

    /// <summary>Orthodox movement for every class; the starting point for most variants.</summary>
    public static IReadOnlyDictionary<PieceKind, IMovementRule> StandardMovementTable { get; } =
        new Dictionary<PieceKind, IMovementRule>
        {
            [PieceKind.Pawn] = StandardMovement.Pawn,
            [PieceKind.Knight] = StandardMovement.Knight,
            [PieceKind.Bishop] = StandardMovement.Bishop,
            [PieceKind.Rook] = StandardMovement.Rook,
            [PieceKind.Queen] = StandardMovement.Queen,
            [PieceKind.King] = StandardMovement.King
        };

    /// <summary>
    /// The rules as agreed: 16-face army die, orthodox movement, stuck chips are destroyed, draw
    /// after 50 quiet turns each.
    /// </summary>
    public static RuleSet Classic { get; } = new(StandardMovementTable) { Name = "Classic" };

    /// <summary>Classic, except a chip without a move survives and the turn is lost.</summary>
    public static RuleSet Forfeit { get; } = new(StandardMovementTable) { Name = "Forfeit", StuckRule = StuckChipRule.ForfeitTurn };

    /// <summary>Classic, except a chip without a move rolls again (destroyed only if no class could move it).</summary>
    public static RuleSet Reroll { get; } = new(StandardMovementTable) { Name = "Reroll", StuckRule = StuckChipRule.Reroll };

    /// <summary>The rule sets players can pick; names are what replays and LAN hosts send.</summary>
    public static IReadOnlyList<RuleSet> Presets { get; } = [Classic, Forfeit, Reroll];

    /// <summary>The preset for a stuck-chip rule.</summary>
    public static RuleSet For(StuckChipRule rule) => rule switch
    {
        StuckChipRule.ForfeitTurn => Forfeit,
        StuckChipRule.Reroll => Reroll,
        _ => Classic
    };

    /// <summary>The preset called <paramref name="name"/>, or null when there is none.</summary>
    public static RuleSet? Named(string name)
    {
        foreach (var preset in Presets)
        {
            if (string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        return null;
    }

    public IMovementRule MovementFor(PieceKind kind) => _movement[(int)kind];

    /// <summary>Legal moves for the chip on <paramref name="from"/> moving as <paramref name="kind"/>.</summary>
    public void LegalMoves(Board board, Square from, PieceKind kind, List<Move> into)
    {
        into.Clear();

        if (board[from] is { } chip)
        {
            _movement[(int)kind].Generate(board, from, chip.Side, into);
        }
    }

    /// <summary>
    /// Probability that the chip on <paramref name="from"/> has no move for a fresh roll. This is
    /// the chance that selecting it ends in a stuck chip.
    /// </summary>
    public double StuckProbability(Board board, Square from, List<Move> scratch)
    {
        var stuckWeight = 0;

        foreach (var face in Die.Faces)
        {
            LegalMoves(board, from, face.Kind, scratch);

            if (scratch.Count == 0)
            {
                stuckWeight += face.Weight;
            }
        }

        return (double)stuckWeight / Die.TotalWeight;
    }
}
