using System;
using System.Collections.Generic;
using DiceChess.Core.Lobby;
using Godot;

namespace DiceChess.Net;

/// <summary>An open game seen on the LAN.</summary>
/// <param name="Address">The host's IP address, as seen by this machine.</param>
/// <param name="Announcement">What the host said about itself.</param>
public readonly record struct LobbyEntry(string Address, LobbyAnnouncement Announcement)
{
    /// <summary>Only games of the same version can be joined.</summary>
    public bool IsCompatible => string.Equals(Announcement.Version, GameVersion.Current, StringComparison.Ordinal);
}

/// <summary>
/// Listens for <see cref="LobbyBeacon"/> announcements and keeps the list of open games current;
/// a game silent for a few seconds has closed and drops off.
/// </summary>
public sealed partial class LobbyBrowser : Node
{
    private const double Timeout = 3.5;

    private readonly PacketPeerUdp _socket = new();
    private readonly Dictionary<string, Seen> _lobbies = new(StringComparer.Ordinal);
    private double _clock;

    /// <summary>The list changed: a game appeared, changed or closed.</summary>
    public event Action<IReadOnlyList<LobbyEntry>>? LobbiesChanged;

    public bool IsListening => _socket.IsBound();

    /// <summary>Starts listening; false when the discovery port is taken.</summary>
    public bool Start()
    {
        if (_socket.IsBound())
        {
            return true;
        }

        _lobbies.Clear();

        if (_socket.Bind(LobbyBeacon.DiscoveryPort) is var error and not Error.Ok)
        {
            GD.PushWarning($"Cannot listen for LAN games on UDP {LobbyBeacon.DiscoveryPort}: {error}");
            return false;
        }

        Publish();
        return true;
    }

    public void Stop()
    {
        _socket.Close();
        _lobbies.Clear();
    }

    public override void _Process(double delta)
    {
        if (!_socket.IsBound())
        {
            return;
        }

        _clock += delta;
        var changed = false;

        while (_socket.GetAvailablePacketCount() > 0)
        {
            var packet = _socket.GetPacket();
            var address = _socket.GetPacketIP();

            if (!LobbyAnnouncement.TryParse(packet, out var announcement))
            {
                continue;
            }

            var entry = new LobbyEntry(address, announcement);
            changed |= !_lobbies.TryGetValue(address, out var known) || known.Entry != entry;
            _lobbies[address] = new Seen(entry, _clock);
        }

        List<string>? stale = null;

        foreach (var (address, seen) in _lobbies)
        {
            if (_clock - seen.At > Timeout)
            {
                (stale ??= []).Add(address);
            }
        }

        if (stale is not null)
        {
            stale.ForEach(address => _lobbies.Remove(address));
            changed = true;
        }

        if (changed)
        {
            Publish();
        }
    }

    public override void _ExitTree() => _socket.Close();

    private void Publish()
    {
        var list = new List<LobbyEntry>(_lobbies.Count);

        foreach (var seen in _lobbies.Values)
        {
            list.Add(seen.Entry);
        }

        list.Sort((a, b) => string.Compare(a.Announcement.Nickname, b.Announcement.Nickname, StringComparison.OrdinalIgnoreCase));
        LobbiesChanged?.Invoke(list);
    }

    private readonly record struct Seen(LobbyEntry Entry, double At);
}
