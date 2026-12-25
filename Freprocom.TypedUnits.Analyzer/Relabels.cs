using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>
/// The comments <c>// Unit change: reason</c> of one compilation, and which of them explain a change of unit.
/// </summary>
internal sealed class Relabels
{
    private const string Words = "Unit change:";

    private static readonly Regex Comment = new(@"^//\s*" + Words + "(?<reason>.*)$");

    private readonly ConcurrentDictionary<Location, bool> _used = new();

    /// <summary>
    /// Whether a reason stands at the end of the line the call starts on, or alone on the line directly above. Such a
    /// comment is used up.
    /// </summary>
    public bool Explain(SyntaxNode call, CancellationToken cancellation)
    {
        var tree = call.SyntaxTree;
        var lines = tree.GetText(cancellation).Lines;
        var line = lines.GetLinePosition(call.SpanStart).Line;
        var above = line > 0 ? line - 1 : line;
        var explained = false;
        foreach (var reason in Reasons(tree.GetRoot(cancellation).DescendantTrivia(
            Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(lines[above].Start, lines[line].End))))
        {
            var at = lines.GetLinePosition(reason.SpanStart);
            var alone = string.IsNullOrWhiteSpace(lines[at.Line].ToString().Substring(0, at.Character));
            if (at.Line == line || (at.Line == above && alone))
            {
                _used[reason.GetLocation()] = true;
                explained = true;
            }
        }

        return explained;
    }

    /// <summary>Reports the comments that no change of unit has used.</summary>
    public void ReportUnused(CompilationAnalysisContext context)
    {
        foreach (var tree in context.Compilation.SyntaxTrees)
        {
            // A tree without these words has no such comment, and walking all its trivia would make all its nodes.
            if (tree.GetText(context.CancellationToken).ToString().IndexOf(Words, StringComparison.Ordinal) < 0)
            {
                continue;
            }

            foreach (var reason in Reasons(tree.GetRoot(context.CancellationToken).DescendantTrivia()))
            {
                var location = reason.GetLocation();
                if (!_used.ContainsKey(location))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Diagnostics.UnusedReason, location));
                }
            }
        }
    }

    /// <summary>The comments that give a reason. One without a letter gives none.</summary>
    private static IEnumerable<SyntaxTrivia> Reasons(IEnumerable<SyntaxTrivia> trivia) =>
        trivia.Where(comment => comment.IsKind(SyntaxKind.SingleLineCommentTrivia)
            && Comment.Match(comment.ToString()) is { Success: true } match
            && match.Groups["reason"].Value.Any(char.IsLetter));
}
