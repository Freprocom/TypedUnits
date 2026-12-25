using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>A member doesn't declare another unit than a member that it overrides or implements.</summary>
internal sealed class RedeclarationRules(DeclaredUnits declared)
{
    public static void Register(CompilationStartAnalysisContext start, DeclaredUnits declared)
    {
        var rules = new RedeclarationRules(declared);
        start.RegisterSymbolAction(rules.Method, SymbolKind.Method);
        start.RegisterSymbolAction(rules.Property, SymbolKind.Property);
        start.RegisterSymbolAction(rules.Type, SymbolKind.NamedType);
    }

    private void Method(SymbolAnalysisContext context)
    {
        // An accessor is compared as its property.
        var method = (IMethodSymbol)context.Symbol;
        if (method.AssociatedSymbol is not null)
        {
            return;
        }

        foreach (var inherited in Bases(method))
        {
            var other = (IMethodSymbol)inherited;
            Compare(context, method, declared.OwnReturn(method), declared.OfReturn(other));
            for (var i = 0; i < method.Parameters.Length; i++)
            {
                Compare(context, method, declared.Own(method.Parameters[i]), declared.Of(other.Parameters[i]));
            }
        }
    }

    private void Property(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        foreach (var inherited in Bases(property))
        {
            var other = (IPropertySymbol)inherited;
            Compare(context, property, declared.Own(property), declared.Of(other));
            for (var i = 0; i < property.Parameters.Length; i++)
            {
                Compare(context, property, declared.Own(property.Parameters[i]), declared.Of(other.Parameters[i]));
            }
        }
    }

    /// <summary>
    /// An interface member that a class implements with a member of a base class: a unit that member has of its own
    /// is reported on the class, which is what says the two are one.
    /// </summary>
    private void Type(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind == TypeKind.Interface)
        {
            return;
        }

        var before = type.BaseType?.AllInterfaces ?? ImmutableArray<INamedTypeSymbol>.Empty;
        foreach (var contracted in type.AllInterfaces.Except<INamedTypeSymbol>(before, SymbolEqualityComparer.Default)
            .SelectMany(contract => contract.GetMembers()))
        {
            var implementation = type.FindImplementationForInterfaceMember(contracted);
            if (implementation is null || implementation.ContainingType.TypeKind == TypeKind.Interface
                || SymbolEqualityComparer.Default.Equals(implementation.ContainingType, type))
            {
                continue;
            }

            if (implementation is IMethodSymbol { AssociatedSymbol: null } method)
            {
                var other = (IMethodSymbol)contracted;
                Compare(context, type, declared.OfReturn(method), declared.OfReturn(other));
                for (var i = 0; i < method.Parameters.Length; i++)
                {
                    Compare(context, type, declared.Of(method.Parameters[i]), declared.Of(other.Parameters[i]));
                }
            }
            else if (implementation is IPropertySymbol property)
            {
                var other = (IPropertySymbol)contracted;
                Compare(context, type, declared.Of(property), declared.Of(other));
                for (var i = 0; i < property.Parameters.Length; i++)
                {
                    Compare(context, type, declared.Of(property.Parameters[i]), declared.Of(other.Parameters[i]));
                }
            }
        }
    }

    private static IEnumerable<ISymbol> Bases(ISymbol member)
    {
        var implemented = DeclarationBases.Implemented(member);
        return DeclarationBases.Overridden(member) is { } overridden ? implemented.Prepend(overridden) : implemented;
    }

    private static void Compare(SymbolAnalysisContext context, ISymbol member, UnitValue? own, UnitValue? inherited)
    {
        // What can't be read is reported as that.
        if (own is null || inherited is null || own.Kind == UnitKind.Failed || inherited.Kind == UnitKind.Failed)
        {
            return;
        }

        if (own.Kind == UnitKind.Grouped || inherited.Kind == UnitKind.Grouped)
        {
            // Element by element. A unit for the whole is one for each element.
            var names = own.Parts.Keys.Union(inherited.Parts.Keys).OrderBy(ElementUnits.Index);
            foreach (var name in names)
            {
                Compare(
                    context,
                    member,
                    own.Kind == UnitKind.Grouped ? own.Find(name) : own,
                    inherited.Kind == UnitKind.Grouped ? inherited.Find(name) : inherited);
            }
        }
        else if (!own.Unit.SameAs(inherited.Unit))
        {
            context.ReportDiagnostic(UnitChecks.Redeclared(member.Locations[0], own, inherited));
        }
    }
}
