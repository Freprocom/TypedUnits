using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>
/// Works out the units of one member: evaluates every operation until the locals stop changing,
/// then once more with reporting on.
/// </summary>
internal sealed class MemberAnalysis
{
    private readonly OperationBlockAnalysisContext _context;
    private readonly Dictionary<IOperation, UnitValue> _values = [];
    private readonly LocalUnits _locals = new();
    private readonly UnitChecks _checks;
    private readonly OperationValues _evaluation;

    public MemberAnalysis(OperationBlockAnalysisContext context, UnitSymbols symbols, DeclaredUnits declared)
    {
        _context = context;
        _checks = new UnitChecks(context.ReportDiagnostic);
        var member = new MemberState(symbols, declared, _values, _locals, _checks, context.OwningSymbol);
        _evaluation = new OperationValues(member);
    }

    public void Run()
    {
        var operations = OperationTree.PostOrder(_context.OperationBlocks);
        foreach (var operation in operations)
        {
            AddLocal(operation);
        }

        do
        {
            Evaluate(operations);
        }
        while (_locals.Settle());

        _checks.Reporting = true;
        Evaluate(operations);
    }

    private void Evaluate(List<IOperation> operations)
    {
        _values.Clear();
        foreach (var operation in operations)
        {
            _context.CancellationToken.ThrowIfCancellationRequested();
            _values[operation] = _evaluation.Evaluate(operation);
        }
    }

    private void AddLocal(IOperation operation)
    {
        var local = operation switch
        {
            IVariableDeclaratorOperation declarator => declarator.Symbol,
            ILocalReferenceOperation reference => reference.Local,
            IDeclarationPatternOperation pattern => pattern.DeclaredSymbol as ILocalSymbol,
            IRecursivePatternOperation pattern => pattern.DeclaredSymbol as ILocalSymbol,
            IListPatternOperation pattern => pattern.DeclaredSymbol as ILocalSymbol,
            _ => null,
        };
        if (local is not null)
        {
            _locals.Add(local);
        }
    }
}
