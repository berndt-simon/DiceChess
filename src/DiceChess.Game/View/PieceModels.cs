using System;
using System.Collections.Generic;
using DiceChess.Core;
using DiceChess.Core.Geometry;
using Godot;

namespace DiceChess.View;

/// <summary>
/// Turned meshes for the chip and the six classes, built once from the engine-free profiles in
/// <see cref="PieceProfiles"/>, plus the parts a lathe cannot make.
/// </summary>
public static class PieceModels
{
    private const int Segments = 40;

    private static readonly Dictionary<PieceKind, ArrayMesh> Lathes = [];

    public static ArrayMesh Chip { get; } = ToArrayMesh(Lathe.Revolve(PieceProfiles.Chip, Segments));

    /// <summary>
    /// A complete model of <paramref name="kind"/> about one unit tall, standing on the origin,
    /// with its "front" (the knight's muzzle) along +Z.
    /// </summary>
    public static Node3D Create(PieceKind kind, Material material)
    {
        var root = new Node3D { Name = kind.ToString() };
        root.AddChild(new MeshInstance3D { Mesh = LatheFor(kind), MaterialOverride = material });

        switch (kind)
        {
            case PieceKind.Rook:
                // Six merlons on the rim of the cup.
                for (var i = 0; i < 6; i++)
                {
                    var angle = i * MathF.Tau / 6f;
                    var merlon = Box(new Vector3(0.075f, 0.08f, 0.10f), material);
                    merlon.Position = new Vector3(MathF.Cos(angle) * 0.185f, 0.80f, MathF.Sin(angle) * 0.185f);
                    merlon.Rotation = new Vector3(0f, -angle, 0f);
                    root.AddChild(merlon);
                }

                break;

            case PieceKind.King:
                root.AddChild(Box(new Vector3(0.055f, 0.22f, 0.055f), material, new Vector3(0f, 1.05f, 0f)));
                root.AddChild(Box(new Vector3(0.16f, 0.055f, 0.055f), material, new Vector3(0f, 1.08f, 0f)));
                break;

            case PieceKind.Knight:
                AddKnightHead(root, material);
                break;

            case PieceKind.Pawn:
            case PieceKind.Bishop:
            case PieceKind.Queen:
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }

        return root;
    }

    private static void AddKnightHead(Node3D root, Material material)
    {
        // Neck leaning back, head pitched forward and down, a mane strip and two ears.
        var neck = Box(new Vector3(0.20f, 0.46f, 0.20f), material, new Vector3(0f, 0.45f, -0.02f));
        neck.Rotation = new Vector3(Mathf.DegToRad(-14f), 0f, 0f);
        root.AddChild(neck);

        var head = Box(new Vector3(0.17f, 0.15f, 0.36f), material, new Vector3(0f, 0.66f, 0.09f));
        head.Rotation = new Vector3(Mathf.DegToRad(28f), 0f, 0f);
        root.AddChild(head);

        var mane = Box(new Vector3(0.07f, 0.42f, 0.07f), material, new Vector3(0f, 0.52f, -0.13f));
        mane.Rotation = new Vector3(Mathf.DegToRad(-14f), 0f, 0f);
        root.AddChild(mane);

        foreach (var side in (ReadOnlySpan<float>)[-1f, 1f])
        {
            var ear = Box(new Vector3(0.045f, 0.10f, 0.05f), material, new Vector3(side * 0.055f, 0.78f, -0.04f));
            ear.Rotation = new Vector3(Mathf.DegToRad(-10f), 0f, side * Mathf.DegToRad(8f));
            root.AddChild(ear);
        }
    }

    private static MeshInstance3D Box(Vector3 size, Material material, Vector3 position = default) => new()
    {
        Mesh = new BoxMesh { Size = size },
        MaterialOverride = material,
        Position = position
    };

    private static ArrayMesh LatheFor(PieceKind kind)
    {
        if (Lathes.TryGetValue(kind, out var mesh))
        {
            return mesh;
        }

        mesh = ToArrayMesh(Lathe.Revolve(PieceProfiles.For(kind), Segments));
        Lathes[kind] = mesh;
        return mesh;
    }

    public static ArrayMesh ToArrayMesh(MeshData data)
    {
        var positions = new Vector3[data.Positions.Length];
        var normals = new Vector3[data.Normals.Length];

        for (var i = 0; i < positions.Length; i++)
        {
            var p = data.Positions[i];
            var n = data.Normals[i];
            positions[i] = new Vector3(p.X, p.Y, p.Z);
            normals[i] = new Vector3(n.X, n.Y, n.Z);
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = data.Indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
