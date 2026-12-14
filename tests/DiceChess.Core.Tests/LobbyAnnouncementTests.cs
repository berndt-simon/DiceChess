using System.Text;
using DiceChess.Core.Lobby;
using Xunit;

namespace DiceChess.Core.Tests;

public sealed class LobbyAnnouncementTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Grace")]
    public void An_announcement_survives_the_round_trip(string opponent)
    {
        var sent = new LobbyAnnouncement("0.3.1-preview.0.4", "Ada", opponent, 24680);

        Assert.True(LobbyAnnouncement.TryParse(Encoding.UTF8.GetBytes(sent.Format()), out var received));
        Assert.Equal(sent, received);
        Assert.Equal(opponent.Length == 0, received.IsOpen);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("dicechess-lobby 1|0.3.0|Ada|24680")]
    [InlineData("dicechess-lobby 2|0.3.0|Ada||24680")]
    [InlineData("dicechess-lobby 1|0.3.0|Ada||99999")]
    [InlineData("dicechess-lobby 1||Ada||24680")]
    public void Foreign_or_damaged_packets_are_ignored(string packet) =>
        Assert.False(LobbyAnnouncement.TryParse(Encoding.UTF8.GetBytes(packet), out _));

    [Theory]
    [InlineData("  Ada  ", "Ada")]
    [InlineData("A|d\na", "Ada")]
    [InlineData("", "Player")]
    [InlineData(null, "Player")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwx")]
    public void Nicknames_are_cleaned(string? raw, string expected) =>
        Assert.Equal(expected, LobbyAnnouncement.CleanNickname(raw));
}
