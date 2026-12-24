// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;
using static ReactiveDB.SqliteImportIndex;

namespace ReactiveDB;

/// <summary>Resolves the physical ordering of SQLite index terms.</summary>
internal static class SqliteSeekLayout
{
    /// <summary>The unsupported layout diagnostic.</summary>
    private const string Unsupported = "Unsupported or malformed SQLite seek index layout.";

    /// <summary>Reads index ordering without evaluating its optional predicate.</summary>
    /// <param name="entry">Index catalog entry.</param>
    /// <param name="info">Owning table metadata.</param>
    /// <param name="fields">Optional destination for the indexed columns in physical order.</param>
    /// <param name="functions">Application functions.</param>
    /// <returns>Collation and direction for each declared index term.</returns>
    /// <exception cref="NotSupportedException">The definition cannot be used for seeking.</exception>
    internal static (string Collation, bool Descending)[] Parse(SqliteSchemaEntry entry, SqliteTableInfo info, List<SqliteIndexField>? fields = null, SqliteFunctionScope functions = default)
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
            if (!SqliteNameComparer.Instance.Equals(name, entry.Name)
                || !SqliteNameComparer.Instance.Equals(owner, entry.TableName)
                || !SqliteNameComparer.Instance.Equals(owner, info.Name))
            {
                throw new NotSupportedException(Unsupported);
            }

            var terms = ReadTerms(tokens, ref position, info, fields, functions);
            ReadTail(tokens, ref position);
            return terms;
        }
        catch (InvalidDataException exception)
        {
            throw new NotSupportedException(Unsupported, exception);
        }
    }

    /// <summary>Reads indexed terms and their effective ordering.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="position">Current token position.</param>
    /// <param name="info">Owning table.</param>
    /// <param name="fields">Optional indexed column destination.</param>
    /// <param name="functions">Application functions.</param>
    /// <returns>Resolved term ordering.</returns>
    /// <exception cref="NotSupportedException">A term is unsupported.</exception>
    private static (string Collation, bool Descending)[] ReadTerms(string[] tokens, ref int position, SqliteTableInfo info, List<SqliteIndexField>? fields, SqliteFunctionScope functions)
    {
        Require(tokens, ref position, "(");
        var terms = new List<(string Collation, bool Descending)>();
        do
        {
            var (column, collation) = ReadField(tokens, ref position, info, functions);
            collation = SqliteGeneratedFunctions.AsciiCase(collation, true);

            var descending = Take(tokens, ref position, "DESC");
            if (!descending)
            {
                _ = Take(tokens, ref position, "ASC");
            }

            fields?.Add(column);
            terms.Add((collation, descending));
        }
        while (Take(tokens, ref position, ","));

        Require(tokens, ref position, ")");
        return terms.ToArray();
    }

    /// <summary>Distinguishes direct columns from function calls and computed keys.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="position">Start of the term, advanced on success.</param>
    /// <param name="info">Owning table.</param>
    /// <param name="functions">Application functions.</param>
    /// <returns>The field and its effective collation.</returns>
    /// <exception cref="NotSupportedException">The term is missing or nested too deeply.</exception>
    private static (SqliteIndexField Field, string Collation) ReadField(string[] tokens, ref int position, SqliteTableInfo info, SqliteFunctionScope functions)
    {
        var cursor = position;
        while (Take(tokens, ref cursor, "("))
        {
            if (cursor - position >= SqliteFunctionScope.MaximumNodes)
            {
                throw new NotSupportedException(Unsupported);
            }
        }

        var depth = cursor - position;
        if (cursor >= tokens.Length)
        {
            throw new NotSupportedException(Unsupported);
        }

        var token = tokens[cursor];
        cursor++;
        string? order = null;
        SqliteIndexField field;
        if (StartsExpression(token) || !CloseColumn(tokens, ref cursor, depth, ref order))
        {
            field = new(null, SqliteGeneratedPlan.BindIndex(info, tokens, ref position, functions));
            order = field.Collation;
        }
        else
        {
            field = new(FindColumn(info, SqliteDdlTokens.Identifier(token)), null);
            position = cursor;
            order ??= field.Collation;
        }

        return (field, Take(tokens, ref position, "COLLATE") ? Identifier(tokens, ref position) : order);
    }

    /// <summary>Recognizes scalar literals and signed expressions before identifier decoding.</summary>
    /// <param name="token">First non-parenthesis token.</param>
    /// <returns>Whether the token cannot name a direct field.</returns>
    private static bool StartsExpression(string token) =>
        char.IsAsciiDigit(token[0]) || token[0] is '.' or '+' or '-' or '~'
        || token.Equals("NULL", StringComparison.OrdinalIgnoreCase) || SqliteDdlDefault.IsBlobToken(token);

    /// <summary>Preserves grouped column identity only when every enclosing group is a plain reference.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="cursor">Lookahead location after the candidate identifier.</param>
    /// <param name="depth">Number of leading parentheses.</param>
    /// <param name="order">Outermost explicit collation within the groups.</param>
    /// <returns>Whether a direct column can supply the physical primary locator.</returns>
    private static bool CloseColumn(string[] tokens, ref int cursor, int depth, ref string? order)
    {
        while (depth > 0)
        {
            if (Take(tokens, ref cursor, "COLLATE"))
            {
                order = Identifier(tokens, ref cursor);
            }

            if (!Take(tokens, ref cursor, ")"))
            {
                return false;
            }

            depth--;
        }

        return cursor == tokens.Length || !ContinuesExpression(tokens[cursor]);
    }

    /// <summary>Detects function calls and binary operations following a field reference.</summary>
    /// <param name="token">Following token.</param>
    /// <returns>Whether the expression parser must consume the full term.</returns>
    private static bool ContinuesExpression(string token) => token is "(" or "+" or "-" or "*" or "/" or "%" or "||" || SqliteBitwise.IsOperator(token);

    /// <summary>Resolves an ordinary column.</summary>
    /// <param name="info">Table metadata.</param>
    /// <param name="name">Index term name.</param>
    /// <returns>Matching column.</returns>
    /// <exception cref="NotSupportedException">The term is unknown.</exception>
    private static SqliteColumnInfo FindColumn(SqliteTableInfo info, string name)
    {
        foreach (var column in info.Columns)
        {
            if (SqliteNameComparer.Instance.Equals(column.Name, name))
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
