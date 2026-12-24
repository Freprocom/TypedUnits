using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>The units of references to fields, properties, parameters and locals.</summary>
internal sealed class ReferenceRules(MemberState member)
{
    /// <summary>With this many numeric type arguments it is clear which numbers the type was made for.</summary>
    private const int UnambiguousNumericArguments = 1;

    public UnitValue Field(IFieldReferenceOperation reference) =>
        member.Declared.Of(reference.Field)
        ?? (reference.Field.HasConstantValue ? UnitValue.Constant : UnitValue.Plain);

    public UnitValue Property(IPropertyReferenceOperation reference) =>
        member.Declared.Of(reference.Property)
        ?? (IsOfTypeParameter(reference.Property.OriginalDefinition.Type, reference.Property.ContainingType, reference.Instance)
            ? member.ValueOf(reference.Instance)
            : UnitValue.Plain);

    public UnitValue Parameter(IParameterReferenceOperation reference) =>
        member.Declared.Of(reference.Parameter) ?? UnitValue.Plain;

    public UnitValue Local(ILocalReferenceOperation reference) =>
        reference.Local.IsConst ? UnitValue.Constant : member.Locals[reference.Local];

    public UnitValue ConditionalInstance(IConditionalAccessInstanceOperation instance) =>
        member.ValueOf(OperationTree.Ancestor<IConditionalAccessOperation>(instance)?.Operation);

    /// <summary>
    /// Whether a member of a generic type carries what the type was made for, as in the element of a
    /// <c>List&lt;double&gt;</c>. Then its unit is the receiver's.
    /// </summary>
    public static bool IsOfTypeParameter(ITypeSymbol originalType, INamedTypeSymbol containingType, IOperation? instance) =>
        instance is not null
        && originalType is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Type } parameter
        && SymbolEqualityComparer.Default.Equals(parameter.ContainingType, containingType.OriginalDefinition)
        && containingType.TypeArguments.Count(IsNumeric) == UnambiguousNumericArguments;

    public static bool IsNumeric(ITypeSymbol type) =>
        type.SpecialType is >= SpecialType.System_SByte and <= SpecialType.System_Double;
}
