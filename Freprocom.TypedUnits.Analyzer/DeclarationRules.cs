using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>
/// The units of a declaration can be read, and they don't give an exact unit to a floating type. The latter is
/// reported where the two first meet: an override or implementation of a member that is floating itself is left to
/// that one.
/// </summary>
internal sealed class DeclarationRules(UnitSymbols symbols, DeclaredUnits declared)
{
    public static void Register(CompilationStartAnalysisContext start, UnitSymbols symbols, DeclaredUnits declared)
    {
        var rules = new DeclarationRules(symbols, declared);
        start.RegisterSymbolAction(rules.Field, SymbolKind.Field);
        start.RegisterSymbolAction(rules.Property, SymbolKind.Property);
        start.RegisterSymbolAction(rules.Method, SymbolKind.Method);
        start.RegisterSymbolAction(rules.Event, SymbolKind.Event);
        start.RegisterSymbolAction(rules.Type, SymbolKind.NamedType);
    }

    /// <summary>The parameters and the return value of a method, also of a local function or a lambda.</summary>
    public IEnumerable<Diagnostic> Signature(IMethodSymbol method, ISymbol named) =>
        method.Parameters.SelectMany(Parameter)
            .Concat(Readable(method.GetReturnTypeAttributes(), method.ReturnType, "return value of '" + named.Name + "'"))
            .Concat(Check(
                declared.OfReturn(method),
                method.ReturnType,
                Originals(method).OfType<IMethodSymbol>().Select(original => original.ReturnType),
                named,
                "return value of '" + named.Name + "'"));

    private IEnumerable<Diagnostic> Parameter(IParameterSymbol parameter) =>
        Readable(parameter.GetAttributes(), parameter.Type, "parameter '" + parameter.Name + "'").Concat(Check(
        declared.Of(parameter),
        parameter.Type,
        Originals(parameter.ContainingSymbol).Select(original => original switch
        {
            IMethodSymbol method => method.Parameters[parameter.Ordinal].Type,
            IPropertySymbol property => property.Parameters[parameter.Ordinal].Type,
            _ => null,
        }),
        parameter,
        "parameter '" + parameter.Name + "'"));

    private IEnumerable<Diagnostic> Readable(ImmutableArray<AttributeData> attributes, ITypeSymbol type, string description) =>
        ElementUnits.Read(symbols, attributes, type, description).Unreadable.Select(Reported);

    private static Diagnostic Reported((AttributeData Unit, string Place, string Why) unreadable) => Diagnostic.Create(
        Diagnostics.Unreadable,
        unreadable.Unit.ApplicationSyntaxReference?.GetSyntax().GetLocation(),
        unreadable.Place,
        unreadable.Why);

    private void Event(SymbolAnalysisContext context) => Report(context, declared.OnAccessors(context.Symbol).Select(Reported));

    private void Field(SymbolAnalysisContext context)
    {
        var field = (IFieldSymbol)context.Symbol;
        if (!field.IsImplicitlyDeclared)
        {
            Report(context, Readable(field.GetAttributes(), field.Type, "field '" + Qualified(field) + "'"));
            Report(context, Check(declared.Of(field), field.Type, [], field, "field '" + Qualified(field) + "'"));
        }
    }

    private void Property(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        Report(context, property.Parameters.SelectMany(Parameter));
        Report(context, declared.OnAccessors(property).Select(Reported));
        Report(context, OnBackingField(property, context.CancellationToken).Select(Reported));
        Report(context, Readable(property.GetAttributes(), property.Type, "property '" + Qualified(property) + "'"));

        // The property of a record's positional parameter is reported on the parameter.
        if (!property.DeclaringSyntaxReferences.Any(declaration => declaration.GetSyntax(context.CancellationToken) is ParameterSyntax))
        {
            Report(context, Check(
                declared.Of(property),
                property.Type,
                Originals(property).OfType<IPropertySymbol>().Select(original => original.Type),
                property,
                "property '" + Qualified(property) + "'"));
        }
    }

    /// <summary>
    /// The units on the backing field of an auto-property, where nothing reads them. A property whose accessors name
    /// the field with <c>field</c> reads them there.
    /// </summary>
    private IEnumerable<(AttributeData Unit, string Place, string Why)> OnBackingField(
        IPropertySymbol property,
        CancellationToken cancellation)
    {
        if (property.DeclaringSyntaxReferences.Any(declaration =>
            declaration.GetSyntax(cancellation).DescendantNodes().OfType<FieldExpressionSyntax>().Any()))
        {
            return [];
        }

        return property.ContainingType.GetMembers()
            .OfType<IFieldSymbol>()
            .Where(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property))
            .SelectMany(field => field.GetAttributes())
            .Where(attribute => symbols.IsUnit(attribute.AttributeClass))
            .Select(attribute => (attribute, "the backing field of property '" + Qualified(property) + "'", "write it on the property"));
    }

    private void Method(SymbolAnalysisContext context)
    {
        // An accessor is checked as its property.
        var method = (IMethodSymbol)context.Symbol;
        if (method.AssociatedSymbol is null && !method.IsImplicitlyDeclared)
        {
            Report(context, Signature(method, method));
        }
    }

    /// <summary>A delegate's signature, or the receiver that an extension block declares for its members.</summary>
    private void Type(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.ExtensionParameter is { } receiver)
        {
            Report(context, Parameter(receiver));
        }

        if (type.DelegateInvokeMethod is { } invoke)
        {
            Report(context, Signature(invoke, type));
        }
    }

    /// <summary>The members of this assembly that a member overrides or implements.</summary>
    private static IEnumerable<ISymbol> Originals(ISymbol member)
    {
        var overridden = DeclarationBases.Overridden(member);
        var implemented = DeclarationBases.Implemented(member);
        return (overridden is null ? implemented : implemented.Prepend(overridden))
            .Where(original => SymbolEqualityComparer.Default.Equals(original.ContainingAssembly, member.ContainingAssembly))

            // As it is written: a member of a generic type says T, which isn't a floating type yet.
            .Select(original => original.OriginalDefinition);
    }

    private IEnumerable<Diagnostic> Check(
        UnitValue? unit,
        ITypeSymbol type,
        IEnumerable<ITypeSymbol?> originals,
        ISymbol at,
        string description)
    {
        if (unit is { IsDeclaredGroup: true })
        {
            var before = originals.OfType<ITypeSymbol>()
                .Select(original => ElementUnits.Elements(unit, original).Select(element => element.Type).ToArray())
                .ToArray();
            return ElementUnits.Elements(unit, type).SelectMany((element, i) => Check(
                element.Unit,
                element.Type,
                before.Select(types => types[i]),
                at,
                element.Unit.Kind == UnitKind.Grouped ? description : element.Unit.Origins[0].Description));
        }

        return Single(unit, type, originals, at, description);
    }

    private IEnumerable<Diagnostic> Single(
        UnitValue? unit,
        ITypeSymbol type,
        IEnumerable<ITypeSymbol?> originals,
        ISymbol at,
        string description)
    {
        if (unit is { IsKnown: true } && symbols.ExactIn(unit) is { } exact && Numbers.Floating(type) is { } floating
            && !originals.Any(original => original is not null && Numbers.Floating(original) is not null))
        {
            yield return UnitChecks.Inexact(at.Locations[0], description, unit, floating, exact);
        }
    }

    private static void Report(SymbolAnalysisContext context, IEnumerable<Diagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static string Qualified(ISymbol member) => member.ContainingType.Name + "." + member.Name;
}
