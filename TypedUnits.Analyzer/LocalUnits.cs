using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>
/// The units of the locals of one member. A local that can carry numbers starts as pending. Every write offers it a
/// value in every pass, pending ones too, so the first pass counts the writes. From then on a local whose writes have
/// all been seen in a pass, none of them pending or with a unit, is settled at once. A tuple local whose elements are
/// written one at a time is split: each element takes its unit as a local of its own does.
/// </summary>
internal sealed class LocalUnits
{
    private readonly Dictionary<ISymbol, Local> _locals = new(SymbolEqualityComparer.Default);
    private readonly List<Local> _inSourceOrder = [];
    private readonly Dictionary<ISymbol, List<ISymbol>> _aliased = new(SymbolEqualityComparer.Default);
    private bool _counted;
    private bool _changed;

    public UnitValue this[ISymbol symbol] => _locals.TryGetValue(symbol, out var local) ? ValueOf(local) : UnitValue.Plain;

    /// <summary>
    /// A local that is only ever given constants is plain, unless it <paramref name="staysConstant"/>: a lambda
    /// parameter over constants is one itself.
    /// </summary>
    public void Add(ISymbol symbol, ITypeSymbol type, bool staysConstant = false)
    {
        if (!_locals.ContainsKey(symbol))
        {
            _locals.Add(symbol, New(type, staysConstant));
        }
    }

    /// <summary>Remembers that the local is, or is a view of, the container that the other local holds.</summary>
    public void Alias(ISymbol local, ISymbol of)
    {
        if (!_aliased.TryGetValue(local, out var others))
        {
            _aliased.Add(local, others = []);
        }

        others.Add(of);
    }

    /// <summary>What is put into the container of a local is in every container it is an alias of.</summary>
    public void OfferContents(ISymbol symbol, UnitValue value)
    {
        foreach (var holder in Holders(symbol))
        {
            Offer(holder, value);
        }
    }

    /// <summary>The same for a copy into the container, which counts as <see cref="OfferFromUse"/> does.</summary>
    public void OfferContentsFromUse(ISymbol symbol, UnitValue value)
    {
        foreach (var holder in Holders(symbol))
        {
            OfferFromUse(holder, value);
        }
    }

    /// <summary>Splits a tuple local down to the element at the end of <paramref name="path"/>.</summary>
    public void Split(ISymbol symbol, IReadOnlyList<string> path)
    {
        if (!_locals.TryGetValue(symbol, out var local))
        {
            return;
        }

        foreach (var element in path)
        {
            if (local.Elements.Count == 0)
            {
                var fields = ((INamedTypeSymbol)local.Type).TupleElements;
                for (var i = 0; i < fields.Length; i++)
                {
                    local.Elements.Add("Item" + (i + 1), New(fields[i].Type, local.StaysConstant));
                }

                _inSourceOrder.Remove(local);
            }

            local = local.Elements[element];
        }
    }

    /// <summary>Whether the local, or the element at the end of the path, is split into elements.</summary>
    public bool IsSplit(ISymbol symbol, IReadOnlyList<string> path) =>
        path.Count == 0 ? _locals.TryGetValue(symbol, out var local) && local.Elements.Count > 0 : Find(symbol, path)?.Elements.Count > 0;

    /// <summary>The value of an element of a split local, or null where the local isn't split that far.</summary>
    public UnitValue? Element(ISymbol symbol, IReadOnlyList<string> path) =>
        Find(symbol, path) is { } element ? ValueOf(element) : null;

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
        if (_locals.TryGetValue(symbol, out var local))
        {
            Offer(local, value);
        }
    }

    /// <summary>
    /// Offers a local a value from a use of it, such as a copy into it. Only its writes are waited for, so this
    /// counts only when it has something to give.
    /// </summary>
    public void OfferFromUse(ISymbol symbol, UnitValue value)
    {
        if (!_locals.TryGetValue(symbol, out var local))
        {
            return;
        }

        value = value.Storable();
        local.SawPlain(value, At);
        if (local.Value.CarriesUnits)
        {
            Join(local, value);
        }
        else if (!local.IsRefused && (value.CarriesUnits || (value.Kind == UnitKind.Failed && local.IsPending)))
        {
            local.Value = Kept(local, value);
            _changed = true;
        }
    }

    /// <summary>The local, or the element of it, has a plain number computed in it.</summary>
    public void MarkPlain(ISymbol symbol, IReadOnlyList<string> path)
    {
        _locals.TryGetValue(symbol, out var local);
        foreach (var element in path)
        {
            if (local is null || !local.Elements.TryGetValue(element, out local))
            {
                return;
            }
        }

        local?.Computed(At);
    }

    /// <summary>Where in the source the operation that is being evaluated is.</summary>
    public int At { get; set; }

    /// <summary>The local, or the element of it, has no range from here on, whatever is written to it.</summary>
    public void DropRange(ISymbol symbol, IReadOnlyList<string> path)
    {
        _locals.TryGetValue(symbol, out var local);
        foreach (var element in path)
        {
            if (local is null || !local.Elements.TryGetValue(element, out local))
            {
                return;
            }
        }

        if (local is not null)
        {
            local.Unranged = true;
            Set(local, local.Value.WithoutRange());
        }
    }

    public void Offer(ISymbol symbol, IReadOnlyList<string> path, UnitValue value)
    {
        if (Find(symbol, path) is { } element)
        {
            Offer(element, value);
        }
    }

    /// <summary>Ends one pass. Returns whether another pass is needed.</summary>
    public bool EndPass(ArgumentLists lists)
    {
        var counting = !_counted;
        _counted = true;
        if (_changed)
        {
            _changed = false;
            return true;
        }

        if (Decide(lists))
        {
            Restart();
            return true;
        }

        var stuck = _inSourceOrder.Find(local => local.IsPending && local.Offered)
            ?? _inSourceOrder.Find(local => local.IsPending);
        if (stuck is null)
        {
            return Refuse(lists);
        }

        // After the counting pass nothing has had a chance to settle yet.
        if (!counting)
        {
            stuck.Settle();
        }

        return true;
    }

    /// <summary>
    /// Once nothing else gives the locals of a list with different units a unit, they take none. Returns whether one was
    /// refused one.
    /// </summary>
    private bool Refuse(ArgumentLists lists)
    {
        var refused = lists.Refuse();
        foreach (var local in refused)
        {
            local.Refuse();
        }

        if (refused.Count > 0)
        {
            Restart();
        }

        return refused.Count > 0;
    }

    /// <summary>
    /// Settles what the locals that hold a number that was read are: each takes the unit of the first place in the
    /// source that asks for one, or is a plain number where something is computed in it before that. Returns whether
    /// one was settled.
    /// </summary>
    private bool Decide(ArgumentLists lists)
    {
        var open = _inSourceOrder.Where(local => local.Value.IsOpenNumber && !local.IsPlain).ToArray();
        foreach (var local in open)
        {
            local.Ask(lists);
        }

        var wanting = open.Where(local => local.MayTake).ToArray();

        if (wanting.Length > 0)
        {
            TakeUnits(wanting);
            return true;
        }

        // Arithmetic in one before any unit was asked of it leaves a plain number.
        var computed = open.Where(local => local.IsComputed).ToArray();
        foreach (var local in computed)
        {
            local.KeepPlain();
        }

        return computed.Length > 0;
    }

    /// <summary>
    /// One that was written from another waits for that one, so that it gets what the other takes. Of locals that are
    /// written from each other, the one asked first in the source takes its unit first.
    /// </summary>
    private static void TakeUnits(Local[] wanting)
    {
        var waiting = new HashSet<Local>(wanting);
        var free = wanting.Where(local => !local.Value.Main.Sources.Any(source => source != local && waiting.Contains(source))).ToArray();
        foreach (var local in free.Length > 0 ? free : [wanting.OrderBy(local => local.WantedAt).First()])
        {
            local.Take();
        }
    }

    /// <summary>
    /// What was worked out from a local before it was settled doesn't hold any more, such as a product of its unit, so
    /// all other locals are worked out again.
    /// </summary>
    private void Restart()
    {
        foreach (var local in _inSourceOrder)
        {
            local.Restart();
        }
    }

    /// <summary>The local and all it is an alias of, directly or through others, each once.</summary>
    private List<ISymbol> Holders(ISymbol first)
    {
        var holders = new List<ISymbol> { first };
        var seen = new HashSet<ISymbol>(holders, SymbolEqualityComparer.Default);
        for (var i = 0; i < holders.Count; i++)
        {
            if (_aliased.TryGetValue(holders[i], out var others))
            {
                holders.AddRange(others.Where(seen.Add));
            }
        }

        return holders;
    }

    private static UnitValue ValueOf(Local local)
    {
        if (local.Elements.Count > 0)
        {
            return UnitValue.Group(local.Elements.Select(element => (element.Key, ValueOf(element.Value))).ToArray());
        }

        if (local.IsPending)
        {
            return UnitValue.PendingOn(local);
        }

        // With a plain number of the user's in it, it isn't a number that was read.
        return !local.Value.IsOpenNumber ? local.Value
            : local.IsPlain ? local.Value.WithMain(_ => UnitValue.Plain)
            : local.AsRead();
    }

    private Local New(ITypeSymbol type, bool staysConstant)
    {
        var local = new Local(type, Numbers.CanHold(type) ? UnitValue.Pending : UnitValue.Plain, staysConstant);
        _inSourceOrder.Add(local);
        return local;
    }

    private Local? Find(ISymbol symbol, IReadOnlyList<string> path)
    {
        _locals.TryGetValue(symbol, out var local);
        foreach (var element in path)
        {
            if (local is null || !local.Elements.TryGetValue(element, out local))
            {
                return null;
            }
        }

        return local;
    }

    private void Offer(Local local, UnitValue value)
    {
        // A write to a whole split local writes each of its elements.
        if (local.Elements.Count > 0)
        {
            foreach (var element in local.Elements)
            {
                Offer(element.Value, value.Kind == UnitKind.Grouped ? value.Part(element.Key)
                    : value.IsKnown && !Numbers.CanHold(element.Value.Type) ? UnitValue.Plain
                    : value);
            }

            return;
        }

        value = value.Storable();
        if (!_counted)
        {
            local.Writes++;
        }

        local.SawPlain(value, At);

        // A write that waits only for the local it writes, as in a = a + 1, says nothing new about it.
        local.Seen(ReferenceEquals(value.WaitsOn, local) ? UnitKind.Constant : value.Kind);
        if (local.Value.CarriesUnits)
        {
            Join(local, value);
        }
        else if (value.CarriesUnits && !local.IsRefused)
        {
            Set(local, Kept(local, value));
        }

        if (_counted)
        {
            SettleIfAllSeen(local);
        }
    }

    /// <summary>A local that is written again has a range that covers everything written to it.</summary>
    private void Join(Local local, UnitValue value) =>
        Set(local, local.Value.Merge(local.Unranged ? value.WithoutRange() : value));

    private static UnitValue Kept(Local local, UnitValue value)
    {
        var kept = local.Unranged ? value.WithoutRange() : value;
        return local.StaysConstant ? kept : kept.Held();
    }

    private void Set(Local local, UnitValue value)
    {
        if (!ReferenceEquals(local.Value, value))
        {
            local.Value = value;
            _changed = true;
        }
    }

    private void SettleIfAllSeen(Local local)
    {
        if (local.IsPending && local.MaySettle)
        {
            local.Settle();
            _changed = true;
        }
    }

    internal sealed class Local(ITypeSymbol type, UnitValue value, bool staysConstant)
    {
        private readonly UnitValue _start = value;
        private UnitValue? _taken;
        private bool _keptPlain;
        private int _seen;
        private bool _waiting;
        private bool _failed;
        private bool _plain;
        private bool _constant;
        private bool _everPlain;
        private int? _computedAt;
        private int _wantedAt;

        public ITypeSymbol Type { get; } = type;

        public bool StaysConstant { get; } = staysConstant;

        /// <summary>The elements of a split tuple local by name. Empty otherwise.</summary>
        public Dictionary<string, Local> Elements { get; } = [];

        public UnitValue Value { get; set; } = value;

        private (UnitValue Value, UnitValue Read)? _read;

        /// <summary>
        /// The value where it is read, as a number without a unit yet that comes from this local. The same for every
        /// read of one value, so that what is written from it finds nothing new in it the next time.
        /// </summary>
        public UnitValue AsRead()
        {
            if (_read is not var (of, read) || !ReferenceEquals(of, Value))
            {
                read = Value.WithMain(main => main.From(this));
                _read = (Value, read);
            }

            return read;
        }

        /// <summary>Whether something is computed in place, so no range holds.</summary>
        public bool Unranged { get; set; }

        /// <summary>How many writes offer this local a value in each pass.</summary>
        public int Writes { get; set; }

        /// <summary>Whether a write of this pass has offered something that is worked out.</summary>
        public bool Offered { get; private set; }

        public bool IsPending => Value.Kind == UnitKind.Pending;

        /// <summary>Whether it was given a number without a unit of the user's, in any pass.</summary>
        public bool IsPlain => _everPlain;

        /// <summary>Whether something is computed in it from a number without a unit yet.</summary>
        public bool IsComputed => _computedAt is not null;

        /// <summary>Whether a use asks for a unit, before anything is computed in it.</summary>
        public bool MayTake => Wanted is not null && (_computedAt is null || _wantedAt < _computedAt);

        /// <summary>From here on it has the unit that was asked of it.</summary>
        public void Take()
        {
            if (Wanted is { } wanted)
            {
                _taken = Value.WithMain(_ => wanted);
            }
        }

        /// <summary>Whether it was refused a unit, and is quiet from there on whatever is written to it.</summary>
        public bool IsRefused { get; private set; }

        public void Refuse()
        {
            IsRefused = true;
            _taken = UnitValue.Failed;
        }

        /// <summary>From here on it is a plain number.</summary>
        public void KeepPlain() => _keptPlain = true;

        /// <summary>Forgets everything but what it was settled to be.</summary>
        public void Restart()
        {
            Value = _taken ?? _start;
            Unranged = false;
            _everPlain = _keptPlain;
            _computedAt = null;
        }

        public void Computed(int at) => _computedAt = _computedAt < at ? _computedAt : at;

        private readonly List<(UnitValue Unit, int At, IOperation? List)> _asked = [];

        /// <summary>The unit that the first use in the source asks a number that was read for.</summary>
        public UnitValue? Wanted { get; private set; }

        public int WantedAt => _wantedAt;

        public void Want(UnitValue unit, int at, IOperation? list) => _asked.Add((unit, at, list));

        /// <summary>Picks what is wanted from the uses of this pass, leaving out the lists that give no unit.</summary>
        public void Ask(ArgumentLists lists)
        {
            foreach (var (unit, at, list) in _asked)
            {
                if ((Wanted is null || at < _wantedAt) && (list is null || lists.Gives(list)))
                {
                    Wanted = unit;
                    _wantedAt = at;
                }
            }
        }

        /// <summary>A number without a unit is put into it: one of the user's, or one computed from numbers that were read.</summary>
        public void SawPlain(UnitValue value, int at)
        {
            if (value.IsFromOpen)
            {
                Computed(at);
            }
            else if (value.Kind == UnitKind.Plain)
            {
                _everPlain = true;
            }
        }

        public bool MaySettle => _seen == Writes && !_waiting;

        public void BeginPass()
        {
            Wanted = null;
            _asked.Clear();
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
            _waiting |= offer is UnitKind.Pending or UnitKind.Known or UnitKind.Grouped or UnitKind.Open;
            _failed |= offer == UnitKind.Failed;
            _plain |= offer == UnitKind.Plain;
            _constant |= offer == UnitKind.Constant;
            Offered |= offer != UnitKind.Pending;
        }

        // A local that was given the result of a reported mix stays quiet.
        public void Settle() => Value =
            _failed ? UnitValue.Failed
            : StaysConstant && _constant && !_plain ? UnitValue.Constant
            : UnitValue.Plain;
    }
}
