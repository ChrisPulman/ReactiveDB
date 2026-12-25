// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds constant membership predicates to the source column domain.</summary>
internal sealed partial class SqlVectorizedPredicate
{
    /// <summary>Reads bounded predicate tokens without evaluating arbitrary expressions.</summary>
    private sealed partial class Parser
    {
        /// <summary>Reads a nonempty constant list after the IN keyword.</summary>
        /// <param name="slot">Source column slot.</param>
        /// <param name="negated">Whether to select nonmembers.</param>
        /// <returns>Membership leaf, unused when parsing fails.</returns>
        private SqlVectorizedPredicate Membership(int slot, bool negated)
        {
            var membership = new SqlVectorMembership(negated);
            _failed |= slot < 0 || !Take("(");
            if (_failed)
            {
                return new(slot, membership);
            }

            do
            {
                AddMember(slot, membership, Literal());
            }
            while (!_failed && Take(","));

            _failed |= !Take(")");
            return new(slot, membership);
        }

        /// <summary>Adds a constant only when its type matches the vectorized column domain.</summary>
        /// <param name="slot">Source column slot.</param>
        /// <param name="membership">Bound constant collection.</param>
        /// <param name="literal">Already decoded numeric cast or SQL literal token.</param>
        private void AddMember(int slot, SqlVectorMembership membership, string literal)
        {
            if (literal.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                membership.AddNull();
                return;
            }

            if (TemporalKind(slot) is { } temporal)
            {
                membership.Add(TemporalValue(temporal, literal));
                return;
            }

            if (boolean(slot))
            {
                AddBoolean(membership, literal);
                return;
            }

            if (textColumn?.Invoke(slot) == true)
            {
                AddText(membership, literal);
                return;
            }

            if (real?.Invoke(slot) == true)
            {
                var number = Number(literal);
                _failed |= number is null;
                if (number is not null)
                {
                    membership.AddDouble(number);
                }

                return;
            }

            _failed |= !Integer(literal, out var integer);
            if (!_failed)
            {
                membership.Add(integer);
            }
        }

        /// <summary>Adds a Boolean literal using its integer lane representation.</summary>
        /// <param name="membership">Target collection.</param>
        /// <param name="literal">SQL token.</param>
        private void AddBoolean(SqlVectorMembership membership, string literal)
        {
            _failed |= !BooleanLiteral(literal, out var value);
            if (!_failed)
            {
                membership.Add(value);
            }
        }

        /// <summary>Checks and decodes a quoted text member.</summary>
        /// <param name="membership">Target collection.</param>
        /// <param name="literal">SQL token.</param>
        private void AddText(SqlVectorMembership membership, string literal)
        {
            var quoted = literal.Length >= 2 && literal[0] == '\'' && literal[^1] == '\'';
            _failed |= !quoted;
            if (quoted)
            {
                membership.Add(SqlStringLiteral.Read(literal));
            }
        }
    }
}
