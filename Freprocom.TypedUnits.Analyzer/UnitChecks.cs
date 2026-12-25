using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>One side of a comparison of units: a value, the source it came from and how a message names it.</summary>
internal readonly struct Operand(UnitValue value, IOperation operation, string? name = null)
{
    public UnitValue Value { get; } = value;

    public IOperation Operation { get; } = operation;

    /// <summary>How a message writes this side: source text in quotes, unless a name is given.</summary>
    public string Name => name ?? Quoted(Operation);

    /// <summary>
    /// The same side with another value. It doesn't write the name, so that a sum doesn't write the text of all its
    /// parts at every one of them.
    /// </summary>
    public Operand With(UnitValue other) => new(other, Operation, name);

    /// <summary>A function stands for the numbers it gives.</summary>
    public static string Quoted(IOperation operation) =>
        (operation.Type?.TypeKind == TypeKind.Delegate ? "the result of '" : "'") + UnitChecks.TextOf(operation) + "'";

    /// <summary>A declared target. A message names it as its declaration does.</summary>
    public static Operand Declared(UnitValue unit, IOperation operation, string name) =>
        new(unit, operation, unit.Origins.IsEmpty ? name : unit.Origins[0].Description);
}

/// <summary>Says whether units fit each other, and reports the ones that don't once reporting is on.</summary>
internal sealed class UnitChecks(
    Action<Diagnostic> report, Func<IOperation, UnitValue> valueOf, Func<UnitValue, Origin?> exactIn, ArgumentLists lists)
{
    private readonly HashSet<(string Id, Location At, string Arguments)> _reported = [];

    public bool Reporting { get; set; }

    private bool _writingLocal;

    /// <summary>
    /// The same as <see cref="Require"/> for what is written into a local, which has no declared unit: it is a place in
    /// no list.
    /// </summary>
    public bool RequireOfLocal(Operand value, Operand local, IOperation at)
    {
        _writingLocal = true;
        var fits = Require(value, local, at);
        _writingLocal = false;
        return fits;
    }

    /// <summary>Runs rules for what they work out, without what they would report.</summary>
    public void Quietly(Action rules)
    {
        var reporting = Reporting;
        Reporting = false;
        rules();
        Reporting = reporting;
    }

    public static string TextOf(IOperation operation) => Regex.Replace(operation.Syntax.ToString(), @"\s*[\r\n]\s*", " ");

    /// <summary>
    /// The unit shared by operands that must all have the same one. The first with a unit is what
    /// the others are held against. A mix is reported on <paramref name="at"/>, or else on the operand that is wrong.
    /// </summary>
    public UnitValue Unify(IReadOnlyList<Operand> operands, IOperation? at = null) => Agree(operands, at, choosing: false);

    /// <summary>
    /// The unit of a sum or a difference. Both sides have one unit, so of numbers without a unit yet and constants it is
    /// a number without one yet too.
    /// </summary>
    public UnitValue Sum(IReadOnlyList<Operand> operands, IOperation? at = null) => Agree(operands, at, choosing: false, summing: true);

    /// <summary>
    /// The unit of operands of which one is chosen, or that are compared. Unlike arithmetic this keeps their range,
    /// and holds the constants among them against it.
    /// </summary>
    public UnitValue Choose(IReadOnlyList<Operand> operands, IOperation? at = null) => Agree(operands, at, choosing: true);

    private UnitValue Agree(IReadOnlyList<Operand> operands, IOperation? at, bool choosing, bool summing = false)
    {
        if (operands.Any(operand => operand.Value.IsLayered))
        {
            var last = Agree(operands.Select(Main).ToArray(), at, choosing, summing);
            return UnitValue.Layered(last, operands.SelectMany(operand => operand.Value.Beside.Keys).Distinct().ToImmutableSortedDictionary(
                position => position,
                position => Agree(
                    operands.SelectMany(operand => operand.Value.Slot(position) is { } beside
                        ? [Beside(operand, position, beside)]
                        : Enumerable.Empty<Operand>()).ToArray(),
                    at,
                    choosing,
                    summing)));
        }

        // A sum has the unit of its parts, so one part with a unit is enough, whatever the others turn out to be.
        // A number that was read as a floating one is held against the others, so that it is the one reported.
        var reference = operands.Where(operand => operand.Value.IsKnown)
            .OrderBy(operand => operand.Value.ReadAs is not null)
            .FirstOrDefault();
        if (reference.Operation is null)
        {
            var groups = operands.Where(operand => operand.Value.Kind == UnitKind.Grouped).Select(operand => operand.Value).ToArray();
            if (groups.Length > 0)
            {
                return choosing ? groups.Aggregate((first, second) => first.Join(second)) : groups[0].WithoutRange();
            }

            var open = operands.Where(operand => operand.Value.IsOpen).Select(operand => operand.Value).ToArray();

            // A local may be given a sum or a choice of itself and a number without a unit yet before it is known to be one.
            if ((summing || choosing) && open.Length > 0
                && operands.All(operand => operand.Value.Kind is UnitKind.Open or UnitKind.Constant or UnitKind.Pending))
            {
                return open.Aggregate((first, second) => first.Join(second));
            }

            if (operands.Any(operand => operand.Value.Kind == UnitKind.Pending))
            {
                return UnitValue.Waiting(operands.Select(operand => operand.Value).ToArray());
            }

            if (operands.Any(operand => operand.Value.Kind == UnitKind.Failed))
            {
                return UnitValue.Failed;
            }

            // One of the values that were read is still one, and so is a sum or a difference of them; other arithmetic on
            // them gives a number without a unit.
            var plain = operands.Where(operand => operand.Value.Kind == UnitKind.Plain).Select(operand => operand.Value).ToArray();

            // A choice or a sum with a plain number of the user's is a plain number.
            if (!choosing && !summing && open.Length > 0)
            {
                return UnitValue.Computed;
            }

            return plain.Length > 0 ? plain.All(value => value.IsFromOpen) ? UnitValue.Computed : UnitValue.Plain
                : open.Length == 0 ? UnitValue.Constant
                : open.Aggregate((first, second) => first.Join(second));
        }

        var shared = choosing
            ? operands.Where(operand => operand.Value.IsKnown)
                .Aggregate(reference.Value, (joined, operand) => joined.Join(operand.Value))
            : reference.Value.WithoutRange();
        var target = reference.With(shared);
        var result = shared;
        foreach (var operand in operands)
        {
            if (!Require(operand, target, at ?? operand.Operation) || operand.Value.Kind == UnitKind.Failed)
            {
                result = UnitValue.Failed;
            }
        }

        return result;
    }

    /// <summary>
    /// Holds a value against a target with a unit, or one declared <c>Plain</c>, which takes none. Any other target
    /// asks for nothing. Returns whether the value fits.
    /// </summary>
    public bool Require(Operand value, Operand target, IOperation at)
    {
        if (target.Value.IsLayered)
        {
            var whole = Require(Main(value), Main(target), at);
            foreach (var position in target.Value.Beside.Keys)
            {
                if (value.Value.Slot(position) is { } beside)
                {
                    whole &= Require(Beside(value, position, beside), Beside(target, position, target.Value.Beside[position]), at);
                }
            }

            return whole;
        }

        if (target.Value.Kind == UnitKind.Grouped)
        {
            return target.Value.IsDeclaredGroup ? RequireElements(value, target, at) : RequireParts(value, target, at);
        }

        if (!target.Value.IsKnown && !target.Value.IsDeclaredPlain)
        {
            return true;
        }

        // The unit of a declaration describes every number of a group.
        if (value.Value.Kind == UnitKind.Grouped)
        {
            var literal = OperationTree.WithoutConversions(value.Operation) as ITupleOperation;
            var fits = true;
            foreach (var part in value.Value.Parts.OrderBy(part => part.Key, StringComparer.Ordinal))
            {
                var element = literal?.Elements[ElementUnits.Index(part.Key)];
                fits &= Require(new Operand(part.Value, element ?? value.Operation), target, element ?? at);
            }

            return fits;
        }

        Take(value, target.Value, at);
        if (!KeepRead(value, target, at))
        {
            return false;
        }

        // A constant may be among the values that a number without a unit yet is chosen from.
        if (value.Value.Kind is UnitKind.Constant or UnitKind.Open && target.Value.Range is { } range)
        {
            return InRange(value.Operation, range);
        }

        if (value.Value.Kind == UnitKind.Plain && target.Value.IsKnown)
        {
            Missing(value, target, at);
            return false;
        }

        if (value.Value.IsKnown && !value.Value.Unit.SameAs(target.Value.Unit))
        {
            Different(value, target, at);
            return false;
        }

        return true;
    }

    /// <summary>
    /// A number without a unit yet that meets a declared place: the locals it comes from take the unit of the place,
    /// and its argument list is told of it.
    /// </summary>
    public void Take(Operand value, UnitValue unit, IOperation at)
    {
        // A place that is declared Plain has no unit to give, but it is a place of another unit than one that has.
        if (!value.Value.IsOpen || unit.GivesNone || !(unit.IsKnown || unit.IsDeclaredPlain))
        {
            return;
        }

        var taken = unit.IsKnown
            ? UnitValue.Known(unit.Unit, unit.Origins).WithRange(unit.Range).WithExact(unit.Exact).WithReadAs(value.Value.ReadAs)
            : null;

        // A list is asked for its units once all of it is known.
        if (!_writingLocal && ArgumentLists.Of(value.Operation) is { } list)
        {
            lists.Add(list, value, unit, taken, at.Syntax.SpanStart);
        }
        else if (taken is not null)
        {
            foreach (var source in value.Value.Sources)
            {
                source.Want(taken, at.Syntax.SpanStart);
            }
        }
    }

    /// <summary>Reports each argument list whose numbers without a unit yet go to places of different units, on the first of them.</summary>
    public void ReportLists()
    {
        foreach (var list in lists.Mixed())
        {
            var passed = list.OrderBy(one => one.At.Syntax.SpanStart).ToArray();
            var names = passed.Select(one => one.Name).Distinct().ToArray();
            var units = passed.GroupBy(one => one.Unit.UnitName)
                .Select(unit => (Name: unit.Key, Numbers: unit.Select(one => one.Name).Distinct().ToArray()))
                .ToArray();

            // With one number for each unit, the two are named in the same order.
            var alone = names.All(name => name == names[0]);
            var paired = units.Length == names.Length && units.Sum(unit => unit.Numbers.Length) == units.Length;
            var numbers = alone ? names[0] + " has no unit of its own and goes"
                : paired ? Listed(names) + " have no unit of their own and go"
                : "Numbers without a unit of their own go";
            var places = paired || alone
                ? Listed(units.Select(unit => unit.Name).ToArray())
                : Listed(units.Select(unit => unit.Name + " (" + Listed(unit.Numbers) + ")").ToArray());
            Report(Diagnostics.OpenUnits, passed[0].At, passed.SelectMany(one => one.Unit.Origins), numbers, places);
        }
    }

    private static string Listed(string[] items)
    {
        var last = items[items.Length - 1];
        var before = string.Join(", ", items.Take(items.Length - 1));
        return before.Length > 0 ? before + " and " + last : last;
    }

    /// <summary>
    /// Reports a number that was read as a floating one and gets into an exact unit in a type that isn't floating: a
    /// floating one is reported on its declaration. A local that took its unit from such a number isn't asked again.
    /// </summary>
    public bool KeepRead(Operand value, Operand target, IOperation at)
    {
        if (value.Value.ReadAs is { } floating && target.Value.ReadAs is null && exactIn(target.Value) is { } exact
            && value.Operation.Type is { } type && Numbers.Floating(type) is null)
        {
            Inexact(new Operand(target.Value, value.Operation), floating, exact, at);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Holds the constants an expression can give against a range: the expression itself, or what it chooses among
    /// or lists. Each one outside is reported on itself.
    /// </summary>
    private bool InRange(IOperation expression, UnitRange range)
    {
        var fits = true;
        var pending = new Stack<IOperation>();
        pending.Push(expression);
        while (pending.Count > 0)
        {
            var operation = pending.Pop();
            if (operation.ConstantValue is { HasValue: true, Value: IConvertible number } && UnitRange.IsNumber(number))
            {
                if (!range.Holds(number))
                {
                    fits = false;
                    Outside(operation, range);
                }

                continue;
            }

            // A conversion to a nullable type isn't a constant itself, so what it converts is looked at.
            var converted = OperationTree.WithoutConversions(operation);
            foreach (var part in converted == operation ? Given(operation) : [converted])
            {
                pending.Push(part);
            }
        }

        return fits;
    }

    private static IEnumerable<IOperation> Given(IOperation operation) => operation switch
    {
        IConditionalOperation { WhenFalse: { } whenFalse } choice => [choice.WhenTrue, whenFalse],
        ICoalesceOperation coalesce => [coalesce.Value, coalesce.WhenNull],
        ISwitchExpressionOperation choice => choice.Arms.Select(arm => arm.Value),
        ITupleOperation tuple => tuple.Elements,
        IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
        IArrayInitializerOperation initializer => initializer.ElementValues,
        ICollectionExpressionOperation collection => collection.Elements,
        IObjectCreationOperation { Initializer: { } initializer } =>
            CallRules.Added(initializer).Where(added => added.IsElement).Select(added => added.Value),
        _ => [],
    };

    private void Outside(IOperation constant, UnitRange range) => Report(
        Diagnostics.OutsideRange,
        constant,
        [range.Declared],
        TextOf(constant),
        range.Declared.Description,
        range.Minimum.ToString(CultureInfo.InvariantCulture),
        range.Maximum.ToString(CultureInfo.InvariantCulture),
        range.Declared.Place);

    /// <summary>A group written into a group is held against it element by element.</summary>
    private bool RequireParts(Operand value, Operand target, IOperation at)
    {
        if (value.Value.Kind != UnitKind.Grouped)
        {
            return true;
        }

        var literal = OperationTree.WithoutConversions(value.Operation) as ITupleOperation;
        var fits = true;
        foreach (var part in target.Value.Parts.OrderBy(part => part.Key, StringComparer.Ordinal))
        {
            var written = literal is null
                ? new Operand(value.Value.Part(part.Key), value.Operation, PartName(value.Operation, part.Key))
                : new Operand(value.Value.Part(part.Key), literal.Elements[ElementUnits.Index(part.Key)]);
            var held = new Operand(part.Value, target.Operation, PartName(target.Operation, part.Key));
            fits &= Require(written, held, literal is null ? at : written.Operation);
        }

        return fits;
    }

    /// <summary>
    /// Holds what is written into a declaration with units on elements against them, element by element: each tuple
    /// that the expression chooses among or lists. A value that has one unit, or none, is every element of its tuple.
    /// </summary>
    private bool RequireElements(Operand value, Operand target, IOperation at)
    {
        if (value.Value.Kind == UnitKind.Pending)
        {
            return true;
        }

        var operation = OperationTree.WithoutConversions(value.Operation);
        var literal = operation as ITupleOperation;
        var fits = true;
        if (literal is null && Given(operation).ToArray() is { Length: > 0 } given)
        {
            foreach (var one in given)
            {
                fits &= Require(new Operand(valueOf(one), one), target, one);
            }

            return fits;
        }

        foreach (var part in target.Value.Parts.OrderBy(part => ElementUnits.Index(part.Key)))
        {
            var held = Operand.Declared(part.Value, target.Operation, target.Name);
            if (literal is not null)
            {
                var element = literal.Elements[ElementUnits.Index(part.Key)];
                fits &= Require(new Operand(valueOf(element), element), held, element);
            }
            else if (value.Value.Kind == UnitKind.Grouped)
            {
                fits &= Require(new Operand(value.Value.Part(part.Key), value.Operation, PartName(value.Operation, part.Key)), held, at);
            }
            else if (!Require(value, held, at))
            {
                return false;
            }
        }

        return fits;
    }

    private static Operand Main(Operand whole) => whole.With(whole.Value.Main);

    /// <summary>What is beside an operand's value at this position, as an operand of its own.</summary>
    private static Operand Beside(Operand whole, int position, UnitValue value) => new(
        value,
        whole.Operation,
        "type argument " + (position + 1).ToString(CultureInfo.InvariantCulture) + " of " + whole.Name);

    private static string PartName(IOperation whole, string part) => "'" + TextOf(whole) + "." + part + "'";

    public void Different(Operand value, Operand other, IOperation at) => Report(
        Diagnostics.DifferentUnits,
        at,
        value.Value.Origins.Concat(other.Value.Origins),
        value.Name,
        value.Value.UnitName,
        Declarations(value),
        other.Name,
        other.Value.UnitName,
        Declarations(other));

    public void Missing(Operand value, Operand other, IOperation at) => Report(
        Diagnostics.MissingUnit,
        at,
        other.Value.Origins,
        value.Name,
        other.Name,
        other.Value.Unit.ToString(),
        Declarations(other));

    public void Unexplained(Operand value, string unit, IOperation at) => Report(
        Diagnostics.UnexplainedChange,
        at,
        value.Value.Origins,
        value.Name,
        value.Value.Unit.ToString(),
        Declarations(value),
        unit);

    /// <summary>A number of an exact unit in a floating type.</summary>
    public static Diagnostic Inexact(Location at, string name, UnitValue value, ITypeSymbol floating, Origin exact) => Diagnostic.Create(
        Diagnostics.InexactType,
        at,
        value.Origins.Append(exact).Select(origin => origin.Location).OfType<Location>().Distinct(),
        name,
        value.UnitName,
        floating.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
        exact.Description,
        exact.Place);

    public void Inexact(Operand value, ITypeSymbol floating, Origin exact, IOperation at) => Report(
        Diagnostics.InexactType,
        at,
        value.Value.Origins.Append(exact),
        value.Name,
        value.Value.UnitName,
        floating.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
        exact.Description,
        exact.Place);

    /// <summary>A member's own unit that isn't the one of a declaration it overrides or implements.</summary>
    public static Diagnostic Redeclared(Location name, UnitValue own, UnitValue inherited) => Diagnostic.Create(
        Diagnostics.DifferentUnits,
        name,
        own.Origins.Concat(inherited.Origins).Select(origin => origin.Location).OfType<Location>().Distinct(),
        own.Origins[0].Description,
        own.UnitName,
        own.Origins[0].Place,
        inherited.Origins[0].Description,
        inherited.UnitName,
        inherited.Origins[0].Place);

    /// <summary>Where the unit of an operand was declared. An operand named as its declaration is not named again.</summary>
    private static string Declarations(Operand operand)
    {
        var origins = operand.Value.Origins;
        return origins.All(origin => origin.Description == operand.Name)
            ? string.Join("; ", origins.Select(origin => origin.Place))
            : string.Join("; ", origins);
    }

    private void Report(DiagnosticDescriptor descriptor, IOperation at, IEnumerable<Origin> origins, params object[] arguments)
    {
        if (Reporting)
        {
            var locations = origins.Select(origin => origin.Location).OfType<Location>().Distinct();
            var location = at.Syntax.GetLocation();

            // The values of a params array are checked as the array and as the arguments: one mistake, one error.
            if (_reported.Add((descriptor.Id, location, string.Join("\n", arguments))))
            {
                report(Diagnostic.Create(descriptor, location, locations, arguments));
            }
        }
    }
}
