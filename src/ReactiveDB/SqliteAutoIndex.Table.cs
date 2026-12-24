// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Collects automatic indexes from SQLite table constraints.</summary>
internal sealed partial class SqliteAutoIndex
{
    /// <summary>Collects a primary-key or unique table constraint.</summary>
    /// <param name="definition">Tokens for one table constraint.</param>
    /// <exception cref="InvalidDataException">The constraint is malformed.</exception>
    internal void Table(string[] definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var position = 0;
        if (SqliteImportIndex.Take(definition, ref position, "CONSTRAINT"))
        {
            _ = SqliteImportIndex.Identifier(definition, ref position);
        }

        var primary = SqliteImportIndex.Take(definition, ref position, "PRIMARY");
        if (primary)
        {
            SqliteImportIndex.Require(definition, ref position, "KEY");
        }
        else if (!SqliteImportIndex.Take(definition, ref position, "UNIQUE"))
        {
            if (SqliteImportIndex.Take(definition, ref position, "CHECK")
                || SqliteImportIndex.Take(definition, ref position, "FOREIGN"))
            {
                return;
            }

            throw new InvalidDataException("Invalid SQLite table constraint.");
        }

        var terms = ReadTableTerms(definition, ref position);
        ReadTableConflict(definition, ref position);
        Add(primary, terms);
    }

    /// <summary>Reads a nonempty list of indexed column terms.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="position">Current position, advanced past the list.</param>
    /// <returns>Terms in declaration order.</returns>
    /// <exception cref="InvalidDataException">The column list is malformed.</exception>
    private static Term[] ReadTableTerms(string[] tokens, ref int position)
    {
        SqliteImportIndex.Require(tokens, ref position, "(");
        var terms = new List<Term>();
        do
        {
            terms.Add(ReadTableTerm(tokens, ref position));
        }
        while (SqliteImportIndex.Take(tokens, ref position, ","));

        SqliteImportIndex.Require(tokens, ref position, ")");
        return terms.ToArray();
    }

    /// <summary>Reads one indexed column and its optional ordering modifiers.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="position">Current position, advanced past the term.</param>
    /// <returns>The decoded index term.</returns>
    /// <exception cref="InvalidDataException">The term is malformed.</exception>
    private static Term ReadTableTerm(string[] tokens, ref int position)
    {
        var name = SqliteImportIndex.Identifier(tokens, ref position);
        string? collation = null;
        if (SqliteImportIndex.Take(tokens, ref position, "COLLATE"))
        {
            collation = SqliteImportIndex.Identifier(tokens, ref position);
        }

        var descending = false;
        if (!SqliteImportIndex.Take(tokens, ref position, "ASC"))
        {
            descending = SqliteImportIndex.Take(tokens, ref position, "DESC");
        }

        return new(name, collation, descending);
    }

    /// <summary>Validates an optional conflict resolution clause and the end of the constraint.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="position">Current position, advanced to the end.</param>
    /// <exception cref="InvalidDataException">The conflict clause or suffix is malformed.</exception>
    private static void ReadTableConflict(string[] tokens, ref int position)
    {
        if (SqliteImportIndex.Take(tokens, ref position, "ON"))
        {
            SqliteImportIndex.Require(tokens, ref position, "CONFLICT");
            if (!SqliteImportIndex.Take(tokens, ref position, "ROLLBACK")
                && !SqliteImportIndex.Take(tokens, ref position, "ABORT")
                && !SqliteImportIndex.Take(tokens, ref position, "FAIL")
                && !SqliteImportIndex.Take(tokens, ref position, "IGNORE")
                && !SqliteImportIndex.Take(tokens, ref position, "REPLACE"))
            {
                throw new InvalidDataException("Invalid SQLite constraint conflict clause.");
            }
        }

        if (position != tokens.Length)
        {
            throw new InvalidDataException("Unexpected SQLite constraint suffix.");
        }
    }
}
