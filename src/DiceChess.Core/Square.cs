using System.Globalization;

namespace DiceChess.Core;

/// <summary>A board coordinate. File 0 is the a-file, rank 0 is White's back rank.</summary>
public readonly record struct Square(int File, int Rank)
{
    public const int Size = 8;
    public const int Count = Size * Size;

    public bool IsOnBoard => (uint)File < Size && (uint)Rank < Size;

    public int Index => Rank * Size + File;

    public static Square FromIndex(int index) => new(index % Size, index / Size);

    public Square Offset(int fileDelta, int rankDelta) => new(File + fileDelta, Rank + rankDelta);

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{(char)('a' + File)}{Rank + 1}");
}
