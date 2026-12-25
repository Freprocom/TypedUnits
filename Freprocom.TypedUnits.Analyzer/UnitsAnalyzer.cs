using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Reports numbers of different units that are mixed.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnitsAnalyzer : DiagnosticAnalyzer
{
    private int _passes;

    /// <summary>How often the operations of a member have been evaluated, over all members. Tests read it.</summary>
    internal int Passes => Volatile.Read(ref _passes);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(
            Diagnostics.DifferentUnits,
            Diagnostics.MissingUnit,
            Diagnostics.UndeclaredBoundary,
            Diagnostics.UnusedReason,
            Diagnostics.UnexplainedChange,
            Diagnostics.OutsideRange,
            Diagnostics.EmptyRange,
            Diagnostics.InexactType,
            Diagnostics.LibraryTwice,
            Diagnostics.Unreadable,
            Diagnostics.OpenUnits,
            Diagnostics.UnreadableReference);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var symbols = UnitSymbols.Find(start.Compilation, out var twice);
            if (symbols is null)
            {
                if (!twice.IsEmpty)
                {
                    start.RegisterCompilationEndAction(end => end.ReportDiagnostic(
                        Diagnostic.Create(Diagnostics.LibraryTwice, Location.None, string.Join(", ", twice))));
                }

                return;
            }

            var declared = new DeclaredUnits(symbols, start.Compilation);
            var relabels = new Relabels();
            var declarations = new DeclarationRules(symbols, declared);
            start.RegisterOperationBlockAction(
                block => Interlocked.Add(ref _passes, new MemberAnalysis(block, symbols, declared, relabels, declarations).Run()));
            start.RegisterCompilationEndAction(relabels.ReportUnused);
            start.RegisterCompilationEndAction(declared.ReportUnreadable);
            StrictRules.Register(start, symbols, declared);
            RedeclarationRules.Register(start, declared);
            UnitClassRules.Register(start, symbols);
            DeclarationRules.Register(start, symbols, declared);
        });
    }
}
