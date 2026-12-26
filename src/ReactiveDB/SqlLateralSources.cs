// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Connects dependent table functions to the ordinary lateral relation binder.</summary>
internal static class SqlLateralSources
{
    /// <summary>Moves source ordinality into the generated relation.</summary>
    internal static readonly Regex Ordinality = new(
        @"\A\s+WITH\s+ORDINALITY\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Finds candidate join inputs outside quoted SQL values and identifiers.</summary>
    private static readonly Regex Inputs = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|(?:\bJOIN|,)\s*(?<lateral>LATERAL\s+)?(?<call>(?:(?<json>json_each|json_tree)|range|generate_series|repeat|sql_tokenize|app_[A-Za-z0-9_]+)\s*\()""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Normalizes dependent function inputs to reusable derived relations.</summary>
    /// <param name="sql">Original statement.</param>
    /// <returns>Normalized statement.</returns>
    internal static string Expand(string sql)
    {
        if (!MayContainSource(sql))
        {
            return sql;
        }

        var matches = Inputs.Matches(sql);
        for (var index = matches.Count - 1; index >= 0; index--)
        {
            var match = matches[index];
            if (match.Groups["call"].Success)
            {
                sql = Rewrite(sql, match);
            }
        }

        return sql;
    }

    /// <summary>Skips scanning queries that mention none of the supported function names.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether the statement might contain a matching function.</returns>
    private static bool MayContainSource(string sql) =>
        sql.Contains("app_", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("sql_tokenize", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("range", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("repeat", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("generate_series", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("json_each", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("json_tree", StringComparison.OrdinalIgnoreCase);

    /// <summary>Wraps a function while leaving its outer relation alias in scope.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="match">Candidate function source.</param>
    /// <returns>Rewritten statement or the original text.</returns>
    private static string Rewrite(string sql, Match match)
    {
        var start = match.Index + match.Length;
        var comma = sql[match.Index] == ',';
        var explicitLateral = match.Groups["lateral"].Success;
        if (!explicitLateral && comma && !SqlNesting.InSourceList(sql.AsSpan(0, match.Index)))
        {
            return sql;
        }

        var close = SqlNesting.Close(sql, start);
        var json = match.Groups["json"].Success;
        if (!explicitLateral && !json && !comma && !SqlSeries.UsesScalarArguments(sql[start..close]))
        {
            return sql;
        }

        var (function, suffix) = MoveModifiers(sql[match.Groups["call"].Index..(close + 1)], sql[(close + 1)..], json);
        return $"{sql[..match.Index]}{(comma ? ", LATERAL" : "JOIN LATERAL")} (SELECT * FROM {function}){suffix}";
    }

    /// <summary>Keeps labels and ordinality with the function they modify.</summary>
    /// <param name="function">Function call.</param>
    /// <param name="suffix">Text after the function.</param>
    /// <param name="json">Whether the wrapped source is a JSON traversal.</param>
    /// <returns>Inner and outer SQL fragments.</returns>
    private static (string Function, string Suffix) MoveModifiers(string function, string suffix, bool json)
    {
        if (!json && Ordinality.Match(suffix) is { Success: true } ordinality)
        {
            function += ordinality.Value;
            suffix = suffix[ordinality.Length..];
        }

        suffix = SqlNesting.SkipAlias(suffix, out var aliases);
        return (aliases.Length == 0 ? function : $"{function} AS __source_labels({aliases})", suffix);
    }
}
