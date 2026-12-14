using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DiceChess.Core;

/// <summary>
/// A finished or running match as the seed plus every decision the players took: which chip,
/// when to roll, which move. Rolls are not stored; they follow from the seed through
/// <see cref="DiceStream"/>. Plain text, one decision per line, so a replay can be read and
/// diffed by eye.
/// <para>
/// Decisions only replay correctly under the rules and dice they were recorded with. The first
/// line carries a <see cref="Revision"/> for exactly that: a game plays every revision from
/// <see cref="OldestReadable"/> up to its own and refuses the rest, older ones it no longer
/// understands and newer ones it does not understand yet. The game version is recorded too, but
/// only to tell the player where a refused file came from.
/// </para>
/// </summary>
/// <example>
/// <code>
/// dicechess-replay 2
/// version 0.3.1
/// rules Classic
/// seed 12345
/// white Player
/// black Bot
/// select e2
/// roll
/// move e2 e4
/// result White Annihilation
/// </code>
/// </example>
public sealed class Replay(string? gameVersion, string rulesName, int seed, string white, string black)
{
    /// <summary>
    /// What this build writes. Bump it whenever the same decisions could play out differently
    /// (movement, the die, <see cref="DiceStream"/>, the stuck-chip rule) or the text layout
    /// changes in a way older builds cannot read.
    /// </summary>
    /// <remarks>
    /// 1: first layout. 2: adds the <c>version</c> line; rules unchanged. 3: the <c>rules</c> line
    /// can name another preset (Forfeit, Reroll); builds before it would play those as Classic.
    /// </remarks>
    public const int Revision = 3;

    /// <summary>
    /// Oldest revision this build still plays. Raise it when a rules change makes older replays
    /// diverge; until then old files keep working.
    /// </summary>
    public const int OldestReadable = 1;

    private const string Magic = "dicechess-replay";

    private readonly List<GameCommand> _decisions = [];

    /// <summary>Version of the game that recorded the match; null for files from before revision 2.</summary>
    public string? GameVersion { get; } = gameVersion;

    public string RulesName { get; } = rulesName;

    public int Seed { get; } = seed;

    /// <summary>Who played White ("Player", "Bot", "Remote player"). Informational only.</summary>
    public string White { get; } = white;

    public string Black { get; } = black;

    /// <summary><see cref="SelectChip"/>, <see cref="RollRequested"/> and <see cref="MakeMove"/> only.</summary>
    public IReadOnlyList<GameCommand> Decisions => _decisions;

    public MatchResult? Result { get; set; }

    /// <summary>Records an accepted command. An applied <see cref="RollDie"/> is stored as a bare roll.</summary>
    public void Record(GameCommand command) => _decisions.Add(command switch
    {
        SelectChip or MakeMove or RollRequested => command,
        RollDie => new RollRequested(),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Not a player decision.")
    });

    /// <summary>Rebuilds the match by replaying every decision against the seeded dice.</summary>
    public Match Play(RuleSet rules)
    {
        var match = new Match(rules);
        var dice = new DiceStream(Seed, rules.Die);

        foreach (var decision in _decisions)
        {
            var command = decision is RollRequested ? new RollDie(dice.Next()) : decision;
            var result = match.Apply(command);

            if (!result.Accepted)
            {
                throw new FormatException($"Replay diverges at ply {match.Ply}: {result.Rejection}");
            }
        }

        return match;
    }

    public string Write()
    {
        var text = new StringBuilder(capacity: 96 + _decisions.Count * 12);
        Line(text, $"{Magic} {Revision}");

        if (GameVersion is not null)
        {
            Line(text, $"version {GameVersion}");
        }

        Line(text, $"rules {RulesName}");
        Line(text, $"seed {Seed}");
        Line(text, $"white {White}");
        Line(text, $"black {Black}");

        foreach (var decision in _decisions)
        {
            switch (decision)
            {
                case SelectChip select:
                    Line(text, $"select {select.Square}");
                    break;
                case RollRequested:
                    text.Append("roll\n");
                    break;
                case MakeMove move:
                    Line(text, $"move {move.From} {move.To}");
                    break;
            }
        }

        if (Result is { } result)
        {
            Line(text, $"result {result.Winner?.ToString() ?? "Draw"} {result.Reason}");
        }

        return text.ToString();
    }

    /// <summary>Reads a replay of any revision this build understands.</summary>
    /// <exception cref="UnsupportedReplayException">Revision outside <see cref="OldestReadable"/>..<see cref="Revision"/>.</exception>
    /// <exception cref="FormatException">Not a replay, or damaged.</exception>
    public static Replay Parse(string text)
    {
        var lines = text.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var revision = lines.Length > 0 && lines[0].StartsWith(Magic + " ", StringComparison.Ordinal)
                       && int.TryParse(lines[0].AsSpan(Magic.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new FormatException($"Not a replay: the first line must be '{Magic} <revision>'.");

        // The version line, if any, is all we may read of a file we do not understand.
        var next = 1;
        string? recordedVersion = null;

        if (lines.Length > 1 && lines[1].StartsWith("version ", StringComparison.Ordinal))
        {
            recordedVersion = lines[1]["version ".Length..];
            next = 2;
        }

        if (revision is < OldestReadable or > Revision)
        {
            throw new UnsupportedReplayException(revision, recordedVersion);
        }

        if (lines.Length < next + 4)
        {
            throw new FormatException("Not a replay: the header is incomplete.");
        }

        var rules = Value(lines[next], "rules");
        var seed = int.Parse(Value(lines[next + 1], "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture);
        var replay = new Replay(recordedVersion, rules, seed, Value(lines[next + 2], "white"), Value(lines[next + 3], "black"));

        for (var index = next + 4; index < lines.Length; index++)
        {
            var parts = lines[index].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            switch (parts[0])
            {
                case "select" when parts.Length == 2:
                    replay._decisions.Add(new SelectChip(ParseSquare(parts[1])));
                    break;
                case "roll" when parts.Length == 1:
                    replay._decisions.Add(new RollRequested());
                    break;
                case "move" when parts.Length == 3:
                    replay._decisions.Add(new MakeMove(ParseSquare(parts[1]), ParseSquare(parts[2])));
                    break;
                case "result":
                    break; // derived by playing the decisions; kept in the file for readers
                default:
                    throw new FormatException($"Line {index + 1}: cannot read '{lines[index]}'.");
            }
        }

        return replay;
    }

    public static Square ParseSquare(string name)
    {
        var square = name.Length == 2 ? new Square(name[0] - 'a', name[1] - '1') : new Square(-1, -1);
        return square.IsOnBoard ? square : throw new FormatException($"'{name}' is not a square.");
    }

    private static void Line(StringBuilder text, FormattableString line) =>
        text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');

    private static string Value(string line, string key) =>
        line.StartsWith(key + " ", StringComparison.Ordinal)
            ? line[(key.Length + 1)..]
            : throw new FormatException($"Expected '{key} ...', found '{line}'.");
}
