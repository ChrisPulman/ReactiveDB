// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;

namespace ReactiveDB;

/// <summary>Replaces conservative scalar arithmetic ranges inside SQL predicates.</summary>
internal static class SqlPredicateArithmetic
{
    /// <summary>Predicate delimiters and literal casts validated by the comparison parser.</summary>
    private static readonly FrozenSet<string> Keywords = new[] { "AND", "OR", "NOT", "IS", "IN", "BETWEEN", "NULL", "TRUE", "FALSE", "CAST" }
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rewrites arithmetic operands without evaluating literal or row values.</summary>
    /// <param name="text">Original predicate.</param>
    /// <param name="bind">Returns a synthetic identifier for supported arithmetic.</param>
    /// <returns>The rewritten predicate, or null when no safe lowering is available.</returns>
    internal static string? Rewrite(string text, Func<string, string?> bind)
    {
        var tokens = new List<(string Value, int Start, int End)>();
        var position = 0;
        while (position < text.Length)
        {
            if (char.IsWhiteSpace(text[position]))
            {
                position++;
                continue;
            }

            var token = SqlScalarToken.Read(text.AsSpan(position));
            tokens.Add((token, position, position + token.Length));
            position += token.Length;
        }

        if (!Balanced(tokens) || HasFunction(tokens))
        {
            return null;
        }

        var output = new StringBuilder();
        var copied = 0;
        var changed = false;
        for (var index = 0; index < tokens.Count; index++)
        {
            var end = index;
            var arithmetic = false;
            if (!Operand(tokens, ref end, ref arithmetic, 0) || !arithmetic)
            {
                continue;
            }

            var start = tokens[index].Start;
            var finish = tokens[end - 1].End;
            var name = bind(text[start..finish]);
            if (name is null)
            {
                return null;
            }

            _ = output.Append(text.AsSpan(copied, start - copied)).Append(name);
            copied = finish;
            index = end - 1;
            changed = true;
        }

        return changed ? output.Append(text.AsSpan(copied)).ToString() : null;
    }

    /// <summary>Checks structural predicate parentheses without inspecting quoted token contents.</summary>
    /// <param name="tokens">Lexical tokens.</param>
    /// <returns>Whether parentheses are balanced.</returns>
    private static bool Balanced(List<(string Value, int Start, int End)> tokens)
    {
        var depth = 0;
        foreach (var token in tokens)
        {
            if (token.Value == "(")
            {
                depth++;
            }
            else if (token.Value == ")")
            {
                depth--;
                if (depth < 0)
                {
                    return false;
                }
            }
        }

        return depth == 0;
    }

    /// <summary>Rejects function calls while permitting predicate membership parentheses.</summary>
    /// <param name="tokens">Lexical tokens.</param>
    /// <returns>Whether an arbitrary function call occurs.</returns>
    private static bool HasFunction(List<(string Value, int Start, int End)> tokens)
    {
        for (var index = 1; index < tokens.Count; index++)
        {
            var previous = tokens[index - 1].Value;
            if (tokens[index].Value == "(" && Atom(previous) && !Keywords.Contains(previous))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads a bounded arithmetic operand and following binary operations.</summary>
    /// <param name="tokens">Lexical tokens.</param>
    /// <param name="index">Token cursor.</param>
    /// <param name="arithmetic">Whether an arithmetic operator occurred.</param>
    /// <param name="depth">Current expression depth.</param>
    /// <returns>Whether a complete arithmetic operand was read.</returns>
    private static bool Operand(List<(string Value, int Start, int End)> tokens, ref int index, ref bool arithmetic, int depth)
    {
        if (!Primary(tokens, ref index, ref arithmetic, depth))
        {
            return false;
        }

        while (index < tokens.Count && tokens[index].Value is "+" or "-" or "*" or "/" or "//" or "%")
        {
            arithmetic = true;
            index++;
            if (!Primary(tokens, ref index, ref arithmetic, depth + 1))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads one literal, identifier, sign or parenthesized arithmetic expression.</summary>
    /// <param name="tokens">Lexical tokens.</param>
    /// <param name="index">Token cursor.</param>
    /// <param name="arithmetic">Whether an arithmetic operator occurred.</param>
    /// <param name="depth">Current expression depth.</param>
    /// <returns>Whether the primary is supported.</returns>
    private static bool Primary(List<(string Value, int Start, int End)> tokens, ref int index, ref bool arithmetic, int depth)
    {
        const int maximumDepth = 64;
        if (index >= tokens.Count || depth >= maximumDepth)
        {
            return false;
        }

        var token = tokens[index].Value;
        index++;
        if (token is "+" or "-")
        {
            return Primary(tokens, ref index, ref arithmetic, depth + 1);
        }

        if (token != "(")
        {
            return Atom(token) && !Keywords.Contains(token);
        }

        if (!Operand(tokens, ref index, ref arithmetic, depth + 1) || index >= tokens.Count || tokens[index].Value != ")")
        {
            return false;
        }

        index++;
        return true;
    }

    /// <summary>Recognizes scalar atom prefixes while preserving quoted literal tokens.</summary>
    /// <param name="token">Token text.</param>
    /// <returns>Whether the token may be a scalar atom.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Atom(string token) => char.IsLetterOrDigit(token[0]) || token[0] is '_' or '\'' or '"';
}
