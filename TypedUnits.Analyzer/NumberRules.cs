using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>The calls of the base library that are known to keep or change a unit.</summary>
internal static class NumberRules
{
    /// <summary>The unit of the call's result, or null for a call these rules don't cover.</summary>
    public static UnitValue? Apply(IInvocationOperation invocation, MemberState member)
    {
        var method = invocation.TargetMethod;
        if (IsMathType(method.ContainingType) && method.IsStatic)
        {
            return Math(invocation, member);
        }

        return IsEnumerable(method.ContainingType) && method.Name is "Sum" or "Average" or "Min" or "Max"
            ? Aggregate(invocation, member)
            : null;
    }

    /// <summary>The unit of what a selector picks from each element, or without one of the elements.</summary>
    private static UnitValue Aggregate(IInvocationOperation invocation, MemberState member)
    {
        var selector = invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Type.TypeKind == TypeKind.Delegate);
        return selector is null ? OfFirstParameter(invocation, member) : member.ValueOf(selector.Value);
    }

    private static UnitValue? Math(IInvocationOperation invocation, MemberState member)
    {
        var numbers = invocation.Arguments
            .Where(argument => argument.Parameter is { } parameter && Numbers.IsNumber(parameter.Type))
            .OrderBy(argument => argument.Parameter?.Ordinal)
            .Select(argument => member.OperandOf(argument.Value))
            .ToArray();
        switch (invocation.TargetMethod.Name)
        {
            case "Abs" or "Min" or "Max" or "Clamp" or "Floor" or "Ceiling" or "Truncate":
                return member.Checks.Unify(numbers);
            case "Round":
                // The other arguments are a number of digits and a way of rounding.
                return OfFirstParameter(invocation, member);
            case "Sqrt":
                return member.Checks.Unify(numbers).SquareRoot();
            default:
                return null;
        }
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
