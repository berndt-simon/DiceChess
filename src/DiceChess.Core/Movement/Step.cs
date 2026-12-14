namespace DiceChess.Core.Movement;

/// <summary>A board offset: a slider's direction or a leaper's jump.</summary>
public readonly record struct Step(int File, int Rank);
