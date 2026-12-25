using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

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

    /// <summary>A number that was read and has no unit yet. It takes the one of the declaration it meets.</summary>
    Open,
}

/// <summary>
/// What is known about the unit of one expression or local. A type with more than one type argument of numbers has a
/// unit for each: the value itself is that of the last one, as of a dictionary's values, and the others are beside it.
/// </summary>
internal sealed class UnitValue
{
    /// <summary>With this many locals waited for, the wait can name its local.</summary>
    private const int OneLocal = 1;

    public static readonly UnitValue Constant = new(UnitKind.Constant, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Plain = new(UnitKind.Plain, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Failed = new(UnitKind.Failed, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Pending = new(UnitKind.Pending, UnitProduct.Empty, ImmutableArray<Origin>.Empty);

    /// <summary>A number without a unit that was computed from numbers without a unit yet.</summary>
    public static readonly UnitValue Computed = new(UnitKind.Plain, UnitProduct.Empty, ImmutableArray<Origin>.Empty);

    public static readonly UnitValue Open = new(UnitKind.Open, UnitProduct.Empty, ImmutableArray<Origin>.Empty);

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

    /// <summary>Whether this is <see cref="Computed"/>.</summary>
    public bool IsFromOpen => ReferenceEquals(this, Computed);

    /// <summary>The locals that a number without a unit yet comes from. They take the unit that it takes.</summary>
    public ImmutableHashSet<LocalUnits.Local> Sources { get; private set; } = ImmutableHashSet<LocalUnits.Local>.Empty;

    /// <summary>The floating type that a number without a unit was read as, or has been since. It isn't exact.</summary>
    public ITypeSymbol? ReadAs { get; private set; }

    /// <summary>The values the number can have, where its unit's range is still known to hold.</summary>
    public UnitRange? Range { get; private set; }

    /// <summary>The exact unit class it was declared by, if it was declared by one.</summary>
    public Origin? Exact { get; private set; }

    /// <summary>
    /// The value with no more than this many levels beside and inside it. A group with others beside it is on the level
    /// of the value itself.
    /// </summary>
    public UnitValue Cut(int levels) =>
        levels == 0 ? (Main.Kind == UnitKind.Grouped ? Plain : Main)
        : Under is { } under ? Rebuilt(
            under.Cut(under.Kind == UnitKind.Grouped && !under.IsLayered ? levels : levels - 1),
            Beside.ToImmutableSortedDictionary(one => one.Key, one => one.Value.Cut(levels - 1)))
        : Kind == UnitKind.Grouped ? Changed(Parts.Select(part => (part.Key, part.Value.Cut(levels - 1))))
        : this;

    /// <summary>The same value with this range. Only a known value has one.</summary>
    public UnitValue WithRange(UnitRange? range) =>
        Under is { } under ? Rebuilt(under.WithRange(range), Beside)
        : !IsKnown || ReferenceEquals(range, Range) ? this
        : new UnitValue(Kind, Unit, Origins) { Range = range, Exact = Exact, ReadAs = ReadAs };

    public UnitValue WithExact(Origin? exact) =>
        Under is { } under ? Rebuilt(under.WithExact(exact), Beside)
        : !IsKnown || exact is null ? this
        : new UnitValue(Kind, Unit, Origins) { Range = Range, Exact = exact, ReadAs = ReadAs };

    /// <summary>What is left after arithmetic: the unit, but no range, in the elements of a group too.</summary>
    public UnitValue WithoutRange() =>
        Under is { } under ? Rebuilt(under.WithoutRange(), Beside.ToImmutableSortedDictionary(one => one.Key, one => one.Value.WithoutRange()))
        : Kind == UnitKind.Grouped ? Changed(Parts.Select(part => (part.Key, part.Value.WithoutRange())))
        : WithRange(null);

    /// <summary>This value where it may be the other one instead: with a range that covers both, if both have one.</summary>
    public UnitValue Join(UnitValue other)
    {
        if (IsLayered || other.IsLayered)
        {
            return Rebuilt(Main.Join(other.Main), Both(other, (first, second) => first.Join(second)));
        }

        if (Kind == UnitKind.Grouped && other.Kind == UnitKind.Grouped)
        {
            return Changed(Parts.Select(part => (part.Key, part.Value.Join(other.Part(part.Key)))));
        }

        if (IsOpen && other.IsOpen)
        {
            return From(other.Sources).WithReadAs(other.ReadAs);
        }

        if (IsOpen && other.CarriesUnits)
        {
            return other;
        }

        return IsKnown && other.IsKnown ? WithRange(UnitRange.Join(Range, other.Range)) : this;
    }

    /// <summary>This value with every number that has no unit yet taken as one without a unit, in elements too.</summary>
    public UnitValue Closed() =>
        Under is { } under ? Rebuilt(under.Closed(), Beside.ToImmutableSortedDictionary(one => one.Key, one => one.Value.Closed()))
        : Kind == UnitKind.Grouped ? Changed(Parts.Select(part => (part.Key, part.Value.Closed())))
        : IsOpen ? Computed
        : this;

    public bool IsOpen => Kind == UnitKind.Open;

    /// <summary>A declaration whose number has no unit yet: what is written to it gets none from it.</summary>
    public bool GivesNone { get; private set; }

    /// <summary>This declaration's unit, as one that gives none to a number without a unit yet where that is so.</summary>
    public UnitValue Giving(bool none) => none == GivesNone ? this : new(Kind, Unit, Origins) { Exact = Exact, GivesNone = none };

    /// <summary>
    /// The value as a local keeps it: a number without a unit yet stays one as the local's own, the last type argument
    /// of numbers. Elements of a group and what is beside it can't take a unit later, so there it is a plain number.
    /// </summary>
    public UnitValue Storable() =>
        Under is { } under ? Rebuilt(under.Storable(), Beside.ToImmutableSortedDictionary(one => one.Key, one => one.Value.Closed()))
        : Kind == UnitKind.Grouped ? Closed()
        : this;

    /// <summary>Whether the number itself has no unit yet, also with others beside it.</summary>
    public bool IsOpenNumber => Main.IsOpen;

    /// <summary>The value with another one for the number itself.</summary>
    public UnitValue WithMain(Func<UnitValue, UnitValue> change) =>
        Under is { } under ? Rebuilt(change(under), Beside) : change(this);

    /// <summary>A number without a unit yet that also comes from these locals, or this one where they are among its own.</summary>
    public UnitValue From(LocalUnits.Local local) => WithSources(Sources.Add(local));

    public UnitValue From(ImmutableHashSet<LocalUnits.Local> locals) => WithSources(Union(Sources, locals));

    private UnitValue WithSources(ImmutableHashSet<LocalUnits.Local> sources) =>
        ReferenceEquals(sources, Sources) ? this : new UnitValue(Kind, Unit, Origins) { Sources = sources, ReadAs = ReadAs };

    /// <summary>
    /// Both sets, the first itself where the second adds nothing to it. The smaller goes into the larger, which shares
    /// its structure with the result, so that a chain of many locals doesn't copy its sources at every one.
    /// </summary>
    private static ImmutableHashSet<LocalUnits.Local> Union(
        ImmutableHashSet<LocalUnits.Local> first, ImmutableHashSet<LocalUnits.Local> second)
    {
        if (ReferenceEquals(first, second))
        {
            return first;
        }

        var (larger, smaller) = first.Count < second.Count ? (second, first) : (first, second);
        foreach (var local in smaller)
        {
            larger = larger.Add(local);
        }

        return larger;
    }

    /// <summary>The same number where it has a unit or may take one, also one that was read as this floating type.</summary>
    public UnitValue WithReadAs(ITypeSymbol? floating) =>
        floating is null || ReadAs is not null || !(IsOpen || IsKnown) ? this
        : new UnitValue(Kind, Unit, Origins) { Sources = Sources, Range = Range, Exact = Exact, ReadAs = floating };

    /// <summary>The number as this type has it. One without a unit yet isn't exact once it is in a floating type.</summary>
    public UnitValue Through(ITypeSymbol type) => IsOpen ? WithReadAs(Numbers.Floating(type)) : this;

    /// <summary>A group with these elements, or this one where none of them is another.</summary>
    private UnitValue Changed(IEnumerable<(string Name, UnitValue Value)> parts)
    {
        var changed = parts.ToArray();
        return changed.All(part => ReferenceEquals(part.Value, Parts[part.Name])) ? this : Group(changed);
    }

    /// <summary>
    /// What a local that has this value is after it is also given another one: the first unit it gets for each type
    /// argument, with a range that covers both.
    /// </summary>
    public UnitValue Merge(UnitValue other) =>
        IsLayered || other.IsLayered ? Rebuilt(Main.Merge(other.Main), Both(other, (first, second) => first.Merge(second)))
        : CarriesUnits ? Join(other)
        : other.CarriesUnits || other.Kind == UnitKind.Failed ? other
        : this;

    /// <summary>The value of the last type argument of numbers, apart from the others.</summary>
    public UnitValue Main => Under ?? this;

    public bool IsLayered => Under is not null;

    private UnitValue? Under { get; set; }

    /// <summary>The units of the other type arguments of numbers by position, those that something is said about.</summary>
    public ImmutableSortedDictionary<int, UnitValue> Beside { get; private set; } = ImmutableSortedDictionary<int, UnitValue>.Empty;

    /// <summary>The value of the type argument at this position, if something is said about it.</summary>
    public UnitValue? Slot(int position) => Beside.TryGetValue(position, out var value) ? value : null;

    /// <summary>The value of a type with these values beside that of its last type argument of numbers.</summary>
    public static UnitValue Layered(UnitValue main, ImmutableSortedDictionary<int, UnitValue> beside)
    {
        var all = beside.Values.Append(main).ToArray();
        if (all.Any(value => value.Kind == UnitKind.Pending))
        {
            return Waiting(all);
        }

        // Without anything to keep apart it is like any other value.
        if (!main.IsLayered && (beside.IsEmpty || all.All(value => value.Kind == UnitKind.Constant)))
        {
            return main;
        }

        return new UnitValue(main.Kind, main.Unit, main.Origins)
        {
            Range = main.Range,
            Exact = main.Exact,
            Parts = main.Parts,
            Under = main,
            Beside = beside,
        };
    }

    /// <summary>
    /// The value as a local keeps it: a number beside which something else is kept is a plain one where no unit was
    /// written to it, as a local without a unit is.
    /// </summary>
    public UnitValue Held() =>
        Under is not { } under ? this : Rebuilt(under.Kind == UnitKind.Constant ? Plain : under.Held(), Beside);

    /// <summary>The same layers with these values, or this one where none of them is another.</summary>
    private UnitValue Rebuilt(UnitValue main, ImmutableSortedDictionary<int, UnitValue> beside) =>
        ReferenceEquals(main, Under) && beside.Count == Beside.Count
        && beside.All(one => Beside.TryGetValue(one.Key, out var held) && ReferenceEquals(held, one.Value))
            ? this
            : Layered(main, beside);

    private ImmutableSortedDictionary<int, UnitValue> Both(UnitValue other, Func<UnitValue, UnitValue, UnitValue> combine) =>
        Beside.Keys.Union(other.Beside.Keys).ToImmutableSortedDictionary(
            position => position,
            position => !Beside.TryGetValue(position, out var first) ? other.Beside[position]
                : !other.Beside.TryGetValue(position, out var second) ? first
                : combine(first, second));

    public bool IsKnown => Kind == UnitKind.Known;

    /// <summary>A declaration that says <c>Plain</c>: a plain number that no unit may be put into.</summary>
    public bool IsDeclaredPlain => Kind == UnitKind.Plain && !Origins.IsEmpty;

    /// <summary>How a message writes the unit.</summary>
    public string UnitName => Unit.IsEmpty ? "Plain" : Unit.ToString();

    /// <summary>Whether there is a unit to hand on: its own, or an element's.</summary>
    public bool CarriesUnits =>
        Kind is UnitKind.Known or UnitKind.Grouped or UnitKind.Open || (Under?.CarriesUnits ?? false) || Beside.Values.Any(value => value.CarriesUnits);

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
            // Beside constants, what a reported mistake left stays quiet.
            return parts.All(part => part.Value.Kind == UnitKind.Constant) ? Constant
                : parts.All(part => part.Value.Kind is UnitKind.Constant or UnitKind.Failed) ? Failed
                : Plain;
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

        // A number that was read stays one when a literal scales it.
        if (IsOpen && other.Kind == UnitKind.Constant)
        {
            return this;
        }

        if (Kind == UnitKind.Constant && other.IsOpen && power > 0)
        {
            return other;
        }

        if (Kind == UnitKind.Constant && other.Kind == UnitKind.Constant)
        {
            return Constant;
        }

        var product = Known(Unit.Multiply(other.Unit, power), FactorOrigins.Concat(other.FactorOrigins).Distinct().ToImmutableArray());
        if (!product.IsKnown)
        {
            return IsOpen || IsFromOpen || other.IsOpen || other.IsFromOpen ? Computed : product;
        }

        return product.WithReadAs(other.Kind == UnitKind.Constant ? ReadAs : null);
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
