using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>A unit in normal form: each atomic unit with its exponent, none of them zero.</summary>
internal sealed class UnitProduct
{
    public static readonly UnitProduct Empty = new(ImmutableDictionary.Create<ITypeSymbol, int>(SymbolEqualityComparer.Default));

    /// <summary>The exponent that is left unwritten.</summary>
    private const int FirstPower = 1;

    private readonly ImmutableDictionary<ITypeSymbol, int> _exponents;

    private UnitProduct(ImmutableDictionary<ITypeSymbol, int> exponents) => _exponents = exponents;

    public bool IsEmpty => _exponents.IsEmpty;

    /// <summary>The units it is a product of, those above the line first, as a message writes them.</summary>
    public IEnumerable<ITypeSymbol> Atoms => _exponents
        .OrderBy(factor => factor.Value < 0)
        .ThenBy(factor => factor.Key.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), StringComparer.Ordinal)
        .Select(factor => factor.Key);

    public static UnitProduct Atom(ITypeSymbol unit) => new(Empty._exponents.Add(unit, FirstPower));

    public UnitProduct Multiply(UnitProduct other, int power)
    {
        var exponents = _exponents;
        foreach (var factor in other._exponents)
        {
            exponents.TryGetValue(factor.Key, out var exponent);
            exponent += factor.Value * power;
            exponents = exponent == 0 ? exponents.Remove(factor.Key) : exponents.SetItem(factor.Key, exponent);
        }

        return new UnitProduct(exponents);
    }

    /// <summary>The root of this degree, if the degree divides every exponent.</summary>
    public UnitProduct? Root(int degree) =>
        _exponents.Values.All(exponent => exponent % degree == 0)
            ? new UnitProduct(_exponents.Aggregate(_exponents, (root, factor) => root.SetItem(factor.Key, factor.Value / degree)))
            : null;

    public bool SameAs(UnitProduct other)
    {
        if (_exponents.Count != other._exponents.Count)
        {
            return false;
        }

        foreach (var factor in _exponents)
        {
            if (!other._exponents.TryGetValue(factor.Key, out var exponent) || exponent != factor.Value)
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString()
    {
        var factors = _exponents
            .Select(factor => (Name: factor.Key.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), Exponent: factor.Value))
            .OrderBy(factor => factor.Name, StringComparer.Ordinal)
            .ToList();
        var numerator = string.Join("*", factors.Where(factor => factor.Exponent > 0).Select(factor => Power(factor.Name, factor.Exponent)));
        var denominator = string.Concat(factors.Where(factor => factor.Exponent < 0).Select(factor => "/" + Power(factor.Name, -factor.Exponent)));
        return (numerator.Length == 0 ? "1" : numerator) + denominator;
    }

    private static string Power(string name, int exponent) => exponent == FirstPower ? name : name + "^" + exponent;
}
