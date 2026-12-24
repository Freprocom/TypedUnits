using System.Collections.Concurrent;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>The unit that the declaration of a symbol gives it, kept for one compilation.</summary>
internal sealed class DeclaredUnits
{
    private readonly UnitSymbols _symbols;
    private readonly Compilation _compilation;
    private readonly ConcurrentDictionary<ISymbol, UnitValue?> _symbolUnits = new(SymbolEqualityComparer.Default);
    private readonly ConcurrentDictionary<ISymbol, UnitValue?> _returnUnits = new(SymbolEqualityComparer.Default);

    public DeclaredUnits(UnitSymbols symbols, Compilation compilation)
    {
        _symbols = symbols;
        _compilation = compilation;
    }

    /// <summary>The unit of a field, property or parameter.</summary>
    public UnitValue? Of(ISymbol symbol) => _symbolUnits.GetOrAdd(symbol, Read);

    /// <summary>The unit of what a method returns.</summary>
    public UnitValue? OfReturn(IMethodSymbol method) => _returnUnits.GetOrAdd(method, _ => ReadReturn(method));

    private UnitValue? Read(ISymbol symbol) => symbol switch
    {
        IFieldSymbol field => FromAttributes(field, field.GetAttributes(), "field '" + Qualified(field) + "'"),
        IPropertySymbol property => ReadProperty(property),
        IParameterSymbol parameter => ReadParameter(parameter),
        _ => null,
    };

    private UnitValue? ReadProperty(IPropertySymbol property)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (Own(current) is { } unit)
            {
                return unit;
            }
        }

        return DeclarationBases.Contracts(property).Select(Of).FirstOrDefault(unit => unit is not null);
    }

    /// <summary>The unit that a property's own declaration gives it.</summary>
    public UnitValue? Own(IPropertySymbol property) =>
        FromAttributes(property, property.GetAttributes(), "property '" + Qualified(property) + "'")
        ?? FromRecordParameter(property);

    /// <summary>The unit that a parameter's own declaration gives it.</summary>
    public UnitValue? Own(IParameterSymbol parameter) =>
        FromAttributes(parameter, parameter.GetAttributes(), "parameter '" + parameter.Name + "'");

    /// <summary>The unit that a method's own declaration gives to what it returns.</summary>
    public UnitValue? OwnReturn(IMethodSymbol method) =>
        FromAttributes(method, method.GetReturnTypeAttributes(), "return value of '" + method.Name + "'");

    private UnitValue? FromRecordParameter(IPropertySymbol property)
    {
        if (!property.ContainingType.IsRecord)
        {
            return null;
        }

        return property.ContainingType.InstanceConstructors
            .SelectMany(constructor => constructor.Parameters)
            .Where(parameter => parameter.Name == property.Name && SymbolEqualityComparer.Default.Equals(parameter.Type, property.Type))
            .Select(parameter => FromAttributes(parameter, parameter.GetAttributes(), "property '" + Qualified(property) + "'"))
            .FirstOrDefault(unit => unit is not null);
    }

    private UnitValue? ReadParameter(IParameterSymbol parameter)
    {
        if (parameter.ContainingSymbol is IMethodSymbol { AssociatedSymbol: IPropertySymbol property } accessor)
        {
            // An accessor has the indexer's parameters, and a setter has the value after them.
            return parameter.Ordinal < property.Parameters.Length
                ? Of(property.Parameters[parameter.Ordinal])
                : accessor.MethodKind == MethodKind.PropertySet ? Of(property) : null;
        }

        var current = parameter;
        while (current is not null)
        {
            if (Own(current) is { } unit)
            {
                return unit;
            }

            current = Overridden(current);
        }

        // A record's positional parameter has what its property takes from what that overrides or implements. A unit
        // written on the property alone is the property's.
        if (DeclarationBases.Positional(parameter) is { } declaredBy && Own(declaredBy) is null)
        {
            return Of(declaredBy);
        }

        return DeclarationBases.Contracts(parameter.ContainingSymbol)
            .Select(contract => contract switch
            {
                IMethodSymbol method => Of(method.Parameters[parameter.Ordinal]),
                IPropertySymbol indexer => Of(indexer.Parameters[parameter.Ordinal]),
                _ => null,
            })
            .FirstOrDefault(unit => unit is not null);
    }

    private static IParameterSymbol? Overridden(IParameterSymbol parameter) => parameter.ContainingSymbol switch
    {
        IMethodSymbol { OverriddenMethod: { } method } => method.Parameters[parameter.Ordinal],
        IPropertySymbol { OverriddenProperty: { } property } => property.Parameters[parameter.Ordinal],
        _ => null,
    };

    private UnitValue? ReadReturn(IMethodSymbol method)
    {
        if (method is { MethodKind: MethodKind.PropertyGet, AssociatedSymbol: IPropertySymbol property })
        {
            return Of(property);
        }

        for (var current = method; current is not null; current = current.OverriddenMethod)
        {
            if (OwnReturn(current) is { } unit)
            {
                return unit;
            }
        }

        return DeclarationBases.Contracts(method)
            .OfType<IMethodSymbol>()
            .Select(OfReturn)
            .FirstOrDefault(unit => unit is not null);
    }

    private UnitValue? FromAttributes(ISymbol symbol, System.Collections.Immutable.ImmutableArray<AttributeData> attributes, string description)
    {
        var unit = attributes.Select(attribute => attribute.AttributeClass).FirstOrDefault(_symbols.IsUnit);
        if (unit is null)
        {
            return null;
        }

        var origin = OriginOf(symbol, description);
        return _symbols.IsPlain(unit) ? UnitValue.DeclaredPlain(origin) : UnitValue.Known(_symbols.Expand(unit), origin).WithRange(_symbols.RangeOf(unit)).WithExact(_symbols.ExactClass(unit));
    }

    private Origin OriginOf(ISymbol symbol, string description) =>
        SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, _compilation.Assembly)
            ? Origin.InSource(description, symbol.Locations.FirstOrDefault() ?? symbol.ContainingSymbol.Locations[0])
            : Origin.InAssembly(description, symbol.ContainingAssembly);

    private static string Qualified(ISymbol member) => member.ContainingType.Name + "." + member.Name;
}
