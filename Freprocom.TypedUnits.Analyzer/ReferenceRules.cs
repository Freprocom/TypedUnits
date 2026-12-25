using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>The units of references to fields, properties, parameters and locals.</summary>
internal sealed class ReferenceRules(MemberState member)
{
    public UnitValue Field(IFieldReferenceOperation reference)
    {
        var field = reference.Field;
        if (member.Declared.Of(field) is { } declared)
        {
            member.KeepExactUse(declared, field.OriginalDefinition.Type, field.Type, "field '" + Qualified(field) + "'", reference);
        }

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

        // A constant that the user names is what it declares, as any field is. A member of an enum or a constant of the
        // base library fits everything, as a literal does.
        return declared
            ?? (!field.HasConstantValue ? OfObject(reference.Instance, field.OriginalDefinition.Type, field.Type, field.ContainingType)
                : field.ContainingType.TypeKind == TypeKind.Enum || DeclarationBases.IsOfBaseLibrary(field) ? UnitValue.Constant
                : UnitValue.Plain);
    }

    /// <summary>A member of a generic object that is what the object was made for has the object's unit.</summary>
    private UnitValue OfObject(IOperation? instance, ITypeSymbol originalType, ITypeSymbol type, INamedTypeSymbol containingType)
    {
        var definition = containingType.OriginalDefinition;
        if (instance is null || TypeParameters.Arguments(definition, containingType) is not { Count: > 0 } arguments
            || !TypeParameters.Mentions(originalType, type, TypeParameters.Among(arguments)))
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
        if (declared is not null)
        {
            member.KeepExactUse(
                declared, property.OriginalDefinition.Type, property.Type, "property '" + Qualified(property) + "'", reference);
        }

        if (member.Declared.ReadsOpen(property) && !IsWritten(reference))
        {
            return UnitValue.Open.Through(property.Type);
        }

        return (IsWritten(reference) ? member.Declared.Written(property) : declared)
            ?? OfObject(reference.Instance, property.OriginalDefinition.Type, property.Type, property.ContainingType);
    }

    /// <summary>Whether a value is written to what is referred to, which its declaration is held against.</summary>
    private static bool IsWritten(IOperation reference)
    {
        var target = reference;
        while (target.Parent is ITupleOperation tuple)
        {
            target = tuple;
        }

        return target.Parent is IAssignmentOperation assignment && assignment.Target == target;
    }

    public UnitValue Parameter(IParameterReferenceOperation reference) =>
        member.Declared.Written(reference.Parameter) ?? member.Locals[reference.Parameter];

    public UnitValue Local(ILocalReferenceOperation reference) => member.Locals[reference.Local];

    public UnitValue ConditionalInstance(IConditionalAccessInstanceOperation instance) =>
        member.ValueOf(OperationTree.Ancestor<IConditionalAccessOperation>(instance)?.Operation);
}
