using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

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
    /// <summary>With this many locals waited for, the wait can name its local.</summary>
    private const int OneLocal = 1;

    public static readonly UnitValue Constant = new(UnitKind.Constant, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Plain = new(UnitKind.Plain, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Failed = new(UnitKind.Failed, UnitProduct.Empty, ImmutableArray<Origin>.Empty);
    public static readonly UnitValue Pending = new(UnitKind.Pending, UnitProduct.Empty, ImmutableArray<Origin>.Empty);

    private UnitValue(UnitKind kind, UnitProduct unit, ImmutableArray<Origin> origins, ISymbol? waitsOn = null)
    {
        WaitsOn = waitsOn;
        Kind = kind;
        Unit = unit;
        Origins = origins;
    }

    public UnitKind Kind { get; }

    /// <summary>The one local a pending value waits for. None if it waits for several.</summary>
    public ISymbol? WaitsOn { get; }

    public UnitProduct Unit { get; }

    public ImmutableArray<Origin> Origins { get; }

    public bool IsKnown => Kind == UnitKind.Known;

    public static UnitValue Known(UnitProduct unit, ImmutableArray<Origin> origins) =>
        unit.IsEmpty ? Plain : new UnitValue(UnitKind.Known, unit, origins);

    public static UnitValue PendingOn(ISymbol local) => new(UnitKind.Pending, UnitProduct.Empty, ImmutableArray<Origin>.Empty, local);

    /// <summary>The pending value of an operation on these: it waits for what its pending operands wait for.</summary>
    public static UnitValue Waiting(params UnitValue[] operands)
    {
        var waitedFor = operands.Where(operand => operand.Kind == UnitKind.Pending)
            .Select(operand => operand.WaitsOn)
            .Distinct(SymbolEqualityComparer.Default)
            .ToArray();
        return waitedFor.Length == OneLocal && waitedFor[0] is ISymbol only ? PendingOn(only) : Pending;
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
            : Known(Unit.Multiply(other.Unit, power), Origins.Concat(other.Origins).Distinct().ToImmutableArray());
    }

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
