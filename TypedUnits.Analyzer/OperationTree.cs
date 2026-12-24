using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace TypedUnits.Analyzer;

/// <summary>Walks of the operation tree that don't use recursion, so deeply nested code can't overflow the stack.</summary>
internal static class OperationTree
{
    /// <summary>All operations of the blocks, each after its children and in source order otherwise.</summary>
    public static List<IOperation> PostOrder(ImmutableArray<IOperation> blocks)
    {
        var ordered = new List<IOperation>();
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
                ordered.Add(operation);
                continue;
            }

            pending.Push((operation, true));
            foreach (var child in operation.ChildOperations.Reverse())
            {
                pending.Push((child, false));
            }
        }

        return ordered;
    }

    public static IEnumerable<IOperation> Descendants(IOperation root) => PostOrder(ImmutableArray.Create(root));

    public static T? Ancestor<T>(IOperation operation)
        where T : class, IOperation
    {
        var current = operation.Parent;
        while (current is not null and not T)
        {
            current = current.Parent;
        }

        return (T?)current;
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
