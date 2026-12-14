using System;

namespace DiceChess.Core;

/// <summary>
/// A replay of a revision this build cannot play: older than <see cref="Replay.OldestReadable"/>
/// (no longer understood) or newer than <see cref="Replay.Revision"/> (not understood yet).
/// </summary>
public sealed class UnsupportedReplayException : FormatException
{
    /// <param name="revision">Revision the file declares.</param>
    /// <param name="recordedVersion">Game version that wrote it, when the file says.</param>
    public UnsupportedReplayException(int revision, string? recordedVersion)
        : base(Describe(revision, recordedVersion))
    {
        Revision = revision;
        RecordedVersion = recordedVersion;
    }

    public int Revision { get; }

    public string? RecordedVersion { get; }

    /// <summary>True when a newer game wrote the file; updating this one would help.</summary>
    public bool IsNewer => Revision > Replay.Revision;

    private static string Describe(int revision, string? recordedVersion)
    {
        var source = recordedVersion is null ? "another version of Dice Chess" : $"Dice Chess {recordedVersion}";
        return revision > Replay.Revision
            ? $"recorded by {source} with rules this version does not know yet (replay revision {revision}, this game reads {Replay.OldestReadable} to {Replay.Revision}). Update the game to watch it."
            : $"recorded by {source} with rules this version no longer plays (replay revision {revision}, this game reads {Replay.OldestReadable} to {Replay.Revision}).";
    }
}
