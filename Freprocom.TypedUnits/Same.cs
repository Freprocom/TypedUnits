namespace Freprocom.TypedUnits;

/// <summary>
/// Any unit, shared by every parameter and return value of one method that carries it.
/// <para>
/// On a return value or out parameter of a method without a parameter that takes it, as on a parser, on a return value
/// where everything passed for such parameters is a literal or has no unit yet, as a parser's fallback, or on a property
/// of a number: the number has no unit yet and takes the one of the declared place it goes to. Such a member gives only
/// numbers that were read, literals and other results of this kind.
/// </para>
/// </summary>
public sealed class Same : Unit;
