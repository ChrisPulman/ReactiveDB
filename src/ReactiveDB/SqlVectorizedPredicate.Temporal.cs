// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Matches calendar predicate constants to their exact lane domain.</summary>
internal sealed partial class SqlVectorizedPredicate
{
    /// <summary>Combines a temporal type token and its quoted payload during binding.</summary>
    private sealed partial class Parser
    {
        /// <summary>Recognizes typed constants without reserving date or timestamp as column names.</summary>
        /// <param name="text">Current token.</param>
        /// <returns>Whether the following quoted token is part of this literal.</returns>
        private bool TypedLiteral(string text) =>
            (text.Equals("DATE", StringComparison.OrdinalIgnoreCase) || text.Equals("TIMESTAMP", StringComparison.OrdinalIgnoreCase))
            && _position < _tokens.Count && _tokens[_position].StartsWith('\'');

        /// <summary>Returns the calendar domain only for a resolved temporal slot.</summary>
        /// <param name="slot">Resolved input.</param>
        /// <returns>Calendar domain or null for other lanes.</returns>
        private SqlVectorizedKind? TemporalKind(int slot) =>
            slot >= 0 && storage?.Invoke(slot) is { } kind && SqlTemporalLane.IsTemporal(kind) ? kind : null;

        /// <summary>Parses a bound constant with the same conversion as scalar SQL.</summary>
        /// <param name="kind">Stored type.</param>
        /// <param name="literal">Tagged typed token.</param>
        /// <returns>Exact lane count, or a placeholder on fallback.</returns>
        private long TemporalValue(SqlVectorizedKind kind, string literal)
        {
            var date = kind == SqlVectorizedKind.Date;
            var prefix = date ? "@DATE" : "@TIMESTAMP";
            if (literal.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var text = SqlStringLiteral.Read(literal.AsSpan(prefix.Length));
                var value = date ? SqlTemporal.Date(text) : SqlTemporal.Timestamp(text);
                if (value is not null)
                {
                    return SqlTemporalLane.Encode(value);
                }
            }

            _failed = true;
            return 0;
        }
    }
}
