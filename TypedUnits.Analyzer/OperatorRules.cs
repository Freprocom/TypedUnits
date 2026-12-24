using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>Operators, conversions and expressions that choose among alternatives.</summary>
internal sealed class OperatorRules(MemberState member)
{
    public UnitValue Binary(IBinaryOperation binary)
    {
        var left = member.ValueOf(binary.LeftOperand);
        var right = member.ValueOf(binary.RightOperand);
        if (binary.OperatorMethod is { } method)
        {
            return DeclaredBy(method);
        }

        if (binary.Type?.SpecialType == SpecialType.System_String)
        {
            return UnitValue.Plain;
        }

        switch (binary.OperatorKind)
        {
            case BinaryOperatorKind.Multiply:
                return left.Multiply(right, 1);
            case BinaryOperatorKind.Divide:
                return left.Multiply(right, -1);
            case BinaryOperatorKind.LeftShift:
            case BinaryOperatorKind.RightShift:
            case BinaryOperatorKind.UnsignedRightShift:
                return left;
            case BinaryOperatorKind.Add:
            case BinaryOperatorKind.Subtract:
            case BinaryOperatorKind.Remainder:
            case BinaryOperatorKind.And:
            case BinaryOperatorKind.Or:
            case BinaryOperatorKind.ExclusiveOr:
                return Pair(binary.LeftOperand, binary.RightOperand);
            case BinaryOperatorKind.Equals:
            case BinaryOperatorKind.NotEquals:
            case BinaryOperatorKind.LessThan:
            case BinaryOperatorKind.LessThanOrEqual:
            case BinaryOperatorKind.GreaterThan:
            case BinaryOperatorKind.GreaterThanOrEqual:
                return Comparison(Pair(binary.LeftOperand, binary.RightOperand));
            default:
                return UnitValue.Plain;
        }
    }

    public UnitValue Tuples(ITupleBinaryOperation comparison)
    {
        if (OperationTree.WithoutConversions(comparison.LeftOperand) is not ITupleOperation left
            || OperationTree.WithoutConversions(comparison.RightOperand) is not ITupleOperation right)
        {
            return UnitValue.Plain;
        }

        var elements = new UnitValue[left.Elements.Length];
        for (var i = 0; i < elements.Length; i++)
        {
            elements[i] = Pair(left.Elements[i], right.Elements[i]);
        }

        return elements.Any(element => element.Kind == UnitKind.Pending) ? UnitValue.Waiting(elements) : UnitValue.Plain;
    }

    public UnitValue Kept(IMethodSymbol? operatorMethod, IOperation operand) =>
        operatorMethod is null ? member.ValueOf(operand) : DeclaredBy(operatorMethod);

    public UnitValue Conversion(IConversionOperation conversion)
    {
        if (conversion.Conversion.IsUserDefined)
        {
            return Kept(conversion.OperatorMethod, conversion.Operand);
        }

        var operand = member.ValueOf(conversion.Operand);
        var keeps = conversion.Type is not { } type || Numbers.CanHold(type)
            || operand.Kind is UnitKind.Pending or UnitKind.Failed;
        return keeps ? operand : UnitValue.Plain;
    }

    public UnitValue Alternatives(params IOperation[] alternatives) =>
        member.Checks.Unify(alternatives.Select(alternative => member.OperandOf(alternative)).ToArray());

    private UnitValue Pair(IOperation left, IOperation right) =>
        member.Checks.Unify([member.OperandOf(left), member.OperandOf(right)], right);

    private static UnitValue Comparison(UnitValue operands) =>
        operands.Kind == UnitKind.Pending ? operands : UnitValue.Plain;

    private UnitValue DeclaredBy(IMethodSymbol operatorMethod) =>
        member.Declared.OfReturn(operatorMethod) ?? UnitValue.Plain;
}
