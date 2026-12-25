using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace TypedUnits.Analyzer;

internal enum UnitKind
{
    /// <summary>A constant without a unit. It fits everything.</summary>
    Constant,

    /// <summary>A number without a unit that isn't a constant.</summary>
    Plain,

    Known,

    /// <summary>The result of a reported mix. It fits everything, so one mistake gives one error.</summary>
    Failed,

    /// <summary>The unit of a local isn't worked out yet.</summary>
    Pending,

    /// <summary>A tuple or anonymous object with a unit in at least one element.</summary>
    Grouped,
}

/// <summary>What is known about the unit of one expression or local.</summary>
internal sealed class UnitValue
{
    /// <summary>With this many locals waited for, the wait can name its local.</summary>
    private const int OneLocal = 1;

    public static readonly UnitValue Constant = new(UnitKind.Constant, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Plain = new(UnitKind.Plain, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Failed = new(UnitKind.Failed, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Pending = new(UnitKind.Pending, UnitProduct.Empty, ImmutableArray<Origin>.Empty);

    private UnitValue(UnitKind kind, UnitProduct unit, ImmutableArray<Origin> origins, LocalUnits.Local? waitsOn = null)
    {
        WaitsOn = waitsOn;
        Kind = kind;
        Unit = unit;
        Origins = origins;
    }

    public UnitKind Kind { get; }

    /// <summary>The one local a pending value waits for. None if it waits for several.</summary>
    public LocalUnits.Local? WaitsOn { get; }

    public UnitProduct Unit { get; }

    public ImmutableArray<Origin> Origins { get; }

    /// <summary>The values the number can have, where its unit's range is still known to hold.</summary>
    public UnitRange? Range { get; private set; }

    /// <summary>The exact unit class it was declared by, if it was declared by one.</summary>
    public Origin? Exact { get; private set; }

    /// <summary>The same value with this range. Only a known value has one.</summary>
    public UnitValue WithRange(UnitRange? range) =>
        !IsKnown || ReferenceEquals(range, Range) ? this : new UnitValue(Kind, Unit, Origins) { Range = range, Exact = Exact };

    public UnitValue WithExact(Origin? exact) =>
        !IsKnown || exact is null ? this : new UnitValue(Kind, Unit, Origins) { Range = Range, Exact = exact };

    /// <summary>What is left after arithmetic: the unit, but no range, in the elements of a group too.</summary>
    public UnitValue WithoutRange() => Kind == UnitKind.Grouped
        ? Changed(Parts.Select(part => (part.Key, part.Value.WithoutRange())))
        : WithRange(null);

    /// <summary>This value where it may be the other one instead: with a range that covers both, if both have one.</summary>
    public UnitValue Join(UnitValue other)
    {
        if (Kind == UnitKind.Grouped && other.Kind == UnitKind.Grouped)
        {
            return Changed(Parts.Select(part => (part.Key, part.Value.Join(other.Part(part.Key)))));
        }

        return IsKnown && other.IsKnown ? WithRange(UnitRange.Join(Range, other.Range)) : this;
    }

    /// <summary>A group with these elements, or this one where none of them is another.</summary>
    private UnitValue Changed(IEnumerable<(string Name, UnitValue Value)> parts)
    {
        var changed = parts.ToArray();
        return changed.All(part => ReferenceEquals(part.Value, Parts[part.Name])) ? this : Group(changed);
    }

    public bool IsKnown => Kind == UnitKind.Known;

    /// <summary>A declaration that says <c>Plain</c>: a plain number that no unit may be put into.</summary>
    public bool IsDeclaredPlain => Kind == UnitKind.Plain && !Origins.IsEmpty;

    /// <summary>How a message writes the unit.</summary>
    public string UnitName => Unit.IsEmpty ? "Plain" : Unit.ToString();

    /// <summary>Whether there is a unit to hand on: its own, or an element's.</summary>
    public bool CarriesUnits => Kind is UnitKind.Known or UnitKind.Grouped;

    /// <summary>The elements of a group by name: <c>Item1</c> and so on in a tuple.</summary>
    public ImmutableDictionary<string, UnitValue> Parts { get; private set; } = ImmutableDictionary<string, UnitValue>.Empty;

    /// <summary>The value of a tuple or anonymous object. Without a unit in any element it is like any other value.</summary>
    public static UnitValue Group(IReadOnlyList<(string Name, UnitValue Value)> parts)
    {
        if (parts.Any(part => part.Value.Kind == UnitKind.Pending))
        {
            return Waiting(parts.Select(part => part.Value).ToArray());
        }

        if (!parts.Any(part => part.Value.CarriesUnits))
        {
            return parts.All(part => part.Value.Kind == UnitKind.Constant) ? Constant : Plain;
        }

        return new UnitValue(UnitKind.Grouped, UnitProduct.Empty, ImmutableArray<Origin>.Empty)
        {
            Parts = parts.ToImmutableDictionary(part => part.Name, part => part.Value),
        };
    }

    /// <summary>
    /// Whether this is a group that a declaration says, which every value written there is held against. It has the
    /// origins of its elements.
    /// </summary>
    public bool IsDeclaredGroup => Kind == UnitKind.Grouped && !Origins.IsEmpty;

    /// <summary>
    /// The value of a declaration with units on elements of its tuple: a group of the elements that have one, a group
    /// also where all of them are <c>Plain</c>.
    /// </summary>
    public static UnitValue DeclaredGroup(IReadOnlyList<(string Name, UnitValue Value)> parts) =>
        new(UnitKind.Grouped, UnitProduct.Empty, parts.SelectMany(part => part.Value.Origins).ToImmutableArray())
        {
            Parts = parts.ToImmutableDictionary(part => part.Name, part => part.Value),
        };

    /// <summary>The element of this name, if it has one.</summary>
    public UnitValue? Find(string name) => Parts.TryGetValue(name, out var part) ? part : null;

    /// <summary>The element of this name, or a plain number where this isn't a group.</summary>
    public UnitValue Part(string name) => Find(name) ?? Plain;

    public static UnitValue Known(UnitProduct unit, ImmutableArray<Origin> origins) =>
        unit.IsEmpty ? Plain : new UnitValue(UnitKind.Known, unit, origins);

    public static UnitValue DeclaredPlain(Origin origin) =>
        new(UnitKind.Plain, UnitProduct.Empty, ImmutableArray.Create(origin));

    public static UnitValue PendingOn(LocalUnits.Local local) => new(UnitKind.Pending, UnitProduct.Empty, ImmutableArray<Origin>.Empty, local);

    /// <summary>The pending value of an operation on these: it waits for what its pending operands wait for.</summary>
    public static UnitValue Waiting(params UnitValue[] operands)
    {
        var waitedFor = operands.Where(operand => operand.Kind == UnitKind.Pending)
            .Select(operand => operand.WaitsOn)
            .Distinct()
            .ToArray();
        return waitedFor.Length == OneLocal && waitedFor[0] is { } only ? PendingOn(only) : Pending;
    }

    public static UnitValue Known(UnitProduct unit, Origin origin) => Known(unit, ImmutableArray.Create(origin));

    /// <summary>The value of a product, or of a quotient when <paramref name="power"/> is -1.</summary>
    public UnitValue Multiply(UnitValue other, int power)
    {
        if (Kind == UnitKind.Pending || other.Kind == UnitKind.Pending)
        {
            return Waiting(this, other);
        }

        if (Kind == UnitKind.Failed || other.Kind == UnitKind.Failed)
        {
            return Failed;
        }

        return Kind == UnitKind.Constant && other.Kind == UnitKind.Constant
            ? Constant
            : Known(Unit.Multiply(other.Unit, power), FactorOrigins.Concat(other.FactorOrigins).Distinct().ToImmutableArray());
    }

    /// <summary>A factor declared <c>Plain</c> isn't where the unit of a product comes from.</summary>
    private IEnumerable<Origin> FactorOrigins => IsDeclaredPlain ? [] : Origins;

    public UnitValue Root(int degree)
    {
        if (!IsKnown)
        {
            return this;
        }

        var root = Unit.Root(degree);
        return root is null ? Plain : Known(root, Origins);
    }
}
