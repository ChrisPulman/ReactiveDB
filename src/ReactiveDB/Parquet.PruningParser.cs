// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Exclusion = System.Func<System.Collections.Generic.Dictionary<int, object>, bool>;

namespace ReactiveDB;

/// <summary>Binds bounded integer predicates to conservative footer tests.</summary>
public static partial class Parquet
{
    /// <summary>Parses the complete filter before allowing any group to be skipped.</summary>
    /// <param name="metadata">Footer metadata.</param>
    /// <param name="schema">Flat file schema.</param>
    /// <param name="tokens">All non-whitespace tokens, including unsupported syntax.</param>
    /// <param name="blooms">Optional per-column Bloom probes.</param>
    private sealed class PruningParser(Dictionary<int, object> metadata, List<object> schema, List<string> tokens, Dictionary<int, BloomColumn>? blooms)
    {
        /// <summary>Limits recursion and the number of exclusions per group.</summary>
        private const int MaximumTokens = 128;

        /// <summary>Recognized integer comparison operators.</summary>
        private static readonly string[] Operators = ["=", "<>", "!=", "<", "<=", ">", ">="];

        /// <summary>Retain unknown tokens so partial parses cannot prune a group.</summary>
        private static readonly Regex Token = new(
            @"[A-Za-z_][A-Za-z_0-9]*|-?[0-9]+|<>|!=|<=|>=|\S",
            RegexOptions.NonBacktracking,
            TimeSpan.FromSeconds(1));

        /// <summary>Next unread token.</summary>
        private int _position;

        /// <summary>Whether a required operand, operator or column was unsupported.</summary>
        private bool _failed;

        /// <summary>Builds a group test for the whole expression.</summary>
        /// <param name="footer">Footer metadata.</param>
        /// <param name="fields">Flat schema.</param>
        /// <param name="expression">Complete filter.</param>
        /// <param name="probes">Optional per-column Bloom probes.</param>
        /// <returns>An exclusion test or null for a full scan.</returns>
        internal static Exclusion? Bind(Dictionary<int, object> footer, List<object> fields, string expression, Dictionary<int, BloomColumn>? probes)
        {
            var matches = new List<string>();
            foreach (var token in Token.EnumerateMatches(expression))
            {
                if (matches.Count == MaximumTokens)
                {
                    return null;
                }

                matches.Add(expression.Substring(token.Index, token.Length));
            }

            var parser = new PruningParser(footer, fields, matches, probes);
            var result = parser.Any(false);
            return parser._failed || parser._position != matches.Count ? null : result;
        }

        /// <summary>Combines proofs of exclusion, reversing the connective under negation.</summary>
        /// <param name="left">First proof.</param>
        /// <param name="right">Second proof.</param>
        /// <param name="either">Whether either proof suffices.</param>
        /// <returns>Combined exclusion.</returns>
        private static Exclusion? Combine(Exclusion? left, Exclusion? right, bool either)
        {
            if (left is null || right is null)
            {
                return null;
            }

            return either ? group => left(group) || right(group) : group => left(group) && right(group);
        }

        /// <summary>Consumes a matching keyword or symbol.</summary>
        /// <param name="text">Expected token.</param>
        /// <returns>Whether it was found.</returns>
        private bool Take(string text)
        {
            if (_position >= tokens.Count || !tokens[_position].Equals(text, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _position++;
            return true;
        }

        /// <summary>Reads an operand or returns an invalid empty token at end.</summary>
        /// <returns>Token spelling.</returns>
        private string Next()
        {
            var index = _position;
            _position++;
            return index < tokens.Count ? tokens[index] : string.Empty;
        }

        /// <summary>Reads a disjunction.</summary>
        /// <param name="inverse">Whether to push down a negation.</param>
        /// <returns>Exclusion proof.</returns>
        private Exclusion? Any(bool inverse)
        {
            var result = All(inverse);
            while (Take("OR"))
            {
                result = Combine(result, All(inverse), inverse);
            }

            return result;
        }

        /// <summary>Reads a conjunction.</summary>
        /// <param name="inverse">Whether to push down a negation.</param>
        /// <returns>Exclusion proof.</returns>
        private Exclusion? All(bool inverse)
        {
            var result = Factor(inverse);
            while (Take("AND"))
            {
                result = Combine(result, Factor(inverse), !inverse);
            }

            return result;
        }

        /// <summary>Pushes negation down to comparisons, never complementing a group decision.</summary>
        /// <param name="inverse">Inherited negation.</param>
        /// <returns>Exclusion proof.</returns>
        private Exclusion? Factor(bool inverse)
        {
            while (Take("NOT"))
            {
                inverse = !inverse;
            }

            if (Take("("))
            {
                var nested = Any(inverse);
                _failed |= !Take(")");
                return nested;
            }

            var name = Next();
            var postfix = Take("NOT");
            if (Take("IN"))
            {
                return Membership(name, inverse ^ postfix);
            }

            if (Take("BETWEEN"))
            {
                var low = Next();
                _failed |= !Take("AND");
                var high = Next();
                var negate = inverse ^ postfix;
                return Combine(Compare(name, ">=", low, negate), Compare(name, "<=", high, negate), !negate);
            }

            _failed |= postfix;
            var operation = Next();
            var right = Next();
            return long.TryParse(name, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
                ? Compare(right, ReversePruning(operation), name, inverse)
                : Compare(name, operation, right, inverse);
        }

        /// <summary>Expands membership into nullable equality tests.</summary>
        /// <param name="name">Column name.</param>
        /// <param name="inverse">Whether to test nonmembership.</param>
        /// <returns>Exclusion proof.</returns>
        private Exclusion? Membership(string name, bool inverse)
        {
            _failed |= !Take("(");
            var result = Compare(name, "=", Next(), inverse);
            while (Take(","))
            {
                result = Combine(result, Compare(name, "=", Next(), inverse), inverse);
            }

            _failed |= !Take(")");
            return result;
        }

        /// <summary>Binds one supported column and literal comparison.</summary>
        /// <param name="name">Column name.</param>
        /// <param name="operation">Comparison token.</param>
        /// <param name="literal">Integer or null literal.</param>
        /// <param name="inverse">Whether to complement the comparison.</param>
        /// <returns>Per-group exclusion proof.</returns>
        private Exclusion? Compare(string name, string operation, string literal, bool inverse)
        {
            var column = PruningColumn(schema, name);
            if (column < 0)
            {
                return null;
            }

            _failed |= Array.IndexOf(Operators, operation) < 0;
            if (literal.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                return static _ => true;
            }

            _failed |= !long.TryParse(literal, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value);
            var physical = ReadNumber(ReadStruct(schema[column + 1]), 1);
            var comparison = inverse ? NegatePruning(operation) : operation;
            var path = System.Text.Encoding.UTF8.GetBytes(ReadText(ReadStruct(schema[column + 1]), ReadValue4));
            var ordered = PruningOrder(metadata, column, schema.Count - 1);
            var candidate = comparison == "=" ? PlanBloom(blooms, column, physical, path, value) : null;
            return group => candidate?.Absent == true || (ordered && PruningExcludes(group, column, physical, path, value, comparison));
        }
    }
}
