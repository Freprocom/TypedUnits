using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>The calls of the base library that are known to keep or change a unit.</summary>
internal static class NumberRules
{
    private const int SquareDegree = 2;
    private const int CubeDegree = 3;

    /// <summary>The unit of the call's result, or null for a call these rules don't cover.</summary>
    public static UnitValue? Apply(IInvocationOperation invocation, MemberState member)
    {
        var method = invocation.TargetMethod;
        if (IsMathType(method.ContainingType) && method.IsStatic)
        {
            var numbers = invocation.Arguments
                .Where(argument => argument.Parameter is { } parameter && Numbers.IsNumber(parameter.Type))
                .OrderBy(argument => argument.Parameter?.Ordinal)
                .Select(argument => member.OperandOf(argument.Value))
                .ToArray();
            return Math(method, numbers, member);
        }

        if (invocation.Instance is { } instance && Numbers.IsNumber(method.ContainingType) && method.Name is "Equals" or "CompareTo")
        {
            return Compared(invocation, instance, member);
        }

        return IsEnumerable(method.ContainingType) && method.Name is "Sum" or "Average" or "Min" or "Max"
            ? Aggregate(invocation, member)
            : null;
    }

    /// <summary>What a method of <c>Math</c> or of a number type makes of these numbers, or null for one not covered.</summary>
    public static UnitValue? Math(IMethodSymbol method, IReadOnlyList<Operand> numbers, MemberState member)
    {
        if (!IsMathType(method.ContainingType) || !method.IsStatic)
        {
            return null;
        }

        switch (method.Name)
        {
            case "Min" or "Max" or "Clamp" or "MaxMagnitude" or "MinMagnitude":
                return member.Checks.Choose(numbers);
            case "Abs" or "Floor" or "Ceiling" or "Truncate" or "Hypot" or "BitIncrement" or "BitDecrement":
                return member.Checks.Unify(numbers);
            case "Round" or "CopySign":
                // The other arguments give digits, a way of rounding or a sign.
                return numbers[0].Value.WithoutRange();
            case "Sqrt":
                return member.Checks.Unify(numbers).Root(SquareDegree);
            case "Cbrt":
                return member.Checks.Unify(numbers).Root(CubeDegree);
            case "Atan2":
                // An angle from two lengths of one unit.
                var sides = member.Checks.Unify(numbers);
                return sides.IsKnown ? UnitValue.Plain : sides;
            default:
                return null;
        }
    }

    private static UnitValue Compared(IInvocationOperation invocation, IOperation instance, MemberState member)
    {
        var others = invocation.Arguments.Where(argument => argument.Parameter is { } parameter && Numbers.IsNumber(parameter.Type));
        var compared = others.Select(argument => member.Checks.Choose(
            [member.OperandOf(instance), member.OperandOf(argument.Value)],
            argument.Value)).ToArray();
        return compared.Any(unit => unit.Kind is UnitKind.Pending or UnitKind.Failed) ? UnitValue.Waiting(compared) : UnitValue.Plain;
    }

    /// <summary>The unit of what a selector picks from each element, or without one of the elements.</summary>
    private static UnitValue Aggregate(IInvocationOperation invocation, MemberState member)
    {
        var selector = invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Type.TypeKind == TypeKind.Delegate);
        var value = selector is null ? OfFirstParameter(invocation, member) : member.ValueOf(selector.Value);
        return invocation.TargetMethod.Name == "Sum" ? value.WithoutRange() : value;
    }

    /// <summary>The value given to the first parameter: the number to round, or the elements of a sequence.</summary>
    private static UnitValue OfFirstParameter(IInvocationOperation invocation, MemberState member) =>
        member.ValueOf(invocation.Arguments.First(argument => argument.Parameter?.Ordinal == 0).Value);

    private static bool IsMathType(INamedTypeSymbol type) =>
        Numbers.IsNumber(type)
        || (type.Name is "Math" or "MathF" && type.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true });

    private static bool IsEnumerable(INamedTypeSymbol type) =>
        type.ToDisplayString() == "System.Linq.Enumerable";
}
