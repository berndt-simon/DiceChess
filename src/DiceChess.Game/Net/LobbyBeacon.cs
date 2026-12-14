using System.Text;
using DiceChess.Core.Lobby;
using Godot;

namespace DiceChess.Net;

/// <summary>
/// While hosting, announces the game to the LAN once a second by UDP broadcast, so a
/// <see cref="LobbyBrowser"/> on another machine can list it.
/// </summary>
public sealed partial class LobbyBeacon : Node
{
    public const int DiscoveryPort = 24681;
    private const double Interval = 1.0;

    private readonly PacketPeerUdp _socket = new();
    private byte[]? _packet;
    private double _untilNext;

    public bool IsAnnouncing => _packet is not null;

    /// <summary>Starts (or updates) announcing a game hosted on <paramref name="port"/>.</summary>
    /// <param name="nickname">The host's name.</param>
    /// <param name="opponent">Who holds the second seat; null while it is open.</param>
    /// <param name="port">Port players and spectators connect to.</param>
    public void Start(string nickname, string? opponent, int port)
    {
        _packet = Encoding.UTF8.GetBytes(new LobbyAnnouncement(GameVersion.Current, nickname, opponent ?? string.Empty, port).Format());
        _socket.SetBroadcastEnabled(true);
        _socket.SetDestAddress("255.255.255.255", DiscoveryPort);
        _untilNext = 0;
    }

    public void Stop() => _packet = null;

    public override void _Process(double delta)
    {
        if (_packet is null)
        {
            return;
        }

        _untilNext -= delta;

        if (_untilNext > 0)
        {
            return;
        }

        _untilNext = Interval;

        if (_socket.PutPacket(_packet) is var error and not Error.Ok)
        {
            GD.PushWarning($"Lobby announcement failed: {error}");
        }
    }

    public override void _ExitTree() => _socket.Close();
}
