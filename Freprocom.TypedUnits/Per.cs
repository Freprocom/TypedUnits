namespace Freprocom.TypedUnits;

/// <summary>The numerator unit divided by the denominator unit. A class derived from it names the derived unit.</summary>
public class Per<TNumerator, TDenominator> : Unit
    where TNumerator : Unit
    where TDenominator : Unit;
