using System.Collections.Generic;

namespace DiceChess.Core;

public enum MatchPhase
{
    /// <summary>The side to move must pick one of its chips.</summary>
    AwaitingSelection = 0,

    /// <summary>A chip is picked; the side may still pick another, or roll.</summary>
    AwaitingRoll = 1,

    /// <summary>The die has given the chip a class and it has at least one legal move.</summary>
    AwaitingMove = 2,

    Finished = 3
}

/// <summary>
/// The authoritative state of one game. Pure: no randomness, no clock. Every change goes through
/// <see cref="Apply"/>, which is what makes local, bot and network play behave identically.
/// </summary>
public sealed class Match(RuleSet rules)
{
    private readonly List<Move> _legalMoves = [];
    private readonly List<Move> _scratch = [];

    public RuleSet Rules { get; } = rules;

    /// <summary>The live board. Read it; change it only through <see cref="Apply"/>.</summary>
    public Board Board { get; } = rules.StartingLayout();

    public Side ToMove { get; private set; } = Side.White;

    public MatchPhase Phase { get; private set; } = MatchPhase.AwaitingSelection;

    public Square? Selected { get; private set; }

    public PieceKind? Rolled { get; private set; }

    public IReadOnlyList<Move> LegalMoves => _legalMoves;

    /// <summary>Half-moves completed so far.</summary>
    public int Ply { get; private set; }

    public int QuietPlies { get; private set; }

    public MatchResult? Result { get; private set; }

    public CommandResult Apply(GameCommand command)
    {
        if (Phase == MatchPhase.Finished)
        {
            return CommandResult.Reject("The match is over.");
        }

        return command switch
        {
            SelectChip select => Select(select.Square),
            RollDie roll => Roll(roll.Face),
            MakeMove move => Move(move.From, move.To),
            _ => CommandResult.Reject($"Unknown command {command}.")
        };
    }

    private CommandResult Select(Square square)
    {
        if (Phase is not (MatchPhase.AwaitingSelection or MatchPhase.AwaitingRoll))
        {
            return CommandResult.Reject("The die has been rolled; the chip is committed.");
        }

        if (!square.IsOnBoard || Board[square] is not { } chip || chip.Side != ToMove)
        {
            return CommandResult.Reject($"There is no {ToMove} chip on {square}.");
        }

        Selected = square;
        Phase = MatchPhase.AwaitingRoll;
        return CommandResult.Accept([new ChipSelected(ToMove, square)]);
    }

    private CommandResult Roll(PieceKind face)
    {
        if (Phase != MatchPhase.AwaitingRoll || Selected is not { } square)
        {
            return CommandResult.Reject("Select a chip before rolling.");
        }

        if (Rules.Die.WeightOf(face) == 0)
        {
            return CommandResult.Reject($"The die has no {face} face.");
        }

        Rules.LegalMoves(Board, square, face, _legalMoves);
        var events = new List<GameEvent>(4) { new DieRolled(ToMove, square, face, _legalMoves.Count) };

        if (_legalMoves.Count > 0)
        {
            Rolled = face;
            Phase = MatchPhase.AwaitingMove;
            return CommandResult.Accept(events);
        }

        switch (Rules.StuckRule)
        {
            case StuckChipRule.ForfeitTurn:
                events.Add(new TurnForfeited(ToMove, square, face));
                EndTurn(eventful: false, events);
                break;

            case StuckChipRule.Reroll when Rules.StuckProbability(Board, square, _scratch) < 1.0:
                events.Add(new RerollRequired(ToMove, square, face));
                break;

            case StuckChipRule.Destroy:
            default:
                var doomed = Board.Remove(square);
                events.Add(new ChipDestroyed(doomed, square, face));
                EndTurn(eventful: true, events);
                break;
        }

        return CommandResult.Accept(events);
    }

    private CommandResult Move(Square from, Square to)
    {
        if (Phase != MatchPhase.AwaitingMove || Rolled is not { } kind)
        {
            return CommandResult.Reject("Roll the die before moving.");
        }

        Move? chosen = null;

        foreach (var candidate in _legalMoves)
        {
            if (candidate.From != from || candidate.To != to)
            {
                continue;
            }

            chosen = candidate;
            break;
        }

        if (chosen is null)
        {
            return CommandResult.Reject($"{from} to {to} is not a legal {kind} move.");
        }

        var mover = Board[from] ?? throw new System.InvalidOperationException($"Legal move from empty {from}.");
        var captured = Board.Shift(from, to);
        var events = new List<GameEvent>(4) { new ChipMoved(mover, from, to, kind) };

        if (captured is { } victim)
        {
            events.Add(new ChipCaptured(victim, to, mover));
        }

        EndTurn(eventful: captured is not null, events);
        return CommandResult.Accept(events);
    }

    private void EndTurn(bool eventful, List<GameEvent> events)
    {
        Ply++;
        QuietPlies = eventful ? 0 : QuietPlies + 1;
        Selected = null;
        Rolled = null;
        _legalMoves.Clear();

        var opponent = ToMove.Opponent;

        if (Board.Count(opponent) == 0)
        {
            Finish(new MatchResult(ToMove, MatchEndReason.Annihilation), events);
        }
        else if (Board.Count(ToMove) == 0)
        {
            Finish(new MatchResult(opponent, MatchEndReason.Annihilation), events);
        }
        else if (Rules.QuietPlyLimit > 0 && QuietPlies >= Rules.QuietPlyLimit)
        {
            Finish(new MatchResult(null, MatchEndReason.QuietLimit), events);
        }
        else
        {
            ToMove = opponent;
            Phase = MatchPhase.AwaitingSelection;
            events.Add(new TurnStarted(ToMove, Ply));
        }
    }

    private void Finish(MatchResult result, List<GameEvent> events)
    {
        Result = result;
        Phase = MatchPhase.Finished;
        events.Add(new MatchEnded(result));
    }
}
