using System;
using System.Collections.Generic;
using System.Globalization;
using DiceChess.Core;
using DiceChess.Core.Bots;
using DiceChess.Core.Lobby;
using DiceChess.Net;
using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess.View;

public enum MenuChoice
{
    VsBotAsWhite,
    VsBotAsBlack,
    Hotseat,
    BotVsBot,
    HostLan,
    JoinLan,

    /// <summary>Connect to a LAN game only to watch it.</summary>
    WatchLan,
    Quit
}

/// <summary>What the game-over panel says: a big title and one line of detail.</summary>
public readonly record struct GameOverText(string Title, string Detail);

/// <summary>
/// Screen overlay. Layout: status and roll button top centre, the die top left, counts and log in
/// a right-hand column, so nothing sits on the board itself.
/// </summary>
public sealed partial class Hud : CanvasLayer
{
    private const int LogLines = 8;
    private const float ColumnWidth = 290f;

    private static readonly Color Accent = new(0.95f, 0.62f, 0.18f);
    private static readonly Color Danger = new(1.0f, 0.36f, 0.30f);
    private static readonly Color Muted = new(1f, 1f, 1f, 0.62f);

    private readonly Label _status = NewLabel(26);
    private readonly Label _hint = NewLabel(15);

    private readonly StyleBoxFlat _swatchStyle = new()
    {
        BorderColor = new Color(1f, 1f, 1f, 0.6f),
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 9,
        CornerRadiusTopRight = 9,
        CornerRadiusBottomLeft = 9,
        CornerRadiusBottomRight = 9
    };

    private readonly Panel _swatch = new()
    {
        CustomMinimumSize = new Vector2(18, 18),
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
    };

    private readonly Label _counts = NewLabel(17);
    private readonly Label _quiet = NewLabel(14);
    private readonly Label _log = NewLabel(13);
    private readonly Label _netStatus = NewLabel(14);
    private readonly Label _dieFocus = NewLabel(13);

    private readonly Button _roll = new()
    {
        Text = "Roll the die  [Space]",
        CustomMinimumSize = new Vector2(280, 48),
        SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
    };

    private readonly Control _menu = new()
    {
        MouseFilter = Control.MouseFilterEnum.Stop
    };

    private readonly Label _menuError = NewLabel(14);

    private readonly Control _waiting = new()
    {
        MouseFilter = Control.MouseFilterEnum.Stop,
        Visible = false
    };

    private readonly Label _waitingText = NewLabel(18);

    private readonly Control _gameOver = new()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore,
        Visible = false
    };

    private readonly Label _gameOverTitle = NewLabel(48);
    private readonly Label _gameOverDetail = NewLabel(17);

    private readonly Button _resume = new()
    {
        Text = "Resume match  [Esc]",
        Visible = false
    };

    private readonly LineEdit _address = new()
    {
        PlaceholderText = "or type an IP address",
        CustomMinimumSize = new Vector2(220, 40),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
    };

    /// <summary>Name shown to the other player; one field in the menu, one in the lobby list.</summary>
    private readonly LineEdit _nickname = NicknameField();

    private readonly LineEdit _lobbyNickname = NicknameField();

    private readonly Control _lobby = new()
    {
        MouseFilter = Control.MouseFilterEnum.Stop,
        Visible = false
    };

    private readonly VBoxContainer _lobbyList = new();
    private readonly Label _lobbyError = NewLabel(14);

    private readonly OptionButton _level = new()
    {
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
    };

    private readonly OptionButton _rules = new()
    {
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        TooltipText = "What happens when the rolled class has no legal move. Applies from the next match; over the LAN the host's choice counts."
    };

    private readonly Button _forfeit = new()
    {
        Text = "Forfeit",
        TooltipText = "Give up this match. The opponent wins.",
        Visible = false,
        CustomMinimumSize = new Vector2(120, 40)
    };

    private readonly OptionButton _board = new()
    {
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
    };

    private readonly CheckButton _inlay = new()
    {
        Text = "Metal inlay between squares"
    };

    private readonly Button _again = new()
    {
        Text = "Play again",
        CustomMinimumSize = new Vector2(0, 44),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
    };

    private readonly Queue<string> _logLines = new();
    private readonly List<Control> _playPanels = [];
    private readonly Dictionary<PieceKind, OddsRow> _odds = [];

    public event Action? RollPressed;

    /// <summary>The player picked another board look in the menu.</summary>
    public event Action<BoardStyle>? BoardStyleChosen;

    /// <summary>The player picked what happens to a chip without a move.</summary>
    public event Action<StuckChipRule>? StuckRuleChosen;

    /// <summary>The player gives up the running match.</summary>
    public event Action? ForfeitPressed;

    /// <summary>The player switched the metal inlay on or off.</summary>
    public event Action<bool>? InlayToggled;

    /// <summary>Bot strength picked in the menu.</summary>
    public event Action<BotLevel>? BotLevelChosen;

    public event Action<MenuChoice>? MenuChosen;

    public event Action? RematchPressed;

    public event Action? ResumePressed;

    /// <summary>The player gave up waiting for a LAN opponent.</summary>
    public event Action? WaitingCancelled;

    /// <summary>The LAN game list opened (true) or closed (false): listen for hosts meanwhile.</summary>
    public event Action<bool>? LobbyBrowsing;

    /// <summary>The player changed their name.</summary>
    public event Action<string>? NicknameChanged;

    /// <summary>Address of the game to join, picked from the list or typed (or preset by dev start modes).</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The player's name for LAN games, cleaned.</summary>
    public string Nickname
    {
        get => LobbyAnnouncement.CleanNickname(_nickname.Text);
        set
        {
            _nickname.Text = value;
            _lobbyNickname.Text = value;
        }
    }

    /// <summary>Strength of every bot in matches started from the menu.</summary>
    public BotLevel BotLevel
    {
        get => (BotLevel)_level.Selected;
        set => _level.Selected = (int)value;
    }

    public bool MenuVisible => _menu.Visible;

    /// <summary>Show saved look choices in the menu without raising the change events.</summary>
    /// <summary>Show the saved stuck-chip rule without raising the change event.</summary>
    public void ShowRules(StuckChipRule rule) => _rules.Selected = (int)rule;

    public void ShowLook(BoardStyle style, bool inlay)
    {
        _board.Selected = (int)style;
        _inlay.SetPressedNoSignal(inlay);
    }

    public override void _Ready()
    {
        var root = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = BuildTheme()
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        BuildStatus(root);
        BuildDie(root);
        BuildRightColumn(root);

        var help = NewLabel(13, "Right-drag: orbit    Wheel: zoom    R: reset view    F11: fullscreen    Esc: menu");
        help.Modulate = new Color(1, 1, 1, 0.45f);
        help.HorizontalAlignment = HorizontalAlignment.Center;
        help.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        help.OffsetTop = -30;
        help.OffsetBottom = -8;
        root.AddChild(help);
        _playPanels.Add(help);

        SetRollEnabled(false);
        ShowPlayPanels(false);

        BuildMenu(root);
        BuildWaiting(root);
        BuildGameOver(root);
        NoKeyboardFocus(root);
    }

    /// <summary>Space is the roll key; a focused button would take it instead.</summary>
    private static void NoKeyboardFocus(Node node)
    {
        if (node is BaseButton button)
        {
            button.FocusMode = Control.FocusModeEnum.None;
        }

        foreach (var child in node.GetChildren())
        {
            NoKeyboardFocus(child);
        }
    }

    /// <param name="status">Headline: whose turn and what to do.</param>
    /// <param name="hint">One line of how.</param>
    /// <param name="side">Colour swatch next to the headline; none when null.</param>
    public void SetStatus(string status, string hint, Color? side)
    {
        _status.Text = status;
        _hint.Text = hint;
        _hint.Visible = hint.Length > 0;
        _swatch.Visible = side is not null;
        _swatchStyle.BgColor = side ?? Colors.Transparent;
    }

    /// <summary>
    /// The die's odds, plus what each face would do to the chip on <paramref name="focus"/>:
    /// <paramref name="movesPerFace"/> holds its legal move count per <see cref="PieceKind"/>.
    /// </summary>
    /// <param name="stuckOutcome">What a face without moves does under the current rules, e.g. "DIES".</param>
    public void SetDie(WeightedDie die, PieceKind? highlight, Square? focus, ReadOnlySpan<int> movesPerFace, string stuckOutcome)
    {
        var showOutcome = focus is not null && movesPerFace.Length == PieceKinds.Count;
        _dieFocus.Text = focus is { } at ? $"If the chip on {at} rolls..." : "Hover a chip to see what each face does.";

        foreach (var kind in PieceKinds.All)
        {
            var row = _odds[kind];
            var probability = die.Probability(kind);
            var lit = highlight == kind;
            row.Name.Text = kind.ToString();
            row.Percent.Text = string.Create(CultureInfo.InvariantCulture, $"{probability * 100:0.#}%");
            row.Bar.CustomMinimumSize = new Vector2(MathF.Max(2f, (float)(probability * 180.0)), 12);
            row.Bar.Color = lit ? new Color(1f, 0.45f, 0.15f) : new Color(0.9f, 0.75f, 0.35f, 0.8f);
            row.Name.Modulate = lit ? new Color(1f, 0.8f, 0.4f) : Colors.White;

            if (!showOutcome)
            {
                row.Outcome.Text = string.Empty;
                continue;
            }

            var moves = movesPerFace[(int)kind];
            row.Outcome.Text = moves switch
            {
                0 => stuckOutcome,
                1 => "1 move",
                _ => string.Create(CultureInfo.InvariantCulture, $"{moves} moves")
            };
            row.Outcome.Modulate = moves == 0 ? Danger : Muted;
        }
    }

    public void SetCounts(Match match)
    {
        _counts.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"White {match.Board.Count(Side.White)}   vs   Black {match.Board.Count(Side.Black)}");

        var limit = match.Rules.QuietPlyLimit;
        _quiet.Text = limit > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Quiet plies: {match.QuietPlies} of {limit} (then draw)")
            : "No draw limit.";
        _quiet.Modulate = limit > 0 && match.QuietPlies >= limit * 3 / 4 ? Accent : Muted;
    }

    public void SetNetStatus(string? text)
    {
        _netStatus.Text = text ?? string.Empty;
        _netStatus.Visible = text is not null;
        _waitingText.Text = text ?? "Waiting...";
    }

    public void SetRollEnabled(bool enabled)
    {
        _roll.Disabled = !enabled;
        _roll.Visible = enabled;
    }

    public void Log(string line)
    {
        _logLines.Enqueue(line);

        while (_logLines.Count > LogLines)
        {
            _logLines.Dequeue();
        }

        _log.Text = string.Join('\n', _logLines);
    }

    public void ClearLog()
    {
        _logLines.Clear();
        _log.Text = string.Empty;
    }

    public void ShowMenu(bool visible)
    {
        _menu.Visible = visible;
        _menuError.Visible = false;
        ShowLobby(false);

        // Nothing in the menu may keep keyboard focus once it closes, or Space would press it.
        _address.ReleaseFocus();
        _nickname.ReleaseFocus();
        _lobbyNickname.ReleaseFocus();
    }

    /// <summary>Red line under the LAN buttons, e.g. when hosting or joining failed.</summary>
    public void SetMenuError(string text)
    {
        _menuError.Text = text;
        _menuError.Visible = true;
        _lobbyError.Text = text;
        _lobbyError.Visible = true;
    }

    /// <summary>Fill the LAN game list with what the browser currently sees.</summary>
    public void ShowLobbies(IReadOnlyList<LobbyEntry> lobbies)
    {
        foreach (var child in _lobbyList.GetChildren())
        {
            child.QueueFree();
        }

        if (lobbies.Count == 0)
        {
            var searching = NewLabel(15, "Looking for games on your network...");
            searching.Modulate = Muted;
            _lobbyList.AddChild(searching);
            return;
        }

        foreach (var lobby in lobbies)
        {
            var game = lobby.Announcement;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            var label = NewLabel(17, game.IsOpen ? $"{game.Nickname} is waiting" : $"{game.Nickname} vs {game.Opponent}");
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            label.TooltipText = lobby.Address;
            label.MouseFilter = Control.MouseFilterEnum.Pass;
            row.AddChild(label);

            if (!lobby.IsCompatible)
            {
                var other = NewLabel(14, $"needs version {game.Version}");
                other.Modulate = Muted;
                row.AddChild(other);
                _lobbyList.AddChild(row);
                continue;
            }

            var address = lobby.Address;

            if (game.IsOpen)
            {
                row.AddChild(LobbyButton("Join", () => Join(address, MenuChoice.JoinLan)));
            }

            row.AddChild(LobbyButton("Watch", () => Join(address, MenuChoice.WatchLan)));
            _lobbyList.AddChild(row);
        }
    }

    /// <summary>The "waiting for an opponent" panel, with the network status as its text.</summary>
    public void ShowWaiting(bool visible) => _waiting.Visible = visible;

    /// <summary>Show the resume entry while a match is in progress behind the menu.</summary>
    public void SetResumeAvailable(bool available) => _resume.Visible = available;

    /// <summary>Offer "Forfeit" while a local player has a match running.</summary>
    public void SetForfeitAvailable(bool available) => _forfeit.Visible = available;

    /// <summary>The in-match panels; hidden until there is a match to describe.</summary>
    public void ShowPlayPanels(bool visible)
    {
        foreach (var panel in _playPanels)
        {
            panel.Visible = visible;
        }
    }

    /// <summary>Fades in after a beat, so the final explosion is seen first.</summary>
    /// <param name="text">What to say; null hides the panel.</param>
    /// <param name="canPlayAgain">
    /// Offer "Play again": not to spectators, who did not play, nor to LAN clients, as only the
    /// host starts matches.
    /// </param>
    /// <param name="delay">Seconds before the panel fades in, so the board's last moment stays visible.</param>
    public void ShowGameOver(GameOverText? text, bool canPlayAgain = true, double delay = 0.9)
    {
        _again.Visible = canPlayAgain;
        SetPlayAgain("Play again", enabled: true);

        if (text is not { } shown)
        {
            _gameOver.Visible = false;
            return;
        }

        _gameOverTitle.Text = shown.Title;
        _gameOverDetail.Text = shown.Detail;
        _gameOver.Visible = true;
        _gameOver.Modulate = new Color(1, 1, 1, 0);
        var fade = _gameOver.CreateTween();
        fade.TweenInterval(delay);
        fade.TweenProperty(_gameOver, CanvasItem.PropertyName.Modulate.ToString(), Colors.White, 0.35);
    }

    private void BuildStatus(Control root)
    {
        var column = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(460, 0)
        };
        column.AddThemeConstantOverride("separation", 4);

        var headline = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        headline.AddThemeConstantOverride("separation", 10);
        _swatch.AddThemeStyleboxOverride("panel", _swatchStyle);
        headline.AddChild(_swatch);
        headline.AddChild(_status);
        column.AddChild(headline);

        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.Modulate = new Color(1, 1, 1, 0.75f);
        column.AddChild(_hint);

        var top = Panel(column);
        top.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var stack = TopCentred(root, 14);
        stack.AddChild(top);
        _playPanels.Add(top);

        // The roll button hangs under the status, away from the board's file letters.
        _roll.AddThemeFontSizeOverride("font_size", 20);
        _roll.AddThemeStyleboxOverride("normal", ButtonStyle(Accent.Darkened(0.25f)));
        _roll.AddThemeStyleboxOverride("hover", ButtonStyle(Accent));
        _roll.AddThemeStyleboxOverride("pressed", ButtonStyle(Accent.Darkened(0.45f)));
        _roll.AddThemeColorOverride("font_color", new Color(0.08f, 0.05f, 0.02f));
        _roll.AddThemeColorOverride("font_hover_color", new Color(0.08f, 0.05f, 0.02f));
        _roll.Pressed += () => RollPressed?.Invoke();
        stack.AddChild(_roll);
    }

    private void BuildDie(Control root)
    {
        var column = new VBoxContainer();
        column.AddChild(NewLabel(18, "The die"));
        _dieFocus.Modulate = Muted;
        column.AddChild(_dieFocus);

        var grid = new GridContainer
        {
            Columns = 4
        };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 3);

        foreach (var kind in PieceKinds.All)
        {
            var name = NewLabel(15);
            name.CustomMinimumSize = new Vector2(64, 0);
            var percent = NewLabel(15);
            percent.HorizontalAlignment = HorizontalAlignment.Right;
            percent.CustomMinimumSize = new Vector2(52, 0);
            var bar = new ColorRect
            {
                CustomMinimumSize = new Vector2(0, 12),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            var outcome = NewLabel(14);
            outcome.CustomMinimumSize = new Vector2(64, 0);
            grid.AddChild(name);
            grid.AddChild(percent);
            grid.AddChild(bar);
            grid.AddChild(outcome);
            _odds[kind] = new OddsRow(name, percent, bar, outcome);
        }

        column.AddChild(grid);
        var panel = Panel(column);
        panel.Position = new Vector2(16, 16);
        root.AddChild(panel);
        _playPanels.Add(panel);
    }

    private void BuildRightColumn(Control root)
    {
        var info = new VBoxContainer();
        info.AddChild(_counts);
        _quiet.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.AddChild(_quiet);
        _netStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _netStatus.Modulate = Accent;
        _netStatus.Visible = false;
        info.AddChild(_netStatus);

        _log.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _log.Modulate = new Color(1, 1, 1, 0.8f);

        var column = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(ColumnWidth, 0)
        };
        column.AddThemeConstantOverride("separation", 8);
        column.AddChild(Panel(info));
        column.AddChild(Panel(_log));
        column.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        column.GrowHorizontal = Control.GrowDirection.Begin;
        column.Position = new Vector2(-16 - ColumnWidth, 16);
        root.AddChild(column);
        _playPanels.Add(column);
    }

    private void BuildMenu(Control root)
    {
        _menu.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _menu.AddChild(Dim(0.65f));

        var list = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(400, 0)
        };
        list.AddThemeConstantOverride("separation", 10);
        var title = NewLabel(44, "DICE CHESS");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        list.AddChild(title);
        var subtitle = NewLabel(15, "Click a chip. The die decides how it moves.");
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        subtitle.Modulate = Muted;
        list.AddChild(subtitle);
        list.AddChild(new HSeparator());

        _resume.CustomMinimumSize = new Vector2(0, 40);
        _resume.AddThemeFontSizeOverride("font_size", 18);
        _resume.Pressed += () => ResumePressed?.Invoke();
        _resume.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _forfeit.AddThemeFontSizeOverride("font_size", 18);
        _forfeit.AddThemeColorOverride("font_color", Danger);
        _forfeit.AddThemeColorOverride("font_hover_color", Danger.Lightened(0.3f));
        _forfeit.Pressed += () => ForfeitPressed?.Invoke();
        var running = new HBoxContainer();
        running.AddThemeConstantOverride("separation", 10);
        running.AddChild(_resume);
        running.AddChild(_forfeit);
        list.AddChild(running);

        var primary = AddMenuButton(list, "Play vs Bot as White", MenuChoice.VsBotAsWhite);
        primary.AddThemeStyleboxOverride("normal", ButtonStyle(Accent.Darkened(0.25f)));
        primary.AddThemeStyleboxOverride("hover", ButtonStyle(Accent));
        primary.AddThemeColorOverride("font_color", new Color(0.08f, 0.05f, 0.02f));
        primary.AddThemeColorOverride("font_hover_color", new Color(0.08f, 0.05f, 0.02f));
        AddMenuButton(list, "Play vs Bot as Black", MenuChoice.VsBotAsBlack);

        var levelRow = new HBoxContainer();
        levelRow.AddThemeConstantOverride("separation", 10);
        levelRow.AddChild(NewLabel(16, "Bot strength"));
        _level.AddItem("Easy - random", (int)BotLevel.Easy);
        _level.AddItem("Medium - looks 1 round ahead", (int)BotLevel.Medium);
        _level.AddItem("Hard - looks 2 rounds ahead", (int)BotLevel.Hard);
        _level.Selected = (int)BotLevel.Medium;
        _level.CustomMinimumSize = new Vector2(0, 36);
        _level.ItemSelected += index => BotLevelChosen?.Invoke((BotLevel)(int)index);
        levelRow.AddChild(_level);
        list.AddChild(levelRow);

        var boardRow = new HBoxContainer();
        boardRow.AddThemeConstantOverride("separation", 10);
        boardRow.AddChild(NewLabel(16, "Board"));
        _board.AddItem("Walnut and maple", (int)BoardStyle.Wood);
        _board.AddItem("Marble", (int)BoardStyle.Marble);
        _board.CustomMinimumSize = new Vector2(0, 36);
        _board.ItemSelected += index => BoardStyleChosen?.Invoke((BoardStyle)(int)index);
        boardRow.AddChild(_board);
        list.AddChild(boardRow);

        var rulesRow = new HBoxContainer();
        rulesRow.AddThemeConstantOverride("separation", 10);
        rulesRow.AddChild(NewLabel(16, "No move?"));
        _rules.AddItem("The chip is destroyed (classic)", (int)StuckChipRule.Destroy);
        _rules.AddItem("The turn is lost", (int)StuckChipRule.ForfeitTurn);
        _rules.AddItem("Roll again", (int)StuckChipRule.Reroll);
        _rules.Selected = (int)StuckChipRule.Destroy;
        _rules.CustomMinimumSize = new Vector2(0, 36);
        _rules.ItemSelected += index => StuckRuleChosen?.Invoke((StuckChipRule)(int)index);
        rulesRow.AddChild(_rules);
        list.AddChild(rulesRow);

        _inlay.ButtonPressed = true;
        _inlay.Toggled += on => InlayToggled?.Invoke(on);
        list.AddChild(_inlay);

        list.AddChild(new HSeparator());
        AddMenuButton(list, "Two players, one screen", MenuChoice.Hotseat);
        AddMenuButton(list, "Watch Bot vs Bot", MenuChoice.BotVsBot);
        list.AddChild(new HSeparator());
        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 10);
        nameRow.AddChild(NewLabel(16, "Your name"));
        nameRow.AddChild(_nickname);
        list.AddChild(nameRow);
        _nickname.TextChanged += text => OnNicknameEdited(text, _lobbyNickname);

        var lan = new HBoxContainer();
        lan.AddThemeConstantOverride("separation", 10);
        var host = new Button
        {
            Text = "Host LAN game",
            TooltipText = "Open a game others on your network can join. You play White.",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 42)
        };
        host.AddThemeFontSizeOverride("font_size", 18);
        host.Pressed += () => MenuChosen?.Invoke(MenuChoice.HostLan);
        lan.AddChild(host);
        var find = new Button
        {
            Text = "Find LAN games",
            TooltipText = "List the games open on your network. You play Black.",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 42)
        };
        find.AddThemeFontSizeOverride("font_size", 18);
        find.Pressed += () => ShowLobby(true);
        lan.AddChild(find);
        list.AddChild(lan);

        _menuError.Modulate = Danger;
        _menuError.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _menuError.Visible = false;
        list.AddChild(_menuError);

        list.AddChild(new HSeparator());
        var rules = NewLabel(14,
            "Each turn: click one of your chips and the die rolls for it. Hover first to see what each "
            + "face would do. The die is weighted like an army: Pawn 50%, Knight, Bishop and Rook 12.5% "
            + "each, Queen and King 6.25%. The chip moves once as the rolled class. If that class has no "
            + "legal move from where it stands, \"No move?\" above decides: the chip is destroyed, the "
            + "turn is lost, or the die rolls again. Pawns move forward only, and two squares from your "
            + "back two ranks. No check, no king: wipe out every enemy chip to win.");
        rules.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rules.Modulate = Muted;
        rules.Visible = false;
        var howTo = new Button
        {
            Text = "How to play",
            ToggleMode = true,
            CustomMinimumSize = new Vector2(0, 34)
        };
        howTo.Toggled += on => rules.Visible = on;
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 10);
        howTo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottom.AddChild(howTo);
        var quit = new Button
        {
            Text = "Quit",
            CustomMinimumSize = new Vector2(110, 34)
        };
        quit.Pressed += () => MenuChosen?.Invoke(MenuChoice.Quit);
        bottom.AddChild(quit);
        list.AddChild(bottom);
        list.AddChild(rules);
        var version = NewLabel(12, $"Version {GameVersion.Current}");
        version.HorizontalAlignment = HorizontalAlignment.Right;
        version.Modulate = new Color(1, 1, 1, 0.35f);
        list.AddChild(version);

        var panel = Panel(list, opaque: true);
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        _menu.AddChild(panel);
        root.AddChild(_menu);
        BuildLobby(root);
    }

    /// <summary>The LAN game list: open games found by broadcast, plus a typed-address fallback.</summary>
    private void BuildLobby(Control root)
    {
        _lobby.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _lobby.AddChild(Dim(0.65f));

        var list = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(460, 0)
        };
        list.AddThemeConstantOverride("separation", 10);
        var title = NewLabel(30, "LAN GAMES");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        list.AddChild(title);

        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 10);
        nameRow.AddChild(NewLabel(16, "Join as"));
        nameRow.AddChild(_lobbyNickname);
        list.AddChild(nameRow);
        _lobbyNickname.TextChanged += text => OnNicknameEdited(text, _nickname);

        list.AddChild(new HSeparator());
        _lobbyList.AddThemeConstantOverride("separation", 6);
        _lobbyList.CustomMinimumSize = new Vector2(0, 120);
        list.AddChild(_lobbyList);
        ShowLobbies([]);
        list.AddChild(new HSeparator());

        var manual = new HBoxContainer();
        manual.AddThemeConstantOverride("separation", 10);
        manual.AddChild(_address);
        var joinTyped = new Button
        {
            Text = "Join",
            CustomMinimumSize = new Vector2(90, 40)
        };
        joinTyped.Pressed += () => Join(_address.Text.Trim(), MenuChoice.JoinLan);
        _address.TextSubmitted += text => Join(text.Trim(), MenuChoice.JoinLan);
        manual.AddChild(joinTyped);
        var watchTyped = new Button
        {
            Text = "Watch",
            CustomMinimumSize = new Vector2(90, 40)
        };
        watchTyped.Pressed += () => Join(_address.Text.Trim(), MenuChoice.WatchLan);
        manual.AddChild(watchTyped);
        list.AddChild(manual);

        _lobbyError.Modulate = Danger;
        _lobbyError.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lobbyError.Visible = false;
        list.AddChild(_lobbyError);

        var back = new Button
        {
            Text = "Back",
            CustomMinimumSize = new Vector2(0, 36)
        };
        back.Pressed += () => ShowLobby(false);
        list.AddChild(back);

        var panel = Panel(list, opaque: true);
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        _lobby.AddChild(panel);
        root.AddChild(_lobby);
    }

    /// <summary>Relabel the game-over "Play again" button, e.g. while waiting for the other player.</summary>
    public void SetPlayAgain(string text, bool enabled)
    {
        _again.Text = text;
        _again.Disabled = !enabled;
    }

    /// <summary>Open the LAN game list over the menu.</summary>
    public void OpenLobby()
    {
        _menu.Visible = true;
        ShowLobby(true);
    }

    private void ShowLobby(bool visible)
    {
        if (_lobby.Visible == visible)
        {
            return;
        }

        _lobby.Visible = visible;
        _lobbyError.Visible = false;
        LobbyBrowsing?.Invoke(visible);
    }

    private static Button LobbyButton(string text, Action pressed)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(90, 38)
        };
        button.Pressed += pressed;
        return button;
    }

    private void Join(string address, MenuChoice how)
    {
        if (address.Length == 0)
        {
            SetMenuError("Pick a game from the list or type the host's IP address.");
            return;
        }

        Address = address;
        MenuChosen?.Invoke(how);
    }

    /// <summary>Mirror an edit into the other name field and report it.</summary>
    private void OnNicknameEdited(string text, LineEdit other)
    {
        other.Text = text;
        NicknameChanged?.Invoke(LobbyAnnouncement.CleanNickname(text));
    }

    private static LineEdit NicknameField() => new()
    {
        MaxLength = LobbyAnnouncement.MaxNicknameLength,
        PlaceholderText = "Your name",
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(0, 36)
    };

    private void BuildWaiting(Control root)
    {
        _waiting.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _waiting.AddChild(Dim(0.5f));

        var list = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(380, 0)
        };
        list.AddThemeConstantOverride("separation", 14);
        _waitingText.HorizontalAlignment = HorizontalAlignment.Center;
        _waitingText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        list.AddChild(_waitingText);
        var cancel = new Button
        {
            Text = "Cancel",
            CustomMinimumSize = new Vector2(0, 40)
        };
        cancel.Pressed += () => WaitingCancelled?.Invoke();
        list.AddChild(cancel);

        var panel = Panel(list, opaque: true);
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        _waiting.AddChild(panel);
        root.AddChild(_waiting);
    }

    private void BuildGameOver(Control root)
    {
        _gameOver.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var list = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(420, 0)
        };
        list.AddThemeConstantOverride("separation", 12);
        _gameOverTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _gameOverDetail.HorizontalAlignment = HorizontalAlignment.Center;
        _gameOverDetail.Modulate = Muted;
        _gameOverDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        list.AddChild(_gameOverTitle);
        list.AddChild(_gameOverDetail);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        _again.Pressed += () => RematchPressed?.Invoke();
        buttons.AddChild(_again);

        var look = new Button
        {
            Text = "View board",
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        look.Pressed += () => ShowGameOver(null);
        buttons.AddChild(look);

        var menu = new Button
        {
            Text = "Main menu",
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        menu.Pressed += () =>
        {
            ShowGameOver(null);
            ShowMenu(true);
        };
        buttons.AddChild(menu);
        list.AddChild(buttons);

        // Upper third, so the board's last moments stay visible below.
        var panel = Panel(list, opaque: true);
        panel.MouseFilter = Control.MouseFilterEnum.Stop;
        panel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        TopCentred(_gameOver, 150).AddChild(panel);
        root.AddChild(_gameOver);
    }

    /// <summary>A full-width column from <paramref name="top"/> pixels down; children centre in it.</summary>
    private static VBoxContainer TopCentred(Control parent, float top)
    {
        var stack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stack.AddThemeConstantOverride("separation", 10);
        stack.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        stack.OffsetTop = top;
        parent.AddChild(stack);
        return stack;
    }

    private Button AddMenuButton(VBoxContainer list, string text, MenuChoice choice)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 42)
        };
        button.AddThemeFontSizeOverride("font_size", 18);
        button.Pressed += () => MenuChosen?.Invoke(choice);
        list.AddChild(button);
        return button;
    }

    /// <summary>Shared look for every button.</summary>
    private static Theme BuildTheme()
    {
        var theme = new Theme();
        theme.SetStylebox("normal", "Button", ButtonStyle(new Color(0.20f, 0.20f, 0.25f)));
        theme.SetStylebox("hover", "Button", ButtonStyle(new Color(0.30f, 0.30f, 0.37f)));
        theme.SetStylebox("pressed", "Button", ButtonStyle(new Color(0.14f, 0.14f, 0.18f)));
        theme.SetStylebox("disabled", "Button", ButtonStyle(new Color(0.15f, 0.15f, 0.17f, 0.6f)));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        theme.SetStylebox("normal", "OptionButton", ButtonStyle(new Color(0.20f, 0.20f, 0.25f)));
        theme.SetStylebox("hover", "OptionButton", ButtonStyle(new Color(0.30f, 0.30f, 0.37f)));
        theme.SetStylebox("pressed", "OptionButton", ButtonStyle(new Color(0.14f, 0.14f, 0.18f)));
        theme.SetStylebox("focus", "OptionButton", new StyleBoxEmpty());
        // Every state a toggle can be in needs the same content margins, or the control shifts
        // when it changes state. hover_pressed is the one easily forgotten: without it, a toggled
        // button under the mouse falls back to the engine's style and its different padding.
        theme.SetStylebox("hover_pressed", "Button", ButtonStyle(new Color(0.24f, 0.24f, 0.30f)));
        theme.SetStylebox("hover_pressed", "OptionButton", ButtonStyle(new Color(0.30f, 0.30f, 0.37f)));

        // Switches sit flat on the panel; hover only lightens the row, padding never changes.
        var flat = ButtonStyle(new Color(0f, 0f, 0f, 0f));
        var lit = ButtonStyle(new Color(1f, 1f, 1f, 0.06f));

        foreach (var state in (ReadOnlySpan<string>)["normal", "pressed", "disabled"])
        {
            theme.SetStylebox(state, "CheckButton", flat);
        }

        theme.SetStylebox("hover", "CheckButton", lit);
        theme.SetStylebox("hover_pressed", "CheckButton", lit);
        theme.SetStylebox("focus", "CheckButton", new StyleBoxEmpty());
        theme.SetColor("font_pressed_color", "CheckButton", Colors.White);
        theme.SetColor("font_hover_pressed_color", "CheckButton", Colors.White);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Accent);
        return theme;
    }

    private static StyleBoxFlat ButtonStyle(Color color) => new()
    {
        BgColor = color,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        ContentMarginLeft = 14,
        ContentMarginRight = 14,
        ContentMarginTop = 6,
        ContentMarginBottom = 6
    };

    private static ColorRect Dim(float alpha)
    {
        var dim = new ColorRect
        {
            Color = new Color(0, 0, 0, alpha),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return dim;
    }

    private static PanelContainer Panel(Control content, bool opaque = false)
    {
        var style = new StyleBoxFlat
        {
            BgColor = opaque ? new Color(0.07f, 0.07f, 0.09f, 0.94f) : new Color(0.05f, 0.05f, 0.07f, 0.74f),
            BorderColor = new Color(1f, 1f, 1f, 0.10f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 12,
            ContentMarginBottom = 12
        };

        var panel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        panel.AddThemeStyleboxOverride("panel", style);
        panel.AddChild(content);
        return panel;
    }

    private static Label NewLabel(int size, string text = "")
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    private readonly record struct OddsRow(Label Name, Label Percent, ColorRect Bar, Label Outcome);
}
