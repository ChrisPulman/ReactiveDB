// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Binds constant pattern filters to text columns.</summary>
internal sealed partial class SqlVectorizedPredicate
{
    /// <summary>Parses pattern operands.</summary>
    private sealed partial class Parser
    {
        /// <summary>Validates the escape scalar and rejects a dangling escape before binding.</summary>
        /// <param name="pattern">Decoded pattern.</param>
        /// <param name="escape">Decoded escape marker.</param>
        /// <returns>Whether scalar matching can safely bind the pattern.</returns>
        private static bool ValidPatternEscape(string pattern, string escape)
        {
            if (escape.Length == 0)
            {
                return true;
            }

            if (!Rune.TryGetRuneAt(escape, 0, out var marker) || marker.Utf16SequenceLength != escape.Length)
            {
                return false;
            }

            var escaped = false;
            foreach (var rune in pattern.EnumerateRunes())
            {
                escaped = !escaped && rune == marker;
            }

            return !escaped;
        }

        /// <summary>Reads a supported constant text pattern predicate.</summary>
        /// <param name="first">Column identifier.</param>
        /// <param name="negated">Whether to complement the match.</param>
        /// <returns>A bound leaf, a failed placeholder, or null when no pattern operator occurs.</returns>
        private SqlVectorizedPredicate? Pattern(string first, bool negated)
        {
            var insensitive = Take("ILIKE");
            var like = insensitive || Take("LIKE");
            if (like)
            {
                return BindPattern(first, negated, insensitive, false, false);
            }

            if (Take("GLOB") || Take("~~~"))
            {
                return BindPattern(first, negated, false, true, false);
            }

            if (!Take("SIMILAR"))
            {
                return null;
            }

            // A regex may hit a runtime bound on a lane skipped by SQL short-circuiting.
            _failed |= !Take("TO") || _tokens.Exists(static item => item.Equals("AND", StringComparison.OrdinalIgnoreCase) || item.Equals("OR", StringComparison.OrdinalIgnoreCase));
            return BindPattern(first, negated, false, false, true);
        }

        /// <summary>Resolves a text column and its constant matcher.</summary>
        /// <param name="first">Column identifier.</param>
        /// <param name="negated">Complement the match.</param>
        /// <param name="insensitive">Fold case.</param>
        /// <param name="glob">Shell syntax.</param>
        /// <param name="similar">Regular expression syntax.</param>
        /// <returns>Bound predicate or failed placeholder.</returns>
        private SqlVectorizedPredicate BindPattern(string first, bool negated, bool insensitive, bool glob, bool similar)
        {
            var like = !glob && !similar;
            var slot = resolve(first);
            _failed |= slot < 0 || textColumn?.Invoke(slot) != true;
            var pattern = PatternLiteral();
            var escape = string.Empty;
            if (like && Take("ESCAPE"))
            {
                escape = PatternLiteral();
            }

            SqlNamePattern? expression = null;
            try
            {
                if (similar)
                {
                    expression = new(pattern, true, false);
                }
                else if (like)
                {
                    _failed |= !ValidPatternEscape(pattern, escape);
                }
            }
            catch (FormatException)
            {
                _failed = true;
            }

            return _failed ? new(slot, false) : new(slot, new SqlPatternSelection(pattern, escape, insensitive, glob, expression, negated));
        }

        /// <summary>Consumes a quoted pattern or marks the predicate unsupported.</summary>
        /// <returns>Decoded string, or an empty failed placeholder.</returns>
        private string PatternLiteral()
        {
            const int minimumQuotedLength = 2;
            var literal = Next();
            if (literal.Length >= minimumQuotedLength && literal[0] == '\'' && literal[^1] == '\'')
            {
                return SqlStringLiteral.Read(literal);
            }

            _failed = true;
            return string.Empty;
        }
    }
}
