using ConsoleAppFramework;
using DiceChess.Core.Bots;
using DiceChess.View;
using Godot;

namespace DiceChess;

/// <summary>
/// Development switches, read from the game's own command line (everything after Godot's
/// <c>--</c>) by ConsoleAppFramework. <c>-- --help</c> prints them all.
/// </summary>
public static class DevOptions
{
    static DevOptions()
    {
        // The game has no console of its own; route the parser's help and errors to Godot's.
        ConsoleApp.Log = GD.Print;
        ConsoleApp.LogError = GD.PushError;
        // Numbers parse invariantly through the [Invariant*] parsers on Apply's parameters.
        ConsoleApp.Run(OS.GetCmdlineUserArgs(), Apply);
    }

    /// <summary>Start this match instead of opening the menu.</summary>
    public static string? StartMode { get; private set; }

    /// <summary>Bot strength for <see cref="StartMode"/> matches.</summary>
    public static BotLevel? Level { get; private set; }

    /// <summary>Fixed dice and bot seed, so a capture shows the same game twice.</summary>
    public static int? Seed { get; private set; }

    /// <summary>Animation speed multiplier for human games.</summary>
    public static float Speed { get; private set; } = 1f;

    /// <summary>Animation speed when only bots play.</summary>
    public static float BotSpeed { get; private set; } = 1.6f;

    /// <summary>A recorded match to watch instead of opening the menu.</summary>
    public static string? ReplayPath { get; private set; }

    /// <summary>Stand all six class models on the board, for checking the meshes.</summary>
    public static bool Showcase { get; private set; }

    /// <summary>Board look for this run, overriding the saved preference; null keeps it.</summary>
    public static BoardStyle? Board { get; private set; }

    /// <summary>Save one frame to this path and quit.</summary>
    public static string? CapturePath { get; private set; }

    /// <summary>Seconds to wait before <see cref="CapturePath"/> is taken.</summary>
    public static double CaptureAfter { get; private set; }

    /// <summary>LAN address for <c>--mode join</c> and <c>--mode watch</c>.</summary>
    public static string Address { get; private set; } = "127.0.0.1";

    /// <summary>Name for LAN games for this run, overriding the saved one.</summary>
    public static string? Nickname { get; private set; }

    /// <summary>A bot plays the local player's seat, for testing LAN games unattended.</summary>
    public static bool Autoplay { get; private set; }

    /// <summary>Seconds after which the local player forfeits (to look at the table flip); 0 never.</summary>
    public static double ForfeitAfter { get; private set; }

    /// <summary>Square to treat as hovered (for screenshots of the odds preview), e.g. "e2".</summary>
    public static string? Hover { get; private set; }

    /// <summary>Dice Chess development options.</summary>
    /// <param name="mode">Skip the menu: bot, bot-black, hotseat, botvbot, or LAN host, join, watch, find.</param>
    /// <param name="level">Bot strength for --mode: Easy, Medium or Hard.</param>
    /// <param name="seed">Fixed dice and bot seed.</param>
    /// <param name="speed">Animation speed multiplier for human games.</param>
    /// <param name="botSpeed">Animation speed multiplier when only bots play.</param>
    /// <param name="replay">Replay file (.dcr) to watch.</param>
    /// <param name="showcase">Show all six class models on the board.</param>
    /// <param name="capture">Save one frame to this PNG path and quit.</param>
    /// <param name="captureAfter">Seconds to wait before the capture.</param>
    /// <param name="board">Board look: Wood or Marble.</param>
    /// <param name="address">Host address for --mode join and watch.</param>
    /// <param name="nick">LAN name for this run.</param>
    /// <param name="autoplay">A bot plays the local seat (for unattended LAN tests).</param>
    /// <param name="forfeitAfter">Seconds after which the local player forfeits; 0 never.</param>
    /// <param name="hover">Square to treat as hovered, e.g. e2 (screenshots of the odds preview).</param>
    private static void Apply(
        string? mode = null,
        BotLevel? level = null,
        int? seed = null,
        [InvariantFloat] float speed = 1f,
        [InvariantFloat] float botSpeed = 1.6f,
        string? replay = null,
        bool showcase = false,
        string? capture = null,
        [InvariantDouble] double captureAfter = 0,
        BoardStyle? board = null,
        string address = "127.0.0.1",
        string? nick = null,
        bool autoplay = false,
        [InvariantDouble] double forfeitAfter = 0,
        string? hover = null)
    {
        Hover = hover;
        ForfeitAfter = forfeitAfter;
        Address = address;
        Nickname = nick;
        Autoplay = autoplay;
        StartMode = mode;
        Level = level;
        Seed = seed;
        Speed = speed > 0f ? speed : 1f;
        BotSpeed = botSpeed > 0f ? botSpeed : 1.6f;
        ReplayPath = replay;
        Showcase = showcase;
        CapturePath = capture;
        CaptureAfter = captureAfter;
        Board = board;
    }
}
