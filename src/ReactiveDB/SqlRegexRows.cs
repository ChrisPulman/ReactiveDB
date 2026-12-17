// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Routes regular expression row splitting through list expansion.</summary>
internal static class SqlRegexRows
{
    /// <summary>Function calls and quoted tokens that must remain untouched.</summary>
    private static readonly Regex Calls = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|\\bregexp_split_to_table\\s*\\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Converts row splitting calls into expandable list expressions.</summary>
    /// <param name="sql">Original SQL.</param>
    /// <returns>SQL using the shared list splitting semantics.</returns>
    /// <exception cref="FormatException">A row expansion is nested within another split.</exception>
    internal static string Rewrite(string sql)
    {
        if (!sql.Contains("regexp_split_to_table", StringComparison.OrdinalIgnoreCase))
        {
            return sql;
        }

        StringBuilder? result = null;
        var offset = 0;
        foreach (var call in Calls.EnumerateMatches(sql))
        {
            if (sql[call.Index] is '\'' or '"')
            {
                continue;
            }

            if (call.Index < offset)
            {
                throw new FormatException("A row split cannot be nested inside another row split.");
            }

            var end = SqlNesting.Close(sql, call.Index + call.Length);
            result ??= new();
            _ = result.Append(sql, offset, call.Index - offset)
                .Append("unnest(regexp_split_to_array(")
                .Append(sql, call.Index + call.Length, end - call.Index - call.Length)
                .Append("))");
            offset = end + 1;
        }

        return result is null ? sql : result.Append(sql.AsSpan(offset)).ToString();
    }
}
