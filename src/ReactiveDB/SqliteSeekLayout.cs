// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;
using static ReactiveDB.SqliteImportIndex;

namespace ReactiveDB;

/// <summary>Resolves the physical ordering of ordinary SQLite index terms.</summary>
internal static class SqliteSeekLayout
{
    /// <summary>The unsupported layout diagnostic.</summary>
    private const string Unsupported = "Unsupported or malformed SQLite seek index layout.";

    /// <summary>Reads index ordering without evaluating its optional predicate.</summary>
    /// <param name="entry">Index catalog entry.</param>
    /// <param name="info">Owning table metadata.</param>
    /// <returns>Collation and direction for each declared index term.</returns>
    /// <exception cref="NotSupportedException">The definition cannot be used for seeking.</exception>
    internal static (string Collation, bool Descending)[] Parse(SqliteSchemaEntry entry, SqliteTableInfo info)
    {
        if (!string.Equals(entry.Type, "index", StringComparison.OrdinalIgnoreCase) || entry.Sql is null
            || entry.Name.StartsWith("sqlite_autoindex_", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(Unsupported);
        }

        try
        {
            var tokens = SqliteDdlTokens.Tokenize(entry.Sql);
            var position = 0;
            Require(tokens, ref position, "CREATE");
            _ = Take(tokens, ref position, "UNIQUE");
            Require(tokens, ref position, "INDEX");
            if (Take(tokens, ref position, "IF"))
            {
                Require(tokens, ref position, "NOT");
                Require(tokens, ref position, "EXISTS");
            }

            var name = Identifier(tokens, ref position);
            Require(tokens, ref position, "ON");
            var owner = Identifier(tokens, ref position);
            if (!string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(owner, entry.TableName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(owner, info.Name, StringComparison.OrdinalIgnoreCase))
            {
                throw new NotSupportedException(Unsupported);
            }

            var terms = ReadTerms(tokens, ref position, info);
            ReadTail(tokens, ref position);
            return terms;
        }
        catch (InvalidDataException exception)
        {
            throw new NotSupportedException(Unsupported, exception);
        }
    }

    /// <summary>Reads ordinary column terms and their effective ordering.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="position">Current token position.</param>
    /// <param name="info">Owning table.</param>
    /// <returns>Resolved term ordering.</returns>
    /// <exception cref="NotSupportedException">A term or collation is unsupported.</exception>
    private static (string Collation, bool Descending)[] ReadTerms(string[] tokens, ref int position, SqliteTableInfo info)
    {
        Require(tokens, ref position, "(");
        var terms = new List<(string Collation, bool Descending)>();
        do
        {
            var name = Identifier(tokens, ref position);
            var column = FindColumn(info, name);
            var collation = Take(tokens, ref position, "COLLATE") ? Identifier(tokens, ref position) : column.Collation;
            collation = collation.ToUpperInvariant();
            if (collation is not ("BINARY" or "NOCASE" or "RTRIM"))
            {
                throw new NotSupportedException(Unsupported);
            }

            var descending = Take(tokens, ref position, "DESC");
            if (!descending)
            {
                _ = Take(tokens, ref position, "ASC");
            }

            terms.Add((collation, descending));
        }
        while (Take(tokens, ref position, ","));

        Require(tokens, ref position, ")");
        return terms.ToArray();
    }

    /// <summary>Resolves an ordinary column.</summary>
    /// <param name="info">Table metadata.</param>
    /// <param name="name">Index term name.</param>
    /// <returns>Matching column.</returns>
    /// <exception cref="NotSupportedException">The term is unknown.</exception>
    private static SqliteColumnInfo FindColumn(SqliteTableInfo info, string name)
    {
        foreach (var column in info.Columns)
        {
            if (string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return column;
            }
        }

        throw new NotSupportedException(Unsupported);
    }

    /// <summary>Skips an opaque, balanced partial predicate and validates termination.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="position">Current token position.</param>
    /// <exception cref="NotSupportedException">The trailing declaration is malformed.</exception>
    private static void ReadTail(string[] tokens, ref int position)
    {
        if (Take(tokens, ref position, "WHERE"))
        {
            var start = position;
            var depth = 0;
            while (position < tokens.Length && tokens[position] != ";")
            {
                depth += tokens[position] switch
                {
                    "(" => 1,
                    ")" => -1,
                    _ => 0,
                };
                position++;
                if (depth < 0)
                {
                    throw new NotSupportedException(Unsupported);
                }
            }

            if (position == start || depth != 0)
            {
                throw new NotSupportedException(Unsupported);
            }
        }

        _ = Take(tokens, ref position, ";");
        if (position != tokens.Length)
        {
            throw new NotSupportedException(Unsupported);
        }
    }
}
