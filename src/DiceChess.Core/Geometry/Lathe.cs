using System;
using System.Collections.Generic;
using System.Numerics;

namespace DiceChess.Core.Geometry;

/// <summary>Builds turned solids (chess pieces, chips) by revolving a profile around +Y.</summary>
public static class Lathe
{
    /// <summary>
    /// Profile corners sharper than this get split normals; gentler bends are smoothed so curved
    /// parts (a pawn's head) do not show facet rings.
    /// </summary>
    private const float SmoothCosine = 0.82f; // cos(35 degrees)

    /// <param name="profile">
    /// Points as (radius, height), running from the axis at the bottom, outward and up, back to
    /// the axis at the top. Walking it in that order keeps the outside facing out.
    /// </param>
    /// <param name="segments">Subdivisions around the axis.</param>
    public static MeshData Revolve(ReadOnlySpan<Vector2> profile, int segments)
    {
        if (profile.Length < 2)
        {
            throw new ArgumentException("A profile needs at least two points.", nameof(profile));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(segments, 3);

        var edges = profile.Length - 1;
        var edgeNormals = new Vector2[edges];

        for (var edge = 0; edge < edges; edge++)
        {
            var tangent = profile[edge + 1] - profile[edge];

            // Walking up the outside of the profile, outward is the tangent turned clockwise.
            Vector2 outward = new(tangent.Y, -tangent.X);
            edgeNormals[edge] = outward.LengthSquared() > 0 ? Vector2.Normalize(outward) : Vector2.UnitY;
        }

        var ring = segments + 1; // seam vertex duplicated so each ring is a simple strip
        var positions = new List<Vector3>(edges * 2 * ring);
        var normals = new List<Vector3>(edges * 2 * ring);
        var indices = new List<int>(edges * segments * 6);

        for (var edge = 0; edge < edges; edge++)
        {
            var startNormal = BlendedNormal(edgeNormals, edge, atStart: true);
            var endNormal = BlendedNormal(edgeNormals, edge, atStart: false);
            var startRing = positions.Count;

            AddRing(positions, normals, profile[edge], startNormal, segments);
            AddRing(positions, normals, profile[edge + 1], endNormal, segments);

            for (var step = 0; step < segments; step++)
            {
                var a = startRing + step;          // lower, this angle
                var b = startRing + ring + step;   // upper, this angle
                var c = a + 1;                     // lower, next angle
                var d = b + 1;                     // upper, next angle

                // Seen from outside, a -> c -> b runs clockwise: Godot's front face.
                indices.Add(a);
                indices.Add(c);
                indices.Add(b);

                indices.Add(b);
                indices.Add(c);
                indices.Add(d);
            }
        }

        return new MeshData([.. positions], [.. normals], [.. indices]);
    }

    private static Vector2 BlendedNormal(Vector2[] edgeNormals, int edge, bool atStart)
    {
        var own = edgeNormals[edge];
        var neighbour = atStart ? edge - 1 : edge + 1;

        if (neighbour < 0 || neighbour >= edgeNormals.Length)
        {
            return own;
        }

        var other = edgeNormals[neighbour];
        return Vector2.Dot(own, other) >= SmoothCosine ? Vector2.Normalize(own + other) : own;
    }

    private static void AddRing(List<Vector3> positions, List<Vector3> normals, Vector2 point, Vector2 normal, int segments)
    {
        for (var step = 0; step <= segments; step++)
        {
            var angle = MathF.Tau * step / segments;
            var (sin, cos) = MathF.SinCos(angle);
            positions.Add(new Vector3(point.X * cos, point.Y, point.X * sin));
            normals.Add(Vector3.Normalize(new Vector3(normal.X * cos, normal.Y, normal.X * sin)));
        }
    }
}
