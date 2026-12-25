using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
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
        IFieldSymbol field => Own(field),
        IPropertySymbol property => ReadProperty(property),
        IParameterSymbol parameter => ReadParameter(parameter),
        _ => null,
    };

    private UnitValue? Own(IFieldSymbol field) =>
        FromAttributes(field, field.GetAttributes(), field.OriginalDefinition.Type, "field '" + Qualified(field) + "'");

    private UnitValue? ReadProperty(IPropertySymbol property) => Inherited(Chain(property), property.OriginalDefinition.Type);

    private IEnumerable<UnitValue?> Chain(IPropertySymbol property)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            yield return Own(current);
        }

        foreach (var contract in DeclarationBases.Contracts(property))
        {
            yield return Of(contract);
        }
    }

    /// <summary>
    /// The first unit of a member and what it inherits from, in that order. Where that is for elements of a tuple, the
    /// ones after it give the elements it says nothing about.
    /// </summary>
    private static UnitValue? Inherited(IEnumerable<UnitValue?> chain, ITypeSymbol type)
    {
        UnitValue? result = null;
        foreach (var unit in chain)
        {
            if (unit is not null)
            {
                result = result is null ? unit : ElementUnits.Inherit(result, unit, type);
                if (result.Kind != UnitKind.Grouped)
                {
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>The unit that a property's own declaration gives it.</summary>
    public UnitValue? Own(IPropertySymbol property) =>
        FromAttributes(property, property.GetAttributes(), property.OriginalDefinition.Type, "property '" + Qualified(property) + "'")
        ?? FromRecordParameter(property);

    /// <summary>The unit that a parameter's own declaration gives it.</summary>
    public UnitValue? Own(IParameterSymbol parameter) => FromAttributes(
        parameter, parameter.GetAttributes(), parameter.OriginalDefinition.Type, "parameter '" + parameter.Name + "'");

    /// <summary>The unit that a method's own declaration gives to what it returns.</summary>
    public UnitValue? OwnReturn(IMethodSymbol method) => FromAttributes(
        method, method.GetReturnTypeAttributes(), method.OriginalDefinition.ReturnType, "return value of '" + method.Name + "'");

    private UnitValue? FromRecordParameter(IPropertySymbol property)
    {
        if (!property.ContainingType.IsRecord)
        {
            return null;
        }

        return property.ContainingType.InstanceConstructors
            .SelectMany(constructor => constructor.Parameters)
            .Where(parameter => parameter.Name == property.Name && SymbolEqualityComparer.Default.Equals(parameter.Type, property.Type))
            .Select(parameter => FromAttributes(
                parameter, parameter.GetAttributes(), parameter.OriginalDefinition.Type, "property '" + Qualified(property) + "'"))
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

        return Inherited(Chain(parameter), parameter.OriginalDefinition.Type);
    }

    private IEnumerable<UnitValue?> Chain(IParameterSymbol parameter)
    {
        var current = parameter;
        while (current is not null)
        {
            yield return Own(current);
            current = Overridden(current);
        }

        // A record's positional parameter has what its property takes from what that overrides or implements. A unit
        // written on the property alone is the property's.
        if (DeclarationBases.Positional(parameter) is { } declaredBy && Own(declaredBy) is null)
        {
            yield return Of(declaredBy);
            yield break;
        }

        foreach (var contract in DeclarationBases.Contracts(parameter.ContainingSymbol))
        {
            yield return contract switch
            {
                IMethodSymbol method => Of(method.Parameters[parameter.Ordinal]),
                IPropertySymbol indexer => Of(indexer.Parameters[parameter.Ordinal]),
                _ => null,
            };
        }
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

        return Inherited(Chain(method), method.OriginalDefinition.ReturnType);
    }

    private IEnumerable<UnitValue?> Chain(IMethodSymbol method)
    {
        for (var current = method; current is not null; current = current.OverriddenMethod)
        {
            yield return OwnReturn(current);
        }

        foreach (var contract in DeclarationBases.Contracts(method).OfType<IMethodSymbol>())
        {
            yield return OfReturn(contract);
        }
    }

    private UnitValue? FromAttributes(ISymbol symbol, ImmutableArray<AttributeData> attributes, ITypeSymbol type, string description)
    {
        var units = attributes.Where(attribute => _symbols.IsUnit(attribute.AttributeClass)).ToArray();
        var elements = new List<(int[] Path, UnitValue Value)>();
        foreach (var attribute in units)
        {
            if (ElementUnits.Named(attribute) is { } name && ElementUnits.Path(type, name) is { } path)
            {
                elements.Add((path, Declaring(attribute, OriginOf(symbol, "element '" + name + "' of " + description))));
            }
        }

        if (elements.Count > 0)
        {
            return ElementUnits.Group(elements);
        }

        return units.Length == 0 ? null : Declaring(units[0], OriginOf(symbol, description));
    }

    private UnitValue Declaring(AttributeData attribute, Origin origin)
    {
        var unit = attribute.AttributeClass!;
        return _symbols.IsPlain(unit) ? UnitValue.DeclaredPlain(origin) : UnitValue.Known(_symbols.Expand(unit), origin).WithRange(_symbols.RangeOf(unit)).WithExact(_symbols.ExactClass(unit));
    }

    private Origin OriginOf(ISymbol symbol, string description) =>
        SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, _compilation.Assembly)
            ? Origin.InSource(description, symbol.Locations.FirstOrDefault() ?? symbol.ContainingSymbol.Locations[0])
            : Origin.InAssembly(description, symbol.ContainingAssembly);

    private static string Qualified(ISymbol member) => member.ContainingType.Name + "." + member.Name;
}
