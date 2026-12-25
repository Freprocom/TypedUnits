using System;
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
                foreach (var (parameter, original, used) in LambdaParameters(argument, lambda))
                {
                    var value = TypeParameters.Build(original, used, type => UnitOf(type, call, index));
                    member.Locals.Offer(parameter, value ?? UnitValue.Plain);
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
                var value = TypeParameters.Build(
                    original.Parameters[i].Type, used.Parameters[i].Type, type => UnitOf(type, call, index));
                passed[i] = new Operand(value ?? UnitValue.Plain, creation);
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
        ITypeParameterSymbol? computed = null;
        if (call.Creation is null && call.Receiver is { } receiver
            && TypeParameters.Described(call.Method.ContainingType) is { } held && Computes(call, held))
        {
            computed = held;
            member.DropRange(receiver);
        }

        OfferLate(call, units);
        OfferByReference(call, units);
        OfferToContainers(call, units);
        if (units.Values.Any(unit => unit.Kind == UnitKind.Failed))
        {
            return UnitValue.Failed;
        }

        var (original, constructed) = call.Creation is null
            ? (call.Method.OriginalDefinition.ReturnType, call.Method.ReturnType)
            : ((ITypeSymbol)call.Method.ContainingType.OriginalDefinition, (ITypeSymbol)call.Method.ContainingType);
        if (!TypeParameters.Mentions(original, constructed, _ => true))
        {
            return null;
        }

        var value = TypeParameters.Build(original, constructed, type =>
        {
            var own = units.TryGetValue(type, out var unit) ? unit : OfReceiver(type, call);
            return SymbolEqualityComparer.Default.Equals(type, computed) ? own?.WithoutRange() : own;
        }) ?? UnitValue.Plain;

        // A number that a method of the type gives may be a sum or any other arithmetic on what it was given.
        return call.Creation is null && Numbers.IsNumber(call.Method.ReturnType) && !OnlyChooses(call.Method)
            && !(TypeParameters.Described(original, constructed) is { } result && CannotCompute(call.Method, result))
            ? value.WithoutRange()
            : value;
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

            foreach (var (parameter, original, used) in LambdaParameters(call.Arguments[index], lambda))
            {
                var later = TypeParameters.Build(original, used, type =>
                    units.TryGetValue(type, out var unit) && call.Arguments.Skip(index).Any(argument => IsSource(argument, type))
                        ? unit
                        : null);
                if (later is not null)
                {
                    member.Locals.Offer(parameter, later);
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
                && TypeParameters.Build(parameter.OriginalDefinition.Type, parameter.Type, Of(units)) is { } unit)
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
                && TypeParameters.Build(parameter.OriginalDefinition.Type, parameter.Type, Of(units)) is { } unit
                && OperationTree.Behind(argument.Value) is ILocalReferenceOperation local)
            {
                member.Locals.OfferFromUse(local.Local, unit);
            }
        }
    }

    private static Func<ITypeParameterSymbol, UnitValue?> Of(Dictionary<ITypeParameterSymbol, UnitValue> units) =>
        type => units.TryGetValue(type, out var unit) ? unit : null;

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

    private static IEnumerable<(IParameterSymbol Parameter, ITypeSymbol Original, ITypeSymbol Used)> LambdaParameters(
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
            var (declared, made) = (original.Parameters[i].Type, used.Parameters[i].Type);
            if (TypeParameters.Mentions(declared, made, _ => true))
            {
                yield return (lambda.Symbol.Parameters[i], declared, made);
            }
        }
    }

    /// <summary>Whether an argument is one of those that decide the unit of a type parameter.</summary>
    private static bool IsSource(IArgumentOperation argument, ITypeParameterSymbol type) =>
        Giving(argument) is var (original, used)
        && TypeParameters.Mentions(original, used, found => SymbolEqualityComparer.Default.Equals(found, type));

    /// <summary>
    /// The type of what an argument gives its method: its own, or what a delegate returns. A comparer only orders what
    /// others give.
    /// </summary>
    private static (ITypeSymbol Original, ITypeSymbol Used)? Giving(IArgumentOperation argument)
    {
        if (argument.Parameter is not { } parameter || IsComparer(parameter.Type))
        {
            return null;
        }

        var original = parameter.OriginalDefinition.Type;
        return TypeParameters.DelegateOf(original) is { } declared && TypeParameters.DelegateOf(parameter.Type) is { } used
            ? (declared.ReturnType, used.ReturnType)
            : (original, parameter.Type);
    }

    private static bool IsComparer(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "IComparer" or "IEqualityComparer", IsGenericType: true }
        && type.ContainingNamespace.ToDisplayString() == "System.Collections.Generic";

    private UnitValue? OfReceiver(ITypeParameterSymbol type, GenericCall call)
    {
        var containing = call.Method.ContainingType;
        var definition = containing.OriginalDefinition;
        if (call.Receiver is null || !TypeParameters.Among(TypeParameters.Arguments(definition, containing))(type))
        {
            return null;
        }

        var value = member.ValueOf(call.Receiver);
        return TypeParameters.In(value, definition, containing)(type) ?? TypeParameters.Unsaid(value);
    }

    /// <summary>The unit of a type parameter from the first <paramref name="count"/> arguments.</summary>
    private UnitValue UnitOf(ITypeParameterSymbol type, GenericCall call, int count)
    {
        if (type.TypeParameterKind == TypeParameterKind.Type && call.Receiver is not null)
        {
            return OfReceiver(type, call) ?? UnitValue.Plain;
        }

        var sources = call.Arguments.Take(count)
            .Where(argument => IsSource(argument, type))
            .SelectMany(argument => Sources(argument, type)
                .Select(source => (Source: source, ByName: IsFunctionByName(argument))))
            .Concat(Elements(call.Creation, type).Select(source => (Source: source, ByName: false)))
            .ToArray();
        bool Lost((Operand Source, bool ByName) source) => source.ByName && source.Source.Value.Kind == UnitKind.Plain;
        var held = sources.Where(source => !Lost(source)).Select(source => source.Source).ToArray();
        var unit = IsOfBaseLibrary(call.Method) || CannotCompute(call.Method, type)
            ? member.Checks.Choose(held)
            : member.Checks.Unify(held);

        // Until such a function is worked out, a unit that the others give isn't known to be the result's.
        if (sources.Any(source => source.ByName && source.Source.Value.Kind == UnitKind.Pending))
        {
            return UnitValue.Waiting(sources.Select(source => source.Source.Value).ToArray());
        }

        // A call of a function without a unit gives a number without one, whatever it is given. So the result of a call
        // that such a function is passed to has none either, and is reported only where a unit is asked of it.
        return sources.Any(Lost) && unit.Kind is not (UnitKind.Failed or UnitKind.Pending)
            ? UnitValue.Plain
            : unit;
    }

    /// <summary>Whether an argument is a function that is passed by name or from where it is kept.</summary>
    private static bool IsFunctionByName(IArgumentOperation argument) =>
        argument.Parameter is { } parameter && TypeParameters.DelegateOf(parameter.OriginalDefinition.Type) is not null
        && LambdaOf(argument) is null;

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

    private IEnumerable<Operand> Sources(IArgumentOperation argument, ITypeParameterSymbol type)
    {
        if (Giving(argument) is not var (original, used))
        {
            return [];
        }

        // A declared parameter is held against its argument already, so it stands for itself.
        if (argument.Parameter is { } parameter && member.Declared.Of(parameter) is { } declared)
        {
            var written = Operand.Declared(declared, argument.Value, "parameter '" + parameter.Name + "'");
            return Parts(written, original, used, type);
        }

        return CallRules.Passed(argument).SelectMany(passed => Parts(member.OperandOf(passed), original, used, type));
    }

    /// <summary>What an operand of this type has of a type parameter.</summary>
    private static IEnumerable<Operand> Parts(Operand whole, ITypeSymbol original, ITypeSymbol used, ITypeParameterSymbol type) =>
        TypeParameters.Take(whole.Value, original, used)
            .Where(part => SymbolEqualityComparer.Default.Equals(part.Parameter, type))
            .Select(part => part.Last
                ? new Operand(part.Value, whole.Operation, whole.Name)
                : new Operand(part.Value, whole.Operation, "the " + type.Name + " of " + whole.Name));

    /// <summary>What a collection initializer adds to the object being made.</summary>
    private IEnumerable<Operand> Elements(IObjectCreationOperation? creation, ITypeParameterSymbol type) =>
        creation?.Initializer is null
            ? []
            : CallRules.Added(creation.Initializer)
                .Where(added => SymbolEqualityComparer.Default.Equals(added.Type, type))
                .Select(added => member.OperandOf(added.Value));
}
