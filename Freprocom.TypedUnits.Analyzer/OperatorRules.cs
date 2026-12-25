using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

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
                return left.Closed().WithoutRange();
            case BinaryOperatorKind.Add:
            case BinaryOperatorKind.Subtract:
                return member.Checks.Sum(Both(binary.LeftOperand, binary.RightOperand), binary.RightOperand);
            case BinaryOperatorKind.Remainder:
            case BinaryOperatorKind.And:
            case BinaryOperatorKind.Or:
            case BinaryOperatorKind.ExclusiveOr:
                return member.Checks.Unify(Both(binary.LeftOperand, binary.RightOperand), binary.RightOperand);
            case BinaryOperatorKind.Equals:
            case BinaryOperatorKind.NotEquals:
            case BinaryOperatorKind.LessThan:
            case BinaryOperatorKind.LessThanOrEqual:
            case BinaryOperatorKind.GreaterThan:
            case BinaryOperatorKind.GreaterThanOrEqual:
                return Comparison(Compared(binary.LeftOperand, binary.RightOperand));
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
            elements[i] = Compared(left.Elements[i], right.Elements[i]);
        }

        return elements.Any(element => element.Kind == UnitKind.Pending) ? UnitValue.Waiting(elements) : UnitValue.Plain;
    }

    public UnitValue Kept(IMethodSymbol? operatorMethod, IOperation operand) =>
        operatorMethod is null ? member.ValueOf(operand) : DeclaredBy(operatorMethod);

    /// <summary>A negated number, or a complement, may be outside the range its operand is in.</summary>
    public UnitValue Unary(IUnaryOperation unary)
    {
        var value = Kept(unary.OperatorMethod, unary.Operand);
        if (unary.OperatorKind is not (UnaryOperatorKind.Plus or UnaryOperatorKind.Minus))
        {
            value = value.Closed();
        }

        return unary.OperatorMethod is null && unary.OperatorKind != UnaryOperatorKind.Plus ? value.WithoutRange() : value;
    }

    public UnitValue Increment(IIncrementOrDecrementOperation increment)
    {
        member.DropRange(increment.Target);
        var value = Kept(increment.OperatorMethod, increment.Target);
        return increment.OperatorMethod is null ? value.WithoutRange() : value;
    }

    public UnitValue Conversion(IConversionOperation conversion)
    {
        member.KeepExact(
            conversion.Operand, member.ValueOf(conversion.Operand), conversion.Operand.Type, conversion.Type, conversion.Operand);
        if (conversion.Conversion.IsUserDefined)
        {
            return Kept(conversion.OperatorMethod, conversion.Operand);
        }

        var operand = member.ValueOf(conversion.Operand);
        var keeps = conversion.Type is not { } type || Numbers.CanHold(type)
            || operand.Kind is UnitKind.Pending or UnitKind.Failed;
        if (!keeps)
        {
            return UnitValue.Plain;
        }

        var seen = TypeParameters.Seen(operand, conversion.Operand.Type, conversion.Type);
        return conversion.Type is { } into ? seen.Through(into) : seen;
    }

    public UnitValue Alternatives(params IOperation[] alternatives) =>
        member.Checks.Choose(alternatives.Select(alternative => member.OperandOf(alternative)).ToArray());

    private Operand[] Both(IOperation left, IOperation right) => [member.OperandOf(left), member.OperandOf(right)];

    private UnitValue Compared(IOperation left, IOperation right) => member.Checks.Choose(Both(left, right), right);

    private static UnitValue Comparison(UnitValue operands) =>
        operands.Kind == UnitKind.Pending ? operands : UnitValue.Plain;

    private UnitValue DeclaredBy(IMethodSymbol operatorMethod) =>
        ReadingCalls.Returns(operatorMethod) ? UnitValue.Open.Through(operatorMethod.ReturnType) : member.Declared.OfReturn(operatorMethod) ?? UnitValue.Plain;
}
