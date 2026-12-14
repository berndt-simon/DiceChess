using System.Collections.Generic;

namespace DiceChess.Core.Movement;

/// <summary>
/// How a chip moves once the die has given it a class. Variants swap these per
/// <see cref="PieceKind"/> on the <see cref="RuleSet"/>.
/// </summary>
public interface IMovementRule
{
    /// <summary>Appends every legal destination for the chip of <paramref name="side"/> on <paramref name="from"/>.</summary>
    void Generate(Board board, Square from, Side side, List<Move> into);
}
