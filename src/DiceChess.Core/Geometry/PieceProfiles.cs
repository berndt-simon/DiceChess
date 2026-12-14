using System;
using System.Collections.Generic;
using System.Numerics;

namespace DiceChess.Core.Geometry;

/// <summary>
/// Lathe profiles for the chip and the six chess classes, in units where a queen is about one
/// tall and a chip is one square wide (radius 0.36 leaves a gap between neighbours).
/// Parts a lathe cannot make (rook merlons, the knight's head, the king's cross) are added by
/// the view from boxes.
/// </summary>
public static class PieceProfiles
{
    // Both faces carry the bevel and the groove ring: a chip tossed in a table flip shows its
    // underside.
    public static Vector2[] Chip { get; } =
    [
        new(0.00f, 0.000f),
        new(0.25f, 0.000f),
        new(0.27f, 0.015f),
        new(0.29f, 0.000f),
        new(0.34f, 0.000f),
        new(0.36f, 0.020f),
        new(0.36f, 0.120f),
        new(0.34f, 0.140f),
        new(0.29f, 0.140f),
        new(0.27f, 0.125f),
        new(0.25f, 0.140f),
        new(0.00f, 0.140f)
    ];

    public static Vector2[] Pawn { get; } = Build(
        Base(),
        [new Vector2(0.13f, 0.24f), new Vector2(0.10f, 0.40f), new Vector2(0.17f, 0.43f), new Vector2(0.17f, 0.47f), new Vector2(0.10f, 0.49f)],
        Arc(centerHeight: 0.61f, radius: 0.13f, fromDegrees: 40f, toDegrees: 180f, steps: 10));

    public static Vector2[] Knight { get; } = Build(
        Base(),
        [new Vector2(0.18f, 0.24f), new Vector2(0.00f, 0.24f)]);

    public static Vector2[] Bishop { get; } = Build(
        Base(),
        [new Vector2(0.13f, 0.24f), new Vector2(0.10f, 0.50f), new Vector2(0.18f, 0.53f), new Vector2(0.18f, 0.57f), new Vector2(0.10f, 0.59f)],
        Ellipse(centerHeight: 0.75f, radiusX: 0.14f, radiusY: 0.19f, fromDegrees: 35f, toDegrees: 172f, steps: 10),
        Arc(centerHeight: 0.98f, radius: 0.045f, fromDegrees: 30f, toDegrees: 180f, steps: 6));

    public static Vector2[] Rook { get; } = Build(
        Base(),
        [
            new Vector2(0.18f, 0.24f), new Vector2(0.17f, 0.62f), new Vector2(0.22f, 0.66f), new Vector2(0.22f, 0.76f),
            new Vector2(0.15f, 0.76f), new Vector2(0.15f, 0.71f), new Vector2(0.00f, 0.71f)
        ]);

    public static Vector2[] Queen { get; } = Build(
        Base(),
        [
            new Vector2(0.14f, 0.24f), new Vector2(0.09f, 0.60f), new Vector2(0.19f, 0.64f), new Vector2(0.19f, 0.68f),
            new Vector2(0.10f, 0.70f), new Vector2(0.21f, 0.90f), new Vector2(0.19f, 0.92f), new Vector2(0.08f, 0.88f)
        ],
        Arc(centerHeight: 0.95f, radius: 0.07f, fromDegrees: 50f, toDegrees: 180f, steps: 8));

    public static Vector2[] King { get; } = Build(
        Base(),
        [
            new Vector2(0.14f, 0.24f), new Vector2(0.10f, 0.64f), new Vector2(0.20f, 0.68f), new Vector2(0.20f, 0.72f),
            new Vector2(0.11f, 0.74f), new Vector2(0.20f, 0.92f), new Vector2(0.18f, 0.94f), new Vector2(0.00f, 0.95f)
        ]);

    public static Vector2[] For(PieceKind kind) => kind switch
    {
        PieceKind.Pawn => Pawn,
        PieceKind.Knight => Knight,
        PieceKind.Bishop => Bishop,
        PieceKind.Rook => Rook,
        PieceKind.Queen => Queen,
        PieceKind.King => King,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    /// <summary>The shared weighted foot every chess piece stands on.</summary>
    private static Vector2[] Base() =>
    [
        new(0.00f, 0.00f),
        new(0.30f, 0.00f),
        new(0.31f, 0.03f),
        new(0.30f, 0.07f),
        new(0.26f, 0.09f),
        new(0.25f, 0.13f),
        new(0.19f, 0.16f)
    ];

    /// <summary>Profile of a sphere's outline, angle measured from straight down.</summary>
    private static Vector2[] Arc(float centerHeight, float radius, float fromDegrees, float toDegrees, int steps) =>
        Ellipse(centerHeight, radius, radius, fromDegrees, toDegrees, steps);

    private static Vector2[] Ellipse(float centerHeight, float radiusX, float radiusY, float fromDegrees, float toDegrees, int steps)
    {
        var points = new Vector2[steps + 1];

        for (var step = 0; step <= steps; step++)
        {
            var degrees = fromDegrees + (toDegrees - fromDegrees) * step / steps;
            var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180f);

            // At 180 degrees sin is a rounding error away from zero; pin the top to the axis.
            var radius = step == steps && toDegrees >= 180f ? 0f : radiusX * sin;
            points[step] = new Vector2(radius, centerHeight - radiusY * cos);
        }

        return points;
    }

    private static Vector2[] Build(params ReadOnlySpan<Vector2[]> parts)
    {
        var points = new List<Vector2>();

        foreach (var part in parts)
        {
            points.AddRange(part);
        }

        return [.. points];
    }
}
