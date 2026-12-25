using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Which type parameter the unit on a generic type speaks of.</summary>
internal static class TypeParameters
{
    /// <summary>
    /// The type parameter that stands for the numbers of a type: the type itself, the element of an array, or the last
    /// type argument of a generic type that can hold numbers, however deeply nested. None for a delegate, and none
    /// where what stands there isn't a number. <paramref name="original"/> is the type as declared and
    /// <paramref name="constructed"/> the same type as used.
    /// </summary>
    public static ITypeParameterSymbol? Described(ITypeSymbol original, ITypeSymbol constructed)
    {
        while (true)
        {
            switch (original, constructed)
            {
                case (ITypeParameterSymbol parameter, _):
                    return Numbers.CanHold(constructed) ? parameter : null;
                case (IArrayTypeSymbol array, IArrayTypeSymbol used):
                    (original, constructed) = (array.ElementType, used.ElementType);
                    break;
                // A collection nested in a generic type, as the values of a dictionary, says what it holds by what it lists.
                case (INamedTypeSymbol named, INamedTypeSymbol { IsGenericType: true, TypeArguments.IsEmpty: true } used)
                    when ElementOf(named) is { } listed && ElementOf(used) is { } element && Numbers.CanHold(element):
                    (original, constructed) = (listed, element);
                    break;
                case (INamedTypeSymbol { TypeKind: not TypeKind.Delegate } named, INamedTypeSymbol used):
                    var last = used.TypeArguments.Length - 1;
                    while (last >= 0 && !Numbers.CanHold(used.TypeArguments[last]))
                    {
                        last--;
                    }

                    if (last < 0)
                    {
                        return null;
                    }

                    (original, constructed) = (named.TypeArguments[last], used.TypeArguments[last]);
                    break;
                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// The type arguments of a type that can hold numbers, each as declared and as used: the element of an array or of a
    /// collection nested in a generic type, or the arguments of a generic type that isn't a delegate.
    /// </summary>
    public static IReadOnlyList<(ITypeSymbol Original, ITypeSymbol Used)> Arguments(ITypeSymbol original, ITypeSymbol used) =>
        (original, used) switch
        {
            (IArrayTypeSymbol array, IArrayTypeSymbol made) => [(array.ElementType, made.ElementType)],
            (INamedTypeSymbol named, INamedTypeSymbol { IsGenericType: true, TypeArguments.IsEmpty: true } made)
                when ElementOf(named) is { } listed && ElementOf(made) is { } element && Numbers.CanHold(element) =>
                [(listed, element)],
            (INamedTypeSymbol { TypeKind: not TypeKind.Delegate } named, INamedTypeSymbol made) => HoldingNumbers(named, made),
            _ => [],
        };

    private static List<(ITypeSymbol Original, ITypeSymbol Used)> HoldingNumbers(INamedTypeSymbol named, INamedTypeSymbol made)
    {
        if (made.TypeArguments.IsEmpty)
        {
            return [];
        }

        var holding = new List<(ITypeSymbol Original, ITypeSymbol Used)>();
        for (var i = 0; i < made.TypeArguments.Length; i++)
        {
            if (Numbers.CanHold(made.TypeArguments[i]))
            {
                holding.Add((named.TypeArguments[i], made.TypeArguments[i]));
            }
        }

        return holding;
    }

    /// <summary>Whether a type parameter is one of those that stand for these arguments.</summary>
    public static Func<ITypeParameterSymbol, bool> Among(IReadOnlyList<(ITypeSymbol Original, ITypeSymbol Used)> arguments) =>
        parameter => arguments.Any(argument => SymbolEqualityComparer.Default.Equals(argument.Original, parameter));

    /// <summary>Whether one of these type parameters stands somewhere for numbers of a type.</summary>
    public static bool Mentions(ITypeSymbol original, ITypeSymbol used, Func<ITypeParameterSymbol, bool> wanted)
    {
        if (original is ITypeParameterSymbol parameter)
        {
            return Numbers.CanHold(used) && wanted(parameter);
        }

        if (original is INamedTypeSymbol { IsTupleType: true } tuple && used is INamedTypeSymbol { IsTupleType: true } tupled)
        {
            for (var i = 0; i < tuple.TupleElements.Length; i++)
            {
                if (Mentions(tuple.TupleElements[i].Type, tupled.TupleElements[i].Type, wanted))
                {
                    return true;
                }
            }

            return false;
        }

        var arguments = Arguments(original, used);
        for (var i = 0; i < arguments.Count; i++)
        {
            if (Mentions(arguments[i].Original, arguments[i].Used, wanted))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The value of a type, from the values of its type parameters. Null where <paramref name="of"/> says nothing about
    /// any of them.
    /// </summary>
    public static UnitValue? Build(ITypeSymbol original, ITypeSymbol used, Func<ITypeParameterSymbol, UnitValue?> of)
    {
        if (original is ITypeParameterSymbol parameter)
        {
            return Numbers.CanHold(used) ? of(parameter) : null;
        }

        if (original is INamedTypeSymbol { IsTupleType: true } tuple && used is INamedTypeSymbol { IsTupleType: true } made)
        {
            var elements = tuple.TupleElements
                .Zip(made.TupleElements, (first, second) => Build(first.Type, second.Type, of))
                .ToArray();
            return elements.All(element => element is null)
                ? null
                : UnitValue.Group(elements.Select((element, i) => (ElementUnits.Name(i), element ?? UnitValue.Plain)).ToArray());
        }

        var arguments = Arguments(original, used);
        if (arguments.Count == 0)
        {
            return null;
        }

        var values = arguments.Select(argument => Build(argument.Original, argument.Used, of)).ToArray();
        if (values.All(value => value is null))
        {
            return null;
        }

        var end = values.Length - 1;
        var beside = ImmutableSortedDictionary.CreateBuilder<int, UnitValue>();
        for (var position = 0; position < end; position++)
        {
            if (values[position] is { } value)
            {
                beside.Add(position, value);
            }
        }

        // A type with one type argument of numbers is what that one is. Where only what is beside the last one is given,
        // that one says nothing, as a constant does.
        return end == 0 ? values[end] : UnitValue.Layered(values[end] ?? UnitValue.Constant, beside.ToImmutable());
    }

    /// <summary>
    /// What a value of a type says about each type parameter in it, and whether that is of the last type argument of
    /// numbers all the way down. Nothing is said about another one where the value has nothing beside it.
    /// </summary>
    public static IEnumerable<(ITypeParameterSymbol Parameter, UnitValue Value, bool Last)> Take(
        UnitValue value,
        ITypeSymbol original,
        ITypeSymbol used)
    {
        var pending = new Stack<(UnitValue Value, ITypeSymbol Original, ITypeSymbol Used, bool Last)>();
        pending.Push((value, original, used, true));
        while (pending.Count > 0)
        {
            var (part, declared, made, last) = pending.Pop();
            if (declared is ITypeParameterSymbol parameter)
            {
                if (Numbers.CanHold(made))
                {
                    yield return (parameter, part, last);
                }
            }
            else if (declared is INamedTypeSymbol { IsTupleType: true } tuple && made is INamedTypeSymbol { IsTupleType: true } tupled)
            {
                for (var i = tuple.TupleElements.Length - 1; i >= 0; i--)
                {
                    var element = part.Kind == UnitKind.Grouped ? part.Part(ElementUnits.Name(i)) : part;
                    pending.Push((element, tuple.TupleElements[i].Type, tupled.TupleElements[i].Type, last));
                }
            }
            else if (Arguments(declared, made) is { Count: > 0 } arguments)
            {
                var end = arguments.Count - 1;
                pending.Push((end == 0 ? part : part.Main, arguments[end].Original, arguments[end].Used, last));
                for (var position = end - 1; position >= 0; position--)
                {
                    if (part.Slot(position) is { } beside)
                    {
                        pending.Push((beside, arguments[position].Original, arguments[position].Used, false));
                    }
                }
            }
        }
    }

    /// <summary>The values that a value of a type gives to the type parameters in it, one for each.</summary>
    public static Func<ITypeParameterSymbol, UnitValue?> In(UnitValue value, ITypeSymbol original, ITypeSymbol used)
    {
        var values = new Dictionary<ITypeParameterSymbol, UnitValue>(SymbolEqualityComparer.Default);
        foreach (var (parameter, part, _) in Take(value, original, used))
        {
            values[parameter] = values.TryGetValue(parameter, out var held) ? held.Merge(part) : part;
        }

        return parameter => values.TryGetValue(parameter, out var own) ? own : null;
    }

    /// <summary>
    /// The value as a place of this type keeps it: with no more levels beside and inside it than the type has, so that
    /// what is written from itself doesn't grow from pass to pass.
    /// </summary>
    public static UnitValue Fit(UnitValue value, ITypeSymbol type) =>
        value.IsLayered || value.Kind == UnitKind.Grouped
            ? value.Cut(Levels(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)))
            : value;

    /// <summary>
    /// How many levels of types a type has above its numbers. A type that says nothing about its parts, such as
    /// <c>object</c>, has one. A type that holds itself is counted once on the way down.
    /// </summary>
    private static int Levels(ITypeSymbol type, HashSet<ITypeSymbol> above)
    {
        var bare = Numbers.WithoutNullable(type);
        if (Numbers.IsNumber(bare) || !above.Add(bare))
        {
            return 0;
        }

        IEnumerable<ITypeSymbol> held = bare switch
        {
            INamedTypeSymbol { IsAnonymousType: true } anonymous => anonymous.GetMembers().OfType<IPropertySymbol>().Select(property => property.Type),
            INamedTypeSymbol { TypeArguments.IsEmpty: false } generic => generic.TypeArguments,
            _ => ElementOf(bare) is { } listed ? [listed] : [],
        };
        var levels = 1 + held.Select(part => Levels(part, above)).DefaultIfEmpty(0).Max();
        above.Remove(bare);
        return levels;
    }

    /// <summary>
    /// What is read of a value where nothing is said about what is read: of a constant or of a reported mix more of the
    /// same, otherwise a number without a unit.
    /// </summary>
    public static UnitValue Unsaid(UnitValue value) => value.Kind switch
    {
        UnitKind.Constant => UnitValue.Constant,
        UnitKind.Failed => UnitValue.Failed,
        _ => UnitValue.Plain,
    };

    /// <summary>
    /// A value of one type as it is seen as a type that it derives from or implements: a grouping that is listed as its
    /// elements has nothing beside them.
    /// </summary>
    public static UnitValue Seen(UnitValue value, ITypeSymbol? from, ITypeSymbol? into)
    {
        if (!value.IsLayered || from is not INamedTypeSymbol source || into is not INamedTypeSymbol target
            || SymbolEqualityComparer.Default.Equals(source.OriginalDefinition, target.OriginalDefinition))
        {
            return value;
        }

        var definition = source.OriginalDefinition;
        var bases = new List<INamedTypeSymbol>(definition.AllInterfaces);
        for (var current = definition.BaseType; current is not null; current = current.BaseType)
        {
            bases.Add(current);
        }

        var view = bases.FirstOrDefault(
            type => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, target.OriginalDefinition));
        return view is null ? value : Build(view, target, In(value, definition, source)) ?? Unsaid(value);
    }

    /// <summary>What a type lists when it is enumerated, if it can be.</summary>
    public static ITypeSymbol? ElementOf(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol named => ListedBy(named),
        _ => null,
    };

    private static ITypeSymbol? ListedBy(INamedTypeSymbol type)
    {
        foreach (var listing in type.AllInterfaces)
        {
            if (IsEnumerableOf(listing))
            {
                return listing.TypeArguments[0];
            }
        }

        return IsEnumerableOf(type) ? type.TypeArguments[0] : null;
    }

    private static bool IsEnumerableOf(INamedTypeSymbol type) =>
        type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T;

    /// <summary>The type parameter of a generic type that stands for its numbers.</summary>
    public static ITypeParameterSymbol? Described(INamedTypeSymbol type) => Described(type.OriginalDefinition, type);

    /// <summary>
    /// Whether a member's type is what its receiver was made for, as in the element of a <c>List&lt;double&gt;</c>.
    /// Then its unit is the receiver's.
    /// </summary>
    public static bool IsOfReceiver(ITypeSymbol originalType, ITypeSymbol type, INamedTypeSymbol containingType) =>
        Described(originalType, type) is { } parameter
        && SymbolEqualityComparer.Default.Equals(parameter, Described(containingType));

    /// <summary>The delegate a parameter takes, also where it takes it as an expression tree.</summary>
    public static IMethodSymbol? DelegateOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Expression", IsGenericType: true } expression
        && expression.ContainingNamespace.ToDisplayString() == "System.Linq.Expressions"
            ? DelegateOf(expression.TypeArguments.First())
            : (type as INamedTypeSymbol)?.DelegateInvokeMethod;
}
