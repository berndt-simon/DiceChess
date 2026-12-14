using System.IO;
using DiceChess.Core;
using DiceChess.Net;
using DiceChess.View;
using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess;

/// <summary>Scene root. Builds the world in code and wires the pieces together.</summary>
public sealed partial class Main : Node3D
{
	private readonly CameraRig _rig = new() { Name = "CameraRig" };
	private readonly Hud _hud = new() { Name = "Hud" };
	private readonly Preferences _preferences = Preferences.Load();

	// Fixed name: RPCs address the node by path, which must match on host and client.
	private readonly NetSession _net = new() { Name = "Net" };
	private readonly LobbyBrowser _browser = new() { Name = "LobbyBrowser" };
	private readonly MatchDirector _director = new() { Name = "Director" };

	public override void _Ready()
	{
		BuildEnvironment();

		var board = new BoardView { Name = "Board", Rig = _rig };
		AddChild(_rig);
		AddChild(board);
		AddChild(_hud);
		AddChild(_net);
		AddChild(_browser);
		AddChild(_director);
		_rig.FaceSide(Side.White, instant: true);

		_director.Attach(board, _hud, _net);
		_hud.MenuChosen += OnMenuChosen;
		_hud.WaitingCancelled += () =>
		{
			_net.Close();
			_hud.ShowWaiting(false);
			_hud.ShowMenu(true);
		};
		// Saved choices first; command-line options override them for this run only.
		var style = DevOptions.Board ?? _preferences.BoardStyle;
		board.SetStyle(style);
		board.SetInlay(_preferences.Inlay);
		_hud.ShowLook(style, _preferences.Inlay);
		_hud.BotLevel = DevOptions.Level ?? _preferences.BotLevel;
		_director.BotLevel = _hud.BotLevel;

		_hud.BoardStyleChosen += chosen =>
		{
			board.SetStyle(chosen);
			_preferences.BoardStyle = chosen;
			_preferences.Save();
		};
		_hud.InlayToggled += on =>
		{
			board.SetInlay(on);
			_preferences.Inlay = on;
			_preferences.Save();
		};
		_director.Rules = RuleSet.For(_preferences.StuckRule);
		_hud.ShowRules(_preferences.StuckRule);
		_hud.StuckRuleChosen += rule =>
		{
			_director.Rules = RuleSet.For(rule);
			_preferences.StuckRule = rule;
			_preferences.Save();
		};
		_hud.ForfeitPressed += _director.ForfeitByLocalPlayer;

		_hud.BotLevelChosen += level =>
		{
			_preferences.BotLevel = level;
			_preferences.Save();
		};

		// LAN: a name to show the other side, and the list of open games while it is on screen.
		_hud.Nickname = DevOptions.Nickname ?? _preferences.Nickname ?? System.Environment.MachineName;
		_hud.NicknameChanged += name =>
		{
			_preferences.Nickname = name;
			_preferences.Save();
		};
		_browser.LobbiesChanged += _hud.ShowLobbies;
		_hud.LobbyBrowsing += browsing =>
		{
			if (!browsing)
			{
				_browser.Stop();
			}
			else if (!_browser.Start())
			{
				_hud.SetMenuError($"Cannot listen for LAN games on UDP port {LobbyBeacon.DiscoveryPort}. Is another copy of the game looking already? You can still type an address.");
			}
		};

		if (DevCapture.FromCommandLine() is { } capture)
		{
			AddChild(capture);
		}

		string? replayError = null;

		if (DevOptions.ReplayPath is { } replayPath)
		{
			try
			{
				_director.StartReplay(Replay.Parse(File.ReadAllText(replayPath)));
				return;
			}
			catch (System.Exception exception) when (exception is IOException or System.FormatException)
			{
				GD.PushError($"Cannot replay {replayPath}: {exception.Message}");
				replayError = $"Cannot play {Path.GetFileName(replayPath)}: {exception.Message}";
			}
		}

		switch (DevOptions.StartMode)
		{
			case "bot":
				_director.StartMatch(Seat.Human, Seat.Bot);
				break;
			case "bot-black":
				_director.StartMatch(Seat.Bot, Seat.Human);
				break;
			case "hotseat":
				_director.StartMatch(Seat.Human, Seat.Human);
				break;
			case "botvbot":
				_director.StartMatch(Seat.Bot, Seat.Bot);
				break;
			case "find":
				_hud.OpenLobby();
				break;
			case "host":
				OnMenuChosen(MenuChoice.HostLan);
				break;
			case "join":
			case "watch":
				_hud.Address = DevOptions.Address;
				OnMenuChosen(DevOptions.StartMode == "join" ? MenuChoice.JoinLan : MenuChoice.WatchLan);
				break;
			default:
				_hud.ShowMenu(true);
				break;
		}

		if (DevOptions.Hover is { } hover)
		{
			_director.PreviewHover(Replay.ParseSquare(hover));
		}

		if (DevOptions.ForfeitAfter > 0)
		{
			GetTree().CreateTimer(DevOptions.ForfeitAfter).Timeout += _director.ForfeitByLocalPlayer;
		}

		if (replayError is not null)
		{
			_hud.SetMenuError(replayError);
		}
	}

	/// <summary>F11 toggles exclusive fullscreen: one full-screen window, the least overhead.</summary>
	public override void _Input(InputEvent @event)
	{
		if (@event is not InputEventKey { Keycode: Key.F11, Pressed: true, Echo: false })
		{
			return;
		}

		var fullscreen = DisplayServer.WindowGetMode() is DisplayServer.WindowMode.ExclusiveFullscreen or DisplayServer.WindowMode.Fullscreen;
		DisplayServer.WindowSetMode(fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.ExclusiveFullscreen);
		GetViewport().SetInputAsHandled();
	}

	private void OnMenuChosen(MenuChoice choice)
	{
		_director.BotLevel = _hud.BotLevel;

		// A replay or a LAN host may have set other rules; the menu's choice counts again.
		_director.Rules = RuleSet.For(_preferences.StuckRule);

		if (choice is not (MenuChoice.HostLan or MenuChoice.JoinLan or MenuChoice.WatchLan))
		{
			_net.Close();
		}

		_net.LocalNickname = _hud.Nickname;

		switch (choice)
		{
			case MenuChoice.VsBotAsWhite:
				_director.StartMatch(Seat.Human, Seat.Bot);
				break;

			case MenuChoice.VsBotAsBlack:
				_director.StartMatch(Seat.Bot, Seat.Human);
				break;

			case MenuChoice.Hotseat:
				_director.StartMatch(Seat.Human, Seat.Human);
				break;

			case MenuChoice.BotVsBot:
				_director.StartMatch(Seat.Bot, Seat.Bot);
				break;

			case MenuChoice.HostLan:
				if (_net.Host() is var hostError and not Error.Ok)
				{
					_hud.SetMenuError($"Could not host a game ({hostError}). Is another copy already hosting?");
					break;
				}

				_hud.ShowMenu(false);
				_hud.ShowWaiting(true);
				break;

			case MenuChoice.JoinLan:
			case MenuChoice.WatchLan:
				if (_net.Join(_hud.Address, watch: choice == MenuChoice.WatchLan) is var joinError and not Error.Ok)
				{
					_hud.SetMenuError($"Could not connect to \"{_hud.Address}\" ({joinError}).");
					break;
				}

				_hud.ShowMenu(false);
				_hud.ShowWaiting(true);
				break;

			case MenuChoice.Quit:
				GetTree().Quit();
				break;

			default:
				throw new System.ArgumentOutOfRangeException(nameof(choice), choice, null);
		}
	}

	private void BuildEnvironment()
	{
		var sky = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color(0.10f, 0.12f, 0.18f),
			SkyHorizonColor = new Color(0.30f, 0.26f, 0.24f),
			GroundBottomColor = new Color(0.03f, 0.03f, 0.03f),
			GroundHorizonColor = new Color(0.20f, 0.17f, 0.15f)
		};

		var environment = new Environment
		{
			BackgroundMode = Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = sky },
			AmbientLightSource = Environment.AmbientSource.Sky,
			AmbientLightEnergy = 0.55f,
			TonemapMode = Environment.ToneMapper.Agx,
			GlowEnabled = true,
			GlowIntensity = 0.6f,
			GlowBloom = 0.05f,
			SsaoEnabled = true,
			SsaoRadius = 0.6f,
			SsaoIntensity = 1.2f
		};

		AddChild(new WorldEnvironment { Environment = environment });

		var sun = new DirectionalLight3D
		{
			LightEnergy = 1.6f,
			LightColor = new Color(1.0f, 0.95f, 0.86f),
			ShadowEnabled = true,
			DirectionalShadowMaxDistance = 30f,
			RotationDegrees = new Vector3(-58f, 80f, 0f)
		};
		AddChild(sun);

		// A warm lamp low over the board for highlights on the chips' clearcoat.
		AddChild(new OmniLight3D
		{
			Position = new Vector3(-4.5f, 5f, 0f),
			LightEnergy = 1.2f,
			OmniRange = 16f,
			LightColor = new Color(1f, 0.82f, 0.6f)
		});
	}
}
