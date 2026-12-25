using System;

namespace Freprocom.TypedUnits;

/// <summary>
/// Makes it an error for a number at a boundary of the assembly to have no unit: in a field or property of a record,
/// and everywhere that is visible outside the assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class StrictUnitsAttribute : Attribute;
