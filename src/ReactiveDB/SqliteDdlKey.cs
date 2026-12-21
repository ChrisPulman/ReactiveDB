// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Recognizes table constraints and extracts declared primary-key column order.</summary>
internal static class SqliteDdlKey
{
    /// <summary>Reads one complete definition from a CREATE TABLE definition list.</summary>
    /// <param name="tokens">Raw SQL tokens with separate punctuation.</param>
    /// <returns>Null for a column, an empty array for other constraints, or primary-key column names.</returns>
    /// <exception cref="InvalidDataException">The primary-key constraint is malformed.</exception>
    internal static string[]? Constraint(string[] tokens)
    {
        var position = 0;
        if (Match(tokens, position, "CONSTRAINT"))
        {
            position++;
            _ = ReadName(tokens, ref position);
        }

        if (Match(tokens, position, "UNIQUE") || Match(tokens, position, "CHECK") || Match(tokens, position, "FOREIGN"))
        {
            return [];
        }

        if (!Match(tokens, position, "PRIMARY"))
        {
            return null;
        }

        position++;
        Require(tokens, ref position, "KEY");
        Require(tokens, ref position, "(");
        var columns = ReadColumns(tokens, ref position);
        ReadConflict(tokens, ref position);
        return columns;
    }

    /// <summary>Reads ordered primary-key columns.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="position">The token cursor.</param>
    /// <returns>The ordered column names.</returns>
    private static string[] ReadColumns(string[] tokens, ref int position)
    {
        List<string> columns = [];
        while (true)
        {
            columns.Add(ReadName(tokens, ref position));
            if (Match(tokens, position, "COLLATE"))
            {
                position++;
                _ = ReadName(tokens, ref position);
            }

            if (Match(tokens, position, "ASC") || Match(tokens, position, "DESC"))
            {
                position++;
            }

            if (Match(tokens, position, ")"))
            {
                position++;
                break;
            }

            Require(tokens, ref position, ",");
        }

        return [.. columns];
    }

    /// <summary>Validates an optional conflict resolution clause.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="position">The token cursor.</param>
    /// <exception cref="InvalidDataException">The trailing clause is invalid.</exception>
    private static void ReadConflict(string[] tokens, ref int position)
    {
        if (position < tokens.Length)
        {
            Require(tokens, ref position, "ON");
            Require(tokens, ref position, "CONFLICT");
            if (!(Match(tokens, position, "ROLLBACK") || Match(tokens, position, "ABORT")
                || Match(tokens, position, "FAIL") || Match(tokens, position, "IGNORE") || Match(tokens, position, "REPLACE")))
            {
                throw new InvalidDataException("Invalid SQLite primary-key conflict clause.");
            }

            position++;
        }

        if (position != tokens.Length)
        {
            throw new InvalidDataException("Unexpected tokens after SQLite primary key.");
        }
    }

    /// <summary>Reads a required identifier.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="position">The token cursor.</param>
    /// <returns>The unescaped identifier.</returns>
    /// <exception cref="InvalidDataException">An identifier is missing.</exception>
    private static string ReadName(string[] tokens, ref int position)
    {
        if (position >= tokens.Length || tokens[position] is "(" or ")" or "," or ";" || tokens[position].Length == 0)
        {
            throw new InvalidDataException("Missing SQLite primary-key identifier.");
        }

        var name = SqliteDdlTokens.Identifier(tokens[position]);
        position++;
        return name;
    }

    /// <summary>Consumes required punctuation or a keyword.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="position">The token cursor.</param>
    /// <param name="expected">Expected token.</param>
    /// <exception cref="InvalidDataException">The required token is absent.</exception>
    private static void Require(string[] tokens, ref int position, string expected)
    {
        if (!Match(tokens, position, expected))
        {
            throw new InvalidDataException("Malformed SQLite primary-key constraint.");
        }

        position++;
    }

    /// <summary>Checks a raw token without treating quoted identifiers as keywords.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="position">The token cursor.</param>
    /// <param name="expected">Expected keyword or punctuation.</param>
    /// <returns>Whether the token matches.</returns>
    private static bool Match(string[] tokens, int position, string expected) =>
        position < tokens.Length && tokens[position].Equals(expected, StringComparison.OrdinalIgnoreCase);
}
