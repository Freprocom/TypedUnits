using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>A call or a creation of an object, as far as type parameters are concerned.</summary>
internal readonly struct GenericCall(
    IMethodSymbol method,
    ImmutableArray<IArgumentOperation> arguments,
    IOperation? receiver,
    IObjectCreationOperation? creation)
{
    public IMethodSymbol Method { get; } = method;

    public ImmutableArray<IArgumentOperation> Arguments { get; } = arguments;

    public IOperation? Receiver { get; } = receiver;

    public IObjectCreationOperation? Creation { get; } = creation;

    /// <summary>The type parameters that the arguments decide: the method's own, or those of the type being made.</summary>
    public ImmutableArray<ITypeParameterSymbol> Parameters =>
        Creation is null ? Method.OriginalDefinition.TypeParameters : Method.ContainingType.OriginalDefinition.TypeParameters;

    public static GenericCall? Of(IOperation? operation) => operation switch
    {
        IInvocationOperation invocation => new(invocation.TargetMethod, invocation.Arguments, invocation.Instance, null),
        IObjectCreationOperation { Constructor: { } constructor } creation => new(constructor, creation.Arguments, null, creation),
        _ => null,
    };
}

/// <summary>
/// The unit of each type parameter of a call: what the arguments of that type have in common, the results of lambdas
/// among them. A lambda's parameters take the unit of their type parameter.
/// </summary>
internal sealed class GenericRules(MemberState member)
{
    /// <summary>
    /// Gives a lambda's parameters their units before its body is evaluated, from what was evaluated before it. Waiting
    /// for the whole call would cost a pass for every lambda that depends on another.
    /// </summary>
    public void Enter(IAnonymousFunctionOperation lambda)
    {
        if (lambda.Parent is { } creation && OperationTree.Ancestor<IArgumentOperation>(creation) is { } argument
            && GenericCall.Of(argument.Parent) is { } call)
        {
            var index = call.Arguments.IndexOf(argument);
            member.Checks.Quietly(() =>
            {
                foreach (var (parameter, type) in LambdaParameters(argument, lambda))
                {
                    member.Locals.Offer(parameter, UnitOf(type, call, index));
                }
            });
        }
    }

    /// <summary>
    /// What a method passed by name gives back: what a call with the arguments that the delegate will get would.
    /// </summary>
    public UnitValue MethodGroup(IDelegateCreationOperation creation, IMethodSymbol method)
    {
        var declared = member.Declared.OfReturn(method);
        if (creation.Parent is not IArgumentOperation argument || GenericCall.Of(argument.Parent) is not { } call
            || argument.Parameter is not { } taking
            || TypeParameters.DelegateOf(taking.OriginalDefinition.Type) is not { } original
            || TypeParameters.DelegateOf(taking.Type) is not { } used)
        {
            return declared ?? UnitValue.Plain;
        }

        var index = call.Arguments.IndexOf(argument);
        var passed = new Operand[used.Parameters.Length];
        member.Checks.Quietly(() =>
        {
            for (var i = 0; i < passed.Length; i++)
            {
                var type = TypeParameters.Described(original.Parameters[i].Type, used.Parameters[i].Type);
                passed[i] = new Operand(type is null ? UnitValue.Plain : UnitOf(type, call, index), creation);
            }
        });
        foreach (var (value, parameter) in passed.Zip(method.Parameters, (value, parameter) => (value, parameter)))
        {
            if (member.Declared.Of(parameter) is { } unit)
            {
                member.Checks.Require(value, Operand.Declared(unit, creation, "parameter '" + parameter.Name + "'"), creation);
            }
        }

        return declared ?? NumberRules.Math(method, passed, member) ?? OfMethodArguments(method, passed) ?? UnitValue.Plain;
    }

    /// <summary>A generic method gives back what it is given of its result's type parameter.</summary>
    private UnitValue? OfMethodArguments(IMethodSymbol method, Operand[] passed)
    {
        var original = method.OriginalDefinition;
        var result = TypeParameters.Described(original.ReturnType, method.ReturnType);
        if (result is not { TypeParameterKind: TypeParameterKind.Method })
        {
            return null;
        }

        var given = passed
            .Where((_, i) => SymbolEqualityComparer.Default.Equals(
                TypeParameters.Described(original.Parameters[i].Type, method.Parameters[i].Type), result))
            .ToArray();
        return CannotCompute(method, result) ? member.Checks.Choose(given) : member.Checks.Unify(given);
    }

    /// <summary>
    /// Holds the arguments of each type parameter against each other. Returns the unit of the call's result, or null
    /// where the result isn't of a type parameter.
    /// </summary>
    public UnitValue? Result(GenericCall call)
    {
        var units = new Dictionary<ITypeParameterSymbol, UnitValue>(SymbolEqualityComparer.Default);
        foreach (var type in call.Parameters)
        {
            var unit = UnitOf(type, call, call.Arguments.Length);

            // A delegate that writes it by reference may leave anything there.
            units[type] = WritesByReference(call, type) ? unit.WithoutRange() : unit;
        }

        // A delegate passed to a member of a generic object may compute what the object gives back or keeps.
        var computed = call.Creation is null && call.Receiver is not null
            && TypeParameters.Described(call.Method.ContainingType) is { } held && Computes(call, held)
            ? held
            : null;
        if (computed is not null)
        {
            member.DropRange(call.Receiver!);
        }

        OfferLate(call, units);
        OfferByReference(call, units);
        OfferToContainers(call, units);
        if (units.Values.Any(unit => unit.Kind == UnitKind.Failed))
        {
            return UnitValue.Failed;
        }

        if (call.Creation is null && Tuple(call, units) is { } group)
        {
            return group;
        }

        var result = call.Creation is null
            ? TypeParameters.Described(call.Method.OriginalDefinition.ReturnType, call.Method.ReturnType)
            : TypeParameters.Described(call.Method.ContainingType);
        if (result is null)
        {
            return null;
        }

        var value = units.TryGetValue(result, out var own) ? own : OfReceiver(result, call);
        if (SymbolEqualityComparer.Default.Equals(result, computed))
        {
            value = value.WithoutRange();
        }

        // A number that a method of the type gives may be a sum or any other arithmetic on what it was given.
        return call.Creation is null && Numbers.IsNumber(call.Method.ReturnType) && !OnlyChooses(call.Method)
            && !CannotCompute(call.Method, result)
            ? value.WithoutRange()
            : value;
    }

    /// <summary>
    /// A method that returns a tuple with elements of type parameters, inside a collection or not, gives a group with
    /// the unit of each. Null for other methods.
    /// </summary>
    private UnitValue? Tuple(GenericCall call, Dictionary<ITypeParameterSymbol, UnitValue> units)
    {
        var (original, constructed) = (call.Method.OriginalDefinition.ReturnType, call.Method.ReturnType);
        while (!original.IsTupleType)
        {
            switch (original, constructed)
            {
                case (IArrayTypeSymbol array, IArrayTypeSymbol used):
                    (original, constructed) = (array.ElementType, used.ElementType);
                    break;
                case (INamedTypeSymbol named, INamedTypeSymbol used)
                    when used.TypeArguments.ToList().FindLastIndex(Numbers.CanHold) is >= 0 and var last:
                    (original, constructed) = (named.TypeArguments[last], used.TypeArguments[last]);
                    break;
                default:
                    return null;
            }
        }

        var elements = ((INamedTypeSymbol)original).TupleElements
            .Zip(((INamedTypeSymbol)constructed).TupleElements, (element, used) => TypeParameters.Described(element.Type, used.Type))
            .ToArray();
        if (elements.All(type => type is null))
        {
            return null;
        }

        return UnitValue.Group(elements
            .Select((type, i) => (
                "Item" + (i + 1),
                type is null ? UnitValue.Plain
                : units.TryGetValue(type, out var own) ? own
                : OfReceiver(type, call)))
            .ToArray());
    }

    /// <summary>A lambda that comes before an argument of its parameter's type, or returns that type, is offered it again.</summary>
    private void OfferLate(GenericCall call, Dictionary<ITypeParameterSymbol, UnitValue> units)
    {
        for (var index = 0; index < call.Arguments.Length; index++)
        {
            if (LambdaOf(call.Arguments[index]) is not { } lambda)
            {
                continue;
            }

            foreach (var (parameter, type) in LambdaParameters(call.Arguments[index], lambda))
            {
                if (units.TryGetValue(type, out var unit) && call.Arguments.Skip(index).Any(argument => IsSource(argument, type)))
                {
                    member.Locals.Offer(parameter, unit);
                }
            }
        }
    }

    /// <summary>A local passed by reference as a type parameter takes that parameter's unit.</summary>
    private void OfferByReference(GenericCall call, Dictionary<ITypeParameterSymbol, UnitValue> units)
    {
        foreach (var argument in call.Arguments)
        {
            if (argument.Parameter is { RefKind: RefKind.Ref or RefKind.Out } parameter && member.Declared.Of(parameter) is null
                && TypeParameters.Described(parameter.OriginalDefinition.Type, parameter.Type) is { } type
                && units.TryGetValue(type, out var unit))
            {
                var target = argument.Value is IDeclarationExpressionOperation declaration ? declaration.Expression : argument.Value;
                member.Offer(target, unit);
            }
        }
    }

    /// <summary>
    /// A local container that a method is given as its type parameter's takes that parameter's unit, as in
    /// <c>Array.Fill(local, value)</c>.
    /// </summary>
    private void OfferToContainers(GenericCall call, Dictionary<ITypeParameterSymbol, UnitValue> units)
    {
        if (call.Creation is not null)
        {
            return;
        }

        foreach (var argument in call.Arguments)
        {
            if (argument.Parameter is { RefKind: RefKind.None } parameter && member.Declared.Of(parameter) is null
                && parameter.OriginalDefinition.Type is not ITypeParameterSymbol
                && TypeParameters.Described(parameter.OriginalDefinition.Type, parameter.Type) is { } type
                && units.TryGetValue(type, out var unit)
                && OperationTree.Behind(argument.Value) is ILocalReferenceOperation local)
            {
                member.Locals.OfferFromUse(local.Local, unit);
            }
        }
    }

    /// <summary>Whether a delegate that is passed can write a value of the type parameter by reference.</summary>
    private static bool WritesByReference(GenericCall call, ITypeParameterSymbol type) =>
        call.Arguments.Any(argument => Delegate(argument) is var (declared, used)
            && declared.Parameters.Zip(used.Parameters, (written, given) => (written, given))
                .Any(parameter => parameter.written.RefKind is RefKind.Ref or RefKind.Out
                    && SymbolEqualityComparer.Default.Equals(
                        TypeParameters.Described(parameter.written.Type, parameter.given.Type), type)));

    /// <summary>
    /// Whether a passed delegate makes values of the type parameter that aren't known to be in a range: what it
    /// returns, or writes by reference.
    /// </summary>
    private bool Computes(GenericCall call, ITypeParameterSymbol type) =>
        WritesByReference(call, type)
        || call.Arguments.Any(argument => Delegate(argument) is var (declared, used)
            && SymbolEqualityComparer.Default.Equals(TypeParameters.Described(declared.ReturnType, used.ReturnType), type)
            && member.ValueOf(argument.Value) is { Range: null, Kind: not UnitKind.Pending });

    /// <summary>The delegate that an argument is passed as: as its parameter declares it, and as it is used.</summary>
    private static (IMethodSymbol Declared, IMethodSymbol Used)? Delegate(IArgumentOperation argument) =>
        argument.Parameter is { } parameter
        && TypeParameters.DelegateOf(parameter.OriginalDefinition.Type) is { } declared
        && TypeParameters.DelegateOf(parameter.Type) is { } used
            ? (declared, used)
            : null;

    private static IAnonymousFunctionOperation? LambdaOf(IArgumentOperation argument) =>
        OperationTree.WithoutConversions(argument.Value) is IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda }
            ? lambda
            : null;

    private static IEnumerable<(IParameterSymbol Parameter, ITypeParameterSymbol Type)> LambdaParameters(
        IArgumentOperation argument,
        IAnonymousFunctionOperation lambda)
    {
        if (argument.Parameter is not { } taking
            || TypeParameters.DelegateOf(taking.OriginalDefinition.Type) is not { } original
            || TypeParameters.DelegateOf(taking.Type) is not { } used)
        {
            yield break;
        }

        for (var i = 0; i < used.Parameters.Length; i++)
        {
            if (TypeParameters.Described(original.Parameters[i].Type, used.Parameters[i].Type) is { } type)
            {
                yield return (lambda.Symbol.Parameters[i], type);
            }
        }
    }

    /// <summary>Whether an argument is one of those that decide the unit of a type parameter.</summary>
    private static bool IsSource(IArgumentOperation argument, ITypeParameterSymbol type)
    {
        if (argument.Parameter is not { } parameter)
        {
            return false;
        }

        var original = parameter.OriginalDefinition.Type;
        var described = TypeParameters.DelegateOf(original) is { } declared && TypeParameters.DelegateOf(parameter.Type) is { } used
            ? TypeParameters.Described(declared.ReturnType, used.ReturnType)
            : TypeParameters.Described(original, parameter.Type);
        return SymbolEqualityComparer.Default.Equals(described, type);
    }

    private UnitValue OfReceiver(ITypeParameterSymbol type, GenericCall call) =>
        SymbolEqualityComparer.Default.Equals(type, TypeParameters.Described(call.Method.ContainingType))
            ? member.ValueOf(call.Receiver)
            : UnitValue.Plain;

    /// <summary>The unit of a type parameter from the first <paramref name="count"/> arguments.</summary>
    private UnitValue UnitOf(ITypeParameterSymbol type, GenericCall call, int count)
    {
        if (type.TypeParameterKind == TypeParameterKind.Type && call.Receiver is not null)
        {
            return OfReceiver(type, call);
        }

        var sources = call.Arguments.Take(count)
            .Where(argument => IsSource(argument, type))
            .SelectMany(Sources)
            .Concat(Elements(call.Creation, type))
            .ToArray();
        return IsOfBaseLibrary(call.Method) || CannotCompute(call.Method, type)
            ? member.Checks.Choose(sources)
            : member.Checks.Unify(sources);
    }

    /// <summary>
    /// Whether a method of the user's can't compute with what it is given of a type parameter, so that what it gives
    /// back of it is one of the values passed: no constraint, direct or through another interface or type parameter,
    /// is an interface of <c>System.Numerics</c>.
    /// </summary>
    private static bool CannotCompute(IMethodSymbol method, ITypeParameterSymbol type)
    {
        if (IsOfBaseLibrary(method))
        {
            return false;
        }

        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>(type.ConstraintTypes);
        while (pending.Count > 0)
        {
            var constraint = pending.Pop();
            if (!seen.Add(constraint))
            {
                continue;
            }

            if (constraint is ITypeParameterSymbol other)
            {
                foreach (var next in other.ConstraintTypes)
                {
                    pending.Push(next);
                }
            }
            else if (constraint.AllInterfaces.Append<ITypeSymbol>(constraint)
                .Any(contract => contract.TypeKind == TypeKind.Interface && contract.ContainingNamespace.ToDisplayString() == "System.Numerics"))
            {
                return false;
            }
        }

        return true;
    }

    private static bool OnlyChooses(IMethodSymbol method) =>
        IsOfBaseLibrary(method) && method.Name is "First" or "FirstOrDefault" or "Last" or "LastOrDefault" or "Single"
            or "SingleOrDefault" or "ElementAt" or "ElementAtOrDefault" or "Min" or "Max" or "MinBy" or "MaxBy" or "Average"
            or "Aggregate" or "Find" or "FindLast" or "Peek" or "Pop" or "Dequeue" or "GetValueOrDefault" or "GetValue"
            or "Exchange" or "CompareExchange";

    /// <summary>Whether a method is in the <c>System</c> namespace or one inside it.</summary>
    private static bool IsOfBaseLibrary(IMethodSymbol method)
    {
        var outermost = method.ContainingNamespace;
        while (outermost is { ContainingNamespace.IsGlobalNamespace: false })
        {
            outermost = outermost.ContainingNamespace;
        }

        return outermost is { Name: "System" };
    }

    private IEnumerable<Operand> Sources(IArgumentOperation argument)
    {
        // A declared parameter is held against its argument already, so it stands for itself.
        if (argument.Parameter is { } parameter && member.Declared.Of(parameter) is { } declared)
        {
            return [Operand.Declared(declared, argument.Value, "parameter '" + parameter.Name + "'")];
        }

        return CallRules.Passed(argument).Select(passed => member.OperandOf(passed));
    }

    /// <summary>What a collection initializer adds to the object being made.</summary>
    private IEnumerable<Operand> Elements(IObjectCreationOperation? creation, ITypeParameterSymbol type) =>
        creation?.Initializer is null
            ? []
            : CallRules.Added(creation.Initializer)
                .Where(added => SymbolEqualityComparer.Default.Equals(added.Type, type))
                .Select(added => member.OperandOf(added.Value));
}
