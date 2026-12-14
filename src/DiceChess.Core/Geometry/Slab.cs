using System;
using System.Collections.Generic;
using System.Numerics;

namespace DiceChess.Core.Geometry;

/// <summary>
/// A rectangular slab whose edge follows a cross-section profile all the way round: a board
/// frame with a rounded or chamfered rim that catches highlights, where a plain box edge would
/// stay dark.
/// </summary>
public static class Slab
{
    /// <summary>Neighbouring profile segments bending less than this share a smoothed normal.</summary>
    private const float SmoothCosine = 0.82f; // cos(35 degrees)

    /// <param name="halfWidth">Half the outer size along X.</param>
    /// <param name="halfDepth">Half the outer size along Z.</param>
    /// <param name="profile">
    /// Points as (inset from the outer edge, height), from the bottom outer corner up and inward to
    /// the top. The first point is the bottom face's edge, the last the top face's.
    /// </param>
    public static MeshData Build(float halfWidth, float halfDepth, ReadOnlySpan<Vector2> profile)
    {
        if (profile.Length < 2)
        {
            throw new ArgumentException("A profile needs at least two points.", nameof(profile));
        }

        var segments = profile.Length - 1;
        var segmentNormals = new Vector2[segments];

        // 2D normal of each segment as (outward, up). Inset grows inward, so a segment's direction
        // in (outward, up) terms is (-dInset, dUp); turning that clockwise gives (dUp, dInset).
        for (var segment = 0; segment < segments; segment++)
        {
            var along = profile[segment + 1] - profile[segment];
            var normal = new Vector2(along.Y, along.X);
            segmentNormals[segment] = normal.LengthSquared() > 0 ? Vector2.Normalize(normal) : Vector2.UnitY;
        }

        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<int>();

        // The four sides: outward direction and the direction along the side.
        ReadOnlySpan<Vector3> outwards = [Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitZ];

        foreach (var outward in outwards)
        {
            var along = new Vector3(-outward.Z, 0f, outward.X);

            for (var segment = 0; segment < segments; segment++)
            {
                var lower = profile[segment];
                var upper = profile[segment + 1];
                var lowerNormal = Blend(segmentNormals, segment, atStart: true);
                var upperNormal = Blend(segmentNormals, segment, atStart: false);

                var a = Corner(outward, along, lower, halfWidth, halfDepth, -1f);
                var b = Corner(outward, along, lower, halfWidth, halfDepth, 1f);
                var c = Corner(outward, along, upper, halfWidth, halfDepth, -1f);
                var d = Corner(outward, along, upper, halfWidth, halfDepth, 1f);
                var nLower = outward * lowerNormal.X + Vector3.UnitY * lowerNormal.Y;
                var nUpper = outward * upperNormal.X + Vector3.UnitY * upperNormal.Y;

                Quad(positions, normals, indices, new SlabVertex(a, nLower), new SlabVertex(b, nLower), new SlabVertex(c, nUpper), new SlabVertex(d, nUpper));
            }
        }

        // Caps: the bottom face looks down, the top face up.
        Cap(positions, normals, indices, profile[0], halfWidth, halfDepth, -Vector3.UnitY);
        Cap(positions, normals, indices, profile[^1], halfWidth, halfDepth, Vector3.UnitY);

        return new MeshData([.. positions], [.. normals], [.. indices]);
    }

    /// <summary>One end of a side's edge at a profile point; corners are mitred at 45 degrees.</summary>
    private static Vector3 Corner(Vector3 outward, Vector3 along, Vector2 point, float halfWidth, float halfDepth, float end)
    {
        var inset = point.X;
        var outwardHalf = MathF.Abs(outward.X) > 0 ? halfWidth : halfDepth;
        var alongHalf = MathF.Abs(outward.X) > 0 ? halfDepth : halfWidth;
        return outward * (outwardHalf - inset) + along * (end * (alongHalf - inset)) + Vector3.UnitY * point.Y;
    }

    private static void Cap(List<Vector3> positions, List<Vector3> normals, List<int> indices, Vector2 point, float halfWidth, float halfDepth, Vector3 normal)
    {
        var x = halfWidth - point.X;
        var z = halfDepth - point.X;
        var y = point.Y;
        Quad(
            positions,
            normals,
            indices,
            new SlabVertex(new Vector3(-x, y, -z), normal),
            new SlabVertex(new Vector3(x, y, -z), normal),
            new SlabVertex(new Vector3(-x, y, z), normal),
            new SlabVertex(new Vector3(x, y, z), normal));
    }

    /// <summary>
    /// Adds quad a-b-c-d (a, b on one edge; c, d opposite) as two triangles, each wound so its
    /// front face (clockwise, Godot's convention) looks the way its shading normals point.
    /// </summary>
    private static void Quad(
        List<Vector3> positions,
        List<Vector3> normals,
        List<int> indices,
        SlabVertex a,
        SlabVertex b,
        SlabVertex c,
        SlabVertex d)
    {
        var first = positions.Count;

        foreach (var vertex in (ReadOnlySpan<SlabVertex>)[a, b, c, d])
        {
            positions.Add(vertex.Position);
            normals.Add(vertex.Normal);
        }

        Triangle(positions, normals, indices, first, first + 1, first + 2);
        Triangle(positions, normals, indices, first + 1, first + 3, first + 2);
    }

    private static void Triangle(List<Vector3> positions, List<Vector3> normals, List<int> indices, int i0, int i1, int i2)
    {
        var face = Vector3.Cross(positions[i2] - positions[i0], positions[i1] - positions[i0]);
        var shading = normals[i0] + normals[i1] + normals[i2];

        indices.Add(i0);

        if (Vector3.Dot(face, shading) >= 0f)
        {
            indices.Add(i1);
            indices.Add(i2);
        }
        else
        {
            indices.Add(i2);
            indices.Add(i1);
        }
    }

    private static Vector2 Blend(Vector2[] segmentNormals, int segment, bool atStart)
    {
        var own = segmentNormals[segment];
        var neighbour = atStart ? segment - 1 : segment + 1;

        if (neighbour < 0 || neighbour >= segmentNormals.Length)
        {
            return own;
        }

        var other = segmentNormals[neighbour];
        return Vector2.Dot(own, other) >= SmoothCosine ? Vector2.Normalize(own + other) : own;
    }

    private readonly record struct SlabVertex(Vector3 Position, Vector3 Normal);
}
