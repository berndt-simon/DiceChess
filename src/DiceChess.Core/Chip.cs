namespace DiceChess.Core;

/// <summary>
/// A generic playing piece. The id is stable for the whole match so a view can follow one chip
/// across moves, captures and its own destruction.
/// </summary>
public readonly record struct Chip(int Id, Side Side);
