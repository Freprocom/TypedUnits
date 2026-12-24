using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>Walks of the operation tree that don't use recursion, so deeply nested code can't overflow the stack.</summary>
internal static class OperationTree
{
    /// <summary>
    /// All operations of the blocks, each after its children and in source order otherwise. A lambda has a second
    /// step, marked as entering, before its children.
    /// </summary>
    public static List<(IOperation Operation, bool Entering)> Steps(ImmutableArray<IOperation> blocks)
    {
        var steps = new List<(IOperation Operation, bool Entering)>();
        var pending = new Stack<(IOperation Operation, bool ChildrenDone)>();
        foreach (var block in blocks.Reverse())
        {
            pending.Push((block, false));
        }

        while (pending.Count > 0)
        {
            var (operation, childrenDone) = pending.Pop();
            if (childrenDone)
            {
                steps.Add((operation, false));
                continue;
            }

            if (operation is IAnonymousFunctionOperation)
            {
                steps.Add((operation, true));
            }

            pending.Push((operation, true));
            foreach (var child in operation.ChildOperations.Reverse())
            {
                pending.Push((child, false));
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

    public static IOperation WithoutConversions(IOperation operation)
    {
        while (operation is IConversionOperation conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }
}
