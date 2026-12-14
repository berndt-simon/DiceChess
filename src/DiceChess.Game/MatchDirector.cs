using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using DiceChess.Core;
using DiceChess.Core.Bots;
using DiceChess.Net;
using DiceChess.View;
using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess;

/// <summary>Who controls one side.</summary>
public enum Seat
{
    Human,
    Bot,
    Remote,

    /// <summary>Decisions come from a replay file.</summary>
    Replay
}

/// <summary>
/// Owns the <see cref="Match"/> and routes every command: from the local player, the bot or the
/// network, through the authority (this machine offline or as host, the host when a client),
/// into the engine, and the resulting events into the view.
/// </summary>
public sealed partial class MatchDirector : Node
{
    private const double BotPause = 0.45;

    private readonly Seat[] _seats = [Seat.Human, Seat.Bot];
    private readonly IRandomSource _seeds;
    private readonly IBot?[] _bots = new IBot?[2];
    private readonly Queue<GameCommand> _playback = new();
    private DiceStream? _dice;
    private Replay? _replay;
    private string? _replayPath;
    private BoardView? _view;
    private Hud? _hud;
    private NetSession? _net;
    private Match? _match;
    private double _botWait;
    private PieceKind? _shownFace;
    private Side _shownSide;
    private Square? _hovered;
    private bool _thinking;

    /// <summary>The other player left mid-match; nobody may move any more.</summary>
    private bool _forfeited;

    /// <summary>Client: a request is on its way to the host; don't send another until it answers.</summary>
    private bool _awaitingHost;

    /// <summary>LAN rematch votes: ours and the other player's.</summary>
    private bool _rematchMine;

    private bool _rematchTheirs;

    private int _seed;

    /// <summary>Every accepted command, rolls with their faces: what a late spectator replays.</summary>
    private readonly List<GameCommand> _applied = [];
    private readonly List<Move> _scratch = [];
    private readonly int[] _movesPerFace = new int[PieceKinds.Count];

    public MatchDirector()
    {
        var seed = DevOptions.Seed ?? (int)(Time.GetTicksUsec() & 0x7fffffff);
        _seeds = new SeededRandom(seed);
    }

    public RuleSet Rules { get; set; } = RuleSet.Classic;

    /// <summary>Strength of the bots in the next match.</summary>
    public BotLevel BotLevel { get; set; } = BotLevel.Medium;

    private BoardView View => _view ?? throw new InvalidOperationException("MatchDirector not attached.");

    private Hud Hud => _hud ?? throw new InvalidOperationException("MatchDirector not attached.");

    private NetSession Net => _net ?? throw new InvalidOperationException("MatchDirector not attached.");

    public void Attach(BoardView view, Hud hud, NetSession net)
    {
        _view = view;
        _hud = hud;
        _net = net;

        view.SquareClicked += OnSquareClicked;
        view.SquareHovered += square => _hovered = square;
        view.EventPresented += OnEventPresented;
        view.IsActionable = IsActionable;
        hud.RollPressed += RollForHuman;
        hud.RematchPressed += Rematch;
        hud.ResumePressed += () => Hud.ShowMenu(false);

        net.PeerJoined += () => StartMatch(Seat.Human, Seat.Remote);
        net.MatchStarted += start =>
        {
            // The host's rules count; both run the same version, so the preset is always known.
            Rules = RuleSet.Named(start.Rules) ?? RuleSet.Classic;
            StartMatch(Seat.Remote, net.IsSpectator ? Seat.Remote : Seat.Human, start.Seed);
        };
        net.Forfeited += side => OnOpponentGone(side, left: false);
        net.Spectating += Spectate;
        net.PlayerLeft += side => OnOpponentGone(side, left: true);
        net.RematchRequested += OnRematchRequested;
        net.CurrentMatch = () => _match is not null && Array.IndexOf(_seats, Seat.Remote) >= 0 ? new MatchSnapshot(_seed, Rules.Name, [.. _applied]) : null;
        net.RequestReceived += OnRemoteRequest;
        net.CommandReceived += command => Execute(command);
        net.StatusChanged += hud.SetNetStatus;
    }

    /// <param name="white">Who plays White.</param>
    /// <param name="black">Who plays Black.</param>
    /// <param name="seed">Dice seed; a fresh one when null. The client gets the host's.</param>
    public void StartMatch(Seat white, Seat black, int? seed = null)
    {
        var matchSeed = seed ?? _seeds.Next(int.MaxValue);
        // Dev: a bot plays for the local player, so LAN sessions can be tested without hands.
        _seats[(int)Side.White] = DevOptions.Autoplay && white == Seat.Human ? Seat.Bot : white;
        _seats[(int)Side.Black] = DevOptions.Autoplay && black == Seat.Human ? Seat.Bot : black;
        _match = new Match(Rules);
        _dice = new DiceStream(matchSeed, Rules.Die);
        _thinking = false;
        _forfeited = false;
        _awaitingHost = false;
        _rematchMine = false;
        _rematchTheirs = false;
        _seed = matchSeed;
        _applied.Clear();

        foreach (var side in (ReadOnlySpan<Side>)[Side.White, Side.Black])
        {
            _bots[(int)side] = _seats[(int)side] == Seat.Bot ? Bot.Create(BotLevel, new SeededRandom(_seeds.Next(int.MaxValue))) : null;
        }

        _replay = new Replay(GameVersion.Current, Rules.Name, matchSeed, Describe(Side.White), Describe(Side.Black));
        _replayPath = white == Seat.Replay ? null : NewReplayPath(matchSeed);
        _botWait = 0;
        _shownFace = null;

        View.Speed = white == Seat.Bot && black == Seat.Bot ? DevOptions.BotSpeed : DevOptions.Speed;
        View.Reset(_match.Board);
        View.FaceSide(black == Seat.Human && white != Seat.Human ? Side.Black : Side.White);

        // Spectators get a slow tour round the board; a still right-click stops it.
        if (white == Seat.Remote && black == Seat.Remote)
        {
            View.Rig.StartOrbit(6f);
        }

        Hud.ShowMenu(false);
        Hud.ShowWaiting(false);
        Hud.ShowPlayPanels(true);
        Hud.ShowGameOver(null);
        Hud.ClearLog();
        Hud.Log($"White: {Describe(Side.White)}   Black: {Describe(Side.Black)}");
        GD.Print($"Match seed {matchSeed}.");

        if (_replayPath is not null)
        {
            GD.Print($"Recording replay to {_replayPath}");
            SaveReplay();
        }

        Net.AnnounceStart(matchSeed, Rules.Name);
    }

    /// <summary>
    /// Spectator: catch up with a match already under way. The commands are applied without
    /// animation, then the board is shown as it stands; later commands arrive and animate as usual.
    /// </summary>
    private void Spectate(MatchSnapshot snapshot)
    {
        Rules = RuleSet.Named(snapshot.Rules) ?? RuleSet.Classic;
        StartMatch(Seat.Remote, Seat.Remote, snapshot.Seed);

        if (_match is not { } match)
        {
            return;
        }

        foreach (var command in snapshot.Commands)
        {
            if (!match.Apply(command).Accepted)
            {
                Hud.Log($"Could not catch up at {command}; the board may be off.");
                break;
            }

            if (command is RollDie)
            {
                _dice?.Next();
            }

            _replay?.Record(command);
            _applied.Add(command);
        }

        _replay?.Result = match.Result;
        View.Reset(match.Board);
        RefreshHud(match);
        Hud.Log($"Joined as spectator after {snapshot.Commands.Count} commands.");

        if (match.Result is { } result)
        {
            Hud.ShowGameOver(GameOver(result), CanPlayAgain);
        }
    }

    /// <summary>The player of <paramref name="side"/> has left over the LAN: they forfeit.</summary>
    /// <summary>
    /// The player of <paramref name="side"/> over the LAN gave up or <paramref name="left"/> the
    /// game: they forfeit, and the table goes flying.
    /// </summary>
    private void OnOpponentGone(Side side, bool left)
    {
        if (_seats[(int)side] != Seat.Remote)
        {
            return;
        }

        var leaver = Who(side);
        EndByForfeit(side, left ? $"{leaver} left the game and forfeits" : $"{leaver} gave up");
    }

    /// <summary>
    /// "Forfeit" in the menu: the local player gives up the running match. At one screen it is
    /// whoever is to move; against a bot or over the LAN, the local side.
    /// </summary>
    public void ForfeitByLocalPlayer()
    {
        if (_match is not { } match || match.Phase == MatchPhase.Finished || _forfeited || LocalHumans == 0)
        {
            return;
        }

        var side = LocalHumans == 2 ? match.ToMove : _seats[(int)Side.White] == Seat.Human ? Side.White : Side.Black;
        Net.SendForfeit();
        Hud.ShowMenu(false);
        EndByForfeit(side, LocalHumans == 1 ? "You gave up" : $"{side} gave up");
    }

    private void EndByForfeit(Side loser, string reason)
    {
        if (_match is not { } match || match.Phase == MatchPhase.Finished || _forfeited)
        {
            return;
        }

        _forfeited = true;
        var winner = loser.Opponent;
        var title = _seats[(int)loser] == Seat.Human && LocalHumans == 1
            ? "YOU FORFEIT"
            : _seats[(int)winner] == Seat.Human && LocalHumans == 1 ? "YOU WIN" : $"{Who(winner).ToUpperInvariant()} WINS";
        var detail = string.Create(CultureInfo.InvariantCulture, $"{reason} after {match.Ply} plies.");
        Hud.SetRollEnabled(false);
        Hud.SetStatus(title == "YOU FORFEIT" ? "You forfeited" : $"{Who(loser)} forfeited", detail, Palette.ChipColor(winner));
        View.FlipTable(loser);
        Hud.ShowGameOver(new GameOverText(title, detail), CanPlayAgain, delay: 2.2);
        Hud.Log(detail);
        GD.Print(detail);
    }

    /// <summary>Watch a recorded match: its seed, its decisions, played at bot pace.</summary>
    /// <exception cref="FormatException">The replay names rules this build does not know.</exception>
    public void StartReplay(Replay replay)
    {
        Rules = RuleSet.Named(replay.RulesName) ?? throw new FormatException($"Unknown rules \"{replay.RulesName}\".");
        _playback.Clear();

        foreach (var decision in replay.Decisions)
        {
            _playback.Enqueue(decision);
        }

        StartMatch(Seat.Replay, Seat.Replay, replay.Seed);
        Hud.Log($"Replaying {replay.White} vs {replay.Black}: {replay.Decisions.Count} decisions.");
    }

    /// <summary>
    /// <see cref="Node._Input"/>, not unhandled input: a focused control (the address field)
    /// would otherwise swallow Esc and leave the player stuck in the menu.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Escape when _match is not null:
                Hud.ShowMenu(!Hud.MenuVisible);
                GetViewport().SetInputAsHandled();
                break;

            case Key.Space when !Hud.MenuVisible:
                RollForHuman();
                GetViewport().SetInputAsHandled();
                break;

            default:
                return;
        }
    }

    public override void _Process(double delta)
    {
        if (_match is not { } match || _view is null || _hud is null)
        {
            return;
        }

        // After a forfeit the status line keeps saying so; nobody is to move any more.
        if (!_forfeited)
        {
            RefreshHud(match);
        }

        Hud.SetResumeAvailable(match.Phase != MatchPhase.Finished && !_forfeited);
        Hud.SetForfeitAvailable(match.Phase != MatchPhase.Finished && !_forfeited && LocalHumans > 0);

        var seat = SeatToMove(match);

        if (_thinking || _awaitingHost || _forfeited || match.Phase == MatchPhase.Finished || View.IsBusy || Hud.MenuVisible || seat is not (Seat.Bot or Seat.Replay))
        {
            _botWait = 0;
            return;
        }

        // Wait in real time so a human can follow the bot; bot-vs-bot runs at the view's speed.
        _botWait += delta * View.Speed;

        if (_botWait < BotPause)
        {
            return;
        }

        _botWait = 0;

        if (seat == Seat.Replay)
        {
            if (_playback.TryDequeue(out var decision))
            {
                Authorise(decision);
            }

            return;
        }

        if (match.Phase == MatchPhase.AwaitingRoll)
        {
            Submit(new RollRequested());
            return;
        }

        if (_bots[(int)match.ToMove] is not { } bot)
        {
            return;
        }

        ThinkAsync(bot, match, match.Phase).SafeFireAndForget();
    }

    /// <summary>
    /// Searches off the main thread: Hard takes a noticeable fraction of a second and the board
    /// keeps animating meanwhile. The match is not touched until the result is back, and the
    /// continuation runs on Godot's main thread through its synchronization context.
    /// </summary>
    private async Task ThinkAsync(IBot bot, Match match, MatchPhase phase)
    {
        _thinking = true;

        try
        {
            // Back on the main thread: Authorise touches nodes.
            var decision = await Task.Run(() => Decide(bot, match, phase)).ConfigureAwait(true);

            // A new match may have started while the bot was thinking about the old one.
            if (ReferenceEquals(_match, match))
            {
                Submit(decision);
            }
        }
        finally
        {
            if (ReferenceEquals(_match, match))
            {
                _thinking = false;
            }
        }
    }

    private static GameCommand Decide(IBot bot, Match match, MatchPhase phase)
    {
        if (phase == MatchPhase.AwaitingSelection)
        {
            return new SelectChip(bot.ChooseChip(match));
        }

        var move = bot.ChooseMove(match);
        return new MakeMove(move.From, move.To);
    }

    private void OnSquareClicked(Square square)
    {
        if (!HumanMayAct(out var match))
        {
            return;
        }

        switch (match.Phase)
        {
            case MatchPhase.AwaitingSelection or MatchPhase.AwaitingRoll:
                if (match.Board[square] is { } chip && chip.Side == match.ToMove)
                {
                    // One click picks the chip and rolls for it: hovering already showed the odds.
                    if (match.Phase != MatchPhase.AwaitingRoll || match.Selected != square)
                    {
                        Submit(new SelectChip(square));
                    }

                    Submit(new RollRequested());
                }

                break;

            case MatchPhase.AwaitingMove:
                foreach (var move in match.LegalMoves)
                {
                    if (move.To != square)
                    {
                        continue;
                    }

                    Submit(new MakeMove(move.From, move.To));
                    break;
                }

                break;
        }
    }

    private void RollForHuman()
    {
        if (HumanMayAct(out var match) && match.Phase == MatchPhase.AwaitingRoll)
        {
            Submit(new RollRequested());
        }
    }

    private void Rematch()
    {
        if (Array.IndexOf(_seats, Seat.Remote) >= 0 && Net.HasPeer && !Net.IsSpectator)
        {
            // Over the LAN both players must agree; the host starts the match once they have.
            _rematchMine = true;
            Net.SendRematch();
            var other = Net.NameOf(OpponentSide) ?? "your opponent";
            Hud.SetPlayAgain($"Waiting for {other}...", enabled: false);
            TryStartRematch();
            return;
        }

        if (Array.IndexOf(_seats, Seat.Remote) >= 0 && !Net.HasPeer)
        {
            // Over the LAN without an opponent: wait for the next one instead of playing nobody.
            if (!Net.IsHost)
            {
                Hud.ShowMenu(true);
                return;
            }

            Hud.ShowGameOver(null);
            Hud.ShowWaiting(true);
            return;
        }

        StartMatch(_seats[0], _seats[1]);
    }

    /// <summary>The other LAN player pressed "Play again".</summary>
    private void OnRematchRequested()
    {
        _rematchTheirs = true;
        var other = Net.NameOf(OpponentSide) ?? "Your opponent";
        Hud.Log($"{other} wants a rematch.");

        if (!_rematchMine)
        {
            Hud.SetPlayAgain($"Rematch {other}", enabled: true);
        }

        TryStartRematch();
    }

    private void TryStartRematch()
    {
        if (Net.IsHost && _rematchMine && _rematchTheirs)
        {
            StartMatch(Seat.Human, Seat.Remote);
        }
    }

    /// <summary>Over the LAN: the side the other player holds (the host is always White).</summary>
    private Side OpponentSide => Net.IsHost ? Side.Black : Side.White;

    /// <summary>A local player's command: to the host when we are a client, else straight in.</summary>
    private void Submit(GameCommand command)
    {
        if (Net.IsClient)
        {
            _awaitingHost = true;
            Net.SendRequest(command);
        }
        else
        {
            Authorise(command);
        }
    }

    private void OnRemoteRequest(GameCommand command)
    {
        // The client may only act for its own seat, and only on its turn.
        if (_match is { } match && SeatToMove(match) == Seat.Remote)
        {
            Authorise(command);
        }
    }

    /// <summary>We are the authority: roll if asked to, apply, and tell the client.</summary>
    private void Authorise(GameCommand command)
    {
        if (_match is null || _dice is null)
        {
            return;
        }

        if (command is RollRequested)
        {
            command = new RollDie(_dice.Next());
        }

        if (Execute(command))
        {
            Net.Broadcast(command);
        }
    }

    private bool Execute(GameCommand command)
    {
        if (_match is not { } match)
        {
            return false;
        }

        var result = match.Apply(command);
        _awaitingHost = false;

        if (!result.Accepted)
        {
            Hud.Log(result.Rejection ?? "Rejected.");
            return false;
        }

        if (Net.IsClient && command is RollDie roll && _dice?.Next() is { } expected && expected != roll.Face)
        {
            // Both sides draw from the same seed; a mismatch means the streams have drifted.
            Hud.Log($"Warning: host rolled {roll.Face}, local dice say {expected}. Replay may not reproduce.");
        }

        _replay?.Record(command);
        _applied.Add(command);
        _replay?.Result = match.Result;
        SaveReplay();

        View.Present(result.Events, match.LegalMoves);

        // "Roll again" leaves nothing to decide, so a local player's die simply rolls again.
        if (match.Phase == MatchPhase.AwaitingRoll && SeatToMove(match) == Seat.Human && !Net.IsSpectator && HasEvent<RerollRequired>(result.Events))
        {
            Submit(new RollRequested());
        }
        return true;
    }

    /// <summary>Rewritten after every decision, so a crash or a quit still leaves a usable replay.</summary>
    private void SaveReplay()
    {
        if (_replay is null || _replayPath is null)
        {
            return;
        }

        try
        {
            File.WriteAllText(_replayPath, _replay.Write());
        }
        catch (IOException exception)
        {
            GD.PushWarning($"Could not write replay {_replayPath}: {exception.Message}");
            _replayPath = null;
        }
    }

    private static string NewReplayPath(int seed)
    {
        var directory = ProjectSettings.GlobalizePath("user://replays");
        Directory.CreateDirectory(directory);
        var stamp = TimeProvider.System.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        return Path.Combine(directory, $"{stamp}-{seed}.dcr");
    }

    private void OnEventPresented(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case DieRolled rolled:
                _shownFace = rolled.Face;
                _shownSide = rolled.Side;

                if (rolled.LegalMoveCount == 0)
                {
                    Hud.Log($"{rolled.Side}: {rolled.Face} on {rolled.Square} has no move.");
                }

                break;

            case ChipMoved moved:
                Hud.Log($"{moved.Chip.Side}: {moved.As} {moved.From}-{moved.To}");
                break;

            case ChipCaptured captured:
                Hud.Log($"   takes the {captured.Chip.Side} chip on {captured.Square}.");
                break;

            case ChipDestroyed destroyed:
                Hud.Log($"   the {destroyed.Chip.Side} chip on {destroyed.Square} is destroyed.");
                GD.Print($"Ply {_match?.Ply}: {destroyed.Chip.Side} chip destroyed on {destroyed.Square} (rolled {destroyed.Face}).");
                break;

            case TurnForfeited forfeited:
                Hud.Log($"{forfeited.Side} cannot move and loses the turn.");
                break;

            case RerollRequired reroll:
                _shownFace = null;
                Hud.Log($"{reroll.Side} must roll again.");
                break;

            case TurnStarted started:
                _shownFace = null;

                // Two players at one screen: the board turns to whoever moves.
                if (_seats[0] == Seat.Human && _seats[1] == Seat.Human)
                {
                    View.FaceSide(started.Side);
                }

                break;

            case MatchEnded ended:
                Hud.ShowGameOver(GameOver(ended.Result), CanPlayAgain);
                Hud.Log(ResultText(ended.Result));
                GD.Print($"Match over after {_match?.Ply} plies: {ResultText(ended.Result)}");
                break;
        }
    }

    private void RefreshHud(Match match)
    {
        var focus = FocusedChip(match);
        _scratch.Clear();

        if (focus is { } at)
        {
            foreach (var kind in PieceKinds.All)
            {
                _scratch.Clear();
                match.Rules.LegalMoves(match.Board, at, kind, _scratch);
                _movesPerFace[(int)kind] = _scratch.Count;
            }

            View.ShowRisk(at, match.Rules.StuckProbability(match.Board, at, _scratch), StuckWord(match.Rules, upper: false));
        }
        else
        {
            View.ShowRisk(null, 0, string.Empty);
        }

        Hud.SetDie(match.Rules.Die, _shownFace, focus, focus is null ? [] : _movesPerFace, StuckWord(match.Rules, upper: true));
        Hud.SetCounts(match);

        var busy = View.IsBusy;
        // Clicking a chip rolls for it, so the roll button is never needed.
        Hud.SetRollEnabled(false);

        if (match.Phase == MatchPhase.Finished)
        {
            Hud.SetStatus(ResultText(match.Result), "Esc opens the menu.", null);
            return;
        }

        if (busy)
        {
            // Mid-animation the engine is already ahead; describe what the board is showing.
            if (_shownFace is { } face)
            {
                Hud.SetStatus($"{Who(_shownSide)} rolled {Shout(face)}", string.Empty, Palette.ChipColor(_shownSide));
            }

            return;
        }

        var side = match.ToMove;
        var who = Who(side);
        var swatch = Palette.ChipColor(side);

        switch (SeatToMove(match))
        {
            case Seat.Bot:
                Hud.SetStatus($"{who} is thinking...", string.Empty, swatch);
                return;

            case Seat.Remote when LocalHumans == 0:
                Hud.SetStatus($"{who} ({side}) to move", "You are watching. Flick right-drag to orbit; a still release stops.", swatch);
                return;

            case Seat.Remote:
                Hud.SetStatus($"{who}'s turn", "Waiting for the other player...", swatch);
                return;

            case Seat.Replay:
                Hud.SetStatus($"Replay: {side} to move", "Esc opens the menu.", swatch);
                return;

            case Seat.Human:
            default:
                break;
        }

        switch (match.Phase)
        {
            case MatchPhase.AwaitingSelection:
                Hud.SetStatus(who == "You" ? "Your turn: pick a chip" : $"{who}: pick a chip", "Click one of your chips to roll for it. Hover first to see the odds.", swatch);
                break;

            case MatchPhase.AwaitingRoll:
                Hud.SetStatus($"Rolling for the chip on {match.Selected}...", string.Empty, swatch);
                break;

            case MatchPhase.AwaitingMove:
                Hud.SetStatus($"{who} rolled {Shout(match.Rolled)}", "Click a marked square to move.", swatch);
                break;

            case MatchPhase.Finished:
            default:
                break;
        }
    }

    /// <summary>
    /// The chip the player is weighing up: the hovered own chip, else the selected one. Only
    /// while a local player is choosing; bots and remote players do not need the help.
    /// </summary>
    /// <summary>Dev: behave as if the mouse were over <paramref name="square"/>.</summary>
    public void PreviewHover(Square square) => _hovered = square;

    private Square? FocusedChip(Match match)
    {
        if (match.Phase is not (MatchPhase.AwaitingSelection or MatchPhase.AwaitingRoll) || !HumanMayAct(out _))
        {
            return null;
        }

        return _hovered is { } hovered && match.Board[hovered] is { } chip && chip.Side == match.ToMove
            ? hovered
            : match.Selected;
    }

    /// <summary>Whether clicking <paramref name="square"/> would do something for the local player now.</summary>
    private bool IsActionable(Square square)
    {
        if (!HumanMayAct(out var match))
        {
            return false;
        }

        switch (match.Phase)
        {
            case MatchPhase.AwaitingSelection or MatchPhase.AwaitingRoll:
                return match.Board[square] is { } chip && chip.Side == match.ToMove;

            case MatchPhase.AwaitingMove:
                foreach (var move in match.LegalMoves)
                {
                    if (move.To == square)
                    {
                        return true;
                    }
                }

                return false;

            default:
                return false;
        }
    }

    private static string Shout(PieceKind? kind) => kind?.ToString().ToUpperInvariant() ?? "?";

    private int LocalHumans => (_seats[0] == Seat.Human ? 1 : 0) + (_seats[1] == Seat.Human ? 1 : 0);

    /// <summary>How the status line names a side: "You" when there is exactly one local player.</summary>
    private string Who(Side side) => _seats[(int)side] switch
    {
        Seat.Human when LocalHumans == 1 => "You",
        Seat.Bot when LocalHumans == 0 => $"{side} ({BotLevel} bot)",
        Seat.Bot => $"Bot ({BotLevel})",
        Seat.Remote => Net.NameOf(side) ?? side.ToString(),
        _ => side.ToString()
    };

    private GameOverText GameOver(MatchResult? result)
    {
        var plies = _match?.Ply ?? 0;
        var detail = $"{ResultText(result)} {plies} plies.";

        if (result?.Winner is not { } winner)
        {
            return new GameOverText("DRAW", detail);
        }

        // Exactly one player on this machine (vs bot or over LAN): speak to them.
        var mine = (_seats[0] == Seat.Human) ^ (_seats[1] == Seat.Human)
            ? (Side?)(_seats[0] == Seat.Human ? Side.White : Side.Black)
            : null;

        return mine switch
        {
            { } me when me == winner => new GameOverText("YOU WIN", detail),
            { } => new GameOverText("YOU LOSE", detail),
            null => new GameOverText($"{winner.ToString().ToUpperInvariant()} WINS", detail)
        };
    }

    private static bool HasEvent<T>(IReadOnlyList<GameEvent> events)
        where T : GameEvent
    {
        foreach (var gameEvent in events)
        {
            if (gameEvent is T)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What a roll without moves does under <paramref name="rules"/>, for odds and risk labels.</summary>
    private static string StuckWord(RuleSet rules, bool upper)
    {
        var word = rules.StuckRule switch
        {
            StuckChipRule.ForfeitTurn => "turn lost",
            StuckChipRule.Reroll => "reroll",
            _ => "dies"
        };

        return upper ? word.ToUpperInvariant() : word;
    }

    /// <summary>Only matches this machine starts can be restarted from here.</summary>
    /// <remarks>
    /// Spectators did not play, so they get no "Play again"; a LAN client whose host has gone has
    /// nobody to play again with.
    /// </remarks>
    private bool CanPlayAgain => Array.IndexOf(_seats, Seat.Remote) < 0 || Net.IsHost || (Net.HasPeer && !Net.IsSpectator);

    private bool HumanMayAct([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Match? match)
    {
        match = _match;
        return match is not null
               && !_forfeited
               && match.Phase != MatchPhase.Finished
               && SeatToMove(match) == Seat.Human
               && !View.IsBusy
               && !Hud.MenuVisible;
    }

    private Seat SeatToMove(Match match) => _seats[(int)match.ToMove];

    private string ResultText(MatchResult? result) => result switch
    {
        { Winner: { } winner, Reason: MatchEndReason.Annihilation } => $"{winner} wins! Every enemy chip is gone.",
        { Reason: MatchEndReason.QuietLimit } => string.Create(CultureInfo.InvariantCulture, $"Draw: {Rules.QuietPlyLimit} plies without a capture or a destroyed chip."),
        _ => "Match over."
    };

    private string Describe(Side side) => _seats[(int)side] switch
    {
        // Over the LAN both players have names; at one screen "Player" says enough.
        Seat.Human when _seats[(int)side.Opponent] == Seat.Remote => Net.LocalNickname,
        Seat.Human => "Player",
        Seat.Bot => $"Bot ({BotLevel})",
        Seat.Replay => "Replay",
        _ => Net.NameOf(side) ?? "Remote player"
    };
}
