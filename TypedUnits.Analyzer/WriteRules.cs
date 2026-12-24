using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>Everything that puts a value somewhere: locals take units from it, declared targets ask for one.</summary>
internal sealed class WriteRules(MemberState member)
{
    public UnitValue Declarator(IVariableDeclaratorOperation declarator)
    {
        if (declarator.Initializer?.Value is not { } value)
        {
            return UnitValue.Plain;
        }

        var local = declarator.Symbol;
        member.Locals.Offer(local, member.ValueOf(value));
        if (!local.IsConst)
        {
            member.Checks.Require(member.OperandOf(value), new Operand(member.Locals[local], declarator, "'" + local.Name + "'"), value);
        }

        return UnitValue.Plain;
    }

    public UnitValue Assignment(ISimpleAssignmentOperation assignment) => Write(assignment.Target, assignment.Value);

    public UnitValue CoalesceAssignment(ICoalesceAssignmentOperation assignment) => Write(assignment.Target, assignment.Value);

    public UnitValue Compound(ICompoundAssignmentOperation assignment)
    {
        var target = member.OperandOf(assignment.Target);
        var value = member.OperandOf(assignment.Value);
        if (assignment.OperatorMethod is not null || assignment.Type?.SpecialType == SpecialType.System_String)
        {
            return target.Value;
        }

        switch (assignment.OperatorKind)
        {
            case BinaryOperatorKind.Add:
            case BinaryOperatorKind.Subtract:
            case BinaryOperatorKind.Remainder:
                Offer(assignment.Target, value.Value);
                return member.Checks.Unify([target, value], assignment.Value);
            case BinaryOperatorKind.Multiply:
            case BinaryOperatorKind.Divide:
                return Scale(target, value);
            default:
                return target.Value;
        }
    }

    public UnitValue Deconstruction(IDeconstructionAssignmentOperation assignment)
    {
        var pairs = new Stack<(IOperation Target, IOperation Value)>();
        pairs.Push((assignment.Target, assignment.Value));
        while (pairs.Count > 0)
        {
            var (target, value) = pairs.Pop();
            if (target is IDeclarationExpressionOperation declaration)
            {
                target = declaration.Expression;
            }

            if (target is not ITupleOperation targets)
            {
                Write(target, value);
            }
            else if (OperationTree.WithoutConversions(value) is ITupleOperation values)
            {
                for (var i = targets.Elements.Length - 1; i >= 0; i--)
                {
                    pairs.Push((targets.Elements[i], values.Elements[i]));
                }
            }
        }

        return UnitValue.Plain;
    }

    public UnitValue Initializer(ISymbolInitializerOperation initializer, IEnumerable<ISymbol> targets, string kind)
    {
        foreach (var target in targets)
        {
            if (member.Declared.Of(target) is { } unit)
            {
                member.Checks.Require(
                    member.OperandOf(initializer.Value),
                    Operand.Declared(unit, initializer, kind + " '" + target.Name + "'"),
                    initializer.Value);
            }
        }

        return UnitValue.Plain;
    }

    public UnitValue ParameterDefault(IParameterInitializerOperation initializer)
    {
        if (member.Declared.Of(initializer.Parameter) is { } unit)
        {
            member.Checks.Require(
                member.OperandOf(initializer.Value),
                Operand.Declared(unit, initializer, "parameter '" + initializer.Parameter.Name + "'"),
                initializer.Value);
        }

        return UnitValue.Plain;
    }

    public UnitValue Return(IReturnOperation returned)
    {
        if (returned.ReturnedValue is not { } value)
        {
            return UnitValue.Plain;
        }

        if (OperationTree.Ancestor<IOperation>(returned, IsFunction) is IAnonymousFunctionOperation lambda)
        {
            member.AddReturn(lambda, member.OperandOf(value));
        }

        var (name, unit) = Returning(returned);
        if (unit is not null)
        {
            member.Checks.Require(member.OperandOf(value), Operand.Declared(unit, returned, name), value);
        }

        return UnitValue.Plain;
    }

    public UnitValue ForEach(IForEachLoopOperation loop)
    {
        // An array is read through a conversion to the untyped IEnumerable.
        var collection = loop.Collection is IConversionOperation { IsImplicit: true } conversion ? conversion.Operand : loop.Collection;
        var elements = member.ValueOf(collection);
        if (loop.LoopControlVariable is IVariableDeclaratorOperation declarator)
        {
            member.Locals.Offer(declarator.Symbol, elements);
        }
        else
        {
            Offer(loop.LoopControlVariable, elements);
        }

        return UnitValue.Plain;
    }

    /// <summary>A loop counter counts what the loop's condition compares it with.</summary>
    public UnitValue For(IForLoopOperation loop)
    {
        if (loop.Condition is null)
        {
            return UnitValue.Plain;
        }

        var counters = new HashSet<ILocalSymbol>(
            loop.Before.SelectMany(OperationTree.Descendants).OfType<IVariableDeclaratorOperation>().Select(declarator => declarator.Symbol),
            SymbolEqualityComparer.Default);
        foreach (var comparison in OperationTree.Descendants(loop.Condition).OfType<IBinaryOperation>())
        {
            if (comparison.OperatorKind is >= BinaryOperatorKind.Equals and <= BinaryOperatorKind.GreaterThan)
            {
                Count(comparison.LeftOperand, comparison.RightOperand, counters);
                Count(comparison.RightOperand, comparison.LeftOperand, counters);
            }
        }

        return UnitValue.Plain;
    }

    private void Count(IOperation counter, IOperation limit, HashSet<ILocalSymbol> counters)
    {
        if (OperationTree.WithoutConversions(counter) is ILocalReferenceOperation reference && counters.Contains(reference.Local))
        {
            member.Locals.Offer(reference.Local, member.ValueOf(limit));
        }
    }

    private static bool IsFunction(IOperation operation) => operation is IAnonymousFunctionOperation or ILocalFunctionOperation;

    private (string Name, UnitValue? Unit) Returning(IReturnOperation returned)
    {
        var symbol = OperationTree.Ancestor<IOperation>(returned, IsFunction) switch
        {
            IAnonymousFunctionOperation lambda => lambda.Symbol,
            ILocalFunctionOperation function => function.Symbol,
            _ => member.Owner,
        };
        return symbol switch
        {
            IMethodSymbol { AssociatedSymbol: IPropertySymbol property, MethodKind: MethodKind.PropertyGet } => OfProperty(property),
            IMethodSymbol method => ("return value of '" + method.Name + "'", member.Declared.OfReturn(method)),
            IPropertySymbol property => OfProperty(property),
            _ => ("", null),
        };
    }

    private (string Name, UnitValue? Unit) OfProperty(IPropertySymbol property) =>
        ("property '" + property.Name + "'", member.Declared.Of(property));

    private UnitValue Write(IOperation target, IOperation value)
    {
        Offer(target, member.ValueOf(value));
        var held = member.OperandOf(target);
        var fits = member.Checks.Require(member.OperandOf(value), held, value);
        return fits ? held.Value : UnitValue.Failed;
    }

    private void Offer(IOperation target, UnitValue value)
    {
        if (target is IDeclarationExpressionOperation declaration)
        {
            target = declaration.Expression;
        }

        // A write to an element is a write to what the container holds.
        member.Offer(Container(target) ?? target, value);
    }

    private static IOperation? Container(IOperation target) => target switch
    {
        IArrayElementReferenceOperation element => element.ArrayReference,
        IImplicitIndexerReferenceOperation element => element.Instance,
        IPropertyReferenceOperation { Property: { IsIndexer: true } property } element
            when TypeParameters.IsOfReceiver(property.OriginalDefinition.Type, property.Type, property.ContainingType) => element.Instance,
        _ => null,
    };

    /// <summary><c>*=</c> and <c>/=</c> keep the target, so they take only a factor without a unit.</summary>
    private UnitValue Scale(Operand target, Operand value)
    {
        if (target.Value.Kind == UnitKind.Pending || value.Value.Kind == UnitKind.Pending)
        {
            return UnitValue.Waiting(target.Value, value.Value);
        }

        if (!value.Value.IsKnown)
        {
            return target.Value;
        }

        if (target.Value.IsKnown)
        {
            member.Checks.Different(value, target, value.Operation);
        }
        else
        {
            member.Checks.Missing(target, value, value.Operation);
        }

        return UnitValue.Failed;
    }
}
