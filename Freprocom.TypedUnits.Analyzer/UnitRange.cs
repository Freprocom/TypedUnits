using System;
using System.Globalization;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>The values that make sense for a unit, and the unit class that says so.</summary>
internal sealed class UnitRange(double minimum, double maximum, Origin declared)
{
    public double Minimum { get; } = minimum;

    public double Maximum { get; } = maximum;

    /// <summary>The unit class: its name as the description, and where it is.</summary>
    public Origin Declared { get; } = declared;

    /// <summary>
    /// The range of a number that is one of two: one that covers both. A number without a range can be anything, so
    /// then there is none.
    /// </summary>
    public static UnitRange? Join(UnitRange? first, UnitRange? second)
    {
        if (first is null || second is null)
        {
            return null;
        }

        if (first.Covers(second))
        {
            return first;
        }

        return second.Covers(first) ? second : new UnitRange(
            Math.Min(first.Minimum, second.Minimum),
            Math.Max(first.Maximum, second.Maximum),
            first.Declared.Named(first.Declared.Description + " or " + second.Declared.Description));
    }

    /// <summary>Whether a constant is a number: not a <c>bool</c>, a <c>char</c> or a string.</summary>
    public static bool IsNumber(IConvertible constant) => constant.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal;

    /// <summary>Whether a number is inside, a <c>float</c> at its own precision. NaN is inside no range.</summary>
    public bool Holds(IConvertible number)
    {
        var value = number.ToDouble(CultureInfo.InvariantCulture);
        return number.GetTypeCode() == TypeCode.Single
            ? (float)value >= (float)Minimum && (float)value <= (float)Maximum
            : value >= Minimum && value <= Maximum;
    }

    private bool Covers(UnitRange other) => Minimum <= other.Minimum && Maximum >= other.Maximum;
}
