using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DiceChess.Analyzers;

/// <summary>
/// Godot's <c>GodotPluginsInitializerGenerator</c> emits the game assembly's native entry point,
/// and its catch block writes to <c>System.Console.Error</c>, which the house list bans (RS0030).
/// That file is Godot's plumbing: the generator has no switch, a pragma cannot be put into
/// generated code, and neither editorconfig nor global analyzer config reaches generator output.
/// So RS0030 is suppressed in exactly that one generated file and nowhere else.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GodotGlueBannedApiSuppressor : DiagnosticSuppressor
{
    private const string GlueFileName = "GodotPlugins.Game.generated.cs";

    private static readonly SuppressionDescriptor Rule = new(
        id: "DCSPR001",
        suppressedDiagnosticId: "RS0030",
        justification: "Godot-generated entry-point glue logs startup failures to Console.Error; not our code.");

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions => [Rule];

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            var path = diagnostic.Location.SourceTree?.FilePath;

            if (path is not null && path.EndsWith(GlueFileName, StringComparison.Ordinal))
            {
                context.ReportSuppression(Suppression.Create(Rule, diagnostic));
            }
        }
    }
}
