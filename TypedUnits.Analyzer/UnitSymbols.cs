using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>The types of the TypedUnits library as one compilation sees them.</summary>
internal sealed class UnitSymbols
{
    private readonly Compilation _compilation;
    private readonly INamedTypeSymbol _unit;
    private readonly INamedTypeSymbol? _inRange;
    private readonly INamedTypeSymbol? _exact;
    private readonly INamedTypeSymbol? _per;
    private readonly INamedTypeSymbol? _times;
    private readonly INamedTypeSymbol? _plain;

    private UnitSymbols(Compilation compilation, INamedTypeSymbol unit)
    {
        _compilation = compilation;
        _unit = unit;
        _inRange = compilation.GetTypeByMetadataName("TypedUnits.InRangeAttribute");
        _exact = compilation.GetTypeByMetadataName("TypedUnits.ExactAttribute");
        _per = compilation.GetTypeByMetadataName("TypedUnits.Per`2");
        _times = compilation.GetTypeByMetadataName("TypedUnits.Times`2");
        _plain = compilation.GetTypeByMetadataName("TypedUnits.Plain");
        Same = compilation.GetTypeByMetadataName("TypedUnits.Same");
        StrictUnits = compilation.GetTypeByMetadataName("TypedUnits.StrictUnitsAttribute");
        Extensions = compilation.GetTypeByMetadataName("TypedUnits.UnitExtensions");
    }

    public INamedTypeSymbol? Same { get; }

    public INamedTypeSymbol? Extensions { get; }

    public INamedTypeSymbol? StrictUnits { get; }

    public static UnitSymbols? Find(Compilation compilation)
    {
        var unit = compilation.GetTypeByMetadataName("TypedUnits.Unit");
        return unit is null ? null : new UnitSymbols(compilation, unit);
    }

    public bool IsUnit(INamedTypeSymbol? type)
    {
        for (var current = type?.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, _unit))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsPlain(ITypeSymbol? type) => SymbolEqualityComparer.Default.Equals(type, _plain);

    public bool IsSame(ITypeSymbol? type) => SymbolEqualityComparer.Default.Equals(type, Same);

    /// <summary>The ends a unit class gives its values, if it gives any.</summary>
    public (double Minimum, double Maximum)? Ends(ITypeSymbol unit)
    {
        var said = unit.OriginalDefinition.GetAttributes()
            .FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _inRange));
        var ends = said?.ConstructorArguments.Select(argument => argument.Value).OfType<double>().ToArray() ?? [];
        return ends.Length != 0 ? (ends.First(), ends.Last()) : null;
    }

    /// <summary>The range of a unit class. One that holds no value is reported on its class, and is none here.</summary>
    public UnitRange? RangeOf(ITypeSymbol unit) =>
        Ends(unit) is var (minimum, maximum) && !(minimum > maximum)
            ? new UnitRange(minimum, maximum, ClassOrigin(unit))
            : null;

    /// <summary>A unit class that says its quantities are exact, as what says so.</summary>
    public Origin? ExactClass(ITypeSymbol unit) =>
        unit.OriginalDefinition.GetAttributes()
            .Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _exact))
            ? ClassOrigin(unit)
            : null;

    /// <summary>
    /// What makes a value exact: the class its unit was declared by, or a unit that its unit contains in any power.
    /// </summary>
    public Origin? ExactIn(UnitValue value) =>
        value.Kind == UnitKind.Grouped
            ? value.Parts.OrderBy(part => part.Key, StringComparer.Ordinal).Select(part => ExactIn(part.Value)).FirstOrDefault(exact => exact is not null)
            : value.Exact ?? value.Unit.Atoms
                .OrderBy(atom => atom.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), StringComparer.Ordinal)
                .Select(ExactClass)
                .FirstOrDefault(exact => exact is not null);

    /// <summary>A unit class as what declares something about its unit.</summary>
    private Origin ClassOrigin(ITypeSymbol unit)
    {
        var name = unit.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        return SymbolEqualityComparer.Default.Equals(unit.ContainingAssembly, _compilation.Assembly)
            ? Origin.InSource(name, unit.OriginalDefinition.Locations[0])
            : Origin.InAssembly(name, unit.ContainingAssembly);
    }

    /// <summary>Takes <c>Per</c> and <c>Times</c> apart into the units they are made of.</summary>
    public UnitProduct Expand(ITypeSymbol unit)
    {
        var product = UnitProduct.Empty;
        var pending = new Stack<(ITypeSymbol Type, int Exponent)>();
        pending.Push((unit, 1));
        while (pending.Count > 0)
        {
            var (type, exponent) = pending.Pop();
            if (Composite(type) is { } composite)
            {
                var isPer = SymbolEqualityComparer.Default.Equals(composite.OriginalDefinition, _per);
                pending.Push((composite.TypeArguments[0], exponent));
                pending.Push((composite.TypeArguments[1], isPer ? -exponent : exponent));
            }
            else if (!IsPlain(type))
            {
                product = product.Multiply(UnitProduct.Atom(type), exponent);
            }
        }

        return product;
    }

    /// <summary>The <c>Per</c> or <c>Times</c> a unit expands to. A cyclic class would expand without end, so it has none.</summary>
    private INamedTypeSymbol? Composite(ITypeSymbol type)
    {
        var composite = Base(type);
        return composite is null || type is not INamedTypeSymbol named || IsCyclic(named.OriginalDefinition) ? null : composite;
    }

    private INamedTypeSymbol? Base(ITypeSymbol type)
    {
        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (IsOperator(current))
            {
                return current;
            }
        }

        return null;
    }

    private bool IsOperator(INamedTypeSymbol type) =>
        SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _per)
        || SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _times);

    /// <summary>
    /// Whether the type arguments of a class's <c>Per</c> or <c>Times</c> base lead back to the class, through any
    /// nesting and through the bases of the classes met on the way. Each definition is followed once.
    /// </summary>
    private bool IsCyclic(INamedTypeSymbol definition)
    {
        if (IsOperator(definition) || Base(definition) is not { } start)
        {
            return false;
        }

        var followed = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>(start.TypeArguments);
        while (pending.Count > 0)
        {
            var type = pending.Pop();
            if (type is IArrayTypeSymbol array)
            {
                pending.Push(array.ElementType);
            }

            if (type is not INamedTypeSymbol named)
            {
                continue;
            }

            if (SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, definition))
            {
                return true;
            }

            foreach (var argument in named.TypeArguments)
            {
                pending.Push(argument);
            }

            if (followed.Add(named.OriginalDefinition) && Base(named.OriginalDefinition) is { } next)
            {
                foreach (var argument in next.TypeArguments)
                {
                    pending.Push(argument);
                }
            }
        }

        return false;
    }
}
