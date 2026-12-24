using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TypedUnits.Analyzer;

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
            Diagnostics.EmptyRange);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var symbols = UnitSymbols.Find(start.Compilation);
            if (symbols is null)
            {
                return;
            }

            var declared = new DeclaredUnits(symbols, start.Compilation);
            var relabels = new Relabels();
            start.RegisterOperationBlockAction(
                block => Interlocked.Add(ref _passes, new MemberAnalysis(block, symbols, declared, relabels).Run()));
            start.RegisterCompilationEndAction(relabels.ReportUnused);
            StrictRules.Register(start, symbols, declared);
            RedeclarationRules.Register(start, declared);
            UnitClassRules.Register(start, symbols);
        });
    }
}
