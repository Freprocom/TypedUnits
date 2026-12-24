using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>
/// The units of the locals of one member. A local that can carry numbers starts as pending. Every write offers it a
/// value in every pass, pending ones too, so the first pass counts the writes. From then on a local whose writes have
/// all been seen in a pass, none of them pending or with a unit, is settled at once.
/// </summary>
internal sealed class LocalUnits
{
    private readonly Dictionary<ISymbol, Local> _locals = new(SymbolEqualityComparer.Default);
    private readonly List<Local> _inSourceOrder = [];
    private bool _counted;
    private bool _changed;

    public UnitValue this[ISymbol symbol]
    {
        get
        {
            if (!_locals.TryGetValue(symbol, out var local))
            {
                return UnitValue.Plain;
            }

            return local.IsPending ? UnitValue.PendingOn(symbol) : local.Value;
        }
    }

    /// <summary>
    /// A local that is only ever given constants is plain, unless it <paramref name="staysConstant"/>: a lambda
    /// parameter over constants is one itself.
    /// </summary>
    public void Add(ISymbol symbol, ITypeSymbol type, bool staysConstant = false)
    {
        if (!_locals.ContainsKey(symbol))
        {
            var local = new Local(Numbers.CanHold(type) ? UnitValue.Pending : UnitValue.Plain, staysConstant);
            _locals.Add(symbol, local);
            _inSourceOrder.Add(local);
        }
    }

    public void BeginPass()
    {
        foreach (var local in _inSourceOrder)
        {
            local.BeginPass();
            if (_counted)
            {
                SettleIfAllSeen(local);
            }
        }
    }

    public void Offer(ISymbol symbol, UnitValue value)
    {
        if (!_locals.TryGetValue(symbol, out var local))
        {
            return;
        }

        if (!_counted)
        {
            local.Writes++;
        }

        // A write that waits only for the local it writes, as in a = a + 1, says nothing new about it.
        local.Seen(SymbolEqualityComparer.Default.Equals(value.WaitsOn, symbol) ? UnitKind.Constant : value.Kind);
        if (value.CarriesUnits && !local.Value.CarriesUnits)
        {
            local.Value = value;
            _changed = true;
        }

        if (_counted)
        {
            SettleIfAllSeen(local);
        }
    }

    /// <summary>Ends one pass. Returns whether another pass is needed.</summary>
    public bool EndPass()
    {
        var counting = !_counted;
        _counted = true;
        if (_changed)
        {
            _changed = false;
            return true;
        }

        var stuck = _inSourceOrder.Find(local => local.IsPending && local.Offered)
            ?? _inSourceOrder.Find(local => local.IsPending);
        if (stuck is null)
        {
            return false;
        }

        // After the counting pass nothing has had a chance to settle yet.
        if (!counting)
        {
            stuck.Settle();
        }

        return true;
    }

    private void SettleIfAllSeen(Local local)
    {
        if (local.IsPending && local.MaySettle)
        {
            local.Settle();
            _changed = true;
        }
    }

    private sealed class Local(UnitValue value, bool staysConstant)
    {
        private int _seen;
        private bool _waiting;
        private bool _failed;
        private bool _plain;
        private bool _constant;

        public UnitValue Value { get; set; } = value;

        /// <summary>How many writes offer this local a value in each pass.</summary>
        public int Writes { get; set; }

        /// <summary>Whether a write of this pass has offered something that is worked out.</summary>
        public bool Offered { get; private set; }

        public bool IsPending => Value.Kind == UnitKind.Pending;

        public bool MaySettle => _seen == Writes && !_waiting;

        public void BeginPass()
        {
            _seen = 0;
            _waiting = false;
            _failed = false;
            _plain = false;
            _constant = false;
            Offered = false;
        }

        public void Seen(UnitKind offer)
        {
            _seen++;
            _waiting |= offer is UnitKind.Pending or UnitKind.Known or UnitKind.Grouped;
            _failed |= offer == UnitKind.Failed;
            _plain |= offer == UnitKind.Plain;
            _constant |= offer == UnitKind.Constant;
            Offered |= offer != UnitKind.Pending;
        }

        // A local that was given the result of a reported mix stays quiet.
        public void Settle() => Value =
            _failed ? UnitValue.Failed
            : staysConstant && _constant && !_plain ? UnitValue.Constant
            : UnitValue.Plain;
    }
}
