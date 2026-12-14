using System;
using System.Linq;
using System.Numerics;
using DiceChess.Core.Geometry;
using Xunit;

namespace DiceChess.Core.Tests;

public sealed class SlabTests
{
    // A frame like the game's: straight wall, rounded rim, flat top.
    private static readonly Vector2[] Profile =
    [
        new(0f, -0.35f), new(0f, -0.07f), new(0.008f, -0.04f), new(0.03f, -0.018f), new(0.06f, -0.01f), new(0.5f, -0.01f)
    ];

    [Fact]
    public void Every_triangle_faces_the_way_its_normals_point()
    {
        var mesh = Slab.Build(4.5f, 4.5f, Profile);

        for (var i = 0; i < mesh.Indices.Length; i += 3)
        {
            var v0 = mesh.Positions[mesh.Indices[i]];
            var v1 = mesh.Positions[mesh.Indices[i + 1]];
            var v2 = mesh.Positions[mesh.Indices[i + 2]];
            var face = Vector3.Cross(v2 - v0, v1 - v0);
            var shading = mesh.Normals[mesh.Indices[i]] + mesh.Normals[mesh.Indices[i + 1]] + mesh.Normals[mesh.Indices[i + 2]];
            Assert.True(Vector3.Dot(face, shading) > 0f, $"Triangle {i / 3} is inside out.");
        }
    }

    [Fact]
    public void Side_normals_point_away_from_the_middle_and_never_down()
    {
        var mesh = Slab.Build(4.5f, 3f, Profile);

        for (var i = 0; i < mesh.Positions.Length; i++)
        {
            var normal = mesh.Normals[i];
            var position = mesh.Positions[i];

            if (MathF.Abs(normal.Y) > 0.999f)
            {
                continue; // caps
            }

            Assert.True(normal.X * position.X + normal.Z * position.Z > 0f, $"Vertex {i} faces inward.");
            Assert.True(normal.Y >= -1e-6f, $"Vertex {i} on the rim faces down.");
        }
    }

    [Fact]
    public void Top_is_inset_and_faces_up_bottom_is_full_size_and_faces_down()
    {
        var mesh = Slab.Build(4.5f, 4.5f, Profile);

        Assert.Contains(mesh.Normals, n => n == Vector3.UnitY);
        Assert.Contains(mesh.Normals, n => n == -Vector3.UnitY);
        Assert.Equal(4.5f, mesh.Positions.Max(p => p.X), precision: 5);
        Assert.Equal(-0.01f, mesh.Positions.Max(p => p.Y), precision: 5);
    }
}
