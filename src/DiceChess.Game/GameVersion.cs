using System.Reflection;

namespace DiceChess;

/// <summary>The build's version, as MinVer stamped it from the git tags.</summary>
public static class GameVersion
{
    /// <summary>
    /// The semantic version without build metadata: two builds of the same commit or tag agree,
    /// whatever the SDK appended after the '+'.
    /// </summary>
    public static string Current { get; } = Read();

    private static string Read()
    {
        var informational = typeof(GameVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = informational.IndexOf('+', System.StringComparison.Ordinal);
        return plus < 0 ? informational : informational[..plus];
    }
}
