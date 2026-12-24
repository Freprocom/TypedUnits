using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>Arguments, calls and object creations.</summary>
internal sealed class CallRules(MemberState member)
{
    /// <summary>An <c>Add</c> with this many arguments adds an element; a dictionary's takes a key too.</summary>
    private const int ArgumentsOfAnElement = 1;

    /// <summary>Holds one argument against its parameter. An out or ref argument of a local gives the local its unit.</summary>
    public UnitValue Argument(IArgumentOperation argument)
    {
        var value = member.ValueOf(argument.Value);
        if (argument.Parameter is not { } parameter)
        {
            return value;
        }

        var declared = member.Declared.Of(parameter);
        if (parameter.GetAttributes().Any(attribute => member.Symbols.IsSame(attribute.AttributeClass)))
        {
            return value;
        }

        var (unit, name) = (declared, "parameter '" + parameter.Name + "'");
        if (unit is null && Receiver(argument) is { } receiver
            && ReferenceRules.IsOfTypeParameter(parameter.OriginalDefinition.Type, parameter.ContainingType, receiver))
        {
            (unit, name) = (member.ValueOf(receiver), Operand.Quoted(receiver));
        }

        if (parameter.RefKind is RefKind.Out or RefKind.Ref)
        {
            WriteBack(argument, Target(argument, unit ?? UnitValue.Plain, name, declared));
        }
        else if (unit is not null)
        {
            foreach (var passed in Passed(argument))
            {
                member.Checks.Require(member.OperandOf(passed), Target(argument, unit, name, declared), passed);
            }
        }

        return value;
    }

    public UnitValue Invocation(IInvocationOperation invocation)
    {
        var method = invocation.TargetMethod;
        if (SymbolEqualityComparer.Default.Equals(method.ContainingType, member.Symbols.Extensions) && method.Name == "As")
        {
            return Given(invocation);
        }

        if (method.Parameters.Any(IsSameParameter))
        {
            return SameUnit(invocation);
        }

        if (NumberRules.Apply(invocation, member) is { } number)
        {
            return number;
        }

        if (member.Declared.OfReturn(method) is { } declared)
        {
            return declared;
        }

        return ReferenceRules.IsOfTypeParameter(method.OriginalDefinition.ReturnType, method.ContainingType, invocation.Instance)
            ? member.ValueOf(invocation.Instance)
            : UnitValue.Plain;
    }

    /// <summary>
    /// The elements of a collection initializer must fit each other. Without elements or arguments
    /// the new object holds no number yet, like a new array.
    /// </summary>
    public UnitValue Creation(IObjectCreationOperation creation)
    {
        var elements = creation.Initializer?.Initializers
            .OfType<IInvocationOperation>()
            .Where(add => add.Arguments.Length == ArgumentsOfAnElement)
            .Select(add => member.OperandOf(add.Arguments[0].Value))
            .ToArray();
        if (elements is { Length: > 0 })
        {
            return member.Checks.Unify(elements);
        }

        return creation.Arguments.IsEmpty ? UnitValue.Constant : UnitValue.Plain;
    }

    /// <summary>The values an argument passes: a <c>params</c> array written as separate values passes each of them.</summary>
    public static IEnumerable<IOperation> Passed(IArgumentOperation argument) => argument switch
    {
        { ArgumentKind: ArgumentKind.ParamArray, Value: IArrayCreationOperation { Initializer: { } initializer } } => initializer.ElementValues,
        { ArgumentKind: ArgumentKind.ParamCollection, Value: ICollectionExpressionOperation collection } => collection.Elements,
        _ => [argument.Value],
    };

    private static IOperation? Receiver(IArgumentOperation argument) => argument.Parent switch
    {
        IInvocationOperation invocation => invocation.Instance,
        IPropertyReferenceOperation property => property.Instance,
        _ => null,
    };

    private static Operand Target(IArgumentOperation argument, UnitValue unit, string name, UnitValue? declared) =>
        declared is null ? new Operand(unit, argument, name) : Operand.Declared(unit, argument, name);

    private void WriteBack(IArgumentOperation argument, Operand parameter)
    {
        var target = argument.Value is IDeclarationExpressionOperation declaration ? declaration.Expression : argument.Value;
        if (target is ILocalReferenceOperation reference)
        {
            member.Locals.Offer(reference.Local, parameter.Value);
        }

        var held = member.OperandOf(argument.Value);

        // A ref parameter is read as well as written, so a unit on either side asks the other for it.
        if (held.Value.IsKnown)
        {
            member.Checks.Require(parameter, held, argument.Value);
        }
        else if (argument.Parameter?.RefKind == RefKind.Ref)
        {
            member.Checks.Require(held, parameter, argument.Value);
        }
    }

    private UnitValue Given(IInvocationOperation invocation)
    {
        var unit = invocation.TargetMethod.TypeArguments[0];
        var description = "As<" + unit.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ">()";
        var given = UnitValue.Known(member.Symbols.Expand(unit), Origin.InSource(description, invocation.Syntax.GetLocation()));
        var receiver = member.OperandOf(invocation.Arguments[0].Value);
        if (receiver.Value.Kind == UnitKind.Pending)
        {
            return UnitValue.Pending;
        }

        if (receiver.Value.IsKnown && !receiver.Value.Unit.SameAs(given.Unit))
        {
            member.Checks.Different(receiver, new Operand(given, invocation), receiver.Operation);
            return UnitValue.Failed;
        }

        return given;
    }

    private bool IsSameParameter(IParameterSymbol parameter) =>
        parameter.GetAttributes().Any(attribute => member.Symbols.IsSame(attribute.AttributeClass));

    private UnitValue SameUnit(IInvocationOperation invocation)
    {
        var shared = member.Checks.Unify(invocation.Arguments
            .Where(argument => argument.Parameter is { } parameter && IsSameParameter(parameter))
            .OrderBy(argument => argument.Syntax.SpanStart)
            .SelectMany(Passed)
            .Select(passed => member.OperandOf(passed))
            .ToArray());
        var method = invocation.TargetMethod;
        if (method.GetReturnTypeAttributes().Any(attribute => member.Symbols.IsSame(attribute.AttributeClass)))
        {
            return shared;
        }

        return member.Declared.OfReturn(method) ?? UnitValue.Plain;
    }
}
