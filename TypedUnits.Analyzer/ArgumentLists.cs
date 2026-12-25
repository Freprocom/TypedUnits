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
internal sealed class ArgumentLists(System.Func<IOperation?, UnitValue> valueOf)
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
    /// itself. A nested call is a list of its own. Null for a value that is in none, as one that is written into a local
    /// is.
    /// </summary>
    public static IOperation? Of(IOperation value)
    {
        ITupleOperation? tuple = null;
        var path = new Stack<int>();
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
                    path.Push(outer.Elements.IndexOf(current));
                    tuple = outer;
                    break;
                case IConversionOperation:
                    break;
                default:
                    return Root(value, tuple, path);
            }
        }

        return Root(value, tuple, path);
    }

    /// <summary>The tuple that a value outside any call is a list with: the literal it is an element of, or itself.</summary>
    private static IOperation? Root(IOperation value, ITupleOperation? tuple, Stack<int> path)
    {
        var root = tuple ?? (value.Type is { IsTupleType: true } ? value : null);
        return root is null || IntoLocal(root, path) ? null : root;
    }

    /// <summary>
    /// Whether the element of a tuple literal at this path is written into a local, which has no declared unit: the
    /// tuple, or a choice of it, is what a local is given, or the element's own target in a deconstruction is one.
    /// </summary>
    private static bool IntoLocal(IOperation tuple, Stack<int> path)
    {
        var current = tuple;
        while (current.Parent is IConversionOperation or IConditionalOperation or ICoalesceOperation
            or ISwitchExpressionArmOperation or ISwitchExpressionOperation)
        {
            current = current.Parent;
        }

        switch (current.Parent)
        {
            case IVariableInitializerOperation:
                return true;
            case IDeconstructionAssignmentOperation deconstruction:
                var target = Declared(deconstruction.Target);
                foreach (var index in path)
                {
                    if (target is not ITupleOperation targets)
                    {
                        break;
                    }

                    target = Declared(targets.Elements[index]);
                }

                // A whole tuple deconstructed into several targets isn't written into one local.
                return !(path.Count == 0 && target is ITupleOperation) && IsLocal(target);
            case IAssignmentOperation assignment:
                return IsLocal(assignment.Target);
            default:
                return false;
        }

        static IOperation Declared(IOperation target) =>
            target is IDeclarationExpressionOperation declaration ? declaration.Expression : target;

        static bool IsLocal(IOperation target) =>
            target is ILocalReferenceOperation or ITupleOperation or IDiscardOperation || OperationTree.TupleElement(target) is not null;
    }

    /// <summary>
    /// Asks the locals of each list for the units of its places: not for a list that has different units, and not for
    /// one with a value that isn't worked out yet, which may turn out to have no unit.
    /// </summary>
    public void Ask()
    {
        foreach (var list in _lists)
        {
            if (IsMixed(list.Value) || IsPending(list.Key))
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

    private bool IsPending(IOperation list)
    {
        var values = list is ITupleOperation tuple
            ? tuple.Elements
            : list.ChildOperations.Select(child => child is IArgumentOperation argument ? CallRules.Passed(argument) : [child])
                .SelectMany(passed => passed);
        return values.Any(value => valueOf(value).Kind == UnitKind.Pending);
    }
}
