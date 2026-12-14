using System;
using System.Collections.Generic;
using DiceChess.Core;
using DiceChess.Core.Lobby;
using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess.Net;

/// <summary>A match in progress as a spectator needs it: the dice seed and every applied command.</summary>
public sealed class MatchSnapshot(int seed, string rules, IReadOnlyList<GameCommand> commands)
{
    public int Seed { get; } = seed;

    /// <summary>Name of the <see cref="RuleSet"/> preset the match is played under.</summary>
    public string Rules { get; } = rules;

    /// <summary>Commands as applied, rolls with their faces, so no dice need to be drawn again.</summary>
    public IReadOnlyList<GameCommand> Commands { get; } = commands;
}

/// <summary>How a match starts over the LAN: the host's dice seed and its rule preset.</summary>
public readonly record struct MatchStart(int Seed, string Rules);

/// <summary>
/// LAN link over ENet: one host (White), at most one player (Black) and a few spectators. The
/// host is authoritative: it validates every command, rolls every die, and sends the accepted
/// commands to everyone; the player only sends requests, spectators send nothing. All run the
/// same deterministic <see cref="Match"/>, so only the command stream crosses the wire. That only
/// holds when everyone runs the same rules, so each peer first says hello with its
/// <see cref="GameVersion"/> and the host refuses any other version.
/// </summary>
public sealed partial class NetSession : Node
{
    public const int DefaultPort = 24680;

    /// <summary>One player plus spectators.</summary>
    private const int MaxPeers = 64;

    private readonly LobbyBeacon _beacon = new()
    {
        Name = "Beacon"
    };

    private readonly HashSet<long> _spectators = [];
    private long _player;
    private int _port = DefaultPort;

    /// <summary>Host side: the opponent has connected.</summary>
    public event Action? PeerJoined;

    /// <summary>Player and spectator side: the host has started a fresh match with this dice seed.</summary>
    public event Action<MatchStart>? MatchStarted;

    /// <summary>Spectator side: welcomed into a match already under way.</summary>
    public event Action<MatchSnapshot>? Spectating;

    /// <summary>The player of this side has left: whatever match is running, they forfeit it.</summary>
    public event Action<Side>? PlayerLeft;

    /// <summary>The player of this side gave up the running match but stays connected.</summary>
    public event Action<Side>? Forfeited;

    /// <summary>The other player pressed "Play again".</summary>
    public event Action? RematchRequested;

    /// <summary>Host side: the player asks for a command. Not yet validated.</summary>
    public event Action<GameCommand>? RequestReceived;

    /// <summary>Player and spectator side: the host accepted this command; apply it.</summary>
    public event Action<GameCommand>? CommandReceived;

    /// <summary>Connection state for the HUD, null once the session is closed.</summary>
    public event Action<string?>? StatusChanged;

    /// <summary>
    /// Host side: the match a newly arrived spectator should catch up with, or null when none is
    /// running.
    /// </summary>
    public Func<MatchSnapshot?>? CurrentMatch { get; set; }

    public bool IsHost { get; private set; }

    /// <summary>Connected to a host, as player or spectator.</summary>
    public bool IsClient { get; private set; }

    /// <summary>Connected to a host only to watch.</summary>
    public bool IsSpectator { get; private set; }

    public bool IsActive => IsHost || IsClient;

    /// <summary>Both seats are taken: host and player know each other.</summary>
    public bool HasPeer { get; private set; }

    /// <summary>Our name, sent to the other side when connecting.</summary>
    public string LocalNickname { get; set; } = "Player";

    public string? WhiteName { get; private set; }

    public string? BlackName { get; private set; }

    /// <summary>The name of whoever plays <paramref name="side"/>, when known.</summary>
    public string? NameOf(Side side) => side == Side.White ? WhiteName : BlackName;

    public override void _Ready()
    {
        AddChild(_beacon);
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnected;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    /// <summary>Quitting must still hang up properly, or the others wait for a time-out.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            HangUp();
        }
    }

    public override void _ExitTree() => HangUp();

    public Error Host(int port = DefaultPort)
    {
        Close();
        var peer = new ENetMultiplayerPeer();
        var error = peer.CreateServer(port, MaxPeers);

        if (error != Error.Ok)
        {
            StatusChanged?.Invoke($"Could not host on port {port}: {error}");
            return error;
        }

        Multiplayer.MultiplayerPeer = peer;
        IsHost = true;
        _port = port;
        WhiteName = LocalNickname;
        _beacon.Start(LocalNickname, null, port);
        StatusChanged?.Invoke($"Hosting as {LocalNickname}. Waiting for an opponent...");
        return Error.Ok;
    }

    /// <param name="address">Host IP address or name.</param>
    /// <param name="watch">Join as spectator rather than as the second player.</param>
    /// <param name="port">Host port.</param>
    public Error Join(string address, bool watch, int port = DefaultPort)
    {
        Close();
        var peer = new ENetMultiplayerPeer();
        var error = peer.CreateClient(address, port);

        if (error != Error.Ok)
        {
            StatusChanged?.Invoke($"Could not connect to {address}: {error}");
            return error;
        }

        Multiplayer.MultiplayerPeer = peer;
        IsClient = true;
        IsSpectator = watch;
        StatusChanged?.Invoke($"Connecting to {address}:{port}...");
        return Error.Ok;
    }

    public void Close()
    {
        HangUp();
        StatusChanged?.Invoke(null);
    }

    /// <summary>
    /// Host: tell player and spectators to reset to a fresh match. The seed travels along so
    /// their replay files are complete and their dice streams can cross-check the host's rolls.
    /// </summary>
    public void AnnounceStart(int seed, string rules)
    {
        foreach (var id in Audience())
        {
            RpcId(id, MethodName.StartMatch, seed, rules);
        }
    }

    /// <summary>Host or player: we give up the running match. Spectators cannot.</summary>
    public void SendForfeit()
    {
        if (IsHost)
        {
            foreach (var id in Audience())
            {
                RpcId(id, MethodName.ForfeitMatch, (int)Side.White);
            }
        }
        else if (IsClient && !IsSpectator && HasPeer)
        {
            RpcId(1, MethodName.ForfeitMatch, (int)Side.Black);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ForfeitMatch(int side)
    {
        var sender = Multiplayer.GetRemoteSenderId();

        if (IsHost)
        {
            // Only the player can give up for Black; pass it on to the spectators.
            if (sender != _player)
            {
                return;
            }

            foreach (var spectator in _spectators)
            {
                RpcId(spectator, MethodName.ForfeitMatch, (int)Side.Black);
            }

            Forfeited?.Invoke(Side.Black);
            return;
        }

        if (IsClient && sender == 1 && side is (int)Side.White or (int)Side.Black)
        {
            Forfeited?.Invoke((Side)side);
        }
    }

    /// <summary>Host: an accepted command every peer must apply.</summary>
    public void Broadcast(GameCommand command)
    {
        var wire = CommandCodec.Encode(command);

        foreach (var id in Audience())
        {
            RpcId(id, MethodName.ApplyCommand, wire.Kind, wire.A, wire.B);
        }
    }

    /// <summary>Player: ask the host to apply a command.</summary>
    public void SendRequest(GameCommand command)
    {
        if (!IsClient || IsSpectator || !HasPeer)
        {
            return;
        }

        var wire = CommandCodec.Encode(command);
        RpcId(1, MethodName.SubmitRequest, wire.Kind, wire.A, wire.B);
    }

    /// <summary>Tell the other player we would play again.</summary>
    public void SendRematch()
    {
        if (IsHost && _player != 0)
        {
            RpcId(_player, MethodName.RematchVote);
        }
        else if (IsClient && !IsSpectator && HasPeer)
        {
            RpcId(1, MethodName.RematchVote);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RematchVote()
    {
        var sender = Multiplayer.GetRemoteSenderId();

        // Only between the two players: the host hears its player, the player hears the host.
        if (IsHost ? sender == _player : IsClient && !IsSpectator && sender == 1)
        {
            RematchRequested?.Invoke();
        }
    }

    /// <summary>Closes the link without raising events: safe while the scene is being torn down.</summary>
    private void HangUp()
    {
        _beacon.Stop();

        if (Multiplayer.MultiplayerPeer is ENetMultiplayerPeer peer)
        {
            peer.Close();
        }

        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        IsHost = false;
        IsClient = false;
        IsSpectator = false;
        HasPeer = false;
        WhiteName = null;
        BlackName = null;
        _player = 0;
        _spectators.Clear();
    }

    /// <summary>Host: everyone who receives the command stream.</summary>
    private List<long> Audience()
    {
        var audience = new List<long>(_spectators.Count + 1);

        if (!IsHost)
        {
            return audience;
        }

        if (_player != 0)
        {
            audience.Add(_player);
        }

        audience.AddRange(_spectators);
        return audience;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SubmitRequest(int kind, int a, int b)
    {
        // Only the seated player may move; spectators and strangers are ignored.
        if (!IsHost || Multiplayer.GetRemoteSenderId() != _player || CommandCodec.Decode(kind, a, b) is not { } command)
        {
            return;
        }

        RequestReceived?.Invoke(command);
    }

    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ApplyCommand(int kind, int a, int b)
    {
        if (CommandCodec.Decode(kind, a, b) is { } command)
        {
            CommandReceived?.Invoke(command);
        }
    }

    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void StartMatch(int seed, string rules) => MatchStarted?.Invoke(new MatchStart(seed, rules));

    /// <summary>Client to host, right after connecting: which version it runs, and in which role.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Hello(string version, string nickname, bool watch)
    {
        var sender = Multiplayer.GetRemoteSenderId();

        if (!IsHost || sender == _player || _spectators.Contains(sender))
        {
            return;
        }

        if (version != GameVersion.Current)
        {
            RpcId(sender, MethodName.Refused, GameVersion.Current);
            StatusChanged?.Invoke($"Turned away a player on version {version} (you run {GameVersion.Current}).");

            // The client hangs up when it reads the refusal; this is the fallback if it does not.
            GetTree().CreateTimer(2.0).Timeout += () => (Multiplayer.MultiplayerPeer as ENetMultiplayerPeer)?.DisconnectPeer(sender);
            return;
        }

        var name = LobbyAnnouncement.CleanNickname(nickname);

        // Someone who wanted to play but lost the seat to a faster player watches instead.
        if (watch || _player != 0)
        {
            _spectators.Add(sender);
            var snapshot = CurrentMatch?.Invoke();
            var commands = new int[3 * (snapshot?.Commands.Count ?? 0)];

            for (var i = 0; i < (snapshot?.Commands.Count ?? 0); i++)
            {
                var wire = CommandCodec.Encode(snapshot!.Commands[i]);
                commands[3 * i] = wire.Kind;
                commands[3 * i + 1] = wire.A;
                commands[3 * i + 2] = wire.B;
            }

            RpcId(sender, MethodName.WelcomeSpectator, WhiteName ?? LocalNickname, BlackName ?? string.Empty, snapshot?.Seed ?? -1, snapshot?.Rules ?? RuleSet.Classic.Name, commands);
            GD.Print($"{name} is watching.");
            return;
        }

        _player = sender;
        HasPeer = true;
        BlackName = name;
        _beacon.Start(LocalNickname, BlackName, _port);
        RpcId(sender, MethodName.Welcome, LocalNickname);

        foreach (var id in _spectators)
        {
            RpcId(id, MethodName.Players, WhiteName ?? LocalNickname, BlackName);
        }

        StatusChanged?.Invoke($"{BlackName} joined.");
        PeerJoined?.Invoke();
    }

    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Welcome(string hostNickname)
    {
        HasPeer = true;
        WhiteName = LobbyAnnouncement.CleanNickname(hostNickname);
        BlackName = LocalNickname;
        StatusChanged?.Invoke($"Connected to {WhiteName}. You play Black.");
    }

    /// <summary>Host to a new spectator: who plays, and the match so far (seed -1: none yet).</summary>
    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void WelcomeSpectator(string white, string black, int seed, string rules, int[] commands)
    {
        IsSpectator = true;
        Players(white, black);

        if (seed < 0)
        {
            StatusChanged?.Invoke($"Watching {WhiteName}'s game. Waiting for an opponent to join...");
            return;
        }

        var decoded = new List<GameCommand>(commands.Length / 3);

        for (var i = 0; i + 2 < commands.Length; i += 3)
        {
            if (CommandCodec.Decode(commands[i], commands[i + 1], commands[i + 2]) is { } command)
            {
                decoded.Add(command);
            }
        }

        StatusChanged?.Invoke($"Watching {WhiteName} vs {BlackName ?? "nobody yet"}.");
        Spectating?.Invoke(new MatchSnapshot(seed, rules, decoded));
    }

    /// <summary>Host to spectators: who sits where now.</summary>
    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Players(string white, string black)
    {
        WhiteName = LobbyAnnouncement.CleanNickname(white);
        BlackName = black.Length == 0 ? null : LobbyAnnouncement.CleanNickname(black);

        if (BlackName is not null)
        {
            StatusChanged?.Invoke($"Watching {WhiteName} vs {BlackName}.");
        }
    }

    /// <summary>Host to spectators: the player has gone.</summary>
    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void PlayerGone() => PlayerLeft?.Invoke(Side.Black);

    [Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Refused(string hostVersion)
    {
        Close();
        StatusChanged?.Invoke($"The host runs version {hostVersion}, you run {GameVersion.Current}. Everyone needs the same version.");
    }

    private void OnPeerDisconnected(long id)
    {
        if (!IsHost)
        {
            return;
        }

        if (id != _player)
        {
            _spectators.Remove(id);
            return;
        }

        var name = BlackName ?? "Opponent";
        _player = 0;
        HasPeer = false;

        // While the name is still known, so the forfeit can say who left.
        PlayerLeft?.Invoke(Side.Black);
        BlackName = null;
        _beacon.Start(LocalNickname, null, _port);

        foreach (var spectator in _spectators)
        {
            RpcId(spectator, MethodName.PlayerGone);
            RpcId(spectator, MethodName.Players, WhiteName ?? LocalNickname, string.Empty);
        }

        StatusChanged?.Invoke($"{name} left. Waiting for a new opponent...");
    }

    private void OnConnected()
    {
        StatusChanged?.Invoke("Connected. Comparing versions...");
        RpcId(1, MethodName.Hello, GameVersion.Current, LocalNickname, IsSpectator);
    }

    private void OnConnectionFailed()
    {
        Close();
        StatusChanged?.Invoke("Connection failed.");
    }

    private void OnServerDisconnected()
    {
        var wasInGame = HasPeer || IsSpectator;
        var host = WhiteName ?? "The host";
        Close();
        StatusChanged?.Invoke($"{host} disconnected.");

        if (wasInGame)
        {
            PlayerLeft?.Invoke(Side.White);
        }
    }
}
