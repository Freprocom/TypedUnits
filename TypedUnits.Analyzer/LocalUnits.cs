using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>
/// The units of the locals of one member. A local starts as pending. Writes offer it values, and
/// <see cref="Settle"/> decides the ones no write has given a unit.
/// </summary>
internal sealed class LocalUnits
{
    private readonly Dictionary<ILocalSymbol, UnitValue> _values = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ILocalSymbol> _offered = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ILocalSymbol> _offeredFailed = new(SymbolEqualityComparer.Default);
    private readonly List<ILocalSymbol> _inSourceOrder = [];
    private bool _changed;

    public UnitValue this[ILocalSymbol local] => _values.TryGetValue(local, out var value) ? value : UnitValue.Plain;

    public void Add(ILocalSymbol local)
    {
        if (!local.IsConst && !_values.ContainsKey(local))
        {
            _values.Add(local, UnitValue.Pending);
            _inSourceOrder.Add(local);
        }
    }

    public void Offer(ILocalSymbol local, UnitValue value)
    {
        if (value.Kind == UnitKind.Pending || !_values.TryGetValue(local, out var current))
        {
            return;
        }

        _offered.Add(local);
        if (value.Kind == UnitKind.Failed)
        {
            _offeredFailed.Add(local);
        }

        if (value.IsKnown && !current.IsKnown)
        {
            _values[local] = value;
            _changed = true;
        }
    }

    /// <summary>Ends one pass. Returns whether another pass is needed.</summary>
    public bool Settle()
    {
        if (_changed)
        {
            _changed = false;
            return true;
        }

        var stuck = _inSourceOrder.Find(local => IsPending(local) && _offered.Contains(local))
            ?? _inSourceOrder.Find(IsPending);
        if (stuck is null)
        {
            return false;
        }

        // A local that was given the result of a reported mix stays quiet.
        _values[stuck] = _offeredFailed.Contains(stuck) ? UnitValue.Failed : UnitValue.Plain;
        return true;
    }

    private bool IsPending(ILocalSymbol local) => _values[local].Kind == UnitKind.Pending;
}
