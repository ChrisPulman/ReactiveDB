// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Follows renamed columns inside conditions, expressions and lists.</summary>
/// <param name="names">New name of each renamed column.</param>
/// <param name="format">Formats a column name where it is read.</param>
internal sealed class SqlRename(IReadOnlyDictionary<string, string> names, Func<string, string> format)
{
    /// <summary>Gets a value indicating whether nothing was renamed.</summary>
    internal bool IsEmpty => names.Count == 0;

    /// <summary>Resolves one name.</summary>
    /// <param name="name">Stored name.</param>
    /// <returns>The current name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Name(string name) => names.GetValueOrDefault(name, name);

    /// <summary>Resolves an index part.</summary>
    /// <param name="part">Column name or expression with an optional direction.</param>
    /// <returns>The current part.</returns>
    internal string Part(string part)
    {
        var (expression, direction) = IndexPart.Parse(part);
        return (names.TryGetValue(expression, out var current) ? current : Text(expression)) + (IndexPart.IsAscending(part) ? IndexPart.Ascending : direction);
    }

    /// <summary>Resolves names in order.</summary>
    /// <param name="items">Stored names.</param>
    /// <returns>The current names.</returns>
    internal IReadOnlyList<string> Names(IReadOnlyList<string> items) => IsEmpty ? items : SqlList.Map(items, Name);

    /// <summary>Replaces names inside an expression that can be absent.</summary>
    /// <param name="sql">Expression, or null.</param>
    /// <returns>The expression with current names, or null.</returns>
    internal string? Optional(string? sql) => sql is null ? null : Text(sql);

    /// <summary>Replaces names inside SQL. Quoted text and function names keep their spelling.</summary>
    /// <param name="sql">Expression.</param>
    /// <returns>The expression with current names.</returns>
    internal string Text(string sql)
    {
        if (IsEmpty)
        {
            return sql;
        }

        var result = new StringBuilder(sql.Length);
        var copied = 0;
        var tokens = new SqlTokens(sql);
        while (tokens.MoveNext())
        {
            var isName = tokens.Kind is SqlTokenKind.Name || (tokens.Kind is SqlTokenKind.Word && !sql.AsSpan(tokens.End).TrimStart().StartsWith('('));
            if (!isName || !names.TryGetValue(tokens.Name, out var current))
            {
                continue;
            }

            _ = result.Append(sql, copied, tokens.Start - copied).Append(format(current));
            copied = tokens.End;
        }

        return result.Append(sql, copied, sql.Length - copied).ToString();
    }
}
