using System;
using System.Globalization;
using ConsoleAppFramework;

namespace DiceChess;

/// <summary>
/// ConsoleAppFramework parses primitives with the current culture. The exported game runs in
/// invariant globalization mode (Directory.Build.props), but in the editor the host's culture
/// applies, and on a German machine "3.6" would become 36. Its hook for that is a parameter attribute implementing
/// <see cref="IArgumentParser{T}"/>; these parse numbers invariantly, the same on every machine.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class InvariantDoubleAttribute : Attribute, IArgumentParser<double>
{
    public static bool TryParse(ReadOnlySpan<char> s, out double result) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
}

/// <inheritdoc cref="InvariantDoubleAttribute"/>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class InvariantFloatAttribute : Attribute, IArgumentParser<float>
{
    public static bool TryParse(ReadOnlySpan<char> s, out float result) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
}
