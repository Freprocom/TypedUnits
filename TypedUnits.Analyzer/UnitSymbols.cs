using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>The types of the TypedUnits library as one compilation sees them.</summary>
internal sealed class UnitSymbols
{
    private readonly INamedTypeSymbol _unit;
    private readonly INamedTypeSymbol? _per;
    private readonly INamedTypeSymbol? _times;

    private UnitSymbols(Compilation compilation, INamedTypeSymbol unit)
    {
        _unit = unit;
        _per = compilation.GetTypeByMetadataName("TypedUnits.Per`2");
        _times = compilation.GetTypeByMetadataName("TypedUnits.Times`2");
        Same = compilation.GetTypeByMetadataName("TypedUnits.Same");
        Extensions = compilation.GetTypeByMetadataName("TypedUnits.UnitExtensions");
    }

    public INamedTypeSymbol? Same { get; }

    public INamedTypeSymbol? Extensions { get; }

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

    public bool IsSame(ITypeSymbol? type) => SymbolEqualityComparer.Default.Equals(type, Same);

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
            else
            {
                product = product.Multiply(UnitProduct.Atom(type), exponent);
            }
        }

        return product;
    }

    private INamedTypeSymbol? Composite(ITypeSymbol type)
    {
        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, _per)
                || SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, _times))
            {
                return current;
            }
        }

        return null;
    }
}
