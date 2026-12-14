using System;
using DiceChess.Core;

namespace DiceChess.Net;

/// <summary>A command as it crosses the wire: what kind, and two integer arguments.</summary>
public readonly record struct WireCommand(int Kind, int A, int B);

/// <summary>Commands on the wire as three integers, which Godot RPCs carry without any marshalling.</summary>
public static class CommandCodec
{
    private const int Select = 0;
    private const int Roll = 1;
    private const int Move = 2;
    private const int RollRequest = 3;

    public static WireCommand Encode(GameCommand command) => command switch
    {
        SelectChip select => new WireCommand(Select, select.Square.Index, 0),
        RollDie roll => new WireCommand(Roll, (int)roll.Face, 0),
        MakeMove move => new WireCommand(Move, move.From.Index, move.To.Index),
        RollRequested => new WireCommand(RollRequest, 0, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Command cannot be sent.")
    };

    /// <summary>Null for anything malformed: the peer is not trusted to send valid data.</summary>
    public static GameCommand? Decode(int kind, int a, int b) => kind switch
    {
        Select when IsSquare(a) => new SelectChip(Square.FromIndex(a)),
        Roll when a is >= 0 and < PieceKinds.Count => new RollDie((PieceKind)a),
        Move when IsSquare(a) && IsSquare(b) => new MakeMove(Square.FromIndex(a), Square.FromIndex(b)),
        RollRequest => new RollRequested(),
        _ => null
    };

    private static bool IsSquare(int index) => index is >= 0 and < Square.Count;
}
