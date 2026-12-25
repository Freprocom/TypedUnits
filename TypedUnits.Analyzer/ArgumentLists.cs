using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>
/// The numbers without a unit yet that go to declared places, by the argument list or tuple literal they are in. Such a
/// list may only send them to places of one unit: where they would go to more, their order isn't said anywhere. A list
/// that does that gives none of its locals a unit. A local that has none from anywhere else takes none, and is quiet
/// from then on.
/// </summary>
internal sealed class ArgumentLists
{
    private readonly Dictionary<IOperation, List<Passed>> _lists = [];
    private readonly Dictionary<IOperation, List<Passed>> _refused = [];

    /// <summary>A number without a unit yet that meets a declared place.</summary>
    internal readonly struct Passed(
        IOperation at, string name, UnitValue unit, ImmutableHashSet<LocalUnits.Local> sources, UnitValue? taken, int askedAt)
    {
        public IOperation At { get; } = at;

        /// <summary>What the locals take from the place, and where it asks. Null for a place that has no unit to give.</summary>
        public UnitValue? Taken { get; } = taken;

        public int AskedAt { get; } = askedAt;

        public string Name { get; } = name;

        public UnitValue Unit { get; } = unit;

        public ImmutableHashSet<LocalUnits.Local> Sources { get; } = sources;
    }

    public void BeginPass()
    {
        _lists.Clear();
    }

    /// <summary>Notes a number without a unit yet that meets a declared place in this list.</summary>
    public void Add(IOperation list, Operand value, UnitValue unit, UnitValue? taken, int askedAt)
    {
        if (!_lists.TryGetValue(list, out var passed))
        {
            _lists.Add(list, passed = []);
        }

        passed.Add(new Passed(value.Operation, value.Name, unit, value.Value.Sources, taken, askedAt));
    }

    /// <summary>
    /// The argument list that a value is in: that of the call whose argument it is, also as an element of a tuple
    /// literal or of a <c>params</c> array, or else the outermost tuple literal it is an element of, or the tuple
    /// itself. A nested call is a list of its own. Null for a value that is in none.
    /// </summary>
    public static IOperation? Of(IOperation value)
    {
        ITupleOperation? tuple = null;
        for (IOperation current = value, parent; current.Parent is not null; current = parent)
        {
            parent = current.Parent;
            switch (parent)
            {
                case IArgumentOperation argument:
                    return argument.Parent;
                case IArrayInitializerOperation { Parent: IArrayCreationOperation { Parent: IArgumentOperation { ArgumentKind: ArgumentKind.ParamArray } argument } }:
                    return argument.Parent;
                case ICollectionExpressionOperation { Parent: IArgumentOperation { ArgumentKind: ArgumentKind.ParamCollection } argument }:
                    return argument.Parent;
                case IInvocationOperation { TargetMethod.ContainingType.IsExtension: true } invocation when invocation.Instance == current:
                    return invocation;
                case ITupleOperation outer:
                    tuple = outer;
                    break;
                case IConversionOperation:
                    break;
                default:
                    return Root(value, tuple);
            }
        }

        return Root(value, tuple);
    }

    /// <summary>The tuple that a value outside any call is a list with: the literal it is an element of, or itself.</summary>
    private static IOperation? Root(IOperation value, ITupleOperation? tuple) =>
        tuple ?? (value.Type is { IsTupleType: true } ? value : null);

    /// <summary>Asks the locals of each list for the units of its places, unless the list has different ones.</summary>
    public void Ask()
    {
        foreach (var list in _lists)
        {
            if (IsMixed(list.Value))
            {
                continue;
            }

            foreach (var passed in list.Value)
            {
                if (passed.Taken is { } taken)
                {
                    foreach (var source in passed.Sources)
                    {
                        source.Want(taken, passed.AskedAt);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The locals of the lists that send numbers without a unit yet to places of different units, for those lists that
    /// have any. Each such list is kept, to be reported.
    /// </summary>
    public IReadOnlyList<LocalUnits.Local> Refuse()
    {
        var locals = new List<LocalUnits.Local>();
        foreach (var list in _lists)
        {
            if (IsMixed(list.Value) && list.Value.Any(passed => !passed.Sources.IsEmpty))
            {
                _refused[list.Key] = list.Value.ToList();
                locals.AddRange(list.Value.SelectMany(passed => passed.Sources));
            }
        }

        return locals;
    }

    /// <summary>The lists to report: those that were refused, and those that have different units now.</summary>
    public IEnumerable<IReadOnlyList<Passed>> Mixed() =>
        _refused.Values.Concat(_lists.Where(list => !_refused.ContainsKey(list.Key) && IsMixed(list.Value)).Select(list => list.Value));

    private static bool IsMixed(List<Passed> passed) => passed.Any(one => !one.Unit.Unit.SameAs(passed[0].Unit.Unit));
}
