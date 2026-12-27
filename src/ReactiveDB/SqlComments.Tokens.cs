// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Walks original tokens without allocating.</summary>
internal static partial class SqlComments
{
    /// <summary>Checks for text that a token reader can reject: a block comment or an escape string.</summary>
    /// <param name="sql">Original text.</param>
    /// <returns>Whether reading the tokens can fail.</returns>
    internal static bool CanFail(string sql)
    {
        const string escape = "E'";
        if (sql.Contains("/*", StringComparison.Ordinal))
        {
            return true;
        }

        for (var start = sql.IndexOf(escape, StringComparison.OrdinalIgnoreCase); start >= 0; start = sql.IndexOf(escape, start + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (start == 0 || !Identifier(sql[start - 1]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the tokens of nonempty statements and skips comments.</summary>
    /// <param name="Sql">Original text.</param>
    internal record struct Tokens(string Sql)
    {
        /// <summary>Position after the current token.</summary>
        private int _next;

        /// <summary>Number of the current statement.</summary>
        private int _statement;

        /// <summary>Whether the current statement has a token.</summary>
        private bool _started;

        /// <summary>Gets the current span and its statement number.</summary>
        internal (int Start, int Length, int Statement) Current { get; private set; }

        /// <summary>Reads the next token.</summary>
        /// <returns>Whether a token remains.</returns>
        internal bool MoveNext()
        {
            while (_next < Sql.Length)
            {
                var start = _next;
                if (char.IsWhiteSpace(Sql[start]))
                {
                    _next++;
                    continue;
                }

                var end = Sql[start] is '-' or '/' ? CommentEnd(Sql, start) : -1;
                if (end >= 0)
                {
                    _next = end + 1;
                    continue;
                }

                if (Sql[start] == ';')
                {
                    _started = false;
                    _next++;
                    continue;
                }

                if (!_started)
                {
                    _started = true;
                    _statement++;
                }

                _next = TokenEnd(Sql, start);
                Current = (start, _next - start, _statement);
                return true;
            }

            return false;
        }
    }
}
