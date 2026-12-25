using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>Walks of the operation tree that don't use recursion, so deeply nested code can't overflow the stack.</summary>
internal static class OperationTree
{
    /// <summary>
    /// All operations of the blocks, each after its children and in source order otherwise. A lambda has a second
    /// step, marked as entering, before its children. A <c>for</c> or <c>foreach</c> loop has one before its body,
    /// where its variable takes its unit.
    /// </summary>
    public static List<(IOperation Operation, bool Entering)> Steps(ImmutableArray<IOperation> blocks)
    {
        var steps = new List<(IOperation Operation, bool Entering)>();
        var pending = new Stack<(IOperation Operation, bool ChildrenDone, bool Entering)>();
        foreach (var block in blocks.Reverse())
        {
            pending.Push((block, false, false));
        }

        while (pending.Count > 0)
        {
            var (operation, childrenDone, entering) = pending.Pop();
            if (childrenDone || entering)
            {
                steps.Add((operation, entering));
                continue;
            }

            if (operation is IAnonymousFunctionOperation)
            {
                steps.Add((operation, true));
            }

            pending.Push((operation, true, false));
            var body = operation is IForEachLoopOperation or IForLoopOperation ? ((ILoopOperation)operation).Body : null;
            foreach (var child in operation.ChildOperations.Reverse())
            {
                pending.Push((child, false, false));
                if (child == body)
                {
                    pending.Push((operation, false, true));
                }
            }
        }

        return steps;
    }

    public static IEnumerable<IOperation> Descendants(IOperation root) =>
        Steps(ImmutableArray.Create(root)).Where(step => !step.Entering).Select(step => step.Operation);

    /// <summary>The nearest operation around this one that is a <typeparamref name="T"/> and passes the test.</summary>
    public static T? Ancestor<T>(IOperation operation, Func<T, bool>? test = null)
        where T : class, IOperation
    {
        var current = operation.Parent;
        while (current is not null)
        {
            if (current is T found && (test is null || test(found)))
            {
                return found;
            }

            current = current.Parent;
        }

        return null;
    }

    /// <summary>The local and the names, <c>Item1</c> and so on, of the elements that an operation reads or writes, as in <c>local.Item1.Item2</c>.</summary>
    public static (ILocalSymbol Local, IReadOnlyList<string> Path)? TupleElement(IOperation operation)
    {
        var path = new List<string>();
        while (operation is IFieldReferenceOperation { Field.CorrespondingTupleField: { } element, Instance: { } instance })
        {
            path.Add(element.Name);
            operation = instance;
        }

        path.Reverse();
        return path.Count > 0 && operation is ILocalReferenceOperation local ? (local.Local, path) : null;
    }

    /// <summary>The tuple local that is written, or the element of one, with the path to it.</summary>
    public static (ILocalSymbol Local, IReadOnlyList<string> Path)? TupleTarget(IOperation target) =>
        target is ILocalReferenceOperation { Type.IsTupleType: true } local ? (local.Local, [])
        : target.Type is { IsTupleType: true } ? TupleElement(target)
        : null;

    /// <summary>
    /// The container behind views of it, such as <c>AsSpan</c>, <c>Slice</c> and <c>Memory.Span</c>: what is written
    /// to a view is written to the container.
    /// </summary>
    public static IOperation Behind(IOperation operation)
    {
        while (true)
        {
            operation = WithoutConversions(operation);
            var viewed = operation switch
            {
                IInvocationOperation { TargetMethod: { Name: "AsSpan" or "AsMemory" or "Slice" } method } view when IsViewing(method.ContainingType) =>
                    view.Instance ?? view.Arguments.First(argument => argument.Parameter?.Ordinal == 0).Value,
                IPropertyReferenceOperation { Property.Name: "Span" } view when IsViewing(view.Property.ContainingType) => view.Instance,
                _ => null,
            };
            if (viewed is null)
            {
                return operation;
            }

            operation = viewed;
        }
    }

    private static bool IsViewing(INamedTypeSymbol type) => type.OriginalDefinition.ToDisplayString()
        is "System.MemoryExtensions" or "System.Span<T>" or "System.ReadOnlySpan<T>" or "System.Memory<T>"
        or "System.ReadOnlyMemory<T>" or "System.ArraySegment<T>";

    public static IOperation WithoutConversions(IOperation operation)
    {
        while (operation is IConversionOperation conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }
}
