// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parses Boolean predicates using nullable integer lanes.</summary>
internal sealed partial class SqlVectorizedPredicate
{
    /// <summary>Extends predicate parsing with Boolean leaves.</summary>
    private sealed partial class Parser
    {
        /// <summary>Reads a Boolean literal as a numeric lane value.</summary>
        /// <param name="text">SQL token.</param>
        /// <param name="value">Zero or one when recognized.</param>
        /// <returns>Whether the token is a Boolean literal.</returns>
        private static bool BooleanLiteral(string text, out long value)
        {
            value = text.Equals("TRUE", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            return value == 1 || text.Equals("FALSE", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Binds a bare Boolean column at a predicate boundary.</summary>
        /// <param name="name">Candidate column name.</param>
        /// <param name="negated">Whether NOT was applied.</param>
        /// <returns>Boolean leaf or null for another predicate.</returns>
        private SqlVectorizedPredicate? BooleanBare(string name, bool negated)
        {
            if (_position < _tokens.Count && !_tokens[_position].Equals("AND", StringComparison.OrdinalIgnoreCase)
                && !_tokens[_position].Equals("OR", StringComparison.OrdinalIgnoreCase) && _tokens[_position] != ")")
            {
                return null;
            }

            var slot = resolve(name);
            return slot >= 0 && boolean(slot) ? new(slot, VectorComparison.Equal, negated ? 0L : 1L) : null;
        }

        /// <summary>Binds a Boolean literal comparison when the source slot is Boolean.</summary>
        /// <param name="slot">Resolved slot.</param>
        /// <param name="comparison">Comparison operation.</param>
        /// <param name="literal">SQL literal text.</param>
        /// <returns>Boolean comparison or null for a different column domain.</returns>
        private SqlVectorizedPredicate? BooleanLeaf(int slot, VectorComparison comparison, string literal)
        {
            if (slot < 0 || !boolean(slot))
            {
                return null;
            }

            if (literal.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                // An ordinary comparison with NULL is unknown even after negation.
                var unknown = new SqlVectorMembership(false);
                unknown.AddNull();
                return new(slot, unknown);
            }

            _failed |= !BooleanLiteral(literal, out var value);
            return new(slot, comparison, value);
        }

        /// <summary>Binds a two-valued IS TRUE or IS FALSE test, including its complement.</summary>
        /// <param name="slot">Candidate Boolean column.</param>
        /// <param name="inverse">Whether to complement the identity test.</param>
        /// <returns>Identity predicate or null for another IS expression.</returns>
        private SqlVectorizedPredicate? TruthIdentity(int slot, bool inverse)
        {
            if (slot < 0 || !boolean(slot) || _position >= _tokens.Count || !BooleanLiteral(_tokens[_position], out var value))
            {
                return null;
            }

            _position++;
            var comparison = new SqlVectorizedPredicate(slot, inverse ? VectorComparison.NotEqual : VectorComparison.Equal, value);
            return inverse ? Combine(comparison, new(slot, false), true) : comparison;
        }
    }
}
