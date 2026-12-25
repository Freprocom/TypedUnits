using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>The unit that the declaration of a symbol gives it, kept for one compilation.</summary>
internal sealed class DeclaredUnits
{
    private readonly UnitSymbols _symbols;
    private readonly Compilation _compilation;
    private readonly ConcurrentDictionary<ISymbol, UnitValue?> _symbolUnits = new(SymbolEqualityComparer.Default);
    private readonly ConcurrentDictionary<ISymbol, UnitValue?> _returnUnits = new(SymbolEqualityComparer.Default);

    private readonly ConcurrentDictionary<(string Place, string Why), bool> _unreadable = new();
    private readonly Func<ISymbol, UnitValue?> _read;
    private readonly Func<ISymbol, UnitValue?> _readReturn;

    public DeclaredUnits(UnitSymbols symbols, Compilation compilation)
    {
        _symbols = symbols;
        _compilation = compilation;
        _read = Read;
        _readReturn = method => ReadReturn((IMethodSymbol)method);
    }

    /// <summary>Whether a declaration says <c>Same</c>.</summary>
    public bool IsSame(UnitValue? declared) =>
        declared is { IsKnown: true } && _symbols.Same is { } same && declared.Unit.SameAs(UnitProduct.Atom(same));

    /// <summary>Whether a method takes a unit through a parameter, which its results then share.</summary>
    public bool TakesSame(ImmutableArray<IParameterSymbol> parameters) =>
        parameters.Any(parameter => parameter.RefKind != RefKind.Out && IsSame(Of(parameter)));

    /// <summary>
    /// Whether what a method returns has no unit yet: <c>Same</c> without a parameter that says which. The elements of a
    /// tuple may be of different units, so a tuple keeps <c>Same</c> as a unit.
    /// </summary>
    public bool ReturnsOpen(IMethodSymbol method) =>
        IsSame(OfReturn(method)) && !TakesSame(method.Parameters) && Numbers.TupleIn(method.ReturnType) is null;

    /// <summary>The same for what a method gives through one of its parameters.</summary>
    public bool WritesOpen(IMethodSymbol method, IParameterSymbol parameter) =>
        parameter.RefKind == RefKind.Out && IsSame(Of(parameter)) && !TakesSame(method.Parameters)
        && Numbers.TupleIn(parameter.Type) is null;

    /// <summary>
    /// The same for a property of a number. The property of a record's positional parameter is given any number through
    /// that, so it keeps <c>Same</c> as a unit.
    /// </summary>
    public bool ReadsOpen(IPropertySymbol property) =>
        IsSame(Of(property)) && !TakesSame(property.Parameters) && Numbers.IsNumber(Numbers.WithoutNullable(property.Type))
        && !property.ContainingType.InstanceConstructors
            .SelectMany(constructor => constructor.Parameters)
            .Any(parameter => parameter.Locations.SequenceEqual(property.Locations));

    /// <summary>The unit that numbers written to a property or parameter are held against.</summary>
    public UnitValue? Written(ISymbol symbol) =>
        Of(symbol)?.Giving(
            none: symbol is IPropertySymbol property && ReadsOpen(property)
                || symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol method } parameter && WritesOpen(method, parameter));

    /// <summary>The same for what is returned from a method.</summary>
    public UnitValue? WrittenReturn(IMethodSymbol method) => OfReturn(method)?.Giving(none: ReturnsOpen(method));

    /// <summary>The unit of a field, property or parameter.</summary>
    public UnitValue? Of(ISymbol symbol) => _symbolUnits.GetOrAdd(symbol, _read);

    /// <summary>The unit of what a method returns.</summary>
    public UnitValue? OfReturn(IMethodSymbol method) => _returnUnits.GetOrAdd(method, _readReturn);

    private UnitValue? Read(ISymbol symbol) => symbol switch
    {
        IFieldSymbol field => Own(field),
        IPropertySymbol property => ReadProperty(property),
        IParameterSymbol parameter => ReadParameter(parameter),
        _ => null,
    };

    private UnitValue? Own(IFieldSymbol field) =>
        FromAttributes(field, field.GetAttributes(), field.OriginalDefinition.Type, "field '" + Qualified(field) + "'");

    private UnitValue? ReadProperty(IPropertySymbol property) =>
        Inherited(Chain(property), property.OriginalDefinition.Type) ?? OfAccessors(property);

    /// <summary>A property without a unit but with one on an accessor of it, or of what it overrides, fits everything.</summary>
    private UnitValue? OfAccessors(IPropertySymbol property)
    {
        UnitValue? result = null;
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            foreach (var (_, place, why) in OnAccessors(current))
            {
                result = UnitValue.Failed;
                if (!IsInSource(current))
                {
                    _unreadable.TryAdd((place + " of " + current.ContainingAssembly.Name, why), true);
                }
            }
        }

        return result;
    }

    /// <summary>The units written on the accessors of a property or event, where none is read.</summary>
    public IEnumerable<(AttributeData Unit, string Place, string Why)> OnAccessors(ISymbol member)
    {
        var (kind, accessors, why) = member switch
        {
            IPropertySymbol { IsIndexer: true } indexer => (
                "indexer", new[] { ("get", indexer.GetMethod), ("set", indexer.SetMethod) }, "write it on the indexer"),
            IPropertySymbol property => (
                "property", new[] { ("get", property.GetMethod), ("set", property.SetMethod) }, "write it on the property"),
            IEventSymbol raised => (
                "event",
                new[] { ("add", raised.AddMethod), ("remove", raised.RemoveMethod) },
                "an event takes no unit, but the parameters of a delegate do"),
            _ => ("", [], ""),
        };
        foreach (var (name, accessor) in accessors)
        {
            if (accessor is null)
            {
                continue;
            }

            var of = " of the " + name + " accessor of " + kind + " '" + Qualified(member) + "'";
            foreach (var unit in Units(accessor.GetReturnTypeAttributes()))
            {
                yield return (unit, "the return value" + of, why);
            }

            // The other parameters are the indexer's own.
            if (accessor.MethodKind != MethodKind.PropertyGet)
            {
                foreach (var unit in Units(accessor.Parameters[accessor.Parameters.Length - 1].GetAttributes()))
                {
                    yield return (unit, "the value" + of, why);
                }
            }
        }
    }

    private IEnumerable<AttributeData> Units(ImmutableArray<AttributeData> attributes) =>
        attributes.Where(attribute => _symbols.IsUnit(attribute.AttributeClass));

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
        var (read, unreadable) = ElementUnits.Read(_symbols, attributes, type, description);
        if (unreadable.Count > 0)
        {
            // It is reported, and fits everything from here on.
            if (!IsInSource(symbol))
            {
                foreach (var (_, place, why) in unreadable)
                {
                    _unreadable.TryAdd((place + " of " + symbol.ContainingAssembly.Name, why), true);
                }
            }

            return UnitValue.Failed;
        }

        if (read.Count == 0)
        {
            return null;
        }

        var units = read
            .Select(unit => (unit.Path, Value: Declaring(unit.Unit, OriginOf(symbol, unit.Place))))
            .ToArray();
        return units[0].Path.Length == 0 ? units[0].Value : ElementUnits.Group(units, depth: 0);
    }

    /// <summary>What can't be read in the declarations of other assemblies that have been asked for.</summary>
    public void ReportUnreadable(CompilationAnalysisContext context)
    {
        foreach (var (place, why) in _unreadable.Keys.OrderBy(key => key.Place, StringComparer.Ordinal).ThenBy(key => key.Why, StringComparer.Ordinal))
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.UnreadableReference, Location.None, place, why));
        }
    }

    private UnitValue Declaring(INamedTypeSymbol unit, Origin origin)
    {
        return _symbols.IsPlain(unit) ? UnitValue.DeclaredPlain(origin) : UnitValue.Known(_symbols.Expand(unit), origin).WithRange(_symbols.RangeOf(unit)).WithExact(_symbols.ExactClass(unit));
    }

    private bool IsInSource(ISymbol symbol) =>
        SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, _compilation.Assembly);

    private Origin OriginOf(ISymbol symbol, string description) =>
        IsInSource(symbol)
            ? Origin.InSource(description, symbol.Locations.FirstOrDefault() ?? symbol.ContainingSymbol.Locations[0])
            : Origin.InAssembly(description, symbol.ContainingAssembly);

    private static string Qualified(ISymbol member) => member.ContainingType.Name + "." + member.Name;
}
