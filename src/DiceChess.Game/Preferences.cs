using DiceChess.Core;
using DiceChess.Core.Bots;
using DiceChess.Core.Lobby;
using DiceChess.View;
using Godot;

namespace DiceChess;

/// <summary>
/// Choices that outlive a session, in <c>user://settings.cfg</c>: the board's look and the bot
/// strength. Saved whenever one changes; unknown or damaged values fall back to defaults.
/// </summary>
public sealed class Preferences
{
    private const string Path = "user://settings.cfg";
    private const string Look = "look";
    private const string Play = "play";

    public BoardStyle BoardStyle { get; set; } = BoardStyle.Wood;

    /// <summary>Raised metal strips between the squares.</summary>
    public bool Inlay { get; set; } = true;

    public BotLevel BotLevel { get; set; } = BotLevel.Medium;

    /// <summary>What happens to a chip whose rolled class has no move.</summary>
    public StuckChipRule StuckRule { get; set; } = StuckChipRule.Destroy;

    /// <summary>Name for LAN games; null until the player types one (the machine name is used).</summary>
    public string? Nickname { get; set; }

    public static Preferences Load()
    {
        var preferences = new Preferences();
        var file = new ConfigFile();

        if (file.Load(Path) != Error.Ok)
        {
            return preferences;
        }

        preferences.BoardStyle = Parse(file.GetValue(Look, "board", "").AsString(), preferences.BoardStyle);
        preferences.Inlay = file.GetValue(Look, "inlay", preferences.Inlay).AsBool();
        preferences.BotLevel = Parse(file.GetValue(Play, "bot_level", "").AsString(), preferences.BotLevel);
        preferences.StuckRule = Parse(file.GetValue(Play, "no_move", "").AsString(), preferences.StuckRule);
        var nickname = file.GetValue(Play, "nickname", "").AsString();
        preferences.Nickname = nickname.Length > 0 ? LobbyAnnouncement.CleanNickname(nickname) : null;
        return preferences;
    }

    public void Save()
    {
        var file = new ConfigFile();
        file.SetValue(Look, "board", BoardStyle.ToString());
        file.SetValue(Look, "inlay", Inlay);
        file.SetValue(Play, "bot_level", BotLevel.ToString());
        file.SetValue(Play, "no_move", StuckRule.ToString());

        if (Nickname is { } nickname)
        {
            file.SetValue(Play, "nickname", nickname);
        }

        if (file.Save(Path) is var error and not Error.Ok)
        {
            GD.PushWarning($"Could not save preferences to {Path}: {error}");
        }
    }

    private static T Parse<T>(string text, T fallback)
        where T : struct, System.Enum =>
        System.Enum.TryParse<T>(text, ignoreCase: true, out var value) && System.Enum.IsDefined(value) ? value : fallback;
}
