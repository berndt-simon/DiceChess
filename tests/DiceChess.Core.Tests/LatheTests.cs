using System.Numerics;
using DiceChess.Core.Geometry;
using Xunit;

namespace DiceChess.Core.Tests;

public sealed class LatheTests
{
    public static TheoryData<string> Profiles => ["Chip", "Pawn", "Knight", "Bishop", "Rook", "Queen", "King"];

    private static Vector2[] Profile(string name) => name switch
    {
        "Chip" => PieceProfiles.Chip,
        "Pawn" => PieceProfiles.Pawn,
        "Knight" => PieceProfiles.Knight,
        "Bishop" => PieceProfiles.Bishop,
        "Rook" => PieceProfiles.Rook,
        "Queen" => PieceProfiles.Queen,
        _ => PieceProfiles.King
    };

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Every_triangle_faces_the_way_its_normals_point(string name)
    {
        // Godot's front face is the clockwise one, whose geometric normal is (v2 - v0) x (v1 - v0).
        // An inside-out lathe does not look wrong in the editor, it looks absent; check it here.
        var mesh = Lathe.Revolve(Profile(name), segments: 24);
        var checkedTriangles = 0;

        for (var i = 0; i < mesh.Indices.Length; i += 3)
        {
            var v0 = mesh.Positions[mesh.Indices[i]];
            var v1 = mesh.Positions[mesh.Indices[i + 1]];
            var v2 = mesh.Positions[mesh.Indices[i + 2]];
            var face = Vector3.Cross(v2 - v0, v1 - v0);

            if (face.LengthSquared() < 1e-12f)
            {
                continue; // collapsed at the axis
            }

            var shading = mesh.Normals[mesh.Indices[i]] + mesh.Normals[mesh.Indices[i + 1]] + mesh.Normals[mesh.Indices[i + 2]];
            Assert.True(Vector3.Dot(face, shading) > 0f, $"{name}: triangle {i / 3} is inside out.");
            checkedTriangles++;
        }

        Assert.True(checkedTriangles > 0);
    }

    [Fact]
    public void Flat_bottom_faces_down_and_flat_top_faces_up()
    {
        var chip = Lathe.Revolve(PieceProfiles.Chip, segments: 16);

        Assert.Equal(-Vector3.UnitY, chip.Normals[1]);
        Assert.True(chip.Normals[^1].Y > 0.99f);
    }
}
