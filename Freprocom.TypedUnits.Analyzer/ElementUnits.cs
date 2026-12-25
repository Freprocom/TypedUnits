using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Units that are declared for elements of a tuple.</summary>
internal static class ElementUnits
{
    /// <summary>The name of an element in a group.</summary>
    public static string Name(int index) => "Item" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>The <c>Element</c> a unit attribute names, if it names one.</summary>
    public static string? Named(AttributeData attribute) => attribute.NamedArguments
        .Where(argument => argument.Key == "Element")
        .Select(argument => argument.Value.Value)
        .OfType<string>()
        .FirstOrDefault();

    /// <summary>
    /// What the unit attributes of one declaration say: each with the element it is for, or with an empty path for the
    /// whole. And what can't be read: the attribute, the place and what is wrong there.
    /// </summary>
    public static (List<(AttributeData Attribute, INamedTypeSymbol Unit, int[] Path, string Place)> Read, List<(AttributeData Unit, string Place, string Why)> Unreadable) Read(
        UnitSymbols symbols,
        ImmutableArray<AttributeData> attributes,
        ITypeSymbol type,
        string description)
    {
        var units = new List<(AttributeData Attribute, INamedTypeSymbol Unit)>();
        foreach (var attribute in attributes)
        {
            if (attribute.AttributeClass is { } unitClass && symbols.IsUnit(unitClass))
            {
                units.Add((attribute, unitClass));
            }
        }

        var byElement = units.Any(unit => Named(unit.Attribute) is not null);
        var read = new List<(AttributeData Attribute, INamedTypeSymbol Unit, int[] Path, string Place)>();
        var unreadable = new List<(AttributeData, string, string)>();
        foreach (var (attribute, unit) in units)
        {
            var name = Named(attribute);
            var place = name is null ? description : "element '" + name + "' of " + description;
            var at = name is null ? (System.Array.Empty<int>(), type) : Find(type, name);
            if (name is null && byElement)
            {
                unreadable.Add((attribute, place, "it has no Element, but another unit there has one"));
            }
            else if (name is not null && symbols.IsSame(unit))
            {
                unreadable.Add((attribute, place, "Same takes no Element"));
            }
            else if (at is not var (path, element))
            {
                unreadable.Add((attribute, description, Numbers.TupleIn(type) is null
                    ? Written(type) + " has no tuple, so it takes no Element"
                    : Written(type) + " has no element '" + name + "'"));
            }
            else if (name is not null && !Numbers.CanHold(element))
            {
                unreadable.Add((attribute, place, Written(element) + " isn't a number"));
            }
            else if (read.Any(other => other.Path.Zip(path, (first, second) => first == second).All(same => same)))
            {
                // One is the other, or an element of it.
                unreadable.Add((attribute, place, "it already has a unit"));
            }
            else
            {
                read.Add((attribute, unit, path, place));
            }
        }

        return (read, unreadable);
    }

    private static string Written(ITypeSymbol type) => "'" + type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + "'";

    /// <summary>
    /// The element of this name in the tuples of a type: the index at each level of a name with dots, and its type.
    /// Null if the type has no such element.
    /// </summary>
    private static (int[] Path, ITypeSymbol Type)? Find(ITypeSymbol type, string name)
    {
        var path = new List<int>();
        var current = type;
        foreach (var segment in name.Split('.'))
        {
            if (Numbers.TupleIn(current) is not { } tuple)
            {
                return null;
            }

            var elements = tuple.TupleElements;
            var index = Enumerable.Range(0, elements.Length)
                .Where(i => elements[i].Name == segment || Name(i) == segment)
                .DefaultIfEmpty(-1)
                .First();
            if (index < 0)
            {
                return null;
            }

            path.Add(index);
            current = elements[index].Type;
        }

        return (path.ToArray(), current);
    }

    /// <summary>The group of the units at these paths.</summary>
    public static UnitValue Group(IReadOnlyList<(int[] Path, UnitValue Value)> units, int depth) =>
        UnitValue.DeclaredGroup(units.GroupBy(unit => unit.Path[depth]).Select(element =>
        {
            var whole = element.Where(unit => unit.Path.Length == depth + 1).Select(unit => unit.Value).FirstOrDefault();
            return (Name(element.Key), whole ?? Group(element.ToArray(), depth + 1));
        }).ToArray());

    /// <summary>
    /// A member's own units for elements, with those that it inherits for the elements it says nothing about. An
    /// inherited unit for the whole is one for each element.
    /// </summary>
    public static UnitValue Inherit(UnitValue own, UnitValue inherited, ITypeSymbol type)
    {
        if (own.Kind != UnitKind.Grouped || Numbers.TupleIn(type) is not { } tuple)
        {
            return own;
        }

        var parts = new List<(string Name, UnitValue Value)>();
        for (var i = 0; i < tuple.TupleElements.Length; i++)
        {
            var (name, element) = (Name(i), tuple.TupleElements[i].Type);
            var before = inherited.Kind == UnitKind.Grouped ? inherited.Find(name)
                : Numbers.CanHold(element) ? inherited
                : null;
            var said = own.Find(name);
            var value = said is null ? before : before is null ? said : Inherit(said, before, element);
            if (value is not null)
            {
                parts.Add((name, value));
            }
        }

        return UnitValue.DeclaredGroup(parts);
    }

    /// <summary>
    /// Each element of a declared group with the type it has in this type: the type itself where this one has no tuple
    /// there, as a type parameter has none.
    /// </summary>
    public static IEnumerable<(UnitValue Unit, ITypeSymbol Type)> Elements(UnitValue group, ITypeSymbol type)
    {
        var elements = Numbers.TupleIn(type)?.TupleElements;
        foreach (var part in group.Parts.OrderBy(part => Index(part.Key)))
        {
            yield return (part.Value, elements?[Index(part.Key)].Type ?? type);
        }
    }

    public static int Index(string name) => int.Parse(name.Substring("Item".Length), CultureInfo.InvariantCulture) - 1;
}
