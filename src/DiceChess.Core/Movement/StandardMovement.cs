namespace DiceChess.Core.Movement;

/// <summary>Orthodox chess movement for each class.</summary>
public static class StandardMovement
{
    public static IMovementRule Pawn { get; } = new PawnMovement();

    public static IMovementRule Knight { get; } =
        new LeapingMovement(new Step(1, 2), new Step(2, 1), new Step(2, -1), new Step(1, -2), new Step(-1, -2), new Step(-2, -1), new Step(-2, 1), new Step(-1, 2));

    public static IMovementRule Bishop { get; } = new SlidingMovement(new Step(1, 1), new Step(1, -1), new Step(-1, -1), new Step(-1, 1));

    public static IMovementRule Rook { get; } = new SlidingMovement(new Step(1, 0), new Step(0, -1), new Step(-1, 0), new Step(0, 1));

    public static IMovementRule Queen { get; } =
        new SlidingMovement(new Step(1, 0), new Step(0, -1), new Step(-1, 0), new Step(0, 1), new Step(1, 1), new Step(1, -1), new Step(-1, -1), new Step(-1, 1));

    public static IMovementRule King { get; } =
        new LeapingMovement(new Step(1, 0), new Step(0, -1), new Step(-1, 0), new Step(0, 1), new Step(1, 1), new Step(1, -1), new Step(-1, -1), new Step(-1, 1));
}
