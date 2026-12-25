using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>What a unit class says about its unit must make sense.</summary>
internal sealed class UnitClassRules(UnitSymbols symbols)
{
    public static void Register(CompilationStartAnalysisContext start, UnitSymbols symbols) =>
        start.RegisterSymbolAction(new UnitClassRules(symbols).Type, SymbolKind.NamedType);

    private void Type(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (symbols.IsUnit(type) && symbols.Ends(type) is var (minimum, maximum) && minimum > maximum)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.EmptyRange,
                type.Locations[0],
                type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                minimum.ToString(CultureInfo.InvariantCulture),
                maximum.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
