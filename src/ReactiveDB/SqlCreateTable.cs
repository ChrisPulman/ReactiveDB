// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Boundaries of a CREATE TABLE command after comment and name normalization.</summary>
/// <param name="Name">Bound destination identifier.</param>
/// <param name="Source">Column declaration or query text.</param>
/// <param name="IsQuery">Whether to materialize the source as a query.</param>
/// <param name="Preserve">Whether an existing table should be left intact.</param>
/// <param name="Replace">Whether to replace an existing table.</param>
internal readonly record struct SqlCreateTable(string Name, string Source, bool IsQuery, bool Preserve, bool Replace)
{
    /// <summary>Reads a single table declaration without starting the general mutation matcher.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <param name="creation">Table operation when recognized.</param>
    /// <returns>Whether the entire statement matches the table creation grammar.</returns>
    internal static bool TryRead(ReadOnlySpan<char> sql, out SqlCreateTable creation)
    {
        creation = default;
        sql = sql.TrimStart();
        if (!Take(ref sql, "CREATE"))
        {
            return false;
        }

        var replace = Take(ref sql, "OR");
        if ((replace && !Take(ref sql, "REPLACE")) || !Take(ref sql, "TABLE"))
        {
            return false;
        }

        var candidate = sql;
        var preserve = Take(ref candidate, "IF") && Take(ref candidate, "NOT") && Take(ref candidate, "EXISTS");
        if (preserve)
        {
            sql = candidate;
        }

        var length = NameLength(sql);
        if (length == 0)
        {
            return false;
        }

        var name = sql[..length];
        var source = sql[length..].Trim();
        if (!ReadSource(ref source, out var query))
        {
            return false;
        }

        creation = new(name.ToString(), source.ToString(), query, preserve, replace);
        return true;
    }

    /// <summary>Consumes a keyword and its mandatory whitespace separator.</summary>
    /// <param name="sql">Unconsumed text.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether both the keyword and separator were consumed.</returns>
    private static bool Take(ref ReadOnlySpan<char> sql, string keyword)
    {
        if (sql.Length <= keyword.Length || !sql.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) || !char.IsWhiteSpace(sql[keyword.Length]))
        {
            return false;
        }

        sql = sql[keyword.Length..].TrimStart();
        return true;
    }

    /// <summary>Finds the end of the normalized identifier using the SQL word character set.</summary>
    /// <param name="text">Input starting at the table name.</param>
    /// <returns>Number of identifier characters.</returns>
    private static int NameLength(ReadOnlySpan<char> text)
    {
        var length = 0;
        foreach (var value in text)
        {
            if (!char.IsLetterOrDigit(value) && char.GetUnicodeCategory(value) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.ConnectorPunctuation))
            {
                break;
            }

            length++;
        }

        return length;
    }

    /// <summary>Separates the table body and checks statement boundaries before catalog access.</summary>
    /// <param name="source">Text after the table name.</param>
    /// <param name="query">Whether the source starts with AS.</param>
    /// <returns>Whether the declaration or query is complete.</returns>
    private static bool ReadSource(ref ReadOnlySpan<char> source, out bool query)
    {
        if (source is [.., ';'])
        {
            source = source[..^1].TrimEnd();
        }

        query = Take(ref source, "AS");
        if (!query)
        {
            if (source is not ['(', .., ')'])
            {
                return false;
            }

            source = source[1..^1];
        }

        return !source.IsEmpty && IsSingleStatement(source);
    }

    /// <summary>Pairs string delimiters, including doubled quotes, and rejects unquoted separators.</summary>
    /// <param name="source">Declaration or query body.</param>
    /// <returns>Whether the body is one statement with complete string literals.</returns>
    private static bool IsSingleStatement(ReadOnlySpan<char> source)
    {
        var position = source.IndexOfAny('\'', ';');
        while (position >= 0)
        {
            if (source[position] == ';')
            {
                return false;
            }

            source = source[(position + 1)..];
            var end = source.IndexOf('\'');
            if (end < 0)
            {
                return false;
            }

            source = source[(end + 1)..];
            position = source.IndexOfAny('\'', ';');
        }

        return true;
    }
}
