namespace Freprocom.TypedUnits;

/// <summary>
/// No unit, said on purpose: a ratio or an exponent. It satisfies <see cref="StrictUnitsAttribute"/>, and a number
/// with a unit can't be put where it stands.
/// </summary>
public sealed class Plain : Unit;
