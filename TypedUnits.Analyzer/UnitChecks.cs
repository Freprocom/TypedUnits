using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>One side of a comparison of units: a value, the source it came from and how a message names it.</summary>
internal readonly struct Operand(UnitValue value, IOperation operation, string? name = null)
{
    public UnitValue Value { get; } = value;

    public IOperation Operation { get; } = operation;

    /// <summary>How a message writes this side: source text in quotes, unless a name is given.</summary>
    public string Name => name ?? Quoted(Operation);

    public static string Quoted(IOperation operation) => "'" + UnitChecks.TextOf(operation) + "'";

    /// <summary>A declared target. A message names it as its declaration does.</summary>
    public static Operand Declared(UnitValue unit, IOperation operation, string name) =>
        new(unit, operation, unit.Origins.IsEmpty ? name : unit.Origins[0].Description);
}

/// <summary>Says whether units fit each other, and reports the ones that don't once reporting is on.</summary>
internal sealed class UnitChecks(Action<Diagnostic> report)
{
    public bool Reporting { get; set; }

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
    public UnitValue Unify(IReadOnlyList<Operand> operands, IOperation? at = null)
    {
        // A sum has the unit of its parts, so one part with a unit is enough, whatever the others turn out to be.
        var reference = operands.FirstOrDefault(operand => operand.Value.IsKnown);
        if (reference.Operation is null)
        {
            var group = operands.FirstOrDefault(operand => operand.Value.Kind == UnitKind.Grouped);
            if (group.Operation is not null)
            {
                return group.Value;
            }

            if (operands.Any(operand => operand.Value.Kind == UnitKind.Pending))
            {
                return UnitValue.Waiting(operands.Select(operand => operand.Value).ToArray());
            }

            return operands.Any(operand => operand.Value.Kind == UnitKind.Failed) ? UnitValue.Failed
                : operands.Any(operand => operand.Value.Kind == UnitKind.Plain) ? UnitValue.Plain
                : UnitValue.Constant;
        }

        var result = reference.Value;
        foreach (var operand in operands)
        {
            if (!Require(operand, reference, at ?? operand.Operation) || operand.Value.Kind == UnitKind.Failed)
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
        if (target.Value.Kind == UnitKind.Grouped)
        {
            return RequireParts(value, target, at);
        }

        if (!target.Value.IsKnown && !target.Value.IsDeclaredPlain)
        {
            return true;
        }

        // The unit of a declaration describes every number of a group.
        if (value.Value.Kind == UnitKind.Grouped)
        {
            var fits = true;
            foreach (var part in value.Value.Parts.OrderBy(part => part.Key, StringComparer.Ordinal))
            {
                fits &= Require(new Operand(part.Value, value.Operation), target, at);
            }

            return fits;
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
                : new Operand(value.Value.Part(part.Key), literal.Elements[IndexOf(part.Key)]);
            var held = new Operand(part.Value, target.Operation, PartName(target.Operation, part.Key));
            fits &= Require(written, held, literal is null ? at : written.Operation);
        }

        return fits;
    }

    private static int IndexOf(string element) => int.Parse(element.Substring("Item".Length), CultureInfo.InvariantCulture) - 1;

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
            report(Diagnostic.Create(descriptor, at.Syntax.GetLocation(), locations, arguments));
        }
    }
}
