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

        return IsEnumerable(method.ContainingType) && KeepsElements(method) ? OfFirstParameter(invocation, member) : null;
    }

    private static UnitValue? Math(IInvocationOperation invocation, MemberState member)
    {
        var numbers = invocation.Arguments
            .Where(argument => argument.Parameter is { } parameter && ReferenceRules.IsNumeric(parameter.Type))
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
        ReferenceRules.IsNumeric(type)
        || (type.Name is "Math" or "MathF" && type.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true });

    private static bool IsEnumerable(INamedTypeSymbol type) =>
        type.ToDisplayString() == "System.Linq.Enumerable";

    private static bool KeepsElements(IMethodSymbol method) =>
        method.Name is "Sum" or "Min" or "Max" or "Average" or "First" or "Last" or "Single" or "ElementAt" or "Where" or "Skip"
            or "Take" or "Order" or "OrderDescending" or "Reverse" or "ToArray" or "ToList"
        && !method.Parameters.Any(IsSelector);

    /// <summary>A delegate that returns something other than a yes or no changes what is aggregated.</summary>
    private static bool IsSelector(IParameterSymbol parameter) =>
        parameter.Type is INamedTypeSymbol { DelegateInvokeMethod: { } invoke }
        && invoke.ReturnType.SpecialType != SpecialType.System_Boolean;
}
