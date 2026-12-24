// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.SqliteImportIndex;

namespace ReactiveDB;

/// <summary>Recognizes predicates that accept every key stored by a destination secondary index.</summary>
/// <remarks>Both unique and lookup projections omit tuples containing a null component. Conjunctions
/// and disjunctions of positive null guards on key columns are true for all remaining tuples.</remarks>
internal static class SqliteIndexNullFilter
{
    /// <summary>Consumes a complete sequence of grouped key guards.</summary>
    /// <param name="tokens">Source definition tokens.</param>
    /// <param name="position">First token after WHERE.</param>
    /// <param name="keys">Indexed column names with SQLite identifier comparison.</param>
    /// <exception cref="InvalidDataException">The filter can exclude a populated key or is malformed.</exception>
    internal static void Read(string[] tokens, ref int position, HashSet<string> keys)
    {
        var depth = 0;
        do
        {
            ReadKey(tokens, ref position, keys, ref depth);
            ReadGuard(tokens, ref position);
            while (depth > 0 && Take(tokens, ref position, ")"))
            {
                depth--;
            }
        }
        while (Take(tokens, ref position, "AND") || Take(tokens, ref position, "OR"));

        if (depth != 0)
        {
            throw new InvalidDataException("Unclosed SQLite index filter.");
        }
    }

    /// <summary>Consumes opening groups and one optionally parenthesized key.</summary>
    /// <param name="tokens">Source definition tokens.</param>
    /// <param name="position">First token of the guard.</param>
    /// <param name="keys">Indexed column names.</param>
    /// <param name="depth">Number of enclosing groups.</param>
    /// <exception cref="InvalidDataException">The key is invalid or exceeds the nesting limit.</exception>
    private static void ReadKey(string[] tokens, ref int position, HashSet<string> keys, ref int depth)
    {
        var enclosing = depth;
        while (Take(tokens, ref position, "("))
        {
            depth++;
            if (depth > SqliteFunctionScope.MaximumNodes)
            {
                throw new InvalidDataException("Excessive SQLite index filter nesting.");
            }
        }

        if (Take(tokens, ref position, "NULL") || !keys.Contains(Identifier(tokens, ref position)))
        {
            throw new InvalidDataException("Expected a SQLite index key column.");
        }

        while (depth > enclosing && Take(tokens, ref position, ")"))
        {
            depth--;
        }
    }

    /// <summary>Accepts only positive tests for non-null values.</summary>
    /// <param name="tokens">Source definition tokens.</param>
    /// <param name="position">Token after the key reference.</param>
    private static void ReadGuard(string[] tokens, ref int position)
    {
        if (Take(tokens, ref position, "NOTNULL"))
        {
            return;
        }

        if (Take(tokens, ref position, "IS") && Take(tokens, ref position, "DISTINCT"))
        {
            Require(tokens, ref position, "FROM");
        }
        else
        {
            Require(tokens, ref position, "NOT");
        }

        Require(tokens, ref position, "NULL");
    }
}
