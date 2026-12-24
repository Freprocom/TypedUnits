using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>The declarations that a member overrides or implements.</summary>
internal static class DeclarationBases
{
    /// <summary>The member that this one overrides, if it overrides one.</summary>
    public static ISymbol? Overridden(ISymbol member) => member switch
    {
        IMethodSymbol method => method.OverriddenMethod,
        IPropertySymbol property => property.OverriddenProperty,
        _ => null,
    };

    /// <summary>The interface members that this member implements, explicitly or not.</summary>
    public static IEnumerable<ISymbol> Implemented(ISymbol member)
    {
        if (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction }
            || member.ContainingType is not { TypeKind: not TypeKind.Interface } type)
        {
            return member switch
            {
                IMethodSymbol method => method.ExplicitInterfaceImplementations,
                IPropertySymbol property => property.ExplicitInterfaceImplementations,
                _ => [],
            };
        }

        return type.AllInterfaces
            .SelectMany(contract => contract.GetMembers())
            .Where(contracted => contracted.Kind == member.Kind
                && SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(contracted), member));
    }
}
