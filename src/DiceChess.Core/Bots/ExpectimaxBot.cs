using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DiceChess.Core.Bots;

/// <summary>
/// Expectimax over the real decisions of a turn: which chip to gamble on (a max or min node),
/// what the die gives it (a chance node over every face), and where to move (max or min).
/// A chip pinned against the far wall (50% pawn roll, no pawn move) is therefore avoided unless
/// the alternatives are worse.
/// </summary>
/// <remarks>
/// <para>
/// One <i>round</i> is the bot's turn plus the opponent's reply. Medium searches one round, every
/// chip, face and move, scored by chip count minus the risk the bot cannot dodge next turn (the
/// stuck probability of its safest chip).
/// </para>
/// <para>
/// Hard searches two rounds. Searched exactly that is about 10^10 positions, so only the root is
/// exact and the turns below it keep a beam: each side considers its <see cref="ChipBeam"/> most
/// promising chips (immediate captures, low stuck risk) and per face its <see cref="MoveBeam"/>
/// best-looking moves (captures first). At the root, Hard re-scores only the chips Medium ranks
/// highest and, per face, only the moves Medium ranks highest, so the deep search is spent where
/// it can change the decision. The root chips are searched in parallel.
/// </para>
/// </remarks>
public sealed class ExpectimaxBot : IBot
{
    private const double WinScore = 1000.0;


    /// <summary>Weight of the bot's unavoidable next-turn risk, in chips.</summary>
    private const double ForcedRiskWeight = 1.0;

    private const double TieTolerance = 1e-9;

    /// <summary>Chips considered per side in a beamed turn.</summary>
    private const int ChipBeam = 3;

    /// <summary>Moves considered per die face in a beamed turn.</summary>
    private const int MoveBeam = 2;

    /// <summary>Root chips re-scored by the deep search.</summary>
    private const int RootChipBeam = 4;

    /// <summary>Moves per face, ranked by Medium's exact score, that the deep search re-scores at the root.</summary>
    private const int RootMoveBeam = 3;

    private const int MaxLevels = 16;

    private readonly IRandomSource _random;
    private readonly int _rounds;

    // One scratch buffer per search level, so nested loops never clobber each other.
    private readonly List<Move>[] _moves = new List<Move>[MaxLevels];
    private readonly List<Square>[] _squares = new List<Square>[MaxLevels];
    private readonly List<Move> _riskMoves = [];
    private readonly List<Square> _riskSquares = [];

    /// <param name="random">Breaks ties between equally scored choices.</param>
    /// <param name="rounds">1 for Medium, 2 for Hard. Each round is a turn and its reply.</param>
    public ExpectimaxBot(IRandomSource random, int rounds = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rounds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rounds, 3);
        _random = random;
        _rounds = rounds;

        for (var level = 0; level < MaxLevels; level++)
        {
            _moves[level] = [];
            _squares[level] = [];
        }
    }

    public BotLevel Level => _rounds >= 2 ? BotLevel.Hard : BotLevel.Medium;

    public Square ChooseChip(Match match)
    {
        var board = match.Board.Clone();
        var me = match.ToMove;
        List<Square> candidates = [];
        board.CollectSquares(me, candidates);

        // Medium's exact one-round score first; for Medium that is the answer.
        var scored = new List<Scored<Square>>(candidates.Count);

        foreach (var square in candidates)
        {
            scored.Add(new Scored<Square>(square, ChipValue(board, match.Rules, square, me, me, round: 0, level: 0, beam: false, roundsOverride: 1)));
        }

        if (_rounds == 1 || scored.Count <= 1)
        {
            return PickBest(scored);
        }

        scored.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        var keep = Math.Min(RootChipBeam, scored.Count);
        var deepScores = new double[keep];
        var rules = match.Rules;

        // Each worker gets its own board and buffers; the search mutates both.
        Parallel.For(0, keep, index =>
        {
            var worker = new ExpectimaxBot(_random, _rounds);
            deepScores[index] = worker.ChipValue(board.Clone(), rules, scored[index].Item, me, me, round: 0, level: 0, beam: false, roundsOverride: _rounds);
        });

        var deep = new List<Scored<Square>>(keep);

        for (var index = 0; index < keep; index++)
        {
            deep.Add(new Scored<Square>(scored[index].Item, deepScores[index]));
        }

        return PickBest(deep);
    }

    public Move ChooseMove(Match match)
    {
        if (match.LegalMoves.Count == 0)
        {
            throw new InvalidOperationException("The match is not waiting for a move.");
        }

        var board = match.Board.Clone();
        var me = match.ToMove;
        var scored = new List<Scored<Move>>(match.LegalMoves.Count);

        foreach (var move in match.LegalMoves)
        {
            var captured = board.Shift(move.From, move.To);
            scored.Add(new Scored<Move>(move, AfterOwnMove(board, match.Rules, me, round: 0, level: 1, _rounds)));
            board.Unshift(move.From, move.To, captured);
        }

        return PickBest(scored);
    }

    /// <summary>
    /// Expected value, for <paramref name="me"/>, of <paramref name="mover"/> committing to the
    /// chip on <paramref name="square"/>: every face weighted by its chance, the mover playing
    /// its best move for each.
    /// </summary>
    private double ChipValue(Board board, RuleSet rules, Square square, Side mover, Side me, int round, int level, bool beam, int roundsOverride)
    {
        var maximise = mover == me;
        var moves = _moves[level];
        var expected = 0.0;
        var rollableWeight = 0;
        var stuckWeight = 0;

        foreach (var face in rules.Die.Faces)
        {
            if (face.Weight == 0)
            {
                continue;
            }

            rules.LegalMoves(board, square, face.Kind, moves);

            if (moves.Count == 0)
            {
                stuckWeight += face.Weight;
                continue;
            }

            var count = beam ? CapturesFirst(moves, MoveBeam)
                : roundsOverride > 1 && level == 0 ? BestByOneRound(board, rules, me, moves, RootMoveBeam, level + 1)
                : moves.Count;
            var best = maximise ? double.NegativeInfinity : double.PositiveInfinity;

            for (var index = 0; index < count; index++)
            {
                // Deeper levels use their own buffers, so moves[index] is still valid here.
                var move = moves[index];
                var captured = board.Shift(move.From, move.To);
                var value = Continue(board, rules, mover, me, round, level + 1, roundsOverride);
                board.Unshift(move.From, move.To, captured);
                best = maximise ? Math.Max(best, value) : Math.Min(best, value);
            }

            expected += face.Weight * best;
            rollableWeight += face.Weight;
        }

        if (stuckWeight == 0)
        {
            return expected / rules.Die.TotalWeight;
        }

        switch (rules.StuckRule)
        {
            case StuckChipRule.Reroll when rollableWeight > 0:
                return expected / rollableWeight;

            case StuckChipRule.ForfeitTurn:
                return (expected + stuckWeight * Continue(board, rules, mover, me, round, level + 1, roundsOverride)) / rules.Die.TotalWeight;

            case StuckChipRule.Destroy:
            default:
                var doomed = board.Remove(square);
                var afterDeath = Continue(board, rules, mover, me, round, level + 1, roundsOverride);
                board.Place(square, doomed);
                return (expected + stuckWeight * afterDeath) / rules.Die.TotalWeight;
        }
    }

    private double Continue(Board board, RuleSet rules, Side mover, Side me, int round, int level, int rounds) =>
        mover == me
            ? AfterOwnMove(board, rules, me, round, level, rounds)
            : AfterOpponentMove(board, rules, me, round, level, rounds);

    /// <summary><paramref name="me"/> has just finished its turn in <paramref name="round"/>.</summary>
    private double AfterOwnMove(Board board, RuleSet rules, Side me, int round, int level, int rounds)
    {
        if (Terminal(board, me) is { } decided)
        {
            return decided;
        }

        if (round == rounds - 1)
        {
            // Last round: the opponent's reply scored by chip count. Exact for Medium; beamed
            // when it sits below Hard's first round, where it is a leaf of a much larger tree.
            return OpponentBestReply(board, rules, me, level, beam: round > 0) - ForcedRiskWeight * SafestChipRisk(board, rules, me);
        }

        return Turn(board, rules, me.Opponent, me, round, level, rounds);
    }

    private double AfterOpponentMove(Board board, RuleSet rules, Side me, int round, int level, int rounds) =>
        Terminal(board, me) ?? Turn(board, rules, me, me, round + 1, level, rounds);

    /// <summary>A beamed turn: <paramref name="mover"/> picks the chip that is best for it.</summary>
    private double Turn(Board board, RuleSet rules, Side mover, Side me, int round, int level, int rounds)
    {
        var chips = _squares[level];
        BeamChips(board, rules, mover, chips, _moves[level]);
        var maximise = mover == me;
        var best = maximise ? double.NegativeInfinity : double.PositiveInfinity;

        foreach (var square in chips)
        {
            var value = ChipValue(board, rules, square, mover, me, round, level, beam: true, rounds);
            best = maximise ? Math.Max(best, value) : Math.Min(best, value);
        }

        return best;
    }

    /// <summary>
    /// The opponent picks the chip that minimises our expected chip count, then for each face the
    /// move that minimises it.
    /// </summary>
    private double OpponentBestReply(Board board, RuleSet rules, Side me, int level, bool beam)
    {
        var them = me.Opponent;
        var chips = _squares[level];
        var moves = _moves[level];

        if (beam)
        {
            BeamChips(board, rules, them, chips, moves);
        }
        else
        {
            board.CollectSquares(them, chips);
        }

        var worstForMe = double.PositiveInfinity;

        foreach (var square in chips)
        {
            var expected = 0.0;
            var rollableWeight = 0;
            var stuckWeight = 0;

            foreach (var face in rules.Die.Faces)
            {
                if (face.Weight == 0)
                {
                    continue;
                }

                rules.LegalMoves(board, square, face.Kind, moves);

                if (moves.Count == 0)
                {
                    stuckWeight += face.Weight;
                    continue;
                }

                var best = double.PositiveInfinity;

                foreach (var move in moves)
                {
                    var captured = board.Shift(move.From, move.To);
                    best = Math.Min(best, Material(board, me));
                    board.Unshift(move.From, move.To, captured);
                }

                expected += face.Weight * best;
                rollableWeight += face.Weight;
            }

            worstForMe = Math.Min(worstForMe, stuckWeight == 0
                ? expected / rules.Die.TotalWeight
                : ReplyWithStuckFaces(board, rules, me, square, expected, rollableWeight, stuckWeight));
        }

        return worstForMe;
    }

    /// <summary>Expected chip count when some faces leave the opponent's chip without a move.</summary>
    private static double ReplyWithStuckFaces(Board board, RuleSet rules, Side me, Square square, double expected, int rollableWeight, int stuckWeight)
    {
        switch (rules.StuckRule)
        {
            case StuckChipRule.Reroll when rollableWeight > 0:
                return expected / rollableWeight;

            case StuckChipRule.ForfeitTurn:
                return (expected + stuckWeight * Material(board, me)) / rules.Die.TotalWeight;

            case StuckChipRule.Destroy:
            default:
                var doomed = board.Remove(square);
                var afterDeath = Material(board, me);
                board.Place(square, doomed);
                return (expected + stuckWeight * afterDeath) / rules.Die.TotalWeight;
        }
    }

    /// <summary>
    /// Fills <paramref name="into"/> with the <see cref="ChipBeam"/> chips of
    /// <paramref name="side"/> that look best by a one-ply heuristic: chance of a capture this
    /// turn minus chance of being stuck.
    /// </summary>
    private static void BeamChips(Board board, RuleSet rules, Side side, List<Square> into, List<Move> scratch)
    {
        board.CollectSquares(side, into);

        if (into.Count <= ChipBeam)
        {
            return;
        }

        Span<double> scores = stackalloc double[into.Count];

        for (var index = 0; index < into.Count; index++)
        {
            var score = 0.0;

            foreach (var face in rules.Die.Faces)
            {
                rules.LegalMoves(board, into[index], face.Kind, scratch);

                if (scratch.Count == 0)
                {
                    score -= face.Weight;
                }
                else if (scratch.Exists(static move => move.IsCapture))
                {
                    score += face.Weight;
                }
            }

            scores[index] = score;
        }

        // Partial selection sort: only the first ChipBeam places matter.
        for (var place = 0; place < ChipBeam; place++)
        {
            var best = place;

            for (var index = place + 1; index < into.Count; index++)
            {
                if (scores[index] > scores[best])
                {
                    best = index;
                }
            }

            (scores[place], scores[best]) = (scores[best], scores[place]);
            (into[place], into[best]) = (into[best], into[place]);
        }

        into.RemoveRange(ChipBeam, into.Count - ChipBeam);
    }

    /// <summary>
    /// Orders <paramref name="moves"/> by Medium's exact one-round score, best first, and returns
    /// how many of them the deep search should take.
    /// </summary>
    private int BestByOneRound(Board board, RuleSet rules, Side me, List<Move> moves, int limit, int level)
    {
        if (moves.Count <= limit)
        {
            return moves.Count;
        }

        var scores = moves.Count <= 64 ? stackalloc double[moves.Count] : new double[moves.Count];

        for (var index = 0; index < moves.Count; index++)
        {
            var move = moves[index];
            var captured = board.Shift(move.From, move.To);
            scores[index] = AfterOwnMove(board, rules, me, round: 0, level, rounds: 1);
            board.Unshift(move.From, move.To, captured);
        }

        for (var place = 0; place < limit; place++)
        {
            var best = place;

            for (var index = place + 1; index < moves.Count; index++)
            {
                if (scores[index] > scores[best])
                {
                    best = index;
                }
            }

            (scores[place], scores[best]) = (scores[best], scores[place]);
            (moves[place], moves[best]) = (moves[best], moves[place]);
        }

        return limit;
    }

    /// <summary>Moves captures to the front and returns how many moves to search.</summary>
    private static int CapturesFirst(List<Move> moves, int limit)
    {
        var front = 0;

        for (var index = 0; index < moves.Count && front < limit; index++)
        {
            if (!moves[index].IsCapture)
            {
                continue;
            }

            (moves[front], moves[index]) = (moves[index], moves[front]);
            front++;
        }

        return Math.Min(limit, moves.Count);
    }

    /// <summary>
    /// Stuck probability of our safest chip. The bot picks freely next turn, so only the risk it
    /// cannot dodge counts; it reaches 0.5 once every chip sits on the far rank.
    /// </summary>
    private double SafestChipRisk(Board board, RuleSet rules, Side me)
    {
        if (rules.StuckRule != StuckChipRule.Destroy)
        {
            return 0.0;
        }

        board.CollectSquares(me, _riskSquares);
        var safest = 1.0;

        foreach (var square in _riskSquares)
        {
            safest = Math.Min(safest, rules.StuckProbability(board, square, _riskMoves));

            if (safest == 0.0)
            {
                break;
            }
        }

        return safest;
    }

    private static double Material(Board board, Side me) =>
        Terminal(board, me) ?? board.Count(me) - board.Count(me.Opponent);

    private static double? Terminal(Board board, Side me) =>
        board.Count(me.Opponent) == 0 ? WinScore
        : board.Count(me) == 0 ? -WinScore
        : null;

    private T PickBest<T>(List<Scored<T>> scored)
    {
        var best = double.NegativeInfinity;

        foreach (var (_, score) in scored)
        {
            best = Math.Max(best, score);
        }

        var ties = new List<T>(scored.Count);

        foreach (var (item, score) in scored)
        {
            if (score >= best - TieTolerance)
            {
                ties.Add(item);
            }
        }

        // Equal scores are common in the opening; picking among them at random keeps the bot
        // from replaying the same game every time.
        return ties[_random.Next(ties.Count)];
    }

    /// <summary>A candidate decision and its expected value.</summary>
    private readonly record struct Scored<T>(T Item, double Score);
}
