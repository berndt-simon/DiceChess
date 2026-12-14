using System.Numerics;

namespace DiceChess.Core.Geometry;

/// <summary>
/// An indexed triangle list in Godot's convention: a triangle's front face is the side from which
/// its three indices run <b>clockwise</b>. Engine-free so the winding can be unit-tested.
/// </summary>
public sealed class MeshData(Vector3[] positions, Vector3[] normals, int[] indices)
{
    public Vector3[] Positions { get; } = positions;

    public Vector3[] Normals { get; } = normals;

    public int[] Indices { get; } = indices;
}
