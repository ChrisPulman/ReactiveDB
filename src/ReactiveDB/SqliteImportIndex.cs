// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Recognizes standalone SQLite indexes that can be imported without expression translation.</summary>
internal static class SqliteImportIndex
{
    /// <summary>Reads a complete simple index definition consistent with its catalog entry.</summary>
    /// <param name="entry">Source catalog entry.</param>
    /// <param name="columns">Indexed column names in declaration order.</param>
    /// <param name="unique">Whether the index enforces uniqueness.</param>
    /// <param name="nonBinary">Columns whose inherited collation cannot be reproduced.</param>
    /// <returns>Whether the entire definition is supported and valid.</returns>
    internal static bool TryRead(SqliteSchemaEntry entry, out string[] columns, out bool unique, HashSet<string>? nonBinary = null)
    {
        columns = [];
        unique = false;
        if (!string.Equals(entry.Type, "index", StringComparison.OrdinalIgnoreCase) || entry.Sql is null
            || entry.Name.StartsWith("sqlite_autoindex_", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            var tokens = SqliteDdlTokens.Tokenize(entry.Sql);
            var position = 0;
            Require(tokens, ref position, "CREATE");
            var parsedUnique = Take(tokens, ref position, "UNIQUE");
            Require(tokens, ref position, "INDEX");
            if (Take(tokens, ref position, "IF"))
            {
                Require(tokens, ref position, "NOT");
                Require(tokens, ref position, "EXISTS");
            }

            var name = Identifier(tokens, ref position);
            Require(tokens, ref position, "ON");
            var table = Identifier(tokens, ref position);
            if (!string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(table, entry.TableName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var parsedColumns = ReadColumns(tokens, ref position, nonBinary);
            _ = Take(tokens, ref position, ";");
            if (position != tokens.Length)
            {
                return false;
            }

            columns = parsedColumns;
            unique = parsedUnique;
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Consumes one decoded identifier.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <returns>Decoded identifier.</returns>
    /// <exception cref="InvalidDataException">The identifier is missing or malformed.</exception>
    internal static string Identifier(string[] tokens, ref int position)
    {
        if (position >= tokens.Length)
        {
            throw new InvalidDataException("Incomplete SQLite index definition.");
        }

        var name = SqliteDdlTokens.Identifier(tokens[position]);
        position++;
        return name;
    }

    /// <summary>Consumes a required keyword or delimiter.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <param name="expected">Required token.</param>
    /// <exception cref="InvalidDataException">The token is missing.</exception>
    internal static void Require(string[] tokens, ref int position, string expected)
    {
        if (!Take(tokens, ref position, expected))
        {
            throw new InvalidDataException("Unsupported SQLite index definition.");
        }
    }

    /// <summary>Consumes an optional exact keyword or delimiter.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <param name="expected">Candidate token.</param>
    /// <returns>Whether the token was consumed.</returns>
    internal static bool Take(string[] tokens, ref int position, string expected)
    {
        if (position >= tokens.Length || !string.Equals(tokens[position], expected, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        position++;
        return true;
    }

    /// <summary>Reads a nonempty list of distinct column references with binary ordering.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <param name="nonBinary">Columns requiring an explicit binary collation.</param>
    /// <returns>Decoded column names.</returns>
    /// <exception cref="InvalidDataException">A column term is unsupported or malformed.</exception>
    private static string[] ReadColumns(string[] tokens, ref int position, HashSet<string>? nonBinary)
    {
        Require(tokens, ref position, "(");
        var columns = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        do
        {
            var column = Identifier(tokens, ref position);
            if (!names.Add(column))
            {
                throw new InvalidDataException("Duplicate SQLite index column.");
            }

            columns.Add(column);
            if (Take(tokens, ref position, "COLLATE"))
            {
                var collation = Identifier(tokens, ref position);
                if (!string.Equals(collation, "BINARY", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Unsupported SQLite index collation.");
                }
            }
            else if (nonBinary?.Contains(column) == true)
            {
                throw new InvalidDataException("Unsupported inherited SQLite index collation.");
            }

            if (!Take(tokens, ref position, "ASC"))
            {
                _ = Take(tokens, ref position, "DESC");
            }
        }
        while (Take(tokens, ref position, ","));

        Require(tokens, ref position, ")");
        return columns.ToArray();
    }
}
