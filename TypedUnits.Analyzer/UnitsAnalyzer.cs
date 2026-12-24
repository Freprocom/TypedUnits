using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TypedUnits.Analyzer;

/// <summary>Reports numbers of different units that are mixed.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnitsAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Diagnostics.DifferentUnits, Diagnostics.MissingUnit);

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
            start.RegisterOperationBlockAction(block => new MemberAnalysis(block, symbols, declared).Run());
        });
    }
}
