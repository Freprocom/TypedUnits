using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>The units of references to fields, properties, parameters and locals.</summary>
internal sealed class ReferenceRules(MemberState member)
{
    public UnitValue Field(IFieldReferenceOperation reference)
    {
        var field = reference.Field;
        member.KeepExactUse(
            member.Declared.Of(field), field.OriginalDefinition.Type, field.Type, "field '" + Qualified(field) + "'", reference);
        return ValueOf(reference);
    }

    private static string Qualified(ISymbol symbol) => symbol.ContainingType.Name + "." + symbol.Name;

    private UnitValue ValueOf(IFieldReferenceOperation reference) =>
        OperationTree.TupleElement(reference) is { } split && member.Locals.Element(split.Local, split.Path) is { } own
            ? own
            : reference.Field.CorrespondingTupleField is { } element && member.ValueOf(reference.Instance) is { Kind: UnitKind.Grouped } group
            ? group.Part(element.Name)
            : reference.Field.CorrespondingTupleField is not null && Numbers.CanHold(reference.Field.Type)
                && member.ValueOf(reference.Instance) is { Kind: UnitKind.Known or UnitKind.Failed } whole
            ? whole
            : OfField(reference);

    private UnitValue OfField(IFieldReferenceOperation reference)
    {
        var field = reference.Field;
        var declared = member.Declared.Of(field);

        // A constant declared Plain is a constant still.
        return field.HasConstantValue && (declared is null || declared.IsDeclaredPlain)
            ? UnitValue.Constant
            : declared ?? OfObject(reference.Instance, field.OriginalDefinition.Type, field.Type, field.ContainingType);
    }

    /// <summary>A member of a generic object that is what the object was made for has the object's unit.</summary>
    private UnitValue OfObject(IOperation? instance, ITypeSymbol originalType, ITypeSymbol type, INamedTypeSymbol containingType)
    {
        var definition = containingType.OriginalDefinition;
        var own = TypeParameters.Among(TypeParameters.Arguments(definition, containingType));
        if (instance is null || !TypeParameters.Mentions(originalType, type, own))
        {
            return UnitValue.Plain;
        }

        var held = member.ValueOf(instance);
        return TypeParameters.Build(originalType, type, TypeParameters.In(held, definition, containingType))
            ?? TypeParameters.Unsaid(held);
    }

    public UnitValue Property(IPropertyReferenceOperation reference)
    {
        var property = reference.Property;
        if (property.ContainingType.IsAnonymousType && member.ValueOf(reference.Instance) is { Kind: UnitKind.Grouped } group)
        {
            return group.Part(property.Name);
        }

        var declared = member.Declared.Of(property);
        member.KeepExactUse(
            declared, property.OriginalDefinition.Type, property.Type, "property '" + Qualified(property) + "'", reference);
        return declared ?? OfObject(reference.Instance, property.OriginalDefinition.Type, property.Type, property.ContainingType);
    }

    public UnitValue Parameter(IParameterReferenceOperation reference) =>
        member.Declared.Of(reference.Parameter) ?? member.Locals[reference.Parameter];

    public UnitValue Local(ILocalReferenceOperation reference) =>
        reference.Local.IsConst ? UnitValue.Constant : member.Locals[reference.Local];

    public UnitValue ConditionalInstance(IConditionalAccessInstanceOperation instance) =>
        member.ValueOf(OperationTree.Ancestor<IConditionalAccessOperation>(instance)?.Operation);
}
