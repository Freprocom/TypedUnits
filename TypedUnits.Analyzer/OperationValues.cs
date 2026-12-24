using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>The unit of one operation, from the units of its children.</summary>
internal sealed class OperationValues
{
    private readonly MemberState _member;
    private readonly ReferenceRules _references;
    private readonly OperatorRules _operators;
    private readonly WriteRules _writes;
    private readonly CallRules _calls;
    private readonly PatternRules _patterns;
    private readonly GenericRules _generics;

    public OperationValues(MemberState member)
    {
        _member = member;
        _references = new ReferenceRules(member);
        _operators = new OperatorRules(member);
        _writes = new WriteRules(member);
        _generics = new GenericRules(member);
        _calls = new CallRules(member, _generics);
        _patterns = new PatternRules(member);
    }

    /// <summary>The step before the body of a lambda or a loop: its parameters or variables take their units.</summary>
    public void Enter(IOperation operation)
    {
        switch (operation)
        {
            case IAnonymousFunctionOperation lambda:
                _generics.Enter(lambda);
                break;
            case IForEachLoopOperation loop:
                _writes.ForEach(loop);
                break;
            case IForLoopOperation loop:
                _writes.For(loop);
                break;
        }
    }

    public UnitValue Evaluate(IOperation operation) => operation switch
    {
        ILiteralOperation or IDefaultValueOperation or IThrowOperation => UnitValue.Constant,

        IFieldReferenceOperation reference => _references.Field(reference),
        IPropertyReferenceOperation reference => _references.Property(reference),
        IParameterReferenceOperation reference => _references.Parameter(reference),
        ILocalReferenceOperation reference => _references.Local(reference),
        IArrayElementReferenceOperation element => _member.ValueOf(element.ArrayReference),
        IImplicitIndexerReferenceOperation indexer => _member.ValueOf(indexer.Instance),
        IConditionalAccessInstanceOperation instance => _references.ConditionalInstance(instance),
        IConditionalAccessOperation access => _member.ValueOf(access.WhenNotNull),
        IDeclarationExpressionOperation declaration => _member.ValueOf(declaration.Expression),
        IAwaitOperation await => _member.ValueOf(await.Operation),

        IBinaryOperation binary => _operators.Binary(binary),
        ITupleBinaryOperation comparison => _operators.Tuples(comparison),
        IUnaryOperation unary => _operators.Kept(unary.OperatorMethod, unary.Operand),
        IIncrementOrDecrementOperation increment => _operators.Kept(increment.OperatorMethod, increment.Target),
        ITranslatedQueryOperation query => _member.ValueOf(query.Operation),
        IConversionOperation conversion => _operators.Conversion(conversion),
        IConditionalOperation { Type: not null, WhenFalse: { } whenFalse } conditional =>
            _operators.Alternatives(conditional.WhenTrue, whenFalse),
        ICoalesceOperation coalesce => _operators.Alternatives(coalesce.Value, coalesce.WhenNull),
        ISwitchExpressionOperation choice => _operators.Alternatives(choice.Arms.Select(arm => arm.Value).ToArray()),

        ITupleOperation tuple => UnitValue.Group(tuple.Elements
            .Select((element, i) => ("Item" + (i + 1), _member.ValueOf(element)))
            .ToArray()),
        IAnonymousObjectCreationOperation creation => UnitValue.Group(creation.Initializers
            .OfType<ISimpleAssignmentOperation>()
            .Select(property => (((IPropertyReferenceOperation)property.Target).Property.Name, _member.ValueOf(property.Value)))
            .ToArray()),
        IArrayCreationOperation creation => creation.Initializer is null ? UnitValue.Constant : _member.ValueOf(creation.Initializer),
        IArrayInitializerOperation initializer => _operators.Alternatives(initializer.ElementValues.ToArray()),
        ICollectionExpressionOperation collection => _operators.Alternatives(collection.Elements.ToArray()),
        ISpreadOperation spread => _member.ValueOf(spread.Operand),
        IObjectCreationOperation creation => _calls.Creation(creation),
        IAnonymousFunctionOperation lambda => _calls.Lambda(lambda),
        IDelegateCreationOperation creation => _calls.Delegate(creation),

        IVariableDeclaratorOperation declarator => _writes.Declarator(declarator),
        ISimpleAssignmentOperation assignment => _writes.Assignment(assignment),
        ICompoundAssignmentOperation assignment => _writes.Compound(assignment),
        ICoalesceAssignmentOperation assignment => _writes.CoalesceAssignment(assignment),
        IDeconstructionAssignmentOperation assignment => _writes.Deconstruction(assignment),
        IFieldInitializerOperation initializer => _writes.Initializer(initializer, initializer.InitializedFields, "field"),
        IPropertyInitializerOperation initializer => _writes.Initializer(initializer, initializer.InitializedProperties, "property"),
        IParameterInitializerOperation initializer => _writes.ParameterDefault(initializer),
        IReturnOperation returned => _writes.Return(returned),
        IArgumentOperation argument => _calls.Argument(argument),
        IInvocationOperation invocation => _calls.Invocation(invocation),

        IDeclarationPatternOperation or IRecursivePatternOperation or IListPatternOperation => _patterns.Declaration((IPatternOperation)operation),
        IRelationalPatternOperation pattern => _patterns.Compared(pattern, pattern.Value),
        IConstantPatternOperation pattern => _patterns.Compared(pattern, pattern.Value),
        ISingleValueCaseClauseOperation clause => _patterns.Case(clause),

        _ => UnitValue.Plain,
    };
}
