using System;
using System.Diagnostics.CodeAnalysis;

namespace TypedUnits;

/// <summary>Base of every unit. A unit is written as an attribute on an ordinary number.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.ReturnValue, AllowMultiple = false)]
[SuppressMessage("Naming", "CA1710", Justification = "A unit is written by its own name, as in [Meter], not as an attribute type.")]
public abstract class Unit : Attribute;
