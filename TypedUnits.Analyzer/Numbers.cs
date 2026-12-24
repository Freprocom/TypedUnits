using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>Which types are numbers, and which can carry them.</summary>
internal static class Numbers
{
    public static bool IsNumber(ITypeSymbol type) =>
        type.SpecialType is (>= SpecialType.System_SByte and <= SpecialType.System_Double)
            or SpecialType.System_IntPtr or SpecialType.System_UIntPtr
        || (type.SpecialType == SpecialType.None
            && type.AllInterfaces.Any(contract => contract.Name == "INumber" && IsIn(contract, "Numerics")));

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

    private static bool Any(ITypeSymbol type, Func<ITypeSymbol, bool> wanted, Func<ITypeSymbol, bool> entered)
    {
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);
        while (pending.Count > 0)
        {
            var part = pending.Pop();
            if (wanted(part))
            {
                return true;
            }

            if (entered(part) && seen.Add(part))
            {
                foreach (var inner in Parts(part))
                {
                    pending.Push(inner);
                }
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
