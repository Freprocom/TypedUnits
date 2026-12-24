using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>The units of references to fields, properties, parameters and locals.</summary>
internal sealed class ReferenceRules(MemberState member)
{
    public UnitValue Field(IFieldReferenceOperation reference) =>
        member.Declared.Of(reference.Field)
        ?? (reference.Field.HasConstantValue ? UnitValue.Constant : UnitValue.Plain);

    public UnitValue Property(IPropertyReferenceOperation reference)
    {
        var property = reference.Property;
        return member.Declared.Of(property)
            ?? (reference.Instance is not null
                && TypeParameters.IsOfReceiver(property.OriginalDefinition.Type, property.Type, property.ContainingType)
                ? member.ValueOf(reference.Instance)
                : UnitValue.Plain);
    }

    public UnitValue Parameter(IParameterReferenceOperation reference) =>
        member.Declared.Of(reference.Parameter) ?? member.Locals[reference.Parameter];

    public UnitValue Local(ILocalReferenceOperation reference) =>
        reference.Local.IsConst ? UnitValue.Constant : member.Locals[reference.Local];

    public UnitValue ConditionalInstance(IConditionalAccessInstanceOperation instance) =>
        member.ValueOf(OperationTree.Ancestor<IConditionalAccessOperation>(instance)?.Operation);
}
