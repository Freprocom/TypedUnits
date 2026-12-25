using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Which types are numbers, and which can carry them.</summary>
internal static class Numbers
{
    public static bool IsNumber(ITypeSymbol type) =>
        type.SpecialType is (>= SpecialType.System_SByte and <= SpecialType.System_Double)
            or SpecialType.System_IntPtr or SpecialType.System_UIntPtr
        || (type.SpecialType == SpecialType.None
            && type.AllInterfaces.Any(contract => contract.Name == "INumber" && IsIn(contract, "Numerics")));

    /// <summary>The type of the number of a nullable one, or the type itself.</summary>
    public static ITypeSymbol WithoutNullable(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

    /// <summary>
    /// Whether a unit on this type says something: a number, an array, a collection or a generic type that has one
    /// among its parts. A type parameter or <c>dynamic</c> might be a number.
    /// </summary>
    public static bool CanHold(ITypeSymbol type) =>
        Any(type, part => IsNumber(part) || part.TypeKind is TypeKind.TypeParameter or TypeKind.Dynamic, _ => true);

    /// <summary>
    /// Whether a type is a number or holds one. A type parameter stands for whatever it is given, and a delegate only
    /// takes and returns numbers.
    /// </summary>
    public static bool Holds(ITypeSymbol type) =>
        Any(type, part => part.TypeKind != TypeKind.TypeParameter && IsNumber(part), part => part.TypeKind != TypeKind.Delegate);

    public static bool IsFloating(ITypeSymbol type) =>
        type.SpecialType is SpecialType.System_Single or SpecialType.System_Double
        || (type.Name == "Half" && type.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true })
        || (type.Name == "NFloat" && type.ContainingNamespace.ToDisplayString() == "System.Runtime.InteropServices");

    /// <summary>
    /// The floating type that a unit on this type would speak of, if there is one: the type itself, an element of an
    /// array or tuple, the last type argument that can hold numbers, or what a collection lists.
    /// </summary>
    public static ITypeSymbol? Floating(ITypeSymbol type)
    {
        if (IsFloating(type))
        {
            return type;
        }

        if (!DescribesAny(type))
        {
            return null;
        }

        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);
        while (pending.Count > 0)
        {
            var part = pending.Pop();
            if (IsFloating(part))
            {
                return part;
            }

            if (!seen.Add(part))
            {
                continue;
            }

            foreach (var inner in Described(part))
            {
                pending.Push(inner);
            }
        }

        return null;
    }

    /// <summary>
    /// The tuple that a type is or holds, on the way that <see cref="Floating"/> takes: the element of a nullable, a
    /// task, a list or an array. Its elements are what a unit names with <c>Element</c>.
    /// </summary>
    public static INamedTypeSymbol? TupleIn(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { IsTupleType: true } whole)
        {
            return whole;
        }

        if (!DescribesAny(type))
        {
            return null;
        }

        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        ITypeSymbol? part = type;
        while (part is not null && seen.Add(part))
        {
            if (part is INamedTypeSymbol { IsTupleType: true } tuple)
            {
                return tuple;
            }

            part = Described(part).FirstOrDefault();
        }

        return null;
    }

    /// <summary>Whether <see cref="Described"/> gives a type, said without making a list of them.</summary>
    private static bool DescribesAny(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsTupleType: true } tuple ? !tuple.TupleElements.IsEmpty
        : type is not INamedTypeSymbol { TypeKind: TypeKind.Delegate } && DescribedOne(type) is not null;

    private static IEnumerable<ITypeSymbol> Described(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { IsTupleType: true } tuple)
        {
            return tuple.TupleElements.Select(element => element.Type);
        }

        if (type is INamedTypeSymbol { TypeKind: TypeKind.Delegate })
        {
            return [];
        }

        var described = DescribedOne(type);
        return described is null ? [] : [described];
    }

    /// <summary>The one type that a type other than a tuple or a delegate is described by.</summary>
    private static ITypeSymbol? DescribedOne(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named)
        {
            for (var i = named.TypeArguments.Length - 1; i >= 0; i--)
            {
                if (CanHold(named.TypeArguments[i]))
                {
                    return named.TypeArguments[i];
                }
            }
        }

        return TypeParameters.ElementOf(type);
    }

    private static bool Any(ITypeSymbol type, Func<ITypeSymbol, bool> wanted, Func<ITypeSymbol, bool> entered)
    {
        if (wanted(type))
        {
            return true;
        }

        if (!entered(type) || !HasParts(type))
        {
            return false;
        }

        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);
        while (pending.Count > 0)
        {
            var part = pending.Pop();
            if (!seen.Add(part))
            {
                continue;
            }

            foreach (var inner in Parts(part))
            {
                if (wanted(inner))
                {
                    return true;
                }

                if (entered(inner) && HasParts(inner))
                {
                    pending.Push(inner);
                }
            }
        }

        return false;
    }

    /// <summary>Whether <see cref="Parts"/> gives a type, said without making a list of them.</summary>
    private static bool HasParts(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol => true,
        INamedTypeSymbol { IsAnonymousType: true } => true,
        INamedTypeSymbol named => !named.TypeArguments.IsEmpty || Lists(named),
        _ => false,
    };

    private static bool Lists(INamedTypeSymbol type)
    {
        foreach (var contract in type.AllInterfaces)
        {
            if (contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<ITypeSymbol> Parts(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => [array.ElementType],
        INamedTypeSymbol { IsAnonymousType: true } anonymous => anonymous.GetMembers().OfType<IPropertySymbol>().Select(property => property.Type),
        INamedTypeSymbol named => named.TypeArguments.Concat(named.AllInterfaces
            .Where(contract => contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            .Select(contract => contract.TypeArguments[0])),
        _ => [],
    };

    private static bool IsIn(ITypeSymbol type, string systemNamespace) =>
        type.ContainingNamespace is { ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } inner
        && inner.Name == systemNamespace;
}
