using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Arguments, calls and object creations.</summary>
internal sealed class CallRules(MemberState member, GenericRules generics)
{
    /// <summary>An <c>Add</c> with this many arguments adds an element; a dictionary's takes a key too.</summary>
    private const int ArgumentsOfAnElement = 1;

    /// <summary>Holds one argument against its parameter. An out or ref argument of a local gives the local its unit.</summary>
    public UnitValue Argument(IArgumentOperation argument)
    {
        var value = member.ValueOf(argument.Value);
        if (argument.Parameter is not { } parameter || IsAtomic(argument.Parent) || IsCopy(argument.Parent))
        {
            return value;
        }

        var declared = member.Declared.Of(parameter);
        if (parameter.ContainingSymbol is IMethodSymbol reading
            && (ReadingCalls.Writes(reading, parameter) || member.Declared.WritesOpen(reading, parameter)))
        {
            var read = UnitValue.Open.Through(parameter.Type);
            WriteBack(argument, new Operand(read, argument, "parameter '" + parameter.Name + "'"));
            return value;
        }

        if (parameter.GetAttributes().Any(attribute => member.Symbols.IsSame(attribute.AttributeClass)))
        {
            return value;
        }

        if (declared is not null)
        {
            member.KeepExactUse(declared, parameter.OriginalDefinition.Type, parameter.Type, Named(parameter), argument);
        }

        var unit = declared;
        string? heldName = null;
        if (unit is null && Receiver(argument) is { } receiver && OfReceiver(argument, parameter, receiver) is var (held, holder))
        {
            (unit, heldName) = (held, holder);
        }

        if (parameter.RefKind is RefKind.Out or RefKind.Ref)
        {
            // What a method's own type parameter is passed by reference is one of its sources, and takes its unit.
            if (declared is null && TypeParameters.Described(parameter.OriginalDefinition.Type, parameter.Type)
                is { TypeParameterKind: TypeParameterKind.Method })
            {
                return value;
            }

            WriteBack(argument, Target(argument, unit ?? UnitValue.Plain, heldName ?? Named(parameter), declared));
        }
        else if (unit is not null && argument.ArgumentKind != ArgumentKind.DefaultValue)
        {
            var name = heldName ?? Named(parameter);
            foreach (var passed in Passed(argument))
            {
                member.Checks.Require(member.OperandOf(passed), Target(argument, unit, name, declared), passed);
            }
        }

        return value;
    }

    /// <summary>How a message names a parameter.</summary>
    private static string Named(IParameterSymbol parameter) => "parameter '" + parameter.Name + "'";

    /// <summary>
    /// What a parameter whose type is made of the receiver's type parameters takes, and what a message calls that. What
    /// is passed goes into the receiver. Null for other parameters.
    /// </summary>
    private (UnitValue Unit, string Name)? OfReceiver(IArgumentOperation argument, IParameterSymbol parameter, IOperation receiver)
    {
        var type = parameter.ContainingType;
        var definition = type.OriginalDefinition;
        var arguments = TypeParameters.Arguments(definition, type);
        var declared = parameter.OriginalDefinition.Type;
        if (arguments.Count == 0 || !TypeParameters.Mentions(declared, parameter.Type, TypeParameters.Among(arguments)))
        {
            return null;
        }

        var value = member.ValueOf(receiver);
        var unit = TypeParameters.Build(declared, parameter.Type, TypeParameters.In(value, definition, type))
            ?? TypeParameters.Unsaid(value);
        var name = Operand.Quoted(receiver);
        if (declared is ITypeParameterSymbol of
            && !SymbolEqualityComparer.Default.Equals(of, TypeParameters.Described(type)))
        {
            name = "the " + of.Name + " of " + name;
        }

        // What is passed as the receiver's type parameter goes into the receiver.
        if (parameter.RefKind != RefKind.Out)
        {
            foreach (var passed in Passed(argument))
            {
                var given = TypeParameters.In(member.ValueOf(passed), declared, parameter.Type);
                if (TypeParameters.Build(definition, type, given) is { } contents)
                {
                    member.OfferContents(receiver, contents);
                }
            }
        }

        return (unit, name);
    }

    public UnitValue Invocation(IInvocationOperation invocation)
    {
        var method = invocation.TargetMethod;
        if (SymbolEqualityComparer.Default.Equals(method.ContainingType, member.Symbols.Extensions) && method.Name == "As")
        {
            return Given(invocation);
        }

        if (IsAtomic(invocation))
        {
            return Atomic(invocation);
        }

        if (IsCopy(invocation))
        {
            return Copy(invocation);
        }

        HoldReceiver(invocation);
        if (ReadingCalls.Returns(method))
        {
            return UnitValue.Open.Through(method.ReturnType);
        }

        if (method.Parameters.Any(parameter => parameter.RefKind != RefKind.Out && IsSameParameter(parameter)))
        {
            return SameUnit(invocation);
        }

        var generic = generics.Result(new GenericCall(method, invocation.Arguments, invocation.Instance, null));
        if (NumberRules.Apply(invocation, member) is { } number)
        {
            return number;
        }

        var declared = member.Declared.OfReturn(method);
        if (declared is not null)
        {
            member.KeepExactUse(
                declared, method.OriginalDefinition.ReturnType, method.ReturnType, "return value of '" + method.Name + "'", invocation);
        }

        return member.Declared.ReturnsOpen(method) ? UnitValue.Open.Through(method.ReturnType) : declared ?? generic ?? UnitValue.Plain;
    }

    /// <summary>The receiver of a method of an extension block is held against the block's parameter.</summary>
    private void HoldReceiver(IInvocationOperation invocation)
    {
        if (invocation.Instance is { } receiver
            && invocation.TargetMethod.ContainingType is { IsExtension: true, ExtensionParameter: { } extended }
            && member.Declared.Of(extended) is { } unit)
        {
            var name = "parameter '" + extended.Name + "'";
            member.Checks.Require(member.OperandOf(receiver), Operand.Declared(unit, receiver, name), receiver);
        }
    }

    /// <summary>
    /// A generic object takes the unit its type parameter gets from the arguments and elements. Of other objects, the
    /// elements of a collection initializer must fit each other. Without elements or arguments the new object holds no
    /// number yet, like a new array.
    /// </summary>
    public UnitValue Creation(IObjectCreationOperation creation)
    {
        if (GenericCall.Of(creation) is { } call && generics.Result(call) is { } generic)
        {
            return generic;
        }

        if (creation.Initializer is { } initializer
            && Added(initializer).Where(added => added.IsElement).Select(added => member.OperandOf(added.Value)).ToArray()
                is { Length: > 0 } elements)
        {
            return member.Checks.Choose(elements);
        }

        return creation.Arguments.IsEmpty ? UnitValue.Constant : UnitValue.Plain;
    }

    /// <summary>
    /// The values a collection initializer adds, each with the type parameter it is added as, if it has one: by an
    /// <c>Add</c> call, or by an indexer as in <c>[key] = value</c>. An element is what the collection is one of, not
    /// what it is found by, as a key is.
    /// </summary>
    public static IEnumerable<(IOperation Value, ITypeParameterSymbol? Type, bool IsElement)> Added(
        IObjectOrCollectionInitializerOperation initializer)
    {
        foreach (var added in initializer.Initializers)
        {
            if (added is IInvocationOperation add)
            {
                var described = TypeParameters.Described(add.TargetMethod.ContainingType);
                foreach (var argument in add.Arguments)
                {
                    var type = argument.Parameter is { } parameter
                        ? TypeParameters.Described(parameter.OriginalDefinition.Type, parameter.Type)
                        : null;
                    var element = described is null
                        ? add.Arguments.Length == ArgumentsOfAnElement
                        : SymbolEqualityComparer.Default.Equals(type, described);
                    if (element || type is not null)
                    {
                        yield return (argument.Value, type, element);
                    }
                }
            }
            else if (added is ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property.IsIndexer: true } indexer } assignment)
            {
                foreach (var argument in indexer.Arguments)
                {
                    if (argument.Parameter is { } parameter
                        && TypeParameters.Described(parameter.OriginalDefinition.Type, parameter.Type) is { } type)
                    {
                        yield return (argument.Value, type, false);
                    }
                }

                yield return (assignment.Value, TypeParameters.Described(indexer.Property.OriginalDefinition.Type, indexer.Property.Type), true);
            }
        }
    }

    /// <summary>A lambda's value is what it returns.</summary>
    public UnitValue Lambda(IAnonymousFunctionOperation lambda) =>
        !Numbers.CanHold(lambda.Symbol.ReturnType) ? UnitValue.Plain
        : member.Declared.ReturnsOpen(lambda.Symbol) ? UnitValue.Open.Through(lambda.Symbol.ReturnType)
        : member.Declared.OfReturn(lambda.Symbol) ?? member.Checks.Choose(member.ReturnsOf(lambda));

    public UnitValue Delegate(IDelegateCreationOperation creation)
    {
        var value = creation.Target switch
        {
            IAnonymousFunctionOperation lambda => member.ValueOf(lambda),
            IMethodReferenceOperation reference => generics.MethodGroup(creation, reference.Method),
            _ => UnitValue.Plain,
        };
        KeepSame(creation, value);
        return value;
    }

    /// <summary>
    /// What is made into a delegate whose result has no unit yet is held to it like a method of its own: the delegate
    /// doesn't inherit the declaration, as an implementation does.
    /// </summary>
    private void KeepSame(IDelegateCreationOperation creation, UnitValue value)
    {
        if (creation.Type is not INamedTypeSymbol { DelegateInvokeMethod: { } invoke } || !member.Declared.ReturnsOpen(invoke)
            || member.Declared.WrittenReturn(invoke) is not { } declared)
        {
            return;
        }

        var name = "return value of '" + creation.Type.Name + "'";
        if (creation.Target is IMethodReferenceOperation)
        {
            member.Checks.Require(new Operand(value, creation), Operand.Declared(declared, creation, name), creation);
        }
        else if (creation.Target is IAnonymousFunctionOperation lambda && member.Declared.OfReturn(lambda.Symbol) is null)
        {
            foreach (var returned in member.ReturnsOf(lambda))
            {
                member.Checks.Require(returned, Operand.Declared(declared, creation, name), returned.Operation);
            }
        }
    }

    /// <summary>The values an argument passes: a <c>params</c> array written as separate values passes each of them.</summary>
    public static IEnumerable<IOperation> Passed(IArgumentOperation argument) => argument switch
    {
        { ArgumentKind: ArgumentKind.ParamArray, Value: IArrayCreationOperation { Initializer: { } initializer } } => initializer.ElementValues,
        { ArgumentKind: ArgumentKind.ParamCollection, Value: ICollectionExpressionOperation collection } => collection.Elements,
        _ => [argument.Value],
    };

    private static IOperation? Receiver(IArgumentOperation argument) => argument.Parent switch
    {
        IInvocationOperation invocation => invocation.Instance,
        IPropertyReferenceOperation property => property.Instance,
        _ => null,
    };

    private static Operand Target(IArgumentOperation argument, UnitValue unit, string name, UnitValue? declared) =>
        declared is null ? new Operand(unit, argument, name) : Operand.Declared(unit, argument, name);

    private void WriteBack(IArgumentOperation argument, Operand parameter)
    {
        var target = argument.Value is IDeclarationExpressionOperation declaration ? declaration.Expression : argument.Value;
        var held = member.OperandOf(argument.Value);

        // A number without a unit yet that goes in by reference meets the parameter as any argument does, so the
        // parameter isn't written into its local.
        if (held.Value.IsOpen && argument.Parameter?.RefKind == RefKind.Ref && parameter.Value.IsKnown)
        {
            member.Checks.Require(held, parameter, argument.Value);
            return;
        }

        member.Offer(target, parameter.Value);

        // A ref parameter is read as well as written, so a unit on either side asks the other for it.
        if (held.Value.IsKnown && parameter.Value.IsDeclaredPlain && argument.Parameter?.RefKind == RefKind.Ref)
        {
            member.Checks.Require(held, parameter, argument.Value);
        }
        else if (held.Value.CarriesUnits)
        {
            member.Checks.Require(parameter, held, argument.Value);
        }
        else if (argument.Parameter?.RefKind == RefKind.Ref)
        {
            member.Checks.Require(held, parameter, argument.Value);
        }
    }

    private UnitValue Given(IInvocationOperation invocation)
    {
        var unit = invocation.TargetMethod.TypeArguments[0];
        var description = "As<" + unit.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ">()";
        var given = UnitValue.Known(member.Symbols.Expand(unit), Origin.InSource(description, invocation.Syntax.GetLocation()))
            .WithRange(member.Symbols.RangeOf(unit));
        var receiver = member.OperandOf(invocation.Arguments[0].Value);
        if (receiver.Value.Kind == UnitKind.Pending)
        {
            return receiver.Value;
        }

        if (receiver.Value.Kind != UnitKind.Failed && (!receiver.Value.IsKnown || member.Symbols.ExactIn(receiver.Value) is null))
        {
            // The number has its exact unit only from here, so this is where it is in the floating type.
            var number = OperationTree.WithoutConversions(invocation.Arguments[0].Value);
            member.KeepExact(number, given.WithExact(member.Symbols.ExactClass(unit)), null, invocation.Type, invocation);
        }

        // As says the unit of a number that was read, and the local it is in has it from here too.
        member.Checks.Take(receiver, given, invocation);
        if (!member.Checks.KeepRead(receiver, new Operand(given.WithExact(member.Symbols.ExactClass(unit)), invocation), invocation))
        {
            return UnitValue.Failed;
        }

        // A constant that is given a unit must be in its range.
        if (receiver.Value.Kind == UnitKind.Constant && !member.Checks.Require(receiver, new Operand(given, invocation), invocation))
        {
            return UnitValue.Failed;
        }

        var changes = receiver.Value.IsKnown && !receiver.Value.Unit.SameAs(given.Unit);

        // A reason beside a number of a reported mix isn't reported as well.
        if (!changes && receiver.Value.Kind != UnitKind.Failed)
        {
            return given;
        }

        if (!member.Relabels.Explain(invocation.Syntax, member.Cancellation) && changes)
        {
            member.Checks.Unexplained(receiver, given.UnitName, invocation);
            return UnitValue.Failed;
        }

        return given;
    }

    /// <summary>A call that copies numbers from one container to another without a type parameter to say so.</summary>
    private static bool IsCopy(IOperation? operation) =>
        operation is IInvocationOperation { TargetMethod: { Name: "Copy" or "ConstrainedCopy" or "BlockCopy" or "CopyTo" or "TryCopyTo" } method }
        && method.ContainingType.OriginalDefinition.ToDisplayString() is var type
        && method.Name switch
        {
            "CopyTo" or "TryCopyTo" => type is "System.Array" or "System.Span<T>" or "System.ReadOnlySpan<T>" or "System.Memory<T>"
                or "System.ReadOnlyMemory<T>" or "System.Collections.Generic.List<T>"
                or "System.Collections.Generic.ICollection<T>",
            "BlockCopy" => type == "System.Buffer",
            _ => type == "System.Array",
        };

    /// <summary>The source and the destination must fit each other, and a local destination takes the source's unit.</summary>
    private UnitValue Copy(IInvocationOperation invocation)
    {
        // Array.Copy takes the source and then the destination; CopyTo takes the destination from its receiver.
        var containers = invocation.Arguments
            .Where(argument => argument.Parameter is { } parameter && !Numbers.IsNumber(parameter.Type))
            .OrderBy(argument => argument.Parameter?.Ordinal)
            .Select(argument => argument.Value);
        var both = (invocation.Instance is { } instance ? containers.Prepend(instance) : containers)
            .Select(OperationTree.WithoutConversions)
            .ToArray();
        var source = member.OperandOf(both[0]);
        if (OperationTree.Behind(both[1]) is ILocalReferenceOperation destination)
        {
            member.Locals.OfferContentsFromUse(destination.Local, source.Value);
        }

        var target = member.OperandOf(both[1]);
        if (target.Value.IsDeclaredPlain)
        {
            member.Checks.Require(source, target, target.Operation);
        }
        else
        {
            member.Checks.Unify([source, target]);
        }

        return UnitValue.Plain;
    }

    private static bool IsAtomic(IOperation? operation) =>
        operation is IInvocationOperation { TargetMethod: { Name: "Add" or "Increment" or "Decrement" or "Exchange" or "CompareExchange" or "Read" or "Write" } method }
        && method.ContainingType.ToDisplayString() is "System.Threading.Interlocked" or "System.Threading.Volatile";

    /// <summary>
    /// The numbers of an atomic operation must fit each other, and nothing else is asked of them. A local passed by
    /// reference takes its unit from the others.
    /// </summary>
    private UnitValue Atomic(IInvocationOperation invocation)
    {
        var numbers = invocation.Arguments
            .Where(argument => argument.Parameter is { } parameter && Numbers.IsNumber(parameter.Type))
            .ToArray();
        foreach (var target in numbers.Where(argument => argument.Parameter?.RefKind == RefKind.Ref))
        {
            // What is declared Plain takes no unit from the others.
            if (member.ValueOf(target.Value).IsDeclaredPlain)
            {
                foreach (var other in numbers.Where(other => other != target))
                {
                    member.Checks.Require(member.OperandOf(other.Value), member.OperandOf(target.Value), other.Value);
                }

                return UnitValue.Plain;
            }

            foreach (var other in numbers.Where(other => other != target))
            {
                member.Offer(target.Value, member.ValueOf(other.Value));
            }

            if (invocation.TargetMethod.Name == "Add")
            {
                member.DropRange(target.Value);
            }
        }

        if (numbers.Length == 0)
        {
            return UnitValue.Plain;
        }

        // Add is a sum; the others put a value where another was.
        var operands = numbers.Select(argument => member.OperandOf(argument.Value)).ToArray();
        return invocation.TargetMethod.Name == "Add" ? member.Checks.Sum(operands) : member.Checks.Choose(operands);
    }

    private bool IsSameParameter(IParameterSymbol parameter) =>
        parameter.GetAttributes().Any(attribute => member.Symbols.IsSame(attribute.AttributeClass));

    private UnitValue SameUnit(IInvocationOperation invocation)
    {
        var shared = member.Checks.Choose(invocation.Arguments
            .Where(argument => argument.Parameter is { } parameter && IsSameParameter(parameter))
            .OrderBy(argument => argument.Syntax.SpanStart)
            .SelectMany(Passed)
            .Select(passed => member.OperandOf(passed))
            .ToArray());
        var method = invocation.TargetMethod;
        if (method.GetReturnTypeAttributes().Any(attribute => member.Symbols.IsSame(attribute.AttributeClass)))
        {
            // With only constants passed, the method is a parser that has a fallback: its number has no unit yet. The
            // elements of a tuple may be of different units, so a tuple isn't one.
            var result = shared.Kind == UnitKind.Constant && Numbers.TupleIn(method.ReturnType) is null ? UnitValue.Open : shared;

            // What the method makes of its arguments is unknown, so their range isn't the result's.
            return result.WithoutRange().Through(method.ReturnType);
        }

        return member.Declared.OfReturn(method) ?? UnitValue.Plain;
    }
}
