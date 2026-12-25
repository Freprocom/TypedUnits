using System;
using System.Diagnostics.CodeAnalysis;

namespace Freprocom.TypedUnits;

/// <summary>Base of every unit. A unit is written as an attribute on an ordinary number.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.ReturnValue, AllowMultiple = true)]
[SuppressMessage("Naming", "CA1710", Justification = "A unit is written by its own name, as in [Meter], not as an attribute type.")]
public abstract class Unit : Attribute
{
    /// <summary>
    /// The tuple element the unit is for: its name, or <c>Item1</c> and so on, with dots into nested tuples. The tuple
    /// is the declared type or what that type holds, as in <c>Task</c> or a list. Null where the unit is for the whole.
    /// </summary>
    public string? Element { get; set; }
}
