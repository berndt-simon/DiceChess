using System.Globalization;

namespace DiceChess;

/// <summary>
/// The game is English: its UI culture is en-US on every machine, not the machine's regional
/// settings. Set by Main's static constructor, before any text is shown. Code below the UI does
/// not rely on it and names the invariant culture itself (see <see cref="InvariantDoubleAttribute"/>).
/// </summary>
internal static class AppCulture
{
    internal static void Apply()
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
