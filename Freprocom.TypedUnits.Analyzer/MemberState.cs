using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>What the rules share while they evaluate one member.</summary>
internal sealed class MemberState(
    UnitSymbols symbols,
    DeclaredUnits declared,
    Dictionary<IOperation, UnitValue> values,
    LocalUnits locals,
    UnitChecks checks,
    ISymbol owner,
    Relabels relabels,
    CancellationToken cancellation)
{
    public UnitSymbols Symbols { get; } = symbols;

    public DeclaredUnits Declared { get; } = declared;

    public LocalUnits Locals { get; } = locals;

    public UnitChecks Checks { get; } = checks;

    public ISymbol Owner { get; } = owner;

    public Relabels Relabels { get; } = relabels;

    public CancellationToken Cancellation { get; } = cancellation;

    private readonly Dictionary<IOperation, List<Operand>> _returns = [];

    /// <summary>Forgets what the last pass worked out, apart from the locals.</summary>
    public void BeginPass()
    {
        values.Clear();
        _returns.Clear();
        Locals.BeginPass();
    }

    public void AddReturn(IOperation lambda, Operand returned)
    {
        if (!_returns.TryGetValue(lambda, out var operands))
        {
            _returns.Add(lambda, operands = []);
        }

        operands.Add(returned);
    }

    /// <summary>Gives a value to the target of a write, if that is something that takes its unit from writes.</summary>
    public void Offer(IOperation target, UnitValue value)
    {
        switch (OperationTree.Behind(target))
        {
            case ILocalReferenceOperation local:
                Locals.Offer(local.Local, value);
                break;
            case IParameterReferenceOperation parameter:
                Locals.Offer(parameter.Parameter, value);
                break;
            case IFieldReferenceOperation field when OperationTree.TupleElement(field) is { } element:
                Locals.Offer(element.Local, element.Path, value);
                break;
        }
    }

    /// <summary>Gives a value to what holds the numbers of a container: an element or an added value goes into it.</summary>
    public void OfferContents(IOperation container, UnitValue value)
    {
        switch (OperationTree.Behind(container))
        {
            case ILocalReferenceOperation local:
                Locals.OfferContents(local.Local, value);
                break;
            case IParameterReferenceOperation parameter:
                Locals.OfferContents(parameter.Parameter, value);
                break;
            default:
                Offer(container, value);
                break;
        }
    }

    /// <summary>
    /// Reports a value of an exact unit that gets from a type into a floating one. One that was floating already was
    /// reported where it got there.
    /// </summary>
    public void KeepExact(IOperation value, UnitValue unit, ITypeSymbol? from, ITypeSymbol? into, IOperation at)
    {
        if (into is not null && Numbers.Floating(into) is { } floating && (from is null || Numbers.Floating(from) is null)
            && Symbols.ExactIn(unit) is { } exact)
        {
            Checks.Inexact(new Operand(unit, value), floating, exact, at);
        }
    }

    /// <summary>
    /// Reports the use of a declaration of an exact unit whose type is floating only as it is used here, as a type
    /// argument makes it. One that is floating as written is reported on the declaration.
    /// </summary>
    public void KeepExactUse(UnitValue? declared, ITypeSymbol written, ITypeSymbol used, string name, IOperation at)
    {
        if (declared is { IsDeclaredGroup: true })
        {
            // Both have the same elements.
            var before = ElementUnits.Elements(declared, written).ToArray();
            foreach (var ((unit, type), i) in ElementUnits.Elements(declared, used).Select((element, i) => (element, i)))
            {
                KeepExactUse(unit, before[i].Type, type, unit.Kind == UnitKind.Grouped ? name : unit.Origins[0].Description, at);
            }
        }
        else if (declared is { IsKnown: true } && Symbols.ExactIn(declared) is { } exact && Numbers.Floating(written) is null
            && Numbers.Floating(used) is { } floating && OperationTree.Ancestor<INameOfOperation>(at) is null)
        {
            Checks.Inexact(new Operand(declared, at, name), floating, exact, at);
        }
    }

    /// <summary>Arithmetic in place on a number that was read leaves a number without a unit.</summary>
    public void MarkPlain(IOperation target)
    {
        switch (OperationTree.Behind(WriteRules.Container(target) ?? target))
        {
            case ILocalReferenceOperation local:
                Locals.MarkPlain(local.Local, []);
                break;
            case IParameterReferenceOperation parameter:
                Locals.MarkPlain(parameter.Parameter, []);
                break;
            case IFieldReferenceOperation field when OperationTree.TupleElement(field) is { } element:
                Locals.MarkPlain(element.Local, element.Path);
                break;
        }
    }

    /// <summary>What is computed in place, as by <c>+=</c> or <c>++</c>, stays in no range.</summary>
    public void DropRange(IOperation target)
    {
        switch (OperationTree.Behind(WriteRules.Container(target) ?? target))
        {
            case ILocalReferenceOperation local:
                Locals.DropRange(local.Local, []);
                break;
            case IParameterReferenceOperation parameter:
                Locals.DropRange(parameter.Parameter, []);
                break;
            case IFieldReferenceOperation field when OperationTree.TupleElement(field) is { } element:
                Locals.DropRange(element.Local, element.Path);
                break;
        }
    }

    public IReadOnlyList<Operand> ReturnsOf(IOperation lambda) =>
        _returns.TryGetValue(lambda, out var operands) ? operands : [];

    /// <summary>The value of an operation that was evaluated before the current one. An absent operation is a constant.</summary>
    public UnitValue ValueOf(IOperation? operation) =>
        operation is null ? UnitValue.Constant
        : values.TryGetValue(operation, out var value) ? value
        : UnitValue.Plain;

    public Operand OperandOf(IOperation operation, string? name = null) => new(ValueOf(operation), operation, name);
}
