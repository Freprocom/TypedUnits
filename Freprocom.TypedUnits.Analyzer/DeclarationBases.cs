using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>The declarations that a member overrides or implements.</summary>
internal static class DeclarationBases
{
    /// <summary>Whether a symbol is in the <c>System</c> namespace or one inside it.</summary>
    public static bool IsOfBaseLibrary(ISymbol symbol)
    {
        var outermost = symbol.ContainingNamespace;
        while (outermost is { ContainingNamespace.IsGlobalNamespace: false })
        {
            outermost = outermost.ContainingNamespace;
        }

        return outermost is { Name: "System" };
    }

    /// <summary>The member that this one overrides, if it overrides one.</summary>
    public static ISymbol? Overridden(ISymbol member) => member switch
    {
        IMethodSymbol method => method.OverriddenMethod,
        IPropertySymbol property => property.OverriddenProperty,
        _ => null,
    };

    /// <summary>The interface members that this member, or one that it overrides, implements.</summary>
    public static IEnumerable<ISymbol> Contracts(ISymbol member)
    {
        for (ISymbol? current = member; current is not null; current = Overridden(current))
        {
            foreach (var contract in Implemented(current))
            {
                yield return contract;
            }
        }
    }

    /// <summary>The property that a parameter of a record's primary constructor declares, if it declares one.</summary>
    public static IPropertySymbol? Positional(IParameterSymbol parameter) =>
        parameter.ContainingType is { IsRecord: true } type
            ? type.GetMembers(parameter.Name)
                .OfType<IPropertySymbol>()
                .FirstOrDefault(property => property.Locations.SequenceEqual(parameter.Locations))
            : null;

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
