using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TypedUnits.Analyzer;

/// <summary>A member doesn't declare another unit than a member that it overrides or implements.</summary>
internal sealed class RedeclarationRules(DeclaredUnits declared)
{
    public static void Register(CompilationStartAnalysisContext start, DeclaredUnits declared)
    {
        var rules = new RedeclarationRules(declared);
        start.RegisterSymbolAction(rules.Method, SymbolKind.Method);
        start.RegisterSymbolAction(rules.Property, SymbolKind.Property);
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

    private static IEnumerable<ISymbol> Bases(ISymbol member)
    {
        var implemented = DeclarationBases.Implemented(member);
        return DeclarationBases.Overridden(member) is { } overridden ? implemented.Prepend(overridden) : implemented;
    }

    private static void Compare(SymbolAnalysisContext context, ISymbol member, UnitValue? own, UnitValue? inherited)
    {
        if (own is not null && inherited is not null && !own.Unit.SameAs(inherited.Unit))
        {
            context.ReportDiagnostic(UnitChecks.Redeclared(member.Locations[0], own, inherited));
        }
    }
}
