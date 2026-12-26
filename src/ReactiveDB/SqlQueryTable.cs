// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Expands constant catalog references into ordinary bound relations.</summary>
internal static class SqlQueryTable
{
    /// <summary>One ordinary or escaped quoted catalog name component.</summary>
    private const string Identifier = """(?:\w+|"(?:[^"]|"")+")""";

    /// <summary>Calls and quoted tokens, scanned together to preserve literal text.</summary>
    private static readonly Regex Calls = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|\\bquery_table\\s*\\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Supported relation introducers.</summary>
    private static readonly Regex Source = new(@"(?:\b(?:FROM|JOIN)|,)\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Literal identifiers accepted by the catalog grammar.</summary>
    private static readonly Regex Name = new(
        @"\A'(?<name>" + Identifier + @"(?:\s*\.\s*" + Identifier + @"){0,2})'\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Optional literal union alignment.</summary>
    private static readonly Regex Alignment = new(
        @"\A(?:by_name\s*(?::=|=)\s*)?(?<value>true|false)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Expands scalar and nonempty list inputs before any source is bound.</summary>
    /// <param name="sql">Comment normalized SQL.</param>
    /// <returns>SQL containing bound derived relations.</returns>
    /// <exception cref="FormatException">An input is not a literal catalog identifier.</exception>
    internal static string Rewrite(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (!sql.Contains("query_table", StringComparison.OrdinalIgnoreCase))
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

            if (!Source.IsMatch(sql.AsSpan(0, call.Index)))
            {
                throw new FormatException("query_table requires a FROM or JOIN source.");
            }

            var close = SqlNesting.Close(sql, call.Index + call.Length);
            var arguments = SqlGrammar.Split(sql[(call.Index + call.Length)..close]);
            var expanded = Expand(arguments);
            result ??= new();
            _ = result.Append(sql, offset, call.Index - offset).Append('(').Append(expanded).Append(')');
            offset = close + 1;
        }

        return result is null ? sql : result.Append(sql.AsSpan(offset)).ToString();
    }

    /// <summary>Validates every literal before producing the union expression.</summary>
    /// <param name="arguments">Input and optional alignment.</param>
    /// <returns>Expanded SELECT expression.</returns>
    /// <exception cref="FormatException">Invalid input or alignment.</exception>
    private static string Expand(string[] arguments)
    {
        const int maximumArguments = 2;
        if (arguments.Length > maximumArguments)
        {
            throw new FormatException("query_table requires a name or list and optional by_name boolean.");
        }

        var input = arguments[0];
        var list = input.StartsWith('[') && input.EndsWith(']');
        var byName = false;
        if (arguments.Length == maximumArguments)
        {
            var alignment = Alignment.Match(arguments[1]);
            if (!list || !alignment.Success)
            {
                throw new FormatException("query_table list alignment requires a literal boolean.");
            }

            byName = alignment.Groups["value"].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        var names = list ? SqlGrammar.Split(input[1..^1]) : [input];
        for (var index = 0; index < names.Length; index++)
        {
            var name = Name.Match(names[index]);
            if (!name.Success)
            {
                throw new FormatException("query_table requires nonempty literal catalog identifiers.");
            }

            names[index] = $"SELECT * FROM {name.Groups[nameof(name)].Value}";
        }

        return string.Join(byName ? " UNION ALL BY NAME " : " UNION ALL ", names);
    }
}
