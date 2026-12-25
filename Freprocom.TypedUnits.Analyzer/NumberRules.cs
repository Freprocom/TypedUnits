using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>The calls of the base library that are known to keep or change a unit.</summary>
internal static class NumberRules
{
    private const int SquareDegree = 2;
    private const int CubeDegree = 3;

    /// <summary>A conversion takes the number and nothing else, such as a format provider.</summary>
    private const int ArgumentsOfAConversion = 1;

    /// <summary>The unit of the call's result, or null for a call these rules don't cover.</summary>
    public static UnitValue? Apply(IInvocationOperation invocation, MemberState member)
    {
        var method = invocation.TargetMethod;
        if (IsConversion(method))
        {
            return Converted(invocation, member);
        }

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

        return method.Name is "Sum" or "Average" or "Min" or "Max" && IsEnumerable(method.ContainingType)
            ? Aggregate(invocation, member)
            : null;
    }

    /// <summary>A method that gives its one number back as another type, as <c>Convert.ToDouble</c> does.</summary>
    private static bool IsConversion(IMethodSymbol method) =>
        method.IsStatic && method.Parameters.Length == ArgumentsOfAConversion
        && (Numbers.IsNumber(method.Parameters[0].Type) || method.Parameters[0].Type.TypeKind == TypeKind.TypeParameter)
        && (Numbers.IsNumber(method.ReturnType) || method.ReturnType.TypeKind == TypeKind.TypeParameter)
        && (method.Name.StartsWith("To", StringComparison.Ordinal)
                && (method.ContainingType.SpecialType == SpecialType.System_Decimal || method.ContainingType.ToDisplayString() == "System.Convert")
            || method.Name is "CreateChecked" or "CreateSaturating" or "CreateTruncating" && Numbers.IsNumber(method.ContainingType));

    private static UnitValue Converted(IInvocationOperation invocation, MemberState member)
    {
        var number = invocation.Arguments[0].Value;
        var value = member.ValueOf(number);
        member.KeepExact(number, value, number.Type, invocation.Type, number);

        // Another type may round it out of its range.
        var converted = value.WithoutRange();
        return invocation.Type is { } into ? converted.Through(into) : converted;
    }

    /// <summary>What a method of <c>Math</c> or of a number type makes of these numbers, or null for one not covered.</summary>
    public static UnitValue? Math(IMethodSymbol method, IReadOnlyList<Operand> numbers, MemberState member)
    {
        if (!IsMathType(method.ContainingType) || !method.IsStatic)
        {
            return null;
        }

        // Of a number without a unit yet, only the number itself or one of those compared stays one.
        var made = Made(method, numbers, member);
        return method.Name is "Abs" or "Min" or "Max" ? made : made?.Closed();
    }

    private static UnitValue? Made(IMethodSymbol method, IReadOnlyList<Operand> numbers, MemberState member)
    {
        switch (method.Name)
        {
            case "Min" or "Max" or "Clamp" or "MaxMagnitude" or "MinMagnitude":
                return member.Checks.Choose(numbers);
            case "Abs" when numbers[0].Value.IsOpen:
                return numbers[0].Value;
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
        if (invocation.TargetMethod.Name == "Average")
        {
            // An average of integers is a double.
            var averaged = selector?.Parameter?.Type is INamedTypeSymbol { DelegateInvokeMethod.ReturnType: var picked }
                ? picked
                : TypeParameters.ElementOf(invocation.TargetMethod.Parameters[0].Type);
            member.KeepExact(invocation, value, averaged, invocation.Type, invocation);
            if (invocation.Type is { } into)
            {
                value = value.Through(into);
            }
        }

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
