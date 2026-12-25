using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>Units that are declared for elements of a tuple.</summary>
internal static class ElementUnits
{
    /// <summary>The name of an element in a group.</summary>
    public static string Name(int index) => "Item" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>The <c>Element</c> a unit attribute names, if it names one.</summary>
    public static string? Named(AttributeData attribute) =>
        attribute.NamedArguments.FirstOrDefault(argument => argument.Key == "Element").Value.Value as string;

    /// <summary>
    /// Where in the tuples of a type an element is: the index at each level of a name with dots. Null if the type has
    /// no such element.
    /// </summary>
    public static int[]? Path(ITypeSymbol type, string name)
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

        return path.ToArray();
    }

    /// <summary>The group of the units at these paths.</summary>
    public static UnitValue Group(IReadOnlyList<(int[] Path, UnitValue Value)> units, int depth = 0) =>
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
    /// Each element of a declared group with its index and the type it has in this type, which is null where this type
    /// has no tuple there.
    /// </summary>
    public static IEnumerable<(UnitValue Unit, ITypeSymbol? Type)> Elements(UnitValue group, ITypeSymbol? type)
    {
        var elements = type is null ? default : Numbers.TupleIn(type)?.TupleElements ?? default;
        foreach (var part in group.Parts.OrderBy(part => Index(part.Key)))
        {
            yield return (part.Value, elements.IsDefault ? null : elements[Index(part.Key)].Type);
        }
    }

    public static int Index(string name) => int.Parse(name.Substring("Item".Length), CultureInfo.InvariantCulture) - 1;
}
