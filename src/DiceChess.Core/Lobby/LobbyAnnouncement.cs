using System;
using System.Globalization;
using System.Text;

namespace DiceChess.Core.Lobby;

/// <summary>
/// What a hosting game broadcasts on the LAN so others can list it: its version, the host's
/// nickname, the opponent's nickname (empty while the seat is open) and the port it accepts
/// players and spectators on. One short line of text per UDP packet.
/// </summary>
/// <example><c>dicechess-lobby 1|0.3.0|Ada||24680</c></example>
public readonly record struct LobbyAnnouncement(string Version, string Nickname, string Opponent, int Port)
{
    /// <summary>Nobody has taken the second seat yet: the game can be joined, not only watched.</summary>
    public bool IsOpen => Opponent.Length == 0;

    /// <summary>Longest nickname kept; longer ones are cut.</summary>
    public const int MaxNicknameLength = 24;

    private const string Magic = "dicechess-lobby 1";
    private const char Separator = '|';

    public string Format() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Magic}{Separator}{Version}{Separator}{CleanNickname(Nickname)}{Separator}{(Opponent.Length == 0 ? string.Empty : CleanNickname(Opponent))}{Separator}{Port}");

    /// <summary>Reads a packet; anything that is not a well-formed announcement yields false.</summary>
    public static bool TryParse(ReadOnlySpan<byte> packet, out LobbyAnnouncement announcement)
    {
        announcement = default;

        if (packet.Length > 256)
        {
            return false;
        }

        var parts = Encoding.UTF8.GetString(packet).Split(Separator);

        if (parts.Length != 5
            || !string.Equals(parts[0], Magic, StringComparison.Ordinal)
            || parts[1].Length == 0
            || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            || port is < 1 or > 65535)
        {
            return false;
        }

        var opponent = parts[3].Trim().Length == 0 ? string.Empty : CleanNickname(parts[3]);
        announcement = new LobbyAnnouncement(parts[1], CleanNickname(parts[2]), opponent, port);
        return true;
    }

    /// <summary>
    /// A nickname safe to show and to send: no separators or control characters, trimmed,
    /// at most <see cref="MaxNicknameLength"/> characters, never empty.
    /// </summary>
    public static string CleanNickname(string? nickname)
    {
        var text = new StringBuilder(MaxNicknameLength);

        foreach (var character in nickname ?? string.Empty)
        {
            if (text.Length == MaxNicknameLength)
            {
                break;
            }

            if (!char.IsControl(character) && character != Separator)
            {
                text.Append(character);
            }
        }

        var clean = text.ToString().Trim();
        return clean.Length > 0 ? clean : "Player";
    }
}
