// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB;

/// <summary>A parsed SQLite table declaration.</summary>
/// <param name="Name">The unquoted table name.</param>
/// <param name="Columns">The declared columns.</param>
/// <param name="Key">The table primary key column names.</param>
/// <param name="WithoutRowId">Whether the table omits row identifiers.</param>
/// <param name="Strict">Whether strict typing is enabled.</param>
internal sealed record SqliteDdlTable(string Name, SqliteDdlColumn[] Columns, string[] Key, bool WithoutRowId, bool Strict)
{
    /// <summary>Parses a single supported CREATE TABLE declaration.</summary>
    /// <param name="sql">The declaration text.</param>
    /// <param name="keys">Optional import constraint collector.</param>
    /// <param name="automatic">Optional automatic index collector.</param>
    /// <returns>The parsed table.</returns>
    internal static SqliteDdlTable Parse(string sql, SqliteImportKeys? keys = null, SqliteAutoIndex? automatic = null)
    {
        var tokens = SqliteDdlTokens.Tokenize(sql);
        var position = 0;
        var name = ReadHeader(tokens, ref position);
        var columns = new List<SqliteDdlColumn>();
        string[]? key = null;
        ReadDefinitions(tokens, ref position, columns, ref key, keys, automatic);
        var options = ReadOptions(tokens, ref position);
        return new(name, [.. columns], key ?? [], options.WithoutRowId, options.Strict);
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <returns>The parsed grammar value.</returns>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    /// <exception cref="NotSupportedException">The table form is unsupported.</exception>
    private static string ReadHeader(string[] tokens, ref int position)
    {
        Require(tokens, ref position, "CREATE");
        if (Take(tokens, ref position, "VIRTUAL"))
        {
            throw new NotSupportedException("Virtual SQLite tables are not supported.");
        }

        if (!Take(tokens, ref position, "TEMP"))
        {
            _ = Take(tokens, ref position, "TEMPORARY");
        }

        Require(tokens, ref position, "TABLE");
        if (Take(tokens, ref position, "IF"))
        {
            Require(tokens, ref position, "NOT");
            Require(tokens, ref position, "EXISTS");
        }

        var name = ReadName(tokens, ref position);
        if (Take(tokens, ref position, "."))
        {
            name = ReadName(tokens, ref position);
        }

        if (Take(tokens, ref position, "AS"))
        {
            throw new NotSupportedException("CREATE TABLE AS is not supported.");
        }

        Require(tokens, ref position, "(");
        return name;
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <returns>The parsed grammar value.</returns>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static string ReadName(string[] tokens, ref int position)
    {
        if (position >= tokens.Length || tokens[position] is "(" or ")" or "," or ";" or ".")
        {
            throw new InvalidDataException("Missing SQLite table name.");
        }

        var name = SqliteDdlTokens.Identifier(tokens[position]);
        position++;
        return name;
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <param name="columns">The parsed column collection.</param>
    /// <param name="key">The table primary key, updated when declared.</param>
    /// <param name="keys">Optional import constraint collector.</param>
    /// <param name="automatic">Optional automatic index collector.</param>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static void ReadDefinitions(string[] tokens, ref int position, List<SqliteDdlColumn> columns, ref string[]? key, SqliteImportKeys? keys, SqliteAutoIndex? automatic)
    {
        while (position < tokens.Length)
        {
            var definition = ReadDefinition(tokens, ref position);
            AddDefinition(definition, columns, ref key, keys, automatic);
            if (Take(tokens, ref position, ")"))
            {
                if (columns.Count == 0)
                {
                    throw new InvalidDataException("SQLite table has no columns.");
                }

                return;
            }

            Require(tokens, ref position, ",");
        }

        throw new InvalidDataException("Incomplete SQLite table definition.");
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <returns>The parsed grammar value.</returns>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static string[] ReadDefinition(string[] tokens, ref int position)
    {
        var start = position;
        var depth = 0;
        while (position < tokens.Length)
        {
            var token = tokens[position];
            if (depth == 0 && token is "," or ")")
            {
                break;
            }

            if (token == "(")
            {
                depth++;
            }
            else if (token == ")")
            {
                depth--;
            }

            position++;
        }

        if (position == start || depth != 0)
        {
            throw new InvalidDataException("Empty or unbalanced SQLite table definition.");
        }

        return tokens[start..position];
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="definition">The tokens of one column or constraint.</param>
    /// <param name="columns">The parsed column collection.</param>
    /// <param name="key">The table primary key, updated when declared.</param>
    /// <param name="keys">Optional import constraint collector.</param>
    /// <param name="automatic">Optional automatic index collector.</param>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static void AddDefinition(string[] definition, List<SqliteDdlColumn> columns, ref string[]? key, SqliteImportKeys? keys, SqliteAutoIndex? automatic)
    {
        var constraint = SqliteDdlKey.Constraint(definition);
        if (constraint is null)
        {
            columns.Add(SqliteDdlColumn.Parse(definition, keys, automatic));
            return;
        }

        automatic?.Table(definition);
        if (constraint.Length == 0)
        {
            keys?.Table(definition);
            return;
        }

        if (key is not null)
        {
            throw new InvalidDataException("Duplicate SQLite primary key.");
        }

        var names = new HashSet<string>(SqliteNameComparer.Instance);
        foreach (var name in constraint)
        {
            if (!names.Add(name))
            {
                throw new InvalidDataException("Duplicate SQLite primary key column.");
            }
        }

        key = constraint;
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <returns>The parsed grammar value.</returns>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static (bool WithoutRowId, bool Strict) ReadOptions(string[] tokens, ref int position)
    {
        var withoutRowId = false;
        var strict = false;
        if (position < tokens.Length && tokens[position] != ";")
        {
            ReadOption(tokens, ref position, ref withoutRowId, ref strict);
            while (Take(tokens, ref position, ","))
            {
                ReadOption(tokens, ref position, ref withoutRowId, ref strict);
            }
        }

        _ = Take(tokens, ref position, ";");
        if (position != tokens.Length)
        {
            throw new InvalidDataException("Unexpected SQLite table suffix.");
        }

        return (withoutRowId, strict);
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <param name="withoutRowId">Whether WITHOUT ROWID has been declared.</param>
    /// <param name="strict">Whether STRICT has been declared.</param>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static void ReadOption(string[] tokens, ref int position, ref bool withoutRowId, ref bool strict)
    {
        if (Take(tokens, ref position, "WITHOUT") && !withoutRowId)
        {
            Require(tokens, ref position, "ROWID");
            withoutRowId = true;
            return;
        }

        if (Take(tokens, ref position, "STRICT") && !strict)
        {
            strict = true;
            return;
        }

        throw new InvalidDataException("Unknown or duplicate SQLite table option.");
    }

    /// <summary>Consumes a matching declaration token.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <param name="expected">The required token text.</param>
    /// <returns>The parsed grammar value.</returns>
    private static bool Take(string[] tokens, ref int position, string expected)
    {
        if (position >= tokens.Length || !string.Equals(tokens[position], expected, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        position++;
        return true;
    }

    /// <summary>Reads and validates the corresponding table declaration grammar.</summary>
    /// <param name="tokens">The declaration tokens.</param>
    /// <param name="position">The current token offset, advanced on consumption.</param>
    /// <param name="expected">The required token text.</param>
    /// <exception cref="InvalidDataException">The declaration is malformed.</exception>
    private static void Require(string[] tokens, ref int position, string expected)
    {
        if (!Take(tokens, ref position, expected))
        {
            throw new InvalidDataException($"Expected {expected} in SQLite table declaration.");
        }
    }
}
