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
}

/// <summary>What is known about the unit of one expression or local.</summary>
internal sealed class UnitValue
{
    public static readonly UnitValue Constant = new(UnitKind.Constant, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Plain = new(UnitKind.Plain, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Failed = new(UnitKind.Failed, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Pending = new(UnitKind.Pending, UnitProduct.Empty, ImmutableArray<Origin>.Empty);

    private UnitValue(UnitKind kind, UnitProduct unit, ImmutableArray<Origin> origins)
    {
        Kind = kind;
        Unit = unit;
        Origins = origins;
    }

    public UnitKind Kind { get; }

    public UnitProduct Unit { get; }

    public ImmutableArray<Origin> Origins { get; }

    public bool IsKnown => Kind == UnitKind.Known;

    public static UnitValue Known(UnitProduct unit, ImmutableArray<Origin> origins) =>
        unit.IsEmpty ? Plain : new UnitValue(UnitKind.Known, unit, origins);

    public static UnitValue Known(UnitProduct unit, Origin origin) => Known(unit, ImmutableArray.Create(origin));

    /// <summary>The value of a product, or of a quotient when <paramref name="power"/> is -1.</summary>
    public UnitValue Multiply(UnitValue other, int power)
    {
        if (Kind == UnitKind.Pending || other.Kind == UnitKind.Pending)
        {
            return Pending;
        }

        if (Kind == UnitKind.Failed || other.Kind == UnitKind.Failed)
        {
            return Failed;
        }

        return Kind == UnitKind.Constant && other.Kind == UnitKind.Constant
            ? Constant
            : Known(Unit.Multiply(other.Unit, power), Origins.Concat(other.Origins).Distinct().ToImmutableArray());
    }

    public UnitValue SquareRoot()
    {
        if (!IsKnown)
        {
            return this;
        }

        var half = Unit.Halve();
        return half is null ? Plain : Known(half, Origins);
    }
}
