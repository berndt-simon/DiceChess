using System;
using System.Collections.Generic;

namespace DiceChess.Core;

public readonly record struct DieFace(PieceKind Kind, int Weight);

/// <summary>
/// A die whose faces are movement classes with integer weights. Weights rather than
/// probabilities so the odds stay exact and a roll is one integer draw.
/// </summary>
public sealed class WeightedDie
{
    private readonly DieFace[] _faces;
    private readonly int[] _weightByKind = new int[PieceKinds.Count];

    public WeightedDie(params ReadOnlySpan<DieFace> faces)
    {
        _faces = [.. faces];

        foreach (var face in _faces)
        {
            if (face.Weight < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(faces), face, "Face weights cannot be negative.");
            }

            _weightByKind[(int)face.Kind] += face.Weight;
            TotalWeight += face.Weight;
        }

        if (TotalWeight == 0)
        {
            throw new ArgumentException("A die needs at least one face with weight.", nameof(faces));
        }
    }

    /// <summary>
    /// Weighted by how many of each piece one chess army starts with: 8 pawns, 2 knights,
    /// 2 bishops, 2 rooks, 1 queen, 1 king. Out of 16.
    /// </summary>
    public static WeightedDie StandardArmy { get; } = new(
        new DieFace(PieceKind.Pawn, 8),
        new DieFace(PieceKind.Knight, 2),
        new DieFace(PieceKind.Bishop, 2),
        new DieFace(PieceKind.Rook, 2),
        new DieFace(PieceKind.Queen, 1),
        new DieFace(PieceKind.King, 1));

    public IReadOnlyList<DieFace> Faces => _faces;

    public int TotalWeight { get; }

    public int WeightOf(PieceKind kind) => _weightByKind[(int)kind];

    public double Probability(PieceKind kind) => (double)WeightOf(kind) / TotalWeight;

    public PieceKind Roll(IRandomSource random)
    {
        var draw = random.Next(TotalWeight);

        foreach (var face in _faces)
        {
            if (draw < face.Weight)
            {
                return face.Kind;
            }

            draw -= face.Weight;
        }

        throw new InvalidOperationException("Random source returned a value outside [0, TotalWeight).");
    }
}
