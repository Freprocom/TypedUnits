using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Patterns and case labels: they compare a value or give it to a new local.</summary>
internal sealed class PatternRules(MemberState member)
{
    public UnitValue Declaration(IPatternOperation pattern)
    {
        var symbol = pattern switch
        {
            IDeclarationPatternOperation declaration => declaration.DeclaredSymbol,
            IRecursivePatternOperation recursive => recursive.DeclaredSymbol,
            IListPatternOperation list => list.DeclaredSymbol,
            _ => null,
        };
        if (symbol is ILocalSymbol local)
        {
            var input = Input(pattern);
            member.Locals.Offer(local, input is null ? UnitValue.Plain : member.ValueOf(input));
        }

        return UnitValue.Plain;
    }

    public UnitValue Compared(IPatternOperation pattern, IOperation value)
    {
        if (Input(pattern) is { } input)
        {
            member.Checks.Choose([member.OperandOf(input), member.OperandOf(value)], value);
        }

        return UnitValue.Plain;
    }

    public UnitValue Case(ISingleValueCaseClauseOperation clause)
    {
        if (OperationTree.Ancestor<ISwitchOperation>(clause) is { } choice)
        {
            member.Checks.Choose([member.OperandOf(choice.Value), member.OperandOf(clause.Value)], clause.Value);
        }

        return UnitValue.Plain;
    }

    /// <summary>The expression a pattern is matched against, where it is one.</summary>
    private static IOperation? Input(IPatternOperation pattern)
    {
        IOperation current = pattern;
        while (current.Parent is IBinaryPatternOperation or INegatedPatternOperation)
        {
            current = current.Parent;
        }

        return current.Parent switch
        {
            IIsPatternOperation test => test.Value,
            IPropertySubpatternOperation property => property.Member,
            ISwitchExpressionArmOperation { Parent: ISwitchExpressionOperation choice } => choice.Value,
            IPatternCaseClauseOperation { Parent: ISwitchCaseOperation { Parent: ISwitchOperation choice } } => choice.Value,
            _ => null,
        };
    }
}
