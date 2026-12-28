// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Finds window operands within scalar projections.</summary>
internal static class SqlWindowExpressions
{
    /// <summary>Opening calls and complete string literals, including escaped quotes.</summary>
    private static readonly Regex Opening = new(
        @"'(?:[^']|'')*'|\b\w+\s*\(",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Optional aggregate filter immediately following the argument list.</summary>
    private static readonly Regex Filter = new(
        @"\A\s*FILTER\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Window definition or reference following a function call.</summary>
    private static readonly Regex Over = new(
        @"\A\s*OVER(?:\s*\(|\s+\w+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Finds non-overlapping window calls in projection order.</summary>
    /// <param name="text">Scalar projection.</param>
    /// <returns>Operand positions and lengths.</returns>
    internal static List<(int Start, int Length)> Find(string text)
    {
        var operands = new List<(int Start, int Length)>();
        _ = Scan(text, operands);
        return operands;
    }

    /// <summary>Checks for a window without materializing its operands.</summary>
    /// <param name="text">Scalar projection.</param>
    /// <returns>Whether any window call was found.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(string text) => Scan(text, null);

    /// <summary>Finds group reductions outside window calls or inside their arguments and specifications.</summary>
    /// <param name="expression">Projection expression.</param>
    /// <returns>Whether grouping precedes window evaluation.</returns>
    internal static bool HasReduction(string expression)
    {
        if (!SqlGrammar.HasReduction(expression))
        {
            return false;
        }

        var windows = Find(expression);
        for (var index = windows.Count - 1; index >= 0; index--)
        {
            var window = windows[index];
            var call = SqlGrammar.WindowCall.Match(expression.Substring(window.Start, window.Length));
            if (SqlGrammar.HasReduction(call.Groups["spec"].Value))
            {
                return true;
            }

            var arguments = call.Groups["args"].Value;
            expression = string.Concat(expression.AsSpan(0, window.Start), arguments, expression.AsSpan(window.Start + window.Length));
        }

        return SqlGrammar.HasReduction(expression);
    }

    /// <summary>Recognizes a window suffix after balanced arguments, skipping quoted text.</summary>
    /// <param name="text">Scalar projection.</param>
    /// <param name="operands">Destination, or null to stop at the first call.</param>
    /// <returns>Whether any window call was found.</returns>
    private static bool Scan(string text, List<(int Start, int Length)>? operands)
    {
        if (!text.Contains("OVER", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var consumed = 0;
        foreach (var match in Opening.EnumerateMatches(text))
        {
            if (match.Index < consumed || text[match.Index] == '\'')
            {
                continue;
            }

            var end = End(text, match.Index + match.Length);
            if (end == 0)
            {
                continue;
            }

            if (operands is null)
            {
                return true;
            }

            operands.Add((match.Index, end - match.Index));
            consumed = end;
        }

        return consumed != 0;
    }

    /// <summary>Locates the exclusive end of a window call.</summary>
    /// <param name="text">Projection text.</param>
    /// <param name="start">First argument position.</param>
    /// <returns>Exclusive end, or zero for an ordinary function.</returns>
    private static int End(string text, int start)
    {
        var offset = SqlNesting.Close(text, start) + 1;
        var filter = Filter.EnumerateMatches(text.AsSpan(offset));
        if (filter.MoveNext())
        {
            offset = SqlNesting.Close(text, offset + filter.Current.Length) + 1;
        }

        var over = Over.EnumerateMatches(text.AsSpan(offset));
        if (!over.MoveNext())
        {
            return 0;
        }

        offset += over.Current.Length;
        return text[offset - 1] == '(' ? SqlNesting.Close(text, offset) + 1 : offset;
    }
}
