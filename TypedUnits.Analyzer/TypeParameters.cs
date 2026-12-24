using System.Linq;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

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
                    var last = used.TypeArguments.ToList().FindLastIndex(Numbers.CanHold);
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

    /// <summary>What a type lists when it is enumerated, if it can be.</summary>
    public static ITypeSymbol? ElementOf(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol named => named.AllInterfaces.Append(named)
            .Where(listing => listing.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            .Select(listing => listing.TypeArguments.First())
            .FirstOrDefault(),
        _ => null,
    };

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
