using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

internal static class Diagnostics
{
    private const string Category = "Freprocom.TypedUnits";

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
        "As changes {0} from {1} ({2}) to {3} without a written reason in a comment '// Unit change: <reason>'",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor OutsideRange = new(
        "TU0006",
        "A constant is outside the range of its unit",
        "{0} is outside {1}, which goes from {2} to {3} ({4})",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor EmptyRange = new(
        "TU0007",
        "A range of a unit holds no value",
        "{0} goes from {1} to {2}, which holds no value",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InexactType = new(
        "TU0008",
        "An exact quantity is in a floating type",
        "{0} is {1} in a {2}, but {3} is exact ({4}). Use decimal or an integer.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor LibraryTwice = new(
        "TU0009",
        "The library is referenced twice",
        "Freprocom.TypedUnits.Unit is in more than one reference ({0}), so no unit is checked. Keep one of them.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor Unreadable = new(
        "TU0010",
        "A declared unit can't be read",
        "The unit on {0} can't be read: {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor OpenUnits = new(
        "TU0011",
        "Numbers without a unit go to places of different units",
        "{0} to different units here: {1}. Give the numbers of all but one unit their .As<...>().",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>The same for a declaration of another assembly, which is reported when the compilation ends.</summary>
    public static readonly DiagnosticDescriptor UnreadableReference = new(
        "TU0010",
        "A declared unit can't be read",
        "The unit on {0} can't be read: {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);
}
