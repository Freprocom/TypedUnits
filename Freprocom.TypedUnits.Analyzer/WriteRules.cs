using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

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
        OfferToLocal(local, [], value);
        if (!local.IsConst)
        {
            member.Checks.RequireOfLocal(
                member.OperandOf(value), new Operand(member.Locals[local], declarator, "'" + local.Name + "'"), value);
        }

        return UnitValue.Plain;
    }

    public UnitValue Assignment(ISimpleAssignmentOperation assignment) =>
        Write(assignment.Target, member.OperandOf(assignment.Value));

    public UnitValue CoalesceAssignment(ICoalesceAssignmentOperation assignment) =>
        Write(assignment.Target, member.OperandOf(assignment.Value));

    public UnitValue Compound(ICompoundAssignmentOperation assignment)
    {
        var target = member.OperandOf(assignment.Target);
        var value = member.OperandOf(assignment.Value);

        // Whatever the operator makes of the two may be outside the range the target was in.
        member.DropRange(assignment.Target);
        if (assignment.OperatorMethod is not null || assignment.Type?.SpecialType == SpecialType.System_String)
        {
            return target.Value.WithoutRange();
        }

        // What is declared Plain takes no number with a unit, however it is put in.
        if (target.Value.IsDeclaredPlain && value.Value.IsKnown)
        {
            member.Checks.Require(value, target, value.Operation);
            return UnitValue.Failed;
        }

        switch (assignment.OperatorKind)
        {
            case BinaryOperatorKind.Add:
            case BinaryOperatorKind.Subtract:
                Offer(assignment.Target, value.Value.WithoutRange());
                return member.Checks.Sum([target, value], assignment.Value);
            case BinaryOperatorKind.Remainder:
                // A remainder in which nothing has a unit is arithmetic on what was read, which gives a plain number.
                var summed = !target.Value.IsKnown && !value.Value.IsKnown;
                if (summed && (target.Value.IsOpen || value.Value.IsOpen))
                {
                    member.MarkPlain(assignment.Target);
                }

                Offer(assignment.Target, summed && value.Value.IsOpen ? UnitValue.Constant : value.Value.WithoutRange());
                return member.Checks.Unify([target, value], assignment.Value);
            case BinaryOperatorKind.Multiply:
            case BinaryOperatorKind.Divide:
                // A literal scales a number that was read; anything else makes a plain number of it.
                if (target.Value.IsOpen && value.Value.Kind != UnitKind.Constant)
                {
                    member.MarkPlain(assignment.Target);
                }

                return Scale(target, value).WithoutRange();
            default:
                if (target.Value.IsOpen)
                {
                    member.MarkPlain(assignment.Target);
                }

                return target.Value.Closed().WithoutRange();
        }
    }

    public UnitValue Deconstruction(IDeconstructionAssignmentOperation assignment)
    {
        Deconstruct(assignment.Target, member.OperandOf(assignment.Value), OperationTree.WithoutConversions(assignment.Value).Type);
        return UnitValue.Plain;
    }

    /// <summary>Writes to each target of a tuple its part of the value: an element of a tuple, or of a key and value.</summary>
    private void Deconstruct(IOperation first, Operand whole, ITypeSymbol? type)
    {
        var pairs = new Stack<(IOperation Target, Operand Value, ITypeSymbol? Type)>();
        pairs.Push((first, whole, type));
        while (pairs.Count > 0)
        {
            var (target, value, valueType) = pairs.Pop();
            if (target is IDeclarationExpressionOperation declaration)
            {
                target = declaration.Expression;
            }

            if (target is not ITupleOperation targets)
            {
                Write(target, value);
                continue;
            }

            var source = OperationTree.WithoutConversions(value.Operation);

            // What is taken out of a reported mistake is quiet as well.
            var parts = value.Value.Kind == UnitKind.Failed && source is not ITupleOperation
                ? targets.Elements.Select(_ => (value, (ITypeSymbol?)null)).ToArray()
                : source is ITupleOperation tuple
                ? tuple.Elements.Select(element => (member.OperandOf(element), element.Type)).ToArray()
                : PartsOfObject(value, valueType, targets.Elements.Length)
                ?? (value.Value.Kind == UnitKind.Grouped ? PartsOfGroup(value, targets.Elements.Length)
                : value.Value.IsKnown && valueType is INamedTypeSymbol { IsTupleType: true } known ? PartsOfKnown(value, known)
                : []);
            for (var i = parts.Length - 1; i >= 0; i--)
            {
                pairs.Push((targets.Elements[i], parts[i].Item1, parts[i].Item2));
            }
        }
    }

    private static (Operand, ITypeSymbol?)[] PartsOfGroup(Operand group, int count) =>
        Enumerable.Range(1, count)
            .Select(i => (new Operand(group.Value.Part("Item" + i), group.Operation), (ITypeSymbol?)null))
            .ToArray();

    /// <summary>The unit of a tuple describes all its numbers, those of its elements too.</summary>
    private static (Operand, ITypeSymbol?)[] PartsOfKnown(Operand tuple, INamedTypeSymbol type) =>
        type.TupleElements
            .Select(element => (new Operand(Numbers.CanHold(element.Type) ? tuple.Value : UnitValue.Plain, tuple.Operation), (ITypeSymbol?)element.Type))
            .ToArray();

    /// <summary>
    /// The parts that a <c>Deconstruct</c> of the type gives, as a key and value pair has one: each with what the object
    /// has of its type. Null for a type without one.
    /// </summary>
    private static (Operand, ITypeSymbol?)[]? PartsOfObject(Operand whole, ITypeSymbol? type, int count)
    {
        var deconstruct = (type as INamedTypeSymbol)?.GetMembers("Deconstruct")
            .OfType<IMethodSymbol>()
            .FirstOrDefault(method => method.Parameters.Length == count);
        if (type is not INamedTypeSymbol named || deconstruct is null)
        {
            return null;
        }

        var of = TypeParameters.In(whole.Value, named.OriginalDefinition, named);
        return deconstruct.Parameters
            .Select(parameter => (
                new Operand(
                    TypeParameters.Build(parameter.OriginalDefinition.Type, parameter.Type, of) ?? TypeParameters.Unsaid(whole.Value),
                    whole.Operation),
                (ITypeSymbol?)parameter.Type))
            .ToArray();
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

    public void ForEach(IForEachLoopOperation loop)
    {
        // An array is read through a conversion to the untyped IEnumerable.
        var collection = loop.Collection is IConversionOperation { IsImplicit: true } conversion ? conversion.Operand : loop.Collection;
        var elements = member.ValueOf(collection);
        if (collection.Type is INamedTypeSymbol keyed && elements.IsLayered)
        {
            var listed = keyed.AllInterfaces.FirstOrDefault(
                type => type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);
            elements = TypeParameters.Seen(elements, keyed, listed);
        }

        if (loop.LoopControlVariable is IVariableDeclaratorOperation declarator)
        {
            // foreach converts each element to the type the variable is declared with.
            var listed = collection.Type is { } list ? TypeParameters.ElementOf(list) : null;
            if (listed is not null)
            {
                member.KeepExact(collection, elements, listed, declarator.Symbol.Type, declarator);
            }

            member.Locals.Offer(declarator.Symbol, elements);
        }
        else
        {
            Deconstruct(
                loop.LoopControlVariable,
                new Operand(elements, collection),
                collection.Type is { } listing ? TypeParameters.ElementOf(listing) : null);
        }
    }

    /// <summary>A loop counter counts what the loop's condition compares it with.</summary>
    public void For(IForLoopOperation loop)
    {
        if (loop.Condition is null)
        {
            return;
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
    }

    private void Count(IOperation counter, IOperation limit, HashSet<ILocalSymbol> counters)
    {
        if (OperationTree.WithoutConversions(counter) is ILocalReferenceOperation reference && counters.Contains(reference.Local))
        {
            // A counter runs up or down to its limit, so it isn't in the limit's range.
            // It isn't a number that was read, whatever its limit is.
            var counted = member.ValueOf(limit);
            member.Locals.Offer(reference.Local, counted.IsOpen ? UnitValue.Plain : counted.WithoutRange());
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
            IMethodSymbol method => ("return value of '" + method.Name + "'", member.Declared.WrittenReturn(method)),
            IPropertySymbol property => OfProperty(property),
            _ => ("", null),
        };
    }

    private (string Name, UnitValue? Unit) OfProperty(IPropertySymbol property) =>
        ("property '" + property.Name + "'", member.Declared.Written(property));

    private UnitValue Write(IOperation target, Operand value)
    {
        if (OperationTree.TupleTarget(target) is { } tuple)
        {
            OfferToLocal(tuple.Local, tuple.Path, value.Operation);
        }
        else
        {
            Offer(target, value.Value);
        }

        var held = member.OperandOf(target);
        var fits = IsLocal(target)
            ? member.Checks.RequireOfLocal(value, held, value.Operation)
            : member.Checks.Require(value, held, value.Operation);
        return fits ? held.Value : UnitValue.Failed;
    }

    /// <summary>Whether what is written to is a local, an element of one, or a lambda parameter that takes its unit as one.</summary>
    private bool IsLocal(IOperation target) => target switch
    {
        ILocalReferenceOperation => true,
        IParameterReferenceOperation reference => member.Declared.Of(reference.Parameter) is null,
        _ => OperationTree.TupleElement(target) is not null,
    };

    /// <summary>
    /// Offers a local, or an element of it, what is written there. A tuple literal offers each element of a split
    /// local its own part, so one element that isn't worked out yet doesn't hold back the others.
    /// </summary>
    private void OfferToLocal(ILocalSymbol local, IReadOnlyList<string> path, IOperation value)
    {
        var pending = new Stack<(IReadOnlyList<string> Path, IOperation Value)>();
        pending.Push((path, value));
        while (pending.Count > 0)
        {
            var (at, written) = pending.Pop();
            if (OperationTree.WithoutConversions(written) is ITupleOperation literal && member.Locals.IsSplit(local, at))
            {
                for (var i = literal.Elements.Length - 1; i >= 0; i--)
                {
                    pending.Push(([.. at, "Item" + (i + 1)], literal.Elements[i]));
                }
            }
            else if (at.Count == 0)
            {
                member.Locals.Offer(local, member.ValueOf(written));
            }
            else
            {
                member.Locals.Offer(local, at, member.ValueOf(written));
            }
        }
    }

    private void Offer(IOperation target, UnitValue value)
    {
        if (target is IDeclarationExpressionOperation declaration)
        {
            target = declaration.Expression;
        }

        // A write to an element is a write to what the container holds.
        if (Container(target) is { } container)
        {
            member.OfferContents(container, target is IPropertyReferenceOperation { Property: var indexer } ? Into(indexer, value) : value);
        }
        else
        {
            member.Offer(target, value);
        }
    }

    /// <summary>What a write to an element of this indexer gives the object: nothing beside its values.</summary>
    private static UnitValue Into(IPropertySymbol indexer, UnitValue value)
    {
        var type = indexer.ContainingType;
        var of = TypeParameters.In(value, indexer.OriginalDefinition.Type, indexer.Type);
        return TypeParameters.Build(type.OriginalDefinition, type, of) ?? value;
    }

    /// <summary>What holds the numbers that a write to an element goes into.</summary>
    public static IOperation? Container(IOperation target) => target switch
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
