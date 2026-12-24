using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

internal static class Diagnostics
{
    private const string Category = "TypedUnits";

    /// <summary>
    /// The end of TU0005's message. It's an argument because a message format of two sentences must end with a
    /// period, and here one would read as part of the comment to write.
    /// </summary>
    public const string HowToExplain = ". Write why in a comment: // Unit change: <reason>";

    public static readonly DiagnosticDescriptor DifferentUnits = new(
        "TU0001",
        "Different units are mixed",
        "{0} is {1} ({2}), but {3} is {4} ({5})",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MissingUnit = new(
        "TU0002",
        "A number without a unit is used as a number with one",
        "{0} has no unit, but {1} is {2} ({3})",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UndeclaredBoundary = new(
        "TU0003",
        "A number at a boundary has no unit",
        "{0} is {1} without a unit. This assembly uses StrictUnits.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnusedReason = new(
        "TU0004",
        "A comment explains no change of unit",
        "This comment explains no change of unit. Remove it.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor UnexplainedChange = new(
        "TU0005",
        "A change of unit has no written reason",
        "As changes {0} from {1} ({2}) to {3}{4}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
