namespace DiceChess.Core;

/// <summary>The two armies. White moves first and starts on ranks 1 and 2.</summary>
public enum Side
{
    White = 0,
    Black = 1
}

public static class SideExtensions
{
    extension(Side side)
    {
        public Side Opponent => side == Side.White ? Side.Black : Side.White;

        /// <summary>The rank direction a pawn roll pushes this side's chips.</summary>
        public int Forward => side == Side.White ? 1 : -1;
    }
}
