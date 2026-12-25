using System;

namespace Freprocom.TypedUnits;

/// <summary>
/// The values that make sense for a unit, both ends among them. An open end is an infinity. A constant outside the
/// range is an error where it meets a number of the unit.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class InRangeAttribute(double minimum, double maximum) : Attribute
{
    /// <summary>The smallest value of the unit.</summary>
    public double Minimum { get; } = minimum;

    /// <summary>The largest value of the unit.</summary>
    public double Maximum { get; } = maximum;
}
