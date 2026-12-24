using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

internal static class Diagnostics
{
    private const string Category = "TypedUnits";

    public static readonly DiagnosticDescriptor DifferentUnits = new(
        "TU0001",
        "Different units are mixed",
        "'{0}' is {1} (declared by {2}), but '{3}' is {4} (declared by {5})",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MissingUnit = new(
        "TU0002",
        "A number without a unit is used as a number with one",
        "'{0}' has no unit, but '{1}' is {2} (declared by {3})",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
