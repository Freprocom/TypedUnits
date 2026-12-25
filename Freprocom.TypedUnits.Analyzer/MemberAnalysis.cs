using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>
/// Works out the units of one member: evaluates every operation until the locals stop changing,
/// then once more with reporting on.
/// </summary>
internal sealed class MemberAnalysis
{
    private readonly OperationBlockAnalysisContext _context;
    private readonly List<(IOperation Operation, bool Entering)> _steps;
    private readonly Dictionary<IOperation, UnitValue> _values;
    private readonly LocalUnits _locals = new();
    private readonly UnitChecks _checks;
    private readonly ArgumentLists _lists;
    private readonly MemberState _member;
    private readonly OperationValues _evaluation;

    private readonly DeclarationRules _declarations;

    public MemberAnalysis(
        OperationBlockAnalysisContext context,
        UnitSymbols symbols,
        DeclaredUnits declared,
        Relabels relabels,
        DeclarationRules declarations)
    {
        _declarations = declarations;
        _context = context;
        _steps = OperationTree.Steps(context.OperationBlocks);
        _values = new Dictionary<IOperation, UnitValue>(_steps.Count);
        _lists = new ArgumentLists();
        _checks = new UnitChecks(
            context.ReportDiagnostic,
            operation => _values.TryGetValue(operation, out var value) ? value : UnitValue.Plain,
            symbols.ExactIn,
            _lists);
        _member = new MemberState(symbols, declared, _values, _locals, _checks, context.OwningSymbol, relabels, context.CancellationToken);
        _evaluation = new OperationValues(_member);
    }

    public int Run()
    {
        var steps = _steps;
        foreach (var (operation, _) in steps)
        {
            AddLocal(operation);
        }

        foreach (var (operation, _) in steps)
        {
            SplitLocals(operation);
            AddAliases(operation);
        }

        var passes = 0;
        do
        {
            Evaluate(steps);
            passes++;
        }
        while (_locals.EndPass(_lists));

        _checks.Reporting = true;
        Evaluate(steps);
        _checks.ReportLists();
        CheckInnerDeclarations(steps);
        return passes + 1;
    }

    /// <summary>What local functions and lambdas declare: no symbol action sees it.</summary>
    private void CheckInnerDeclarations(List<(IOperation Operation, bool Entering)> steps)
    {
        foreach (var (operation, entering) in steps)
        {
            var method = operation switch
            {
                ILocalFunctionOperation function => function.Symbol,
                IAnonymousFunctionOperation lambda when !entering => lambda.Symbol,
                _ => null,
            };
            if (method is not null)
            {
                foreach (var diagnostic in _declarations.Signature(method, method))
                {
                    _context.ReportDiagnostic(diagnostic);
                }
            }
        }
    }

    private void Evaluate(List<(IOperation Operation, bool Entering)> steps)
    {
        _member.BeginPass();
        _lists.BeginPass();
        foreach (var (operation, entering) in steps)
        {
            _context.CancellationToken.ThrowIfCancellationRequested();
            _locals.At = operation.Syntax.SpanStart;
            if (entering)
            {
                _evaluation.Enter(operation);
            }
            else
            {
                _values[operation] = _evaluation.Evaluate(operation);
            }
        }
    }

    /// <summary>A tuple local whose elements are written takes the unit of each on its own.</summary>
    private void SplitLocals(IOperation operation)
    {
        if (operation is IAssignmentOperation { Value: { } value } write and not ICompoundAssignmentOperation
            && OperationTree.WithoutConversions(value) is ITupleOperation literal
            && OperationTree.TupleTarget(write.Target) is { } whole)
        {
            SplitByLiteral(whole.Local, whole.Path, literal);
        }

        // A tuple local declared with a literal keeps the unit of each element on its own too.
        if (operation is IVariableDeclaratorOperation { Initializer.Value: { } initial, Symbol: { Type.IsTupleType: true } declared }
            && OperationTree.WithoutConversions(initial) is ITupleOperation first)
        {
            SplitByLiteral(declared, [], first);
        }

        var written = operation switch
        {
            IDeconstructionAssignmentOperation assignment => OperationTree.Descendants(assignment.Target),
            IAssignmentOperation assignment => [assignment.Target],
            IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } argument => [argument.Value],
            _ => [],
        };
        foreach (var target in written)
        {
            if (OperationTree.TupleElement(WriteRules.Container(target) ?? target) is { } element)
            {
                _locals.Split(element.Local, element.Path);
            }
        }
    }

    /// <summary>A tuple literal written to a tuple local writes each of its elements, the nested ones too.</summary>
    private void SplitByLiteral(ILocalSymbol local, IReadOnlyList<string> at, ITupleOperation literal)
    {
        var pending = new Stack<(IReadOnlyList<string> Path, ITupleOperation Literal)>();
        pending.Push((at, literal));
        _locals.Split(local, at);
        while (pending.Count > 0)
        {
            var (path, tuple) = pending.Pop();
            for (var i = 0; i < tuple.Elements.Length; i++)
            {
                IReadOnlyList<string> element = [.. path, "Item" + (i + 1)];
                _locals.Split(local, element);
                if (OperationTree.WithoutConversions(tuple.Elements[i]) is ITupleOperation nested)
                {
                    pending.Push((element, nested));
                }
            }
        }
    }

    /// <summary>A local container that is written from another local, or from a view of one, is an alias of it.</summary>
    private void AddAliases(IOperation operation)
    {
        var (target, value) = operation switch
        {
            IVariableDeclaratorOperation { Initializer.Value: { } initial } declarator => (declarator.Symbol, initial),
            ISimpleAssignmentOperation assignment => (Referenced(assignment.Target), assignment.Value),
            ICoalesceAssignmentOperation assignment => (Referenced(assignment.Target), assignment.Value),
            _ => (null, null),
        };
        if (target is not null && value is not null)
        {
            AddAlias(target, value);
        }

        if (operation is IDeconstructionAssignmentOperation deconstruction
            && OperationTree.WithoutConversions(deconstruction.Value) is ITupleOperation values)
        {
            var left = deconstruction.Target is IDeclarationExpressionOperation declaration ? declaration.Expression : deconstruction.Target;
            if (left is ITupleOperation targets)
            {
                for (var i = 0; i < targets.Elements.Length; i++)
                {
                    var element = targets.Elements[i] is IDeclarationExpressionOperation declared ? declared.Expression : targets.Elements[i];
                    if (Referenced(element) is { } written)
                    {
                        AddAlias(written, values.Elements[i]);
                    }
                }
            }
        }
    }

    private void AddAlias(ISymbol local, IOperation value)
    {
        var type = local is ILocalSymbol declared ? declared.Type : ((IParameterSymbol)local).Type;
        if (!Numbers.IsNumber(type) && !type.IsTupleType && Referenced(OperationTree.Behind(value)) is { } other)
        {
            _locals.Alias(local, other);
        }
    }

    private static ISymbol? Referenced(IOperation operation) => operation switch
    {
        ILocalReferenceOperation local => local.Local,
        IParameterReferenceOperation parameter => parameter.Parameter,
        _ => null,
    };

    private void AddLocal(IOperation operation)
    {
        // A lambda parameter without a declared unit takes one like a local.
        if (operation is IParameterReferenceOperation { Parameter: { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } } parameter }
            && _member.Declared.Of(parameter) is null)
        {
            _locals.Add(parameter, parameter.Type, staysConstant: true);
        }

        var local = operation switch
        {
            IVariableDeclaratorOperation declarator => declarator.Symbol,
            ILocalReferenceOperation reference => reference.Local,
            IDeclarationPatternOperation pattern => pattern.DeclaredSymbol as ILocalSymbol,
            IRecursivePatternOperation pattern => pattern.DeclaredSymbol as ILocalSymbol,
            IListPatternOperation pattern => pattern.DeclaredSymbol as ILocalSymbol,
            _ => null,
        };
        // A constant local that is only ever given literals is one.
        if (local is not null)
        {
            _locals.Add(local, local.Type, staysConstant: local.IsConst);
        }
    }
}
