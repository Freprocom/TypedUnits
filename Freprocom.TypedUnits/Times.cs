namespace Freprocom.TypedUnits;

/// <summary>The left unit multiplied by the right unit. A class derived from it names the derived unit.</summary>
public class Times<TLeft, TRight> : Unit
    where TLeft : Unit
    where TRight : Unit;
