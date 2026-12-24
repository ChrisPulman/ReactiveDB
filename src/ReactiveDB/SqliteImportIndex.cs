// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Recognizes standalone SQLite indexes that can be imported without expression translation.</summary>
internal static class SqliteImportIndex
{
    /// <summary>Reads a complete simple index definition consistent with its catalog entry.</summary>
    /// <param name="entry">Source catalog entry.</param>
    /// <param name="columns">Indexed column names in declaration order.</param>
    /// <param name="unique">Whether the index enforces uniqueness.</param>
    /// <param name="nonBinary">Columns whose inherited collation cannot be reproduced.</param>
    /// <param name="tableInfo">Optional source schema for validating column references.</param>
    /// <returns>Whether the entire definition is supported and valid.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryRead(SqliteSchemaEntry entry, out string[] columns, out bool unique, HashSet<string>? nonBinary = null, SqliteTableInfo? tableInfo = null) =>
        TryPlan(entry, out columns, out unique, out _, nonBinary, tableInfo);

    /// <summary>Reads an explicit index and preserves a nonredundant null predicate.</summary>
    /// <param name="entry">Source catalog entry.</param>
    /// <param name="columns">Destination key fields.</param>
    /// <param name="unique">Whether to enforce uniqueness.</param>
    /// <param name="guard">Optional destination predicate.</param>
    /// <param name="nonBinary">Unsupported collations.</param>
    /// <param name="tableInfo">Source table schema.</param>
    /// <returns>Whether the index can be rebuilt.</returns>
    internal static bool TryPlan(SqliteSchemaEntry entry, out string[] columns, out bool unique, out SqlIndexGuard? guard, HashSet<string>? nonBinary, SqliteTableInfo? tableInfo)
    {
        guard = null;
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
            if (!SqliteNameComparer.Instance.Equals(name, entry.Name)
                || !SqliteNameComparer.Instance.Equals(table, entry.TableName))
            {
                return false;
            }

            var parsedColumns = ReadColumns(tokens, ref position, nonBinary, tableInfo, out var predicate);
            _ = Take(tokens, ref position, ";");
            if (position != tokens.Length)
            {
                return false;
            }

            guard = predicate;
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
        if (position >= tokens.Length || !SqliteNameComparer.Instance.Equals(tokens[position], expected))
        {
            return false;
        }

        position++;
        return true;
    }

    /// <summary>Unwraps grouped column references and retains the outermost explicit collation.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <param name="collation">Effective explicit collation if present.</param>
    /// <param name="function">Canonical text function, or null for an ordinary column.</param>
    /// <param name="allowFunction">Whether a top-level text call is allowed.</param>
    /// <returns>The underlying column name.</returns>
    /// <exception cref="InvalidDataException">The term is a literal or exceeds the expression nesting limit.</exception>
    private static string ReadColumn(string[] tokens, ref int position, out string? collation, out string? function, bool allowFunction = true)
    {
        var depth = 0;
        while (Take(tokens, ref position, "("))
        {
            depth++;
            if (depth > SqliteFunctionScope.MaximumNodes)
            {
                throw new InvalidDataException("Excessive SQLite index nesting.");
            }
        }

        if (Take(tokens, ref position, "NULL"))
        {
            throw new InvalidDataException("A null literal is not an index column.");
        }

        var column = ReadOperand(tokens, ref position, allowFunction, out function);
        collation = null;
        while (true)
        {
            while (Take(tokens, ref position, "COLLATE"))
            {
                collation = Identifier(tokens, ref position);
            }

            if (depth == 0)
            {
                return column;
            }

            Require(tokens, ref position, ")");
            depth--;
        }
    }

    /// <summary>Reads an ordinary column or one nonnested text call.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <param name="allowFunction">Whether a function call may begin here.</param>
    /// <param name="function">Canonical text operation.</param>
    /// <returns>Underlying decoded column.</returns>
    /// <exception cref="InvalidDataException">A literal or unsupported argument collation was supplied.</exception>
    private static string ReadOperand(string[] tokens, ref int position, bool allowFunction, out string? function)
    {
        if (!allowFunction && position < tokens.Length && tokens[position].StartsWith('\''))
        {
            throw new InvalidDataException("A string literal is not a SQLite text expression index argument.");
        }

        function = null;
        if (!allowFunction || !IsTextCall(tokens, position))
        {
            return Identifier(tokens, ref position);
        }

        function = $"SQLITE_{tokens[position].ToUpperInvariant()}";
        position++;
        Require(tokens, ref position, "(");
        var column = ReadColumn(tokens, ref position, out var argumentCollation, out _, false);
        RequireBinary(argumentCollation, false);
        Require(tokens, ref position, ")");
        return column;
    }

    /// <summary>Recognizes only unquoted source text function names.</summary>
    /// <param name="tokens">Raw source tokens.</param>
    /// <param name="position">Candidate function token.</param>
    /// <returns>Whether a supported call begins at this position.</returns>
    private static bool IsTextCall(string[] tokens, int position) =>
        position + 1 < tokens.Length && tokens[position + 1] == "("
        && (SqliteNameComparer.Instance.Equals(tokens[position], "lower")
            || SqliteNameComparer.Instance.Equals(tokens[position], "upper")
            || SqliteNameComparer.Instance.Equals(tokens[position], "trim")
            || SqliteNameComparer.Instance.Equals(tokens[position], "ltrim")
            || SqliteNameComparer.Instance.Equals(tokens[position], "rtrim"));

    /// <summary>Checks explicit and inherited ordering against binary destination keys.</summary>
    /// <param name="collation">Explicit source collation.</param>
    /// <param name="inheritedNonBinary">Whether an ordinary source column inherits unsupported ordering.</param>
    /// <exception cref="InvalidDataException">The effective collation is unsupported.</exception>
    private static void RequireBinary(string? collation, bool inheritedNonBinary)
    {
        if (collation is null ? inheritedNonBinary : !SqliteNameComparer.Instance.Equals(collation, "BINARY"))
        {
            throw new InvalidDataException("Unsupported SQLite index collation.");
        }
    }

    /// <summary>Reads a nonempty list of distinct column references with binary ordering.</summary>
    /// <param name="tokens">Definition tokens.</param>
    /// <param name="position">Current position.</param>
    /// <param name="nonBinary">Columns requiring an explicit binary collation.</param>
    /// <param name="tableInfo">Optional source schema for binding names.</param>
    /// <param name="guard">Retained predicate on a non-key column.</param>
    /// <returns>Decoded column names.</returns>
    /// <exception cref="InvalidDataException">A column term is unsupported or malformed.</exception>
    private static string[] ReadColumns(string[] tokens, ref int position, HashSet<string>? nonBinary, SqliteTableInfo? tableInfo, out SqlIndexGuard? guard)
    {
        Require(tokens, ref position, "(");
        var columns = new List<string>();
        var names = new HashSet<string>(SqliteNameComparer.Instance);
        var terms = new HashSet<string>(SqliteNameComparer.Instance);
        do
        {
            var column = ReadColumn(tokens, ref position, out var collation, out var function);
            var term = function is null ? column : SqliteTextIndexTerm.Translate(function, column, tableInfo);
            if (!terms.Add(term) || !HasColumn(tableInfo, column))
            {
                throw new InvalidDataException("Duplicate or unknown SQLite index column.");
            }

            columns.Add(term);
            _ = names.Add(column);
            RequireBinary(collation, function is null && nonBinary?.Contains(column) == true);

            if (!Take(tokens, ref position, "ASC"))
            {
                _ = Take(tokens, ref position, "DESC");
            }
        }
        while (Take(tokens, ref position, ","));

        Require(tokens, ref position, ")");
        guard = Take(tokens, ref position, "WHERE") ? ReadGuard(tokens, ref position, names, tableInfo) : null;

        return columns.ToArray();
    }

    /// <summary>Retains a simple non-key null test or validates redundant key guards.</summary>
    /// <param name="tokens">Tokenized source definition.</param>
    /// <param name="position">First predicate token.</param>
    /// <param name="names">Indexed columns.</param>
    /// <param name="info">Source column declarations.</param>
    /// <returns>Predicate when the index requires explicit membership tracking.</returns>
    /// <exception cref="InvalidDataException">A literal was supplied instead of a column.</exception>
    private static SqlIndexGuard? ReadGuard(string[] tokens, ref int position, HashSet<string> names, SqliteTableInfo? info)
    {
        if (info is not null && position + 1 < tokens.Length && tokens[position + 1] == "=")
        {
            return ReadIntegerGuard(tokens, ref position, info);
        }

        if (info is not null && position + 1 < tokens.Length && SqliteNameComparer.Instance.Equals(tokens[position + 1], "IS"))
        {
            var probe = position;
            var column = GuardColumn(tokens, ref probe);
            if (!names.Contains(column) && HasColumn(info, column))
            {
                probe++;
                var isNull = !Take(tokens, ref probe, "NOT");
                Require(tokens, ref probe, "NULL");
                position = probe;
                return new(column, isNull);
            }
        }

        SqliteIndexNullFilter.Read(tokens, ref position, names);
        return null;
    }

    /// <summary>Consumes a column reference without interpreting a quoted string as a name.</summary>
    /// <param name="tokens">Source SQL tokens.</param>
    /// <param name="position">Index of the predicate operand.</param>
    /// <returns>Decoded column identifier.</returns>
    /// <exception cref="InvalidDataException">A literal was supplied instead of a column.</exception>
    private static string GuardColumn(string[] tokens, ref int position)
    {
        if (tokens[position][0] == '\'' || SqliteNameComparer.Instance.Equals(tokens[position], "NULL"))
        {
            throw new InvalidDataException("A literal cannot be used as a partial index column.");
        }

        return Identifier(tokens, ref position);
    }

    /// <summary>Reads a signed decimal comparison against a declared integer column.</summary>
    /// <param name="tokens">Tokenized SQLite definition.</param>
    /// <param name="position">Column token.</param>
    /// <param name="info">Source table schema.</param>
    /// <returns>Signed equality predicate.</returns>
    /// <exception cref="InvalidDataException">The operand or constant is not a supported integer.</exception>
    private static SqlIndexGuard ReadIntegerGuard(string[] tokens, ref int position, SqliteTableInfo info)
    {
        var name = GuardColumn(tokens, ref position);
        position++;
        var negative = Take(tokens, ref position, "-");
        if (!negative)
        {
            _ = Take(tokens, ref position, "+");
        }

        if (position >= tokens.Length || !long.TryParse(negative ? $"-{tokens[position]}" : tokens[position], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            throw new InvalidDataException("Expected a signed decimal integer literal.");
        }

        position++;
        foreach (var column in info.Columns)
        {
            if (column.Affinity == SqliteAffinity.Integer && SqliteNameComparer.Instance.Equals(column.Name, name))
            {
                return new(column.Name, false, number);
            }
        }

        throw new InvalidDataException("Expected a declared SQLite integer column.");
    }

    /// <summary>Distinguishes column references from constants and unresolved schema names.</summary>
    /// <param name="info">Source table definition.</param>
    /// <param name="name">Decoded term.</param>
    /// <returns>Whether the column exists under SQLite name comparison.</returns>
    private static bool HasColumn(SqliteTableInfo? info, string name)
    {
        if (info is null)
        {
            return true;
        }

        var columns = info.Columns;
        for (var i = 0; i < columns.Count; i++)
        {
            if (SqliteNameComparer.Instance.Equals(columns[i].Name, name))
            {
                return true;
            }
        }

        return false;
    }
}
